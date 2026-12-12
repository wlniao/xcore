using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Wlniao.AspNetCore.Shared;
using Wlniao.Endpoints;
using Wlniao.Text;
using Encoding = System.Text.Encoding;

namespace Wlniao.Mvc
{
    /// <summary>
    /// XCore扩展的Controller
    /// </summary>
    public partial class XCoreController : Controller
    {
        private RequestSupport support;

        /// <summary>
        /// MVC 与 Minimal API 共用的请求/响应支持对象。
        /// </summary>
        internal RequestSupport Support => support ?? (support = new RequestSupport(HttpContext));

        /// <summary>
        /// 当前执行的方法，参数：do=
        /// </summary>
        protected string method = "";
        /// <summary>
        /// 错误消息（不为空时输出）
        /// </summary>
        protected string errorMsg = "";
        /// <summary>
        /// 错误提醒页面标题
        /// </summary>
        protected string errorTitle = "错误";
        /// <summary>
        /// 错误提醒页面图标
        /// </summary>
        protected string errorIcon = ErrorIcon;
        /// <summary>
        /// 错误提醒页面模板
        /// </summary>
        protected string errorHtml = ErrorHtml;
        /// <summary>
        /// 当前请求是否安全
        /// </summary>
        protected bool RequestSecurity = true;
        /// <summary>
        /// 错误提醒页面图标
        /// </summary>
        internal const string ErrorIcon = "data:image/png;base64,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";
        /// <summary>
        /// 错误提醒页面模板
        /// </summary>
        internal const string ErrorHtml = "<html><head><title>{{errorTitle}}</title><link rel=\"icon\" href=\"data:image/ico;base64,aWNv\" /><meta charset=\"UTF-8\"/><meta name=\"viewport\" content=\"user-scalable=no,width=device-width,initial-scale=1.0\"/></head><body onselectstart=\"return false\" style=\"text-align:center;background:#f9f9f9\"><div><img src=\"{{errorIcon}}\" style=\"width:9rem;margin-top:9rem;\"></div><div style=\"color:#999999;font-family:Segoe UI, Segoe UI Midlevel, Segoe WP, Arial, Sans-Serif;padding:1rem\">{{errorMsg}}</div></body></html>";
        /// <summary>
        ///
        /// </summary>
        /// <param name="filterContext"></param>
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            method = Request.Query.ContainsKey("do") ? Request.Query["do"].ToString() : "";
            base.OnActionExecuting(filterContext);
        }
        /// <summary>
        ///
        /// </summary>
        /// <param name="context"></param>
        public override void OnActionExecuted(ActionExecutedContext context)
        {
            if(context.HttpContext.WebSockets.IsWebSocketRequest)
            {
                return;
            }
            RequestSecurity = RequestSecurity && Support.RequestSecurity;
            if (!RequestSecurity)
            {
                errorMsg = Config.GetConfigs("NoSecurityMessage", "请求参数包含非法字符");
                if (string.IsNullOrEmpty(errorMsg))
                {
                    errorMsg = "请求参数包含非法字符";
                }
            }

            Support.ApplyCommonHeaders();
            if (string.IsNullOrEmpty(errorMsg))
            {
                base.OnActionExecuted(context);
            }
            else if (string.IsNullOrEmpty(method))
            {
                context.Result = new ContentResult
                {
                    ContentType = "text/html",
                    Content = errorHtml.Replace("{{errorTitle}}", errorTitle).Replace("{{errorIcon}}", errorIcon).Replace("{{errorMsg}}", errorMsg)
                };
            }
            else
            {
                context.Result = new ContentResult
                {
                    ContentType = "text/json",
                    Content = Wlniao.Json.Serialize(new Dictionary<string, object>
                    {
                        { "success", false },
                        { "message", errorMsg },
                        { "data", "" }
                    }, Wlniao.JsonContext.Instance.DictionaryStringObject)
                };
            }
        }

