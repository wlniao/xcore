using System;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Wlniao.Endpoints;
using Wlniao.Mvc;

namespace Wlniao.AspNetCore.Shared
{
    /// <summary>
    /// MVC IActionResult 与 Minimal API ApiReply 之间的共用转换与序列化实现。
    /// </summary>
    internal static class ReplySupport
    {
        internal static string Serialize(object? body, System.Text.Json.JsonSerializerOptions? options = null)
        {
            return body switch
            {
                null => "null",
                string text => text,
                JsonObject node => node.ToJsonString(options ?? Wlniao.XCore.JsonSerializerOptions),
                _ => ResponseJson.Serialize(body, options)
            };
        }

        internal static ContentResult ToActionResult(ApiReply reply, Encoding? encoding = null)
        {
            if (reply == null)
            {
                reply = new ApiReply(null);
            }
            var content = Serialize(reply.Body);
            var result = new ContentResult
            {
                Content = content,
                ContentType = reply.ContentType,
                StatusCode = reply.StatusCode
            };
            if (encoding != null && !string.IsNullOrEmpty(reply.ContentType)
                && reply.ContentType.IndexOf("charset=", StringComparison.OrdinalIgnoreCase) < 0)
            {
                result.ContentType = reply.ContentType + "; charset=" + encoding.WebName;
            }
            return result;
        }

        internal static ApiReply ToReply(IActionResult? result)
        {
            switch (result)
            {
                case ContentResult content:
                    return new ApiReply(content.Content ?? string.Empty, content.StatusCode ?? 200, content.ContentType ?? "application/json", true);
                case StatusCodeResult status:
                    return new ApiReply(string.Empty, status.StatusCode, "application/json", true);
                case JsonResult json:
                    return new ApiReply(json.Value, json.StatusCode ?? 200, json.ContentType ?? "application/json", true);
                case EmptyResult:
                    return new ApiReply(string.Empty, 200, "application/json", true);
                case ObjectResult obj:
                    return new ApiReply(obj.Value, obj.StatusCode ?? 200,
                        obj.ContentTypes != null && obj.ContentTypes.Count > 0 ? obj.ContentTypes[0] : "application/json", true);
                default:
                    throw new NotSupportedException(
                        $"无法将 {result?.GetType().Name ?? "null"} 转换为 ApiReply；端点业务请直接返回 ApiReply。");
            }
        }
    }
}
