/*==============================================================================
    文件名称：RedisClient.cs
    适用环境：CoreCLR 5.0,.NET Framework 2.0/4.0/5.0
    功能描述：Redis客户端封装
================================================================================
 
    Copyright 2017 XieChaoyi

    Licensed under the Apache License, Version 2.0 (the "License");
    you may not use this file except in compliance with the License.
    You may obtain a copy of the License at

               http://www.apache.org/licenses/LICENSE-2.0

    Unless required by applicable law or agreed to in writing, software
    distributed under the License is distributed on an "AS IS" BASIS,
    WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
    See the License for the specific language governing permissions and
    limitations under the License.
===============================================================================*/
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Wlniao.Log;
using Wlniao.Runtime;

namespace Wlniao.Net
{
    /// <summary>
    /// Redis 错误日志节流：同一类失败在一个窗口内只输出一次，窗口内被抑制的条数在下次输出时附带。
    /// </summary>
    internal static class RedisErrorLog
    {
        private sealed class State
        {
            public long LastTicks;
            public int Suppressed;
        }

        private static readonly Dictionary<string, State> States = new Dictionary<string, State>(StringComparer.Ordinal);
        private static readonly object Sync = new object();

        /// <summary>
        /// 按类别（key）输出节流后的错误日志。
        /// </summary>
        /// <param name="key">日志类别，如 Caching.Redis.Get / RedisClient.Connect</param>
        /// <param name="message">完整日志内容</param>
        /// <param name="level">日志级别</param>
        internal static void Topic(string key, string message, LogLevel level = LogLevel.Error)
        {
            var seconds = 180;
            if (int.TryParse(Config.GetConfigs("WLN_REDIS_ERROR_LOG_INTERVAL"), out var configured) && configured > 0)
            {
                seconds = configured;
            }
            var intervalTicks = TimeSpan.FromSeconds(seconds).Ticks;
            var now = DateTime.UtcNow.Ticks;
            int suppressed;
            lock (Sync)
            {
                if (!States.TryGetValue(key, out var state))
                {
                    state = new State();
                    States.Add(key, state);
                }
                if (state.LastTicks > 0 && now - state.LastTicks < intervalTicks)
                {
                    state.Suppressed++;
                    return;
                }
                state.LastTicks = now;
                suppressed = state.Suppressed;
                state.Suppressed = 0;
            }
            Loger.Topic("xcore", suppressed > 0 ? $"{message} (suppressed {suppressed} similar messages)" : message, level);
        }
    }

    /// <summary>
    /// Redis客户端
    /// </summary>
    public class RedisClient : IDisposable
    {
        /// <summary>
        /// 当前选中的数据库
        /// </summary>
        public int SelectDb = 0;
        /// <summary>
        /// 
        /// </summary>
        public string Username = null;
        /// <summary>
        /// 
        /// </summary>
        public string Password = null;
        
        /// <summary>
        /// 数据处理编码
        /// </summary>
        public Encoding Encoding { get; set; }= Encoding.UTF8;
        
        /// <summary>
        /// Socket 是否正在使用 Nagle 算法。
        /// </summary>
        public bool NoDelaySocket { get; set; } = true;
        
        /// <summary>
        /// 
        /// </summary>
        private List<WlnSocket> _socketList = new List<WlnSocket>();
        
        /// <summary>
        /// 连接终结点集合
        /// </summary>
        internal List<EndPoint> EndPointList = new List<EndPoint>();
        
        private readonly object _lock = new object();
        
        private const int MaxConnections = 30; // 最大连接数限制
        
        private const int ConnectionTimeoutSeconds = 120; // 2分钟超时

        // 单条 Redis 命令的发送/接收超时
        private const int SocketTimeoutSeconds = 5;

        /// <summary>
        /// 建立 TCP 连接的超时（秒）。独立于池满等待与收发超时；Send/ReceiveTimeout 不约束 Connect。
        /// </summary>
        public const int ConnectTimeoutSeconds = 3;
        