        /// <summary>
        /// 启用耗时统计
        /// </summary>
        [NonAction]
        public void OpenUseTime()
        {
            Support.OpenUseTime();
        }
        /// <summary>
        /// 输出调试消息
        /// </summary>
        /// <param name="message"></param>
        [NonAction]
        public void DebugMessage(string message)
        {
            Support.DebugMessage(message);
        }
        /// <summary>
        ///
        /// </summary>
        /// <param name="url"></param>
        /// <param name="seconds"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult RedirectWait(string url, int seconds)
        {
            return ReplySupport.ToActionResult(Support.RedirectWait(url, seconds));
        }
        /// <summary>
        /// Object输出
        /// </summary>
        /// <param name="data"></param>
        /// <returns></returns>
        [NonAction]
        public new ActionResult Json(object data)
        {
            return Json(data, Encoding.UTF8);
        }
        /// <summary>
        /// Object输出
        /// </summary>
        /// <param name="data"></param>
        /// <param name="encoding"></param>
        /// <returns></returns>
        [NonAction]
        public ActionResult Json(object? data, Encoding encoding)
        {
            return ReplySupport.ToActionResult(Support.Json(data == null ? string.Empty : data), encoding ?? Encoding.UTF8);
        }
        /// <summary>
        /// Json字符串输出
        /// </summary>
        /// <param name="jsonStr"></param>
        /// <returns></returns>
        [NonAction]
        public ActionResult JsonStr(string jsonStr)
        {
            return JsonStr(jsonStr, Encoding.UTF8);
        }
        /// <summary>
        /// Json字符串输出
        /// </summary>
        /// <param name="jsonStr"></param>
        /// <param name="encoding"></param>
        /// <returns></returns>
        [NonAction]
        public ActionResult JsonStr(string jsonStr, Encoding encoding)
        {
            return ReplySupport.ToActionResult(Support.JsonStr(jsonStr), encoding ?? Encoding.UTF8);
        }
        /// <summary>
        /// 输出错误消息
        /// </summary>
        /// <param name="message"></param>
        /// <returns></returns>
        [NonAction]
        public ActionResult ErrorMsg(string? message = null)
        {
            if (string.IsNullOrEmpty(message))
            {
                message = errorMsg;
            }
            var reply = Support.ErrorMsg(message, !string.IsNullOrEmpty(method), errorHtml, errorTitle, errorIcon);
            return string.IsNullOrEmpty(method)
                ? ReplySupport.ToActionResult(reply)
                : ReplySupport.ToActionResult(reply, Encoding.UTF8);
        }
        /// <summary>
        /// 获取 Cookie 值。
        /// </summary>
        /// <param name="key">Cookie 名</param>
        /// <returns>Cookie 值</returns>
        [Obsolete("GetCookies 将在下一个大版本中移除，请改用 Request.Cookies 读取。")]
        [NonAction]
        public string GetCookies(string key)
        {
            return Support.GetCookies(key);
        }

        /// <summary>
        /// 获取请求参数Get及Post
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected string GetRequestNoSecurity(string key, string defaultValue = "")
        {
            return Support.GetRequestNoSecurity(key, defaultValue);
        }


        /// <summary>
        /// 获取请求参数（过滤非安全字符）
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected string GetRequestSecurity(string key, string defaultValue = "")
        {
            var value = Support.GetRequestSecurity(key, defaultValue);
            RequestSecurity = RequestSecurity && Support.RequestSecurity;
            return value;
        }
        /// <summary>
        /// 获取请求参数（仅标记但不过滤非安全字符）
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected string GetRequest(string key, string defaultValue = "")
        {
            var value = Support.GetRequest(key, defaultValue);
            RequestSecurity = RequestSecurity && Support.RequestSecurity;
            return value;
        }
        /// <summary>
        /// 获取请求参数
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected string GetRequestDecode(string key, string defaultValue = "")
        {
            return GetRequest(key, defaultValue);
        }
        /// <summary>
        /// 获取请求参数
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        [NonAction]
        protected int GetRequestInt(string key)
        {
            return Support.GetRequestInt(key);
        }
        /// <summary>
        /// 获取Post的文本内容
        /// </summary>
        /// <returns></returns>
        [NonAction]
        protected string GetPostString()
        {
            return Support.GetPostString();
        }

        /// <summary>
        /// 读取请求体文本内容（带缓冲，可重复读取）
        /// </summary>
        /// <returns></returns>
        [NonAction]
        protected async Task<string> GetPostStringAsync()
        {
            return await Support.GetPostStringAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// 获取请求参数（仅标记但不过滤非安全字符）
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        protected string PostRequest(string key, string defaultValue = "")
        {
            return Support.PostRequest(key, defaultValue);
        }
        /// <summary>
        /// 获取请求参数（仅标记但不过滤非安全字符）
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected async Task<string> PostRequestAsync(string key, string defaultValue = "")
        {
            return await Support.PostRequestAsync(key, defaultValue).ConfigureAwait(false);
        }

        /// <summary>
        /// 获取请求参数
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        [NonAction]
        protected int PostRequestInt(string key)
        {
            return Support.PostRequestInt(key);
        }

        /// <summary>
        /// 获取请求请求头信息
        /// </summary>
        /// <param name="key"></param>
        /// <param name="defaultValue"></param>
        /// <returns></returns>
        [NonAction]
        protected string HeaderRequest(string key, string defaultValue = "")
        {
            return Support.HeaderRequest(key, defaultValue);
        }
        /// <summary>
        /// 客户端请求是否为HTTPS协议(兼容X-Forwarded-Proto属性)
        /// </summary>
        public bool IsHttps => Support.IsHttps;

        /// <summary>
        /// 当前浏览器UserAgent
        /// </summary>
        /// <returns></returns>
        public string UserAgent => Support.UserAgent;

        /// <summary>
        /// 获取当前访问使用的平台
        /// </summary>
        /// <returns></returns>
        public string GetPlatform => Support.GetPlatform;

        /// <summary>
        /// 客户端IP地址
        /// </summary>
        public string ClientIP => Support.ClientIP;

        /// <summary>
        /// 当前请求Host（带协议头）
        /// </summary>
        public string UrlHost => Support.UrlHost;

        /// <summary>
        /// 当前请求域名
        /// </summary>
        public string UrlDomain => Support.UrlDomain;

        /// <summary>
        /// 页面引用地址
        /// </summary>
        public string UrlReferer => Support.UrlReferer;

        /// <summary>
        /// 链路追踪ID
        /// </summary>
        public string TraceId => Support.TraceId;
    }
}
