using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Wlniao.Crypto;
using Wlniao.Endpoints;
using Wlniao.Engine;
using Wlniao.Log;

namespace Wlniao.AspNetCore.Shared
{
    /// <summary>
    /// EngineController 与 EngineEndpointBase 共用的初始化、鉴权、错误与序列化实现。
    /// </summary>
    internal static class EngineSupport
    {
        internal const string DefaultErrorMessage = "系统异常，稍后可尝试重新提交";

        internal static async Task<IContext> InitAsync(IContext ctx, HttpRequest request)
        {
            try
            {
                await ctx.InitAsync(request).ConfigureAwait(false);
            }
            catch (AggregateException e) when (e.InnerException != null)
            {
                Loger.Error($"Init Context: {e.InnerException.Message}{Environment.NewLine}{e.InnerException.StackTrace}");
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            }
            catch (Exception e)
            {
                Loger.Error($"Init Context: {e.Message}{Environment.NewLine}{e.StackTrace}");
                throw;
            }
            if (ctx.Continue)
            {
                await ctx.AuthAsync().ConfigureAwait(false);
            }
            return ctx;
        }

        internal static ApiReply AuthFailed(IContext ctx)
        {
            var callback = ctx.AuthFailedCallback?.Invoke();
            return callback == null ? NotAuthorized() : ReplySupport.ToReply(callback);
        }

        internal static ApiReply NotAuthorized()
        {
            return Error(401, "unauthorized", StatusCodes.Status401Unauthorized);
        }

        internal static ApiReply Error(int code, Exception e)
        {
            Loger.Error($"Engine.Invoke: {e.Message}{Environment.NewLine}{e.StackTrace}");
            var message = XCore.IsDevTest ? e.Message : DefaultErrorMessage;
            return Error(code, message, StatusCodes.Status200OK);
        }

        internal static ApiReply Error(int code, string message, int statusCode = StatusCodes.Status200OK)
        {
            var payload = new System.Text.Json.Nodes.JsonObject
            {
                ["code"] = code,
                ["message"] = message ?? string.Empty
            };
            return new ApiReply(payload, statusCode, "application/json; charset=utf-8", true);
        }

        internal static void ApplyHeaderOutput(IContext ctx, HttpResponse response)
        {
            foreach (var kv in ctx.HeaderOutput)
            {
                response.Headers.TryAdd(kv.Key, kv.Value);
            }
        }

        internal static string? Encrypt(IContext ctx, string json)
        {
            var sKey = (ctx as Wlniao.Engine.Context)?.SKey;
            return string.IsNullOrEmpty(sKey) ? null : Encryptor.SM4EncryptECBToHex(json, sKey);
        }

        internal static string OutputContentType(IContext ctx, string fallback)
        {
            var sKey = (ctx as Wlniao.Engine.Context)?.SKey;
            return string.IsNullOrEmpty(sKey) ? fallback : "text/plain";
        }

        internal static ApiReply Output(IContext ctx, object? obj)
        {
            ctx.Output = obj!;
            return ReplySupport.ToReply(ctx.OutputSerialize(obj));
        }
    }
}
