using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Wlniao.Endpoints;
using Wlniao.Log;
using Wlniao.Middleware;
using Wlniao.Mvc;
using Wlniao.Text;

namespace Wlniao.AspNetCore.Shared
{
    /// <summary>
    /// MVC 控制器与 Minimal API 共用的请求读取、通用响应与响应头实现。
    /// </summary>
    internal sealed partial class RequestSupport
    {
        private readonly HttpContext http;
        private DateTime useTimeStart = DateTime.MinValue;
        private string trace;
        private string host;
        private string domain;
        private string strPost;
        private Dictionary<string, object> ctxPost;

        internal RequestSupport(HttpContext http)
        {
            this.http = http ?? throw new ArgumentNullException(nameof(http));
        }

        internal bool RequestSecurity { get; set; } = true;

        internal string Method => http.Request.Query.ContainsKey("do") ? http.Request.Query["do"].ToString() : "";

        internal string DebugMessageValue { get; set; }


        internal string TraceId
        {
            get
            {
                if (trace != null)
                {
                    return trace;
                }
                if (http.Request.Headers.TryGetValue("X-TraceId", out var values) && values.Count > 0)
                {
                    trace = values.ToString();
                }
                else if (http.Request.Headers.TryGetValue("wln-trace-id", out var wln) && wln.Count > 0)
                {
                    trace = wln.ToString();
                }
                else
                {
                    trace = Guid.NewGuid().ToString("N");
                }
                return trace;
            }
        }

        private bool https;

        internal bool IsHttps
        {
            get
            {
                if (https || http.Request.IsHttps)
                {
                    return true;
                }
                if (http.Request.Headers.TryGetValue("x-forwarded-proto", out var proto) && proto.ToString().ToLower() == "https")
                {
                    https = true;
                }
                if (!https && http.Request.Headers.TryGetValue("x-client-scheme", out var scheme) && scheme.ToString().ToLower() == "https")
                {
                    https = true;
                }
                if (!https && http.Request.Headers.TryGetValue("referer", out var referer) && referer.ToString().Contains("https"))
                {
                    https = true;
                }
                return https;
            }
        }

        internal string UserAgent => http.Request.Headers.TryGetValue("User-Agent", out var value) ? value.ToString() : "";

        internal string GetPlatform
        {
            get
            {
                var agent = (UserAgent ?? string.Empty).ToLower();
                if (agent.Contains("wxwork"))
                {
                    return "wxwork";
                }
                if (agent.Contains("micromessenger"))
                {
                    return "weixin";
                }
                if (agent.Contains("alipay"))
                {
                    return "alipay";
                }
                if (agent.Contains("dingtalk"))
                {
                    return "dingtalk";
                }
                if (agent.Contains("wlniao"))
                {
                    return "wlniao";
                }
                if (agent.Contains("wlnapp"))
                {
                    return "wlnapp";
                }
                return "other";
            }
        }

        internal string ClientIP
        {
            get
            {
                http.Request.Headers.TryGetValue("x-forwarded-for", out var forwarded);
                return ClientIpResolver.Resolve(http.Connection.RemoteIpAddress, forwarded.ToString());
            }
        }

        internal string UrlHost
        {
            get
            {
                if (!string.IsNullOrEmpty(host))
                {
                    return host;
                }
                host = Config.GetConfigs("WLN_HOST");
                if (string.IsNullOrEmpty(host))
                {
                    if (http.Request.Headers.TryGetValue("X-Webroxy", out var webroxy))
                    {
                        host = webroxy.ToString();
                    }
                    if (string.IsNullOrEmpty(host) && http.Request.Headers.TryGetValue("Host", out var hostValue))
                    {
                        host = hostValue.ToString();
                    }
                    if (string.IsNullOrEmpty(host))
                    {
                        host = http.Request.Host.Value ?? string.Empty;
                    }
                }
                if (host.IndexOf("://", StringComparison.Ordinal) < 0)
                {
                    host = (XCore.IsUseHttps || IsHttps ? "https://" : "http://") + host;
                }
                return host;
            }
        }

        internal string UrlDomain
        {
            get
            {
                if (!string.IsNullOrEmpty(domain))
                {
                    return domain;
                }
                if (http.Request.Headers.TryGetValue("X-Webroxy", out var webroxy))
                {
                    domain = webroxy.ToString();
                }
                if (string.IsNullOrEmpty(domain))
                {
                    domain = http.Request.Host.Host;
                }
                return domain;
            }
        }