        // 获取连接的最大等待时间（秒）
        private const int GetConnectionMaxWaitSeconds = 5;
        
        // 等待重试间隔（毫秒）
        private const int WaitRetryIntervalMs = 10;

        private bool _disposed = false;
        
        /// <summary>
        /// 
        /// </summary>
        public RedisClient()
        {
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="endpoint"></param>
        public RedisClient(EndPoint endpoint)
        {
            EndPointList.Add(endpoint);
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="endpoint"></param>
        /// <param name="password"></param>
        public RedisClient(EndPoint endpoint, string password)
        {
            Password = password;
            EndPointList.Add(endpoint);
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="endpoint"></param>
        /// <param name="username"></param>
        /// <param name="password"></param>
        /// <param name="nagle"></param>
        public RedisClient(EndPoint endpoint, string username, string password, bool nagle = false)
        {
            Username = username;
            Password = password;
            NoDelaySocket = nagle;
            EndPointList.Add(endpoint);
        }
        
        /// <summary>
        /// 
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
        
        /// <summary>
        /// 
        /// </summary>
        /// <param name="disposing"></param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed || !disposing)
            {
                return;
            }
            lock (_lock)
            {
                foreach (var socket in _socketList)
                {
                    try
                    {
                        socket?.Shutdown(SocketShutdown.Both);
                        socket?.Close();
                        socket?.Dispose();
                    }
                    catch { /* 忽略清理异常 */ }
                }
                _socketList.Clear();
            }
            _disposed = true;
        }
        
        /// <summary>
        /// 
        /// </summary>
        /// <param name="endpoint"></param>
        public void AddEndPoint(EndPoint endpoint)
        {
            EndPointList.Add(endpoint);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public string Get(string key)
        {
            WlnSocket socket = null;
            try
            {
                socket = GetSocket();
                var byteKey = Encoding.UTF8.GetBytes(key);
                return ResToText(SendCommand(socket, RedisCommand.Get, byteKey));
            }
            catch
            {
                ReleaseSocket(socket, true);
                throw;
            }
            finally
            {
                if (socket != null)
                {
                    ReleaseSocket(socket);
                }
            }
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="expire"></param>
        public bool Set(string key, byte[] value, int expire)
        {
            WlnSocket socket = null;
            try
            {
                socket = GetSocket();
                var byteKey = Encoding.UTF8.GetBytes(key);
                if (expire > 0)
                {
                    return ResToBool(SetByPipeline(socket, byteKey, value, expire));
                }
                // expire<=0 与 InMemory/FileCache 对齐：立即过期（EXPIRE 0 会删键，写完读不到）
                return ResToBool(SetByPipeline(socket, byteKey, value, 0));
            }
            catch
            {
                ReleaseSocket(socket, true);
                throw;
            }
            finally
            {
                if (socket != null)
                {
                    ReleaseSocket(socket);
                }
            }
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        public bool KeyDelete(string key)
        {
            WlnSocket socket = null;
            try
            {
                socket = GetSocket();
                var byteKey = Encoding.UTF8.GetBytes(key);
                return ResToBool(SendCommand(socket, RedisCommand.Del, byteKey));
            }
            catch
            {
                ReleaseSocket(socket, true);
                throw;
            }
            finally
            {
                if (socket != null)
                {
                    ReleaseSocket(socket);
                }
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        public bool KeyExists(string key)
        {
            WlnSocket socket = null;
            try
            {
                socket = GetSocket();
                var byteKey = Encoding.UTF8.GetBytes(key);
                return ResToBool(SendCommand(socket, RedisCommand.Exists, byteKey));
            }
            catch
            {
                ReleaseSocket(socket, true);
                throw;
            }
            finally
            {
                if (socket != null)
                {
                    ReleaseSocket(socket);
                }
            }
        }


        #region 命令类型定义
        /// <summary>
        /// Redis命令
        /// </summary>
        public enum RedisCommand
        {
            /// <summary>
            /// 简单密码认证
            /// </summary>
            Auth,
            /// <summary>
            /// 关闭当前连接
            /// </summary>
            Quit,
            /// <summary>
            /// 切换到指定的数据库
            /// </summary>
            Select,
            /// <summary>
            /// Redis信息
            /// </summary>
            Info,
            /// <summary>
            /// 添加或更新一个值
            /// </summary>
            Set,
            /// <summary>
            /// 删除键
            /// </summary>
            Del,
            /// <summary>
            /// 获取一个key的值
            /// </summary>
            Get,
            /// <summary>
            /// 查询键
            /// </summary>
            Keys,
            /// <summary>
            /// 确认一个key是否存在
            /// </summary>
            Exists,
            /// <summary>
            /// 设置过期时间
            /// </summary>
            Expire,
            /// <summary>
            /// 标记一个事务块开始
            /// </summary>
            Multi,
            /// <summary>
            /// 执行所有 MULTI 之后发的命令
            /// </summary>
            Exec,
            /// <summary>
            /// 将数据同步保存到磁盘
            /// </summary>
            Save,
            /// <summary>
            /// 将数据异步保存到磁盘
            /// </summary>
            BgSave,
        }
        #endregion

        #region 通讯处理方法
        private void CleanupInvalidSockets()
        {
            var socketsToRemove = _socketList.Where(s => s.Catch || !s.Connected || (DateTime.UtcNow.Ticks - s.LastUse) > TimeSpan.FromSeconds(ConnectionTimeoutSeconds).Ticks).ToList();
            foreach (var socket in socketsToRemove)
            {
                try
                {
                    _socketList.Remove(socket);
                    if (socket.Connected)
                    {
                        socket.Shutdown(SocketShutdown.Both);
                    }
                    socket.Close();
                    socket.Dispose();
                }
                catch { /* 忽略清理异常 */ }
            }
        }

        /// <summary>
        /// 从连接池获取一个实例
        /// </summary>
        /// <returns></returns>
        private WlnSocket GetSocket()
        {
            WlnSocket socket = null;
            
            try
            {
                lock (_lock)
                {
                    // 清理过期和异常连接
                    CleanupInvalidSockets();
                    
                    // 寻找可用连接
                    foreach (var s in _socketList.OrderBy(a => a.LastUse))
                    {
                        if (!s.Using && s.Connected && !s.Catch)
                        {
                            s.Using = true;
                            s.LastUse = DateTime.UtcNow.Ticks;
                            socket = s;
                            break;
                        }
                    }
                }
                
                if (socket != null)
                {
                    return socket;
                }
                
                // 如果没有可用连接，创建新连接
                socket = CreateNewConnection();
                
                // 将新连接加入池
                lock (_lock)
                {
                    _socketList.Add(socket);
                }
                
                return socket;
            }
            catch
            {
                // 如果获取连接失败，确保释放资源
                if (socket != null && !_socketList.Contains(socket))
                {
                    // 新创建的连接，直接释放
                    try
                    {
                        if (socket.Connected)
                        {
                            socket.Shutdown(SocketShutdown.Both);
                        }
                        socket.Close();
                        socket.Dispose();
                    }
                    catch { /* 忽略清理异常 */ }
                }
                throw;
            }
        }
        
        /// <summary>
        /// 创建新连接
        /// </summary>
        /// <returns></returns>
        private WlnSocket CreateNewConnection()
        {
            // 检查是否达到最大连接数限制
            var startTime = DateTime.UtcNow;
            while (true)
            {
                lock (_lock)
                {
                    CleanupInvalidSockets();
                    if (_socketList.Count < MaxConnections)
                    {
                        break;
                    }

                    // 检查是否有可用连接
                    foreach (var s in _socketList.OrderBy(a => a.LastUse))
                    {
                        if (!s.Using && s.Connected && !s.Catch)
                        {
                            s.Using = true;
                            s.LastUse = DateTime.UtcNow.Ticks;
                            return s;
                        }
                    }
                }

                // 检查是否超时
                if ((DateTime.UtcNow - startTime).TotalSeconds > GetConnectionMaxWaitSeconds)
                {
                    throw new XCoreException($"Redis: 获取连接超时，等待时间超过 {GetConnectionMaxWaitSeconds} 秒，当前连接数: {_socketList.Count}, 最大连接数: {MaxConnections}", 500);
                }

                // 等待后重试
                System.Threading.Thread.Sleep(WaitRetryIntervalMs);
            }

            // 在锁外创建并复用同一个 socket 对象（避免在锁内执行网络IO）
            var connMsg = "Redis connection configuration error: not config server";

            foreach (var endPoint in EndPointList)
            {
                var newsocket = new WlnSocket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
                {
                    Using = true,
                    LastUse = DateTime.UtcNow.Ticks,
                    NoDelay = NoDelaySocket,
                    SendTimeout = SocketTimeoutSeconds * 1000,
                    ReceiveTimeout = SocketTimeoutSeconds * 1000
                };
                try
                {
                    // 不使用带 CancellationToken 的 ConnectAsync 重载：.NET 10 之前，取消与连接完成竞态时
                    // 它可能“成功返回但 socket 未连接”（dotnet/runtime#75889），会把可达的 Redis 误判为
                    // connect failed。超时改由独立计时任务 + 关闭 socket 实现，SendTimeout/ReceiveTimeout
                    // 只约束收发，无法约束 Connect。
                    var connectTask = newsocket.ConnectAsync(endPoint);
                    using (var cts = new CancellationTokenSource())
                    {
                        var timeoutTask = Task.Delay(TimeSpan.FromSeconds(ConnectTimeoutSeconds), cts.Token);
                        if (Task.WhenAny(connectTask, timeoutTask).GetAwaiter().GetResult() != connectTask)
                        {
                            // 关闭 socket 让未完成的 ConnectAsync 立即失败；观察异常避免 UnobservedTaskException
                            _ = connectTask.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                            newsocket.Dispose();
                            throw new XCoreException($"Redis: 连接 {endPoint} 超时（{ConnectTimeoutSeconds} 秒）", 500);
                        }
                        cts.Cancel();
                    }
                    // connectTask 已完成，真实 socket 异常在这里抛出
                    connectTask.GetAwaiter().GetResult();
                    if (!newsocket.Connected)
                    {
                        newsocket.Close();
                        newsocket.Dispose();
                        connMsg = "Redis connection configuration error: connect failed";
                        continue;
                    }

                    // 认证和数据库选择
                    if (!string.IsNullOrEmpty(Password))
                    {
                        if (string.IsNullOrEmpty(Username))
                        {
                            Username = "default";
                        }
                        if (!ResToBool(SendCommand(newsocket, RedisCommand.Auth, Encoding.GetBytes(Username), Encoding.GetBytes(Password))))
                        {
                            throw new XCoreException("Redis: client password is error!", 500);
                        }
                    }

                    if (SelectDb > 0)
                    {
                        if (!ResToBool(SendCommand(newsocket, RedisCommand.Select, Encoding.GetBytes(SelectDb.ToString()))))
                        {
                            throw new XCoreException("Redis: client database select error!", 500);
                        }
                    }

                    // 重置使用标记，因为SendCommand会将其设置为false
                    newsocket.Using = true;
                    newsocket.LastUse = DateTime.UtcNow.Ticks;
                    return newsocket;
                }
                catch (Exception ex)
                {
                    RedisErrorLog.Topic("RedisClient.Connect", $"Redis connect {endPoint} failed: {ex.Message}");
                    newsocket.Catch = true;
                    newsocket.Close();
                    newsocket.Dispose();
                    throw;
                }
            }

            throw new XCoreException(connMsg, 500);
        }

        
        /// <summary>
        /// 释放连接回连接池
        /// </summary>
        /// <param name="socket"></param>
        /// <param name="markAsError">是否标记为错误</param>
        private void ReleaseSocket(WlnSocket socket, bool markAsError = false)
        {
            if (socket == null) return;
            
            try
            {
                lock (_lock)
                {
                    // 标记为错误或异常状态
                    if (markAsError)
                    {
                        socket.Catch = true;
                    }
                    
                    // 释放连接
                    socket.Using = false;
                    socket.LastUse = DateTime.UtcNow.Ticks;
                }
            }
            catch { /* 忽略锁异常 */ }
        }
        
        /// <summary>
        /// 关闭并移除连接
        /// </summary>
        /// <param name="socket"></param>
        private void CloseSocket(WlnSocket socket)
        {
            if (socket == null) return;
            
            try
            {
                lock (_lock)
                {
                    _socketList.Remove(socket);
                }
                
                if (socket.Connected)
                {
                    socket.Shutdown(SocketShutdown.Both);
                }
                socket.Close();
                socket.Dispose();
            }
            catch { /* 忽略清理异常 */ }
        }
        /// <summary>
        /// 创建事务
        /// </summary>
        /// <param name="socket"></param>
        private byte[] Multi(WlnSocket socket)
        {
            return SendData(socket, RedisCommand.Multi, new byte[][] { });
        }
        /// <summary>
        /// 执行事务
        /// </summary>
        /// <param name="socket"></param>
        /// <returns></returns>
        private byte[] Exec(WlnSocket socket)
        {
            return SendData(socket, RedisCommand.Exec, new byte[][] { });
        }
        /// <summary>
        /// 
        /// </summary>
        /// <param name="socket"></param>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="second"></param>
        /// <returns></returns>
        private byte[] SetByPipeline(WlnSocket socket, byte[] key, byte[] value, int second)
        {
            this.Multi(socket);
            this.AddCommand(socket, RedisCommand.Set, key, value);
            this.AddCommand(socket, RedisCommand.Expire, key, Encoding.GetBytes(second.ToString()));
            return this.Exec(socket);
        }
        /// <summary>
        /// 添加命令
        /// </summary>
        /// <param name="socket"></param>
        /// <param name="command"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        private byte[] AddCommand(WlnSocket socket, RedisCommand command, params byte[][]args)
        {
            return SendData(socket, command, args);
        }
        /// <summary>
        /// 发送命令
        /// </summary>
        /// <param name="socket"></param>
        /// <param name="command"></param>
        /// <param name="data"></param>
        /// <returns></returns>
        private byte[] SendCommand(WlnSocket socket, RedisCommand command, params byte[][] data)
        {
            return SendData(socket, command, data);
        }

        /// <summary>
        /// 数据发送方法
        /// </summary>
        /// <param name="socket"></param>
        /// <param name="command"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        private byte[] SendData(WlnSocket socket, RedisCommand command, byte[][] args)
        {
            // 参数命令
            var cmd = command.ToString();
            // 数据缓冲区
            var buffer = new List<byte>();
            // 请求头部格式， *<number of arguments>\r\n
            var headstr = Encoding.GetBytes($"*{args.Length + 1}\r\n");
            // 参数信息       $<number of bytes of argument N>\r\n<argument data>\r\n
            var bulkstr = Encoding.GetBytes($"${cmd.Length}\r\n{cmd}\r\n");
            buffer.AddRange(headstr);
            buffer.AddRange(bulkstr);
            foreach (var arg in args)
            {
                buffer.AddRange(Encoding.GetBytes($"${arg.Length}\r\n"));
                buffer.AddRange(arg);
                buffer.AddRange(Encoding.GetBytes("\r\n"));
            }  
            socket.Send(buffer.ToArray());
            buffer = new List<byte>();
            while (true)
            {
                var rev = new byte[4086];
                var count = socket.Receive(rev, rev.Length, SocketFlags.None);
                if (count <= 0)
                {
                    break;
                }
                buffer.AddRange(rev.Take(count));
                var bytes = buffer.ToArray();
                if (TryReadRespItem(bytes, 0, bytes.Length, out _) && buffer.Count >= 2)
                {
                    break;
                }
            }
            return buffer.ToArray();
        }

        /// <summary>
        /// 判断 Redis RESP 响应是否已完整接收（支持 Simple/Error/Integer/Bulk/Array）
        /// </summary>
        private static bool TryReadRespItem(byte[] data, int offset, int length, out int consumed)
        {
            consumed = 0;
            if (offset >= length)
            {
                return false;
            }
            var type = (char)data[offset];
            if (type == '+' || type == '-' || type == ':')
            {
                for (var i = offset; i < length; i++)
                {
                    if (data[i] == '\n')
                    {
                        consumed = i - offset + 1;
                        return true;
                    }
                }
                return false;
            }
            if (type == '$')
            {
                var lineEnd = -1;
                for (var i = offset; i < length; i++)
                {
                    if (data[i] == '\n')
                    {
                        lineEnd = i;
                        break;
                    }
                }
                if (lineEnd < 0 || !int.TryParse(System.Text.Encoding.ASCII.GetString(data, offset + 1, lineEnd - offset - 2), out var bulkLength))
                {
                    return false;
                }
                if (bulkLength < 0)
                {
                    // RESP null bulk：$-1\r\n，只有头行，没有数据体
                    consumed = lineEnd - offset + 1;
                    return true;
                }
                var end = lineEnd + 1 + bulkLength + 2;
                if (end > length)
                {
                    return false;
                }
                consumed = end - offset;
                return true;
            }
            if (type == '*')
            {
                var lineEnd = -1;
                for (var i = offset; i < length; i++)
                {
                    if (data[i] == '\n')
                    {
                        lineEnd = i;
                        break;
                    }
                }
                if (lineEnd < 0 || !int.TryParse(System.Text.Encoding.ASCII.GetString(data, offset + 1, lineEnd - offset - 2), out var count))
                {
                    return false;
                }
                if (count <= 0)
                {
                    consumed = lineEnd - offset + 1;
                    return true;
                }
                var pos = lineEnd + 1;
                for (var i = 0; i < count; i++)
                {
                    if (!TryReadRespItem(data, pos, length, out var itemLength))
                    {
                        return false;
                    }
                    pos += itemLength;
                }
                consumed = pos - offset;
                return true;
            }
            // 未知协议前缀按行结束处理，避免异常响应导致接收循环卡死
            for (var i = offset; i < length; i++)
            {
                if (data[i] == '\n')
                {
                    consumed = i - offset + 1;
                    return true;
                }
            }
            return false;
        }
        #endregion


        #region 数据处理方法
        private string ResToText(byte[] res)
        {
            if (res.Length <= 0)
            {
                return "";
            }
            var temp = Encoding.GetString(res, 0, res.Length > 16 ? 16 : res.Length);
            if (temp[0] == '-')
            {
                temp = Encoding.GetString(res);
                throw new XCoreException("Redis: " + temp.Substring(1, temp.LastIndexOf('\r')), 500);
            }
            else if (temp[0] == '$')
            {
                var length = Convert.ToInt(temp.Substring(1, temp.IndexOf('\r') - 1));
                if (length > 0)
                {
                    return Encoding.GetString(res, temp.IndexOf('\n') + 1, length);
                }
            }
            return "";
        }
        private bool ResToBool(byte[] res)
        {
            var temp = Encoding.GetString(res, 0, res.Length > 16 ? 16 : res.Length);
            if (temp.StartsWith("+OK"))
            {
                return true;
            }
            else if (temp[0] == '*')
            {
                var lines = temp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                return lines.Length == 3 && lines[1].StartsWith("+OK");
            }
            else if (temp[0] == '-')
            {
                temp = Encoding.GetString(res);
                throw new XCoreException("Redis: " + temp.Substring(1, temp.LastIndexOf('\r')), 500);
            }
            else if (temp[0] == ':')
            {
                // DEL / EXISTS / EXPIRE 等命令返回整数回复（:0\r\n / :1\r\n）
                var end = temp.IndexOf('\r');
                return end > 1 && long.TryParse(temp.Substring(1, end - 1), out var value) && value > 0;
            }
            else
            {
                return false;
            }
        }
        #endregion

    }
}