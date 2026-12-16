using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Wlniao
{
    /// <summary>
    /// 轻量 HTTP 服务。请求体保留原始字节，响应支持字节/字符串两种输出，不依赖运行时反射序列化，可用于 NativeAOT。
    /// </summary>
    public class Http : IDisposable
    {
        /// <summary>
        /// 监听的端口；设为 0 时由系统分配，Start 后可从 BoundPort 读取
        /// </summary>
        public int ListenPort = 80;

        /// <summary>
        /// 实际绑定的端口（ListenPort = 0 时由系统分配）
        /// </summary>
        public int BoundPort { get; private set; }

        /// <summary>
        /// 单个请求（含头与体）允许的最大字节数，默认 1MB；可通过 WLN_HTTP_MAX_REQUEST_SIZE 配置
        /// </summary>
        public int MaxRequestSize { get; set; }

        /// <summary>
        /// 最大并发连接数，默认 100；可通过 WLN_HTTP_MAX_CONNECTIONS 配置
        /// </summary>
        public int MaxConnections { get; set; }

        /// <summary>
        /// 连接满时排队等待的毫秒数，默认 5000；超时返回 503。可通过 WLN_HTTP_QUEUE_WAIT_MS 配置
        /// </summary>
        public int ConnectionQueueWaitMs { get; set; }

        /// <summary>
        /// 请求处理程序
        /// </summary>
        public Action<Context> Handler { get; set; }

        private SemaphoreSlim _connectionSlots;
        private Socket _listener;
        private readonly CancellationTokenSource _stopSource = new CancellationTokenSource();
        private readonly object _activeLock = new object();
        private int _activeConnections;
        private int _started;
        private int _disposed;

        /// <summary>
        /// 单次请求上下文
        /// </summary>
        public class Context
        {
            private string _contentType = "text/plain; charset=utf-8";
            /// <summary>
            /// 请求时间（Unix 秒）
            /// </summary>
            public long Time { get; set; }
            /// <summary>
            /// 响应状态
            /// </summary>
            public int StatusCode = 200;
            /// <summary>
            /// 自定义状态原因短语；为空时按 StatusCode 取标准值
            /// </summary>
            public string ReasonPhrase { get; set; }
            /// <summary>
            /// URL 解码后的请求路径
            /// </summary>
            public string Path { get; set; }
            /// <summary>
            /// URL 解码前的原始请求路径
            /// </summary>
            public string RawPath { get; set; }
            /// <summary>
            /// 原始查询串（第一个 ? 之后的内容，不解码）
            /// </summary>
            public string Query { get; set; }
            /// <summary>
            /// 已解析并解码的查询参数；同名键取最后一个值
            /// </summary>
            public Dictionary<string, string> QueryParams { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
            /// <summary>
            /// 请求方式（大写）
            /// </summary>
            public string Method { get; set; }
            /// <summary>
            /// 客户端IP
            /// </summary>
            public string ClientIP { get; set; }
            /// <summary>
            /// 请求体的 UTF-8 字符串视图；二进制内容请用 RequestBytes
            /// </summary>
            public string Request { get; set; }
            /// <summary>
            /// 请求体原始字节（GET/PUT 等任意方法均可用）
            /// </summary>
            public byte[] RequestBytes { get; set; }
            /// <summary>
            /// 请求头（键不区分大小写）
            /// </summary>
            public Dictionary<string, string> Headers { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>
            /// 输出内容（字符串，需由处理器自行序列化；二进制响应请使用 ResponseBytes）
            /// </summary>
            public string Response { get; set; }
            /// <summary>
            /// 原始二进制输出（优先级高于 Response；用于图片、文件等非文本响应）
            /// </summary>
            public byte[] ResponseBytes { get; set; }
            /// <summary>
            /// 自定义响应头（键不区分大小写）；Content-Type 请用 ContentType 属性设置
            /// </summary>
            public Dictionary<string, string> ResponseHeaders { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>
            /// 身份令牌，来自不区分大小写的 Token 请求头
            /// </summary>
            public string AuthToken { get; set; }
            /// <summary>
            /// 输出 Content-Type；设为空或 null 恢复默认值 text/plain; charset=utf-8
            /// </summary>
            [System.Text.Json.Serialization.JsonIgnore]
            public string ContentType
            {
                get
                {
                    return _contentType;
                }
                set
                {
                    _contentType = string.IsNullOrEmpty(value) ? "text/plain; charset=utf-8" : value;
                }
            }

            /// <summary>
            /// 读取请求头（不区分大小写）
            /// </summary>
            public string GetHeader(string name)
            {
                return string.IsNullOrEmpty(name) || Headers == null ? null : Headers.TryGetValue(name, out var value) ? value : null;
            }
        }

        /// <summary>
        /// 创建 HTTP 服务
        /// </summary>
        public Http(int port = 80)
        {
            ListenPort = port;
            MaxRequestSize = ReadConfig("WLN_HTTP_MAX_REQUEST_SIZE", 1024 * 1024, false);
            MaxConnections = ReadConfig("WLN_HTTP_MAX_CONNECTIONS", 100, false);
            ConnectionQueueWaitMs = ReadConfig("WLN_HTTP_QUEUE_WAIT_MS", 5000, true);
            Handler = new Action<Context>((ctx) => { Console.WriteLine("default handler unregistered"); });
        }

        /// <summary>
        /// 启动服务（阻塞当前线程直到 Stop 或监听失败）
        /// </summary>
        public void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0)
            {
                throw new InvalidOperationException("HTTP server already started");
            }
            if (_disposed != 0)
            {
                throw new ObjectDisposedException(nameof(Http));
            }
            _connectionSlots = new SemaphoreSlim(MaxConnections, MaxConnections);
            try
            {
                _listener = new Socket(SocketType.Stream, ProtocolType.Tcp);
                _listener.Bind(new IPEndPoint(IPAddress.Any, ListenPort));
                _listener.Listen(MaxConnections);
                BoundPort = ((IPEndPoint)_listener.LocalEndPoint).Port;
                Console.WriteLine("Http listening on: http://127.0.0.1:" + BoundPort, ConsoleColor.DarkGreen);
                while (!_stopSource.IsCancellationRequested)
                {
                    Socket socket;
                    try
                    {
                        socket = _listener.Accept();
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                    catch (SocketException) when (_stopSource.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (SocketException ex)
                    {
                        Log.Loger.Error("Http.Accept:" + ex.Message);
                        continue;
                    }
                    Interlocked.Increment(ref _activeConnections);
                    var accepted = socket;
                    Task.Run(() => HandleSocket(accepted));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }

        /// <summary>
        /// 停止服务：关闭监听并等待在途请求结束（最多等待 timeout）
        /// </summary>
        public void Stop(TimeSpan timeout = default)
        {
            if (!_stopSource.IsCancellationRequested)
            {
                _stopSource.Cancel();
            }
            try { _listener?.Shutdown(SocketShutdown.Both); } catch { }
            try { _listener?.Dispose(); } catch { }
            if (timeout <= TimeSpan.Zero)
            {
                timeout = TimeSpan.FromSeconds(5);
            }
            var deadline = DateTime.UtcNow + timeout;
            lock (_activeLock)
            {
                while (_activeConnections > 0)
                {
                    var remain = deadline - DateTime.UtcNow;
                    if (remain <= TimeSpan.Zero)
                    {
                        break;
                    }
                    Monitor.Wait(_activeLock, remain);
                }
            }
        }

        /// <summary>
        /// 停止服务并释放内部资源
        /// </summary>
        public void Dispose()
        {
            Stop(TimeSpan.FromSeconds(1));
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }
            _stopSource.Dispose();
            _connectionSlots?.Dispose();
        }

        private void HandleSocket(Socket socket)
        {
            var acquired = false;
            try
            {
                if (!_connectionSlots.Wait(ConnectionQueueWaitMs))
                {
                    SendSimpleResponse(socket, 503, "Service Unavailable", "HTTP server is busy, please retry later");
                    return;
                }
                acquired = true;
                socket.ReceiveTimeout = 30000;
                socket.SendTimeout = 3000;

                var start = DateTime.UtcNow;
                if (!TryReadRequest(socket, MaxRequestSize, out var requestLine, out var headers, out var body))
                {
                    return;
                }

                var ctx = new Context
                {
                    Time = (long)(start - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds,
                    StatusCode = 200,
                    Path = "/",
                    Query = "",
                    Request = Encoding.UTF8.GetString(body),
                    ClientIP = (socket.RemoteEndPoint as IPEndPoint)?.Address.MapToIPv4().ToString(),
                    Headers = headers,
                    AuthToken = GetHeaderValue(headers, "Token"),
                    RequestBytes = body
                };
                ParseTarget(requestLine, ctx);
                try
                {
                    Handler(ctx);
                }
                catch (Exception ex)
                {
                    ctx.StatusCode = 500;
                    ctx.Response = ex.Message;
                    ctx.ResponseBytes = null;
                    Log.Loger.Error("Http.Handler:" + ex.Message);
                }
                SendResponse(socket, start, ctx);
            }
            catch (Exception ex)
            {
                Log.Loger.Error("Error:" + ex.Message);
            }
            finally
            {
                if (acquired)
                {
                    try { _connectionSlots.Release(); } catch { }
                }
                try { socket.Shutdown(SocketShutdown.Both); } catch { }
                try { socket.Dispose(); } catch { }
                lock (_activeLock)
                {
                    _activeConnections--;
                    Monitor.PulseAll(_activeLock);
                }
            }
        }

        private static bool TryReadRequest(Socket socket, int maxRequestSize, out string[] requestLine, out Dictionary<string, string> headers, out byte[] body)
        {
            requestLine = Array.Empty<string>();
            headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            body = Array.Empty<byte>();
            var buffer = new List<byte>(8192);
            var chunk = new byte[8192];
            var headerEnd = -1;
            var headerMatch = 0;
            var scanned = 0;
            while (true)
            {
                if (!ReceiveMore(socket, chunk, buffer, maxRequestSize))
                {
                    return false;
                }
                if (headerEnd < 0)
                {
                    while (scanned < buffer.Count)
                    {
                        var b = buffer[scanned++];
                        if (b == HeaderEndBytes[headerMatch])
                        {
                            headerMatch++;
                            if (headerMatch == HeaderEndBytes.Length)
                            {
                                headerEnd = scanned - HeaderEndBytes.Length;
                                break;
                            }
                        }
                        else
                        {
                            headerMatch = b == HeaderEndBytes[0] ? 1 : 0;
                        }
                    }
                    if (headerEnd < 0)
                    {
                        continue;
                    }
                    ParseHeaders(Encoding.UTF8.GetString(buffer.GetRange(0, headerEnd).ToArray()), out requestLine, headers);
                    if (requestLine.Length < 2)
                    {
                        SendSimpleResponse(socket, 400, "Bad Request", "Malformed request line");
                        return false;
                    }
                    var transferEncoding = GetHeaderValue(headers, "Transfer-Encoding");
                    if (!string.IsNullOrEmpty(transferEncoding) && transferEncoding.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return TryReadChunkedBody(socket, chunk, buffer, headerEnd + 4, maxRequestSize, out body);
                    }
                    var length = ReadContentLength(headers);
                    if (length > 0)
                    {
                        if (headerEnd + 4L + length > maxRequestSize)
                        {
                            SendSimpleResponse(socket, 413, "Payload Too Large", "HTTP request too large");
                            return false;
                        }
                        var needed = headerEnd + 4 + length;
                        while (buffer.Count < needed)
                        {
                            if (!ReceiveMore(socket, chunk, buffer, maxRequestSize))
                            {
                                return false;
                            }
                        }
                        body = buffer.GetRange(headerEnd + 4, length).ToArray();
                    }
                    return true;
                }
            }
        }

        private static bool TryReadChunkedBody(Socket socket, byte[] chunk, List<byte> buffer, int start, int maxRequestSize, out byte[] body)
        {
            body = Array.Empty<byte>();
            var bodyBuffer = new List<byte>();
            var pos = start;
            while (true)
            {
                var lineEnd = IndexOfCRLF(buffer, pos);
                while (lineEnd < 0)
                {
                    if (!ReceiveMore(socket, chunk, buffer, maxRequestSize))
                    {
                        return false;
                    }
                    lineEnd = IndexOfCRLF(buffer, pos);
                }
                var sizeLine = Encoding.ASCII.GetString(buffer.GetRange(pos, lineEnd - pos).ToArray());
                pos = lineEnd + 2;
                var extension = sizeLine.IndexOf(';');
                if (extension >= 0)
                {
                    sizeLine = sizeLine.Substring(0, extension);
                }
                if (!int.TryParse(sizeLine.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var size) || size < 0)
                {
                    SendSimpleResponse(socket, 400, "Bad Request", "Invalid chunk size");
                    return false;
                }
                if (size == 0)
                {
                    while (true)
                    {
                        var trailerEnd = IndexOfCRLF(buffer, pos);
                        if (trailerEnd < 0)
                        {
                            if (!ReceiveMore(socket, chunk, buffer, maxRequestSize))
                            {
                                return false;
                            }
                            continue;
                        }
                        var emptyLine = trailerEnd == pos;
                        pos = trailerEnd + 2;
                        if (emptyLine)
                        {
                            body = bodyBuffer.ToArray();
                            return true;
                        }
                    }
                }
                if (bodyBuffer.Count + size > maxRequestSize)
                {
                    SendSimpleResponse(socket, 413, "Payload Too Large", "HTTP request too large");
                    return false;
                }
                while (buffer.Count < pos + size + 2)
                {
                    if (!ReceiveMore(socket, chunk, buffer, maxRequestSize))
                    {
                        return false;
                    }
                }
                bodyBuffer.AddRange(buffer.GetRange(pos, size));
                pos += size + 2;
            }
        }

        private static bool ReceiveMore(Socket socket, byte[] chunk, List<byte> buffer, int maxRequestSize)
        {
            var received = socket.Receive(chunk, chunk.Length, SocketFlags.None);
            if (received <= 0)
            {
                return false;
            }
            for (var i = 0; i < received; i++)
            {
                buffer.Add(chunk[i]);
            }
            if (buffer.Count > maxRequestSize)
            {
                SendSimpleResponse(socket, 413, "Payload Too Large", "HTTP request too large");
                return false;
            }
            return true;
        }

        private static int IndexOfCRLF(List<byte> buffer, int start)
        {
            for (var i = start; i + 1 < buffer.Count; i++)
            {
                if (buffer[i] == 13 && buffer[i + 1] == 10)
                {
                    return i;
                }
            }
            return -1;
        }

        private static void ParseHeaders(string headerText, out string[] requestLine, Dictionary<string, string> headers)
        {
            requestLine = Array.Empty<string>();
            var lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            for (var i = 0; i < lines.Length; i++)
            {
                if (i == 0)
                {
                    requestLine = lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    continue;
                }
                var colon = lines[i].IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }
                headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }
        }

        private static void ParseTarget(string[] requestLine, Context ctx)
        {
            if (requestLine.Length < 2)
            {
                return;
            }
            ctx.Method = requestLine[0].ToUpperInvariant();
            var target = requestLine[1];
            var question = target.IndexOf('?');
            ctx.RawPath = question < 0 ? target : target.Substring(0, question);
            ctx.Path = Decode(ctx.RawPath);
            ctx.QueryParams = new Dictionary<string, string>(StringComparer.Ordinal);
            if (question < 0)
            {
                return;
            }
            ctx.Query = target.Substring(question + 1);
            foreach (var pair in ctx.Query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var equal = pair.IndexOf('=');
                if (equal < 0)
                {
                    ctx.QueryParams[Decode(pair)] = "";
                }
                else
                {
                    ctx.QueryParams[Decode(pair.Substring(0, equal))] = Decode(pair.Substring(equal + 1));
                }
            }
        }

        private static string Decode(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }
            try
            {
                return Text.StringUtil.UrlDecode(value, "utf-8");
            }
            catch
            {
                return value;
            }
        }

        private static string GetHeaderValue(Dictionary<string, string> headers, string name)
        {
            return headers == null ? null : headers.TryGetValue(name, out var value) ? value : null;
        }

        private static int ReadContentLength(Dictionary<string, string> headers)
        {
            var value = GetHeaderValue(headers, "Content-Length");
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) && length >= 0 ? length : 0;
        }

        private static void SendResponse(Socket socket, DateTime start, Context ctx)
        {
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(ctx.StatusCode).Append(' ').Append(GetReasonPhrase(ctx.StatusCode, ctx.ReasonPhrase)).Append("\r\n");
            sb.Append("Date: ").Append(DateTime.UtcNow.ToString("r")).Append("\r\n");
            sb.Append("Server: wlniao/1.0\r\n");
            sb.Append("X-UseTime: ").Append(DateTime.UtcNow.Subtract(start).TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)).Append("ms\r\n");
            sb.Append("Connection: close\r\n");
            var data = ctx.ResponseBytes;
            if (data == null && !string.IsNullOrEmpty(ctx.Response))
            {
                data = Encoding.UTF8.GetBytes(ctx.Response);
            }
            if (ctx.StatusCode != 204 && ctx.StatusCode != 304)
            {
                sb.Append("Content-Type: ").Append(ctx.ContentType).Append("\r\n");
                sb.Append("Content-Length: ").Append(data == null ? 0 : data.Length).Append("\r\n");
            }
            if (ctx.ResponseHeaders != null)
            {
                foreach (var item in ctx.ResponseHeaders)
                {
                    if (IsReservedHeader(item.Key))
                    {
                        continue;
                    }
                    sb.Append(item.Key).Append(": ").Append(item.Value).Append("\r\n");
                }
            }
            sb.Append("\r\n");
            SendAll(socket, Encoding.UTF8.GetBytes(sb.ToString()));
            if (data != null && data.Length > 0)
            {
                SendAll(socket, data);
            }
        }

        private static bool IsReservedHeader(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }
            return name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Connection", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Date", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Server", StringComparison.OrdinalIgnoreCase)
                || name.Equals("X-UseTime", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetReasonPhrase(int statusCode, string custom)
        {
            if (!string.IsNullOrEmpty(custom))
            {
                return custom;
            }
            return statusCode switch
            {
                200 => "OK",
                201 => "Created",
                202 => "Accepted",
                204 => "No Content",
                301 => "Moved Permanently",
                302 => "Found",
                304 => "Not Modified",
                400 => "Bad Request",
                401 => "Unauthorized",
                403 => "Forbidden",
                404 => "Not Found",
                405 => "Method Not Allowed",
                408 => "Request Timeout",
                409 => "Conflict",
                410 => "Gone",
                413 => "Payload Too Large",
                415 => "Unsupported Media Type",
                429 => "Too Many Requests",
                500 => "Internal Server Error",
                501 => "Not Implemented",
                502 => "Bad Gateway",
                503 => "Service Unavailable",
                504 => "Gateway Timeout",
                _ => ""
            };
        }

        private static void SendAll(Socket socket, byte[] data)
        {
            var sent = 0;
            while (sent < data.Length)
            {
                var count = socket.Send(data, sent, data.Length - sent, SocketFlags.None);
                if (count <= 0)
                {
                    break;
                }
                sent += count;
            }
        }

        private static int ReadConfig(string key, int defaultValue, bool allowZero)
        {
            var raw = Config.GetConfigs(key);
            if (int.TryParse(raw, out var value) && (allowZero ? value >= 0 : value > 0))
            {
                return value;
            }
            return defaultValue;
        }

        /// <summary>
        /// HTTP 头结束符
        /// </summary>
        private static readonly byte[] HeaderEndBytes = { 13, 10, 13, 10 };

        /// <summary>
        /// 发送简单文本响应；用于连接满、请求过大等前置拒绝场景
        /// </summary>
        private static void SendSimpleResponse(Socket socket, int statusCode, string reason, string message)
        {
            try
            {
                var body = Encoding.UTF8.GetBytes(message ?? "");
                var header = $"HTTP/1.1 {statusCode} {reason}\r\n" +
                             $"Date: {DateTime.UtcNow.ToString("r")}\r\n" +
                             "Server: wlniao/1.0\r\n" +
                             "Content-Type: text/plain; charset=utf-8\r\n" +
                             $"Content-Length: {body.Length}\r\n" +
                             "Connection: close\r\n\r\n";
                var headerBytes = Encoding.UTF8.GetBytes(header);
                SendAll(socket, headerBytes);
                if (body.Length > 0)
                {
                    SendAll(socket, body);
                }
            }
            catch (Exception ex)
            {
                Log.Loger.Error("SendSimpleResponse:" + ex.Message);
            }
        }
    }
}