        internal string UrlReferer => http.Request.Headers.TryGetValue("referer", out var value) ? value.ToString() : "";

        internal void OpenUseTime()
        {
            useTimeStart = DateTime.UtcNow;
        }

        internal void DebugMessage(string message)
        {
            if (string.IsNullOrEmpty(message) || http.Response.Headers.ContainsKey("X-Debug"))
            {
                return;
            }
            DebugMessageValue = message;
            http.Response.Headers.TryAdd("X-Debug", message);
        }

        internal void ApplyCommonHeaders()
        {
            if (http.Response.HasStarted)
            {
                return;
            }
            if (useTimeStart > DateTime.MinValue)
            {
                http.Response.Headers.TryAdd("X-UseTime", DateTime.UtcNow.Subtract(useTimeStart).TotalMilliseconds.ToString("F2") + "ms");
            }
            if (string.IsNullOrEmpty(trace))
            {
                if (http.Request.Headers.TryGetValue("X-TraceId", out var incoming) && incoming.Count > 0)
                {
                    trace = incoming.ToString();
                }
                else if (http.Request.Headers.TryGetValue("wln-trace-id", out var wln) && wln.Count > 0)
                {
                    trace = wln.ToString();
                }
            }
            if (!string.IsNullOrEmpty(trace))
            {
                http.Response.Headers.TryAdd("X-TraceId", trace);
            }
            if (!string.IsNullOrEmpty(XCore.XServerId))
            {
                http.Response.Headers.TryAdd("X-Service", XCore.XServerId);
            }
            if (!string.IsNullOrEmpty(DebugMessageValue))
            {
                http.Response.Headers.TryAdd("X-Debug", DebugMessageValue);
            }
        }

        internal ApiReply Json(object? data, int statusCode = 200)
        {
            return new ApiReply(data, statusCode);
        }

        internal ApiReply JsonStr(string json, int statusCode = 200)
        {
            return new ApiReply(json, statusCode);
        }

        internal ApiReply Error(int code, string message, int statusCode = 200)
        {
            var payload = new JsonObject
            {
                ["code"] = code,
                ["message"] = message ?? string.Empty
            };
            return new ApiReply(payload, statusCode);
        }

        internal ApiReply Unauthorized()
        {
            return Error(401, "unauthorized", StatusCodes.Status401Unauthorized);
        }

        internal ApiReply ErrorMsg(string? message = null, bool? jsonMode = null, string? htmlTemplate = null, string? title = null, string? icon = null)
        {
            if (string.IsNullOrEmpty(message))
            {
                message = string.Empty;
            }
            var useJson = jsonMode ?? !string.IsNullOrEmpty(Method);
            if (!useJson)
            {
                var html = (htmlTemplate ?? XCoreController.ErrorHtml)
                    .Replace("{{errorTitle}}", title ?? "错误")
                    .Replace("{{errorIcon}}", icon ?? XCoreController.ErrorIcon)
                    .Replace("{{errorMsg}}", message);
                return new ApiReply(html, 200, "text/html");
            }
            return JsonStr(Wlniao.Json.Serialize(new Dictionary<string, object>
            {
                { "success", false },
                { "message", message }
            }, Wlniao.JsonContext.Instance.DictionaryStringObject));
        }

        internal ApiReply RedirectWait(string url, int seconds)
        {
            var html = "<html><head><link rel=\"icon\" href=\"data:image/ico;base64,aWNv\"><meta http-equiv=\"refresh\" content=\"" + seconds + ";url=" + url + "\"></head></html>";
            return new ApiReply(html, 200, "text/html");
        }

        internal string GetCookies(string key)
        {
            key = key.ToLower();
            var item = http.Request.Cookies.FirstOrDefault(o => o.Key.ToLower() == key);
            return item.Value ?? "";
        }

        internal string GetRequestNoSecurity(string key, string defaultValue = "")
        {
            key = key.ToLower();
            foreach (var item in http.Request.Query.Keys)
            {
                if (item.ToLower() != key || string.IsNullOrEmpty(http.Request.Query[item]))
                {
                    continue;
                }
                defaultValue = http.Request.Query[item].ToString().Trim();
                if (!string.IsNullOrEmpty(defaultValue) && defaultValue.IndexOf('%') >= 0)
                {
                    defaultValue = StringUtil.UrlDecode(defaultValue);
                }
                return defaultValue.Trim();
            }
            return defaultValue.Trim();
        }

