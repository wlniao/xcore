using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Wlniao.Endpoints;

namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 版的 XCoreController：全部请求/响应逻辑复用 MVC 控制器的共享实现。
    /// </summary>
    public abstract class XCoreEndpointBase : ApiEndpointBase
    {
        /// <summary>
        /// 当前执行的方法，来自 do 查询参数。
        /// </summary>
        protected string Method => Support.Method;

        /// <summary>
        /// 请求参数是否包含非法字符。
        /// </summary>
        protected bool RequestSecurity
        {
            get => Support.RequestSecurity;
            set => Support.RequestSecurity = value;
        }

        /// <summary>
        /// 请求是否为 HTTPS。
        /// </summary>
        protected bool IsHttps => Support.IsHttps;

        /// <summary>
        /// 当前 User-Agent。
        /// </summary>
        protected string UserAgent => Support.UserAgent;

        /// <summary>
        /// 客户端平台标识。
        /// </summary>
        protected string GetPlatform => Support.GetPlatform;

        /// <summary>
        /// 客户端 IP。
        /// </summary>
        protected string ClientIP => Support.ClientIP;

        /// <summary>
        /// 当前请求 Host（带协议头）。
        /// </summary>
        protected string UrlHost => Support.UrlHost;

        /// <summary>
        /// 当前请求域名。
        /// </summary>
        protected string UrlDomain => Support.UrlDomain;

        /// <summary>
        /// 页面引用地址。
        /// </summary>
        protected string UrlReferer => Support.UrlReferer;

        /// <summary>
        /// 输出错误消息：无 do 参数输出 HTML，否则输出 JSON。
        /// </summary>
        /// <param name="message">错误消息</param>
        /// <returns>响应封装</returns>
        protected ApiReply ErrorMsg(string? message = null)
        {
            return Support.ErrorMsg(message);
        }

        /// <summary>
        /// 输出延时跳转页面。
        /// </summary>
        /// <param name="url">目标地址</param>
        /// <param name="seconds">延时秒数</param>
        /// <returns>响应封装</returns>
        protected ApiReply RedirectWait(string url, int seconds)
        {
            return Support.RedirectWait(url, seconds);
        }

        /// <summary>
        /// 读取 Cookie 值。
        /// </summary>
        /// <param name="key">Cookie 名</param>
        /// <returns>Cookie 值</returns>
        [Obsolete("GetCookies 将在下一个大版本中移除，请改用 Request.Cookies 读取。")]
        protected string GetCookies(string key)
        {
            return Support.GetCookies(key);
        }

        /// <summary>
        /// 读取请求参数，不过滤非法字符。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected string GetRequestNoSecurity(string key, string defaultValue = "")
        {
            return Support.GetRequestNoSecurity(key, defaultValue);
        }

        /// <summary>
        /// 读取请求参数并过滤非法字符。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected string GetRequestSecurity(string key, string defaultValue = "")
        {
            return Support.GetRequestSecurity(key, defaultValue);
        }

        /// <summary>
        /// 读取请求参数，仅标记非法字符。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected string GetRequest(string key, string defaultValue = "")
        {
            return Support.GetRequest(key, defaultValue);
        }

        /// <summary>
        /// 读取请求参数（兼容旧命名）。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected string GetRequestDecode(string key, string defaultValue = "")
        {
            return Support.GetRequestDecode(key, defaultValue);
        }

        /// <summary>
        /// 读取整数请求参数。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <returns>整数值</returns>
        protected int GetRequestInt(string key)
        {
            return Support.GetRequestInt(key);
        }

        /// <summary>
        /// 同步读取请求体。
        /// </summary>
        /// <returns>请求体文本</returns>
        protected string GetPostString()
        {
            return Support.GetPostString();
        }

        /// <summary>
        /// 异步读取请求体。
        /// </summary>
        /// <returns>请求体文本</returns>
        protected async Task<string> GetPostStringAsync()
        {
            return await Support.GetPostStringAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// 读取请求参数（QueryString / Form / JSON 体）。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected string PostRequest(string key, string defaultValue = "")
        {
            return Support.PostRequest(key, defaultValue);
        }

        /// <summary>
        /// 异步读取请求参数（QueryString / Form / JSON 体）。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <param name="defaultValue">默认值</param>
        /// <returns>参数值</returns>
        protected async Task<string> PostRequestAsync(string key, string defaultValue = "")
        {
            return await Support.PostRequestAsync(key, defaultValue).ConfigureAwait(false);
        }

        /// <summary>
        /// 读取整数请求参数。
        /// </summary>
        /// <param name="key">参数名</param>
        /// <returns>整数值</returns>
        protected int PostRequestInt(string key)
        {
            return Support.PostRequestInt(key);
        }

        /// <summary>
        /// 读取请求头。
        /// </summary>
        /// <param name="key">请求头名称</param>
        /// <returns>请求头值</returns>
        protected string HeaderRequest(string key)
        {
            return Support.HeaderRequest(key);
        }
    }
}
