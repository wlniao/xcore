using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Wlniao.AspNetCore.Shared;
using Wlniao.Engine;
using Wlniao.Endpoints;

namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 版的 EngineController：初始化、鉴权、错误与序列化全部复用共享实现。
    /// </summary>
    public abstract class EngineEndpointBase : ApiEndpointBase
    {
        /// <summary>
        /// 需要登录。
        /// </summary>
        protected const bool MustAuthentication = true;

        /// <summary>
        /// 非开发环境统一异常提示。
        /// </summary>
        protected const string DefaultErrorMessage = EngineSupport.DefaultErrorMessage;

        /// <summary>
        /// 引擎上下文。
        /// </summary>
        protected readonly IContext Ctx;

        /// <summary>
        /// 创建引擎端点。
        /// </summary>
        /// <param name="ctx">引擎上下文</param>
        protected EngineEndpointBase(IContext ctx)
        {
            Ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
        }

        /// <summary>
        /// 是否强制校验管理员账号；默认关闭。
        /// </summary>
        protected virtual bool RequireAdmin => false;

        /// <summary>
        /// 管理员判据；默认全部拒绝。
        /// </summary>
        /// <param name="ctx">引擎上下文</param>
        /// <returns>是否管理员</returns>
        protected virtual bool IsAdmin(IContext ctx)
        {
            return false;
        }

        /// <summary>
        /// 使用引擎上下文的 JSON 选项。
        /// </summary>
        protected override JsonSerializerOptions? SerializerOptions => Wlniao.Engine.Context.JsonSerializerOptions;

        /// <summary>
        /// 回写业务响应头。
        /// </summary>
        protected override void ApplyContextHeaders()
        {
            EngineSupport.ApplyHeaderOutput(Ctx, Response);
        }

        /// <summary>
        /// SKey 存在时整串 SM4 加密。
        /// </summary>
        /// <param name="json">序列化后的 JSON</param>
        /// <returns>加密后的内容，null 表示不加密</returns>
        protected override string? TransformJson(string json)
        {
            return EngineSupport.Encrypt(Ctx, json);
        }

        /// <summary>
        /// SKey 加密后 Content-Type 改为 text/plain。
        /// </summary>
        /// <param name="reply">响应封装</param>
        /// <returns>实际 Content-Type</returns>
        protected override string TransformContentType(ApiReply reply)
        {
            var sKey = (Ctx as Wlniao.Engine.Context)?.SKey;
            if (reply.SkipTransform || string.IsNullOrEmpty(sKey))
            {
                return base.TransformContentType(reply);
            }
            return "text/plain";
        }

        private Task<IContext> InitAsync()
        {
            return EngineSupport.InitAsync(Ctx, Request);
        }

        /// <summary>
        /// 执行业务方法并返回完整响应封装。
        /// </summary>
        /// <param name="func">业务方法</param>
        /// <param name="mustAuthentication">是否要求已登录</param>
        /// <returns>响应封装</returns>
        protected async Task<ApiReply> Invoke(Func<IContext, Task<ApiReply>> func, bool mustAuthentication = false)
        {
            try
            {
                await InitAsync().ConfigureAwait(false);
                if (mustAuthentication && Ctx.Session.NotValid)
                {
                    return EngineSupport.AuthFailed(Ctx);
                }
                if (RequireAdmin && !IsAdmin(Ctx))
                {
                    return EngineSupport.NotAuthorized();
                }
                return await func(Ctx).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                return EngineSupport.Error(400, e);
            }
        }

        /// <summary>
        /// 执行业务方法并序列化返回值。
        /// </summary>
        /// <param name="func">业务方法</param>
        /// <param name="mustAuthentication">是否要求已登录</param>
        /// <returns>响应封装</returns>
        protected async Task<ApiReply> Invoke(Func<IContext, Task<object?>> func, bool mustAuthentication = false)
        {
            try
            {
                await InitAsync().ConfigureAwait(false);
                if (mustAuthentication && Ctx.Session.NotValid)
                {
                    return EngineSupport.AuthFailed(Ctx);
                }
                if (RequireAdmin && !IsAdmin(Ctx))
                {
                    return EngineSupport.NotAuthorized();
                }
                return EngineSupport.Output(Ctx, await func(Ctx).ConfigureAwait(false));
            }
            catch (Exception e)
            {
                return EngineSupport.Error(400, e);
            }
        }

        /// <summary>
        /// 执行同步业务方法并序列化返回值。
        /// </summary>
        /// <param name="func">业务方法</param>
        /// <param name="mustAuthentication">是否要求已登录</param>
        /// <returns>响应封装</returns>
        protected Task<ApiReply> Invoke(Func<IContext, object?> func, bool mustAuthentication = false)
        {
            return Invoke(ctx => Task.FromResult(func(ctx)), mustAuthentication);
        }

        /// <summary>
        /// 输出统一格式的错误内容。
        /// </summary>
        /// <param name="code">业务错误码</param>
        /// <param name="e">异常对象</param>
        /// <returns>响应封装</returns>
        protected ApiReply ErrorResult(int code, Exception e)
        {
            return EngineSupport.Error(code, e);
        }

        /// <summary>
        /// 输出统一格式的错误内容。
        /// </summary>
        /// <param name="code">业务错误码</param>
        /// <param name="message">错误消息</param>
        /// <returns>响应封装</returns>
        protected ApiReply ErrorResult(int code, string message)
        {
            return EngineSupport.Error(code, message);
        }

        /// <summary>
        /// 输出未认证内容。
        /// </summary>
        /// <returns>响应封装</returns>
        protected ApiReply NotAuthorized()
        {
            return EngineSupport.NotAuthorized();
        }
    }
}