        internal string GetRequestSecurity(string key, string defaultValue = "")
        {
            defaultValue = GetRequestNoSecurity(key, defaultValue);
            var str = MyRegex().Replace(defaultValue, string.Empty).Replace("\"", string.Empty);
            if (str != defaultValue)
            {
                RequestSecurity = false;
            }
            return str;
        }

        internal string GetRequest(string key, string defaultValue = "")
        {
            defaultValue = GetRequestNoSecurity(key, defaultValue);
            var str = MyRegex().Replace(defaultValue, string.Empty).Replace("\"", string.Empty);
            if (str != defaultValue)
            {
                RequestSecurity = false;
            }
            return defaultValue;
        }

        internal string GetRequestDecode(string key, string defaultValue = "")
        {
            return GetRequest(key, defaultValue);
        }

        internal int GetRequestInt(string key)
        {
            return Convert.ToInt(GetRequest(key, "0"));
        }

        internal string GetPostString()
        {
            return ReadBodyAsync().GetAwaiter().GetResult();
        }

        internal async Task<string> GetPostStringAsync()
        {
            return await ReadBodyAsync().ConfigureAwait(false);
        }

        private async Task<string> ReadBodyAsync()
        {
            if (strPost != null)
            {
                return strPost;
            }
            if (http.Request.Method != "POST")
            {
                strPost = string.Empty;
                return strPost;
            }
            try
            {
                http.Request.EnableBuffering();
                if (http.Request.ContentType?.StartsWith("application/x-www-form-urlencoded") ?? false)
                {
                    strPost = string.Join("&", http.Request.Form.Select(kv => kv.Key + "=" + kv.Value));
                }
                else
                {
                    if (http.Request.Body.CanSeek)
                    {
                        http.Request.Body.Position = 0;
                    }
                    using var reader = new StreamReader(http.Request.Body, Encoding.UTF8, false, 1024, true);
                    strPost = await reader.ReadToEndAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Loger.Debug($"Read body: {ex.Message}");
                strPost = string.Empty;
            }
            finally
            {
                if (http.Request.Body.CanSeek)
                {
                    http.Request.Body.Position = 0;
                }
            }
            return strPost;
        }

        internal string PostRequest(string key, string defaultValue = "")
        {
            return PostRequestAsync(key, defaultValue).GetAwaiter().GetResult();
        }

        internal async Task<string> PostRequestAsync(string key, string defaultValue = "")
        {
            if (ctxPost == null)
            {
                try
                {
                    ctxPost = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    if (http.Request.Method == "POST")
                    {
                        try
                        {
                            var contentType = http.Request.ContentType ?? string.Empty;
                            if (contentType.Contains("application/x-www-form-urlencoded") || contentType.Contains("multipart/form-data"))
                            {
                                foreach (var item in http.Request.Form.Keys)
                                {
                                    ctxPost.Add(item.ToLower(), http.Request.Form[item].ToString().Trim());
                                }
                                strPost = string.Empty;
                            }
                            else if (http.Request.ContentLength > 0)
                            {
                                if (strPost == null)
                                {
                                    strPost = await ReadBodyAsync().ConfigureAwait(false);
                                }
                                if (!string.IsNullOrEmpty(strPost))
                                {
                                    var parsed = Wlniao.Json.DeserializeToDic(strPost);
                                    if (parsed != null)
                                    {
                                        foreach (var kv in parsed)
                                        {
                                            ctxPost.TryAdd(kv.Key, kv.Value);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception pex)
                        {
                            Loger.Debug("Parse request body: " + pex.Message);
                        }
                    }
                    foreach (var item in http.Request.Query.Keys)
                    {
                        ctxPost.TryAdd(item, StringUtil.UrlDecode(http.Request.Query[item].ToString().Trim()));
                    }
                }
                catch (Exception pex)
                {
                    Loger.Debug("Load request input: " + pex.Message);
                }
            }
            return ctxPost.GetString(key, defaultValue);
        }

        internal int PostRequestInt(string key)
        {
            return Convert.ToInt(PostRequest(key, "0"));
        }

        internal string HeaderRequest(string key, string defaultValue = "")
        {
            key = key.ToLower();
            if (http.Request.Headers.TryGetValue(key, out var value))
            {
                defaultValue = value.ToString();
            }
            return defaultValue.Trim();
        }

        [GeneratedRegex(@"[;|/|\(|\)|\[|\]|\}|\{|%|\*|!|\'|\.|<|>]")]
        private static partial Regex MyRegex();
    }
}
