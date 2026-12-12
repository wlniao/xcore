using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Wlniao.AspNetCore.Shared;
using Wlniao.Endpoints;

namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 端点基类：请求读取、响应写出均复用 MVC 控制器同一套共享实现。
    /// </summary>
    public abstract class ApiEndpointBase
    {
        private RequestSupport support;

        /// <summary>
        /// 当前 HttpContext，由 ApiEndpoint.Handler 注入。
        /// </summary>
        public HttpContext Http { get; set; } = null!;

        /// <summary>
        /// 共享请求支持对象，派生类与 MVC 控制器使用同一实现。
        /// </summary>
        internal RequestSupport Support => support ?? (support = new RequestSupport(Http));

        /// <summary>
        /// 当前请求。
        /// </summary>
        protected HttpRequest Request => Http.Request;

        /// <summary>
        /// 当前响应。
        /// </summary>
        protected HttpResponse Response => Http.Response;

        /// <summary>
        /// JSON 序列化选项；默认使用框架 ResponseJson 约定。
        /// </summary>
        protected virtual JsonSerializerOptions? SerializerOptions => null;

        /// <summary>
        /// 链路追踪 ID。
        /// </summary>
        protected string TraceId => Support.TraceId;

        /// <summary>
        /// 启用 X-UseTime 耗时统计。
        /// </summary>
        protected void OpenUseTime()
        {
            Support.OpenUseTime();
        }

        /// <summary>
        /// 写出 X-Debug 响应头。
        /// </summary>
        /// <param name="message">调试消息</param>
        protected void DebugMessage(string message)
        {
            Support.DebugMessage(message);
        }

        /// <summary>
        /// 返回 JSON 响应封装。
        /// </summary>
        /// <param name="data">响应载荷</param>
        /// <param name="statusCode">HTTP 状态码</param>
        /// <returns>响应封装</returns>
        protected ApiReply Json(object? data, int statusCode = 200)
        {
            return Support.Json(data, statusCode);
        }

        /// <summary>
        /// 返回 JSON 字符串响应封装。
        /// </summary>
        /// <param name="json">JSON 字符串</param>
        /// <param name="statusCode">HTTP 状态码</param>
        /// <returns>响应封装</returns>
        protected ApiReply JsonStr(string json, int statusCode = 200)
        {
            return Support.JsonStr(json, statusCode);
        }

        /// <summary>
        /// 返回统一格式的业务错误。
        /// </summary>
        /// <param name="code">业务错误码</param>
        /// <param name="message">错误消息</param>
        /// <param name="statusCode">HTTP 状态码</param>
        /// <returns>响应封装</returns>
        protected ApiReply Error(int code, string message, int statusCode = 200)
        {
            return Support.Error(code, message, statusCode);
        }

        /// <summary>
        /// 返回未认证响应。
        /// </summary>
        /// <returns>响应封装</returns>
        protected ApiReply Unauthorized()
        {
            return Support.Unauthorized();
        }

        /// <summary>
        /// 回写端点特有响应头；默认空实现。
        /// </summary>
        protected virtual void ApplyContextHeaders()
        {
        }

        /// <summary>
        /// 回写通用响应头；复用 MVC 控制器的响应头实现。
        /// </summary>
        protected virtual void ApplyHeaders()
        {
            Support.ApplyCommonHeaders();
        }

        /// <summary>
        /// 序列化后 JSON 的最终变换钩子，默认不变换。
        /// </summary>
        /// <param name="json">序列化后的 JSON</param>
        /// <returns>变换后的内容，null 表示不变换</returns>
        protected virtual string? TransformJson(string json)
        {
            return null;
        }

        /// <summary>
        /// 最终 Content-Type 钩子，默认保持响应封装约定。
        /// </summary>
        /// <param name="reply">响应封装</param>
        /// <returns>实际 Content-Type</returns>
        protected virtual string TransformContentType(ApiReply reply)
        {
            var contentType = reply.ContentType;
            if (!string.IsNullOrEmpty(contentType)
                && contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)
                && contentType.IndexOf("charset=", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return contentType + "; charset=utf-8";
            }
            return contentType;
        }

        /// <summary>
        /// MVC IActionResult 转响应封装，复用共享转换实现。
        /// </summary>
        /// <param name="result">动作结果</param>
        /// <returns>响应封装，无法识别时返回 null</returns>
        protected static ApiReply ToReply(IActionResult? result)
        {
            return ReplySupport.ToReply(result);
        }

        /// <summary>
        /// 写出响应。
        /// </summary>
        /// <param name="reply">响应封装</param>
        /// <returns>异步任务</returns>
        public virtual async Task WriteAsync(ApiReply reply)
        {
            if (reply == null)
            {
                reply = new ApiReply(null);
            }
            ApplyContextHeaders();
            ApplyHeaders();
            Response.StatusCode = reply.StatusCode;
            Response.ContentType = TransformContentType(reply);
            var json = ReplySupport.Serialize(reply.Body, SerializerOptions);
            var transformed = reply.SkipTransform ? null : TransformJson(json);
            if (transformed != null)
            {
                json = transformed;
            }
            await Response.WriteAsync(json).ConfigureAwait(false);
        }
    }
}
