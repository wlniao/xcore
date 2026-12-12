using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Wlniao.AspNetCore.Shared;
using Wlniao.Log;

namespace Wlniao.Engine
{
    /// <summary>
    /// 
    /// </summary>
    public class EngineController : Mvc.XCoreController
    {
        private readonly IContext _ctx;
        /// <summary>
        /// 【常量】需要登录
        /// </summary>
        protected const bool MustAuthentication = true;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="ctx"></param>
        public EngineController(IContext ctx) : base()
        {
            _ctx = ctx;
        }

        /// <summary>
        /// 通用请求执行内容：复用 Minimal API 端点同一套初始化逻辑
        /// </summary>
        /// <returns></returns>
        private Task<IContext> Invoke()
        {
            return EngineSupport.InitAsync(_ctx, Request);
        }


        /// <summary>
        /// 执行请求调用并返回通用内容
        /// </summary>
        /// <param name="func"></param>
        /// <param name="mustAuthentication"></param>
        /// <returns></returns>
        [NonAction]
        protected async Task<IActionResult> Invoke(Func<IContext, Task<IActionResult>> func, bool mustAuthentication = false)
        {
            try
            {
                await Invoke().ConfigureAwait(false);
                if (!mustAuthentication || !_ctx.Session.NotValid)
                {
                    return await func(_ctx).ConfigureAwait(false);
                }

                return _ctx.AuthFailedCallback?.Invoke() ?? NotAuthorized();
            }
            catch (Exception e)
            {
                return ErrorResult(400, e);
            }
        }

        /// <summary>
        /// 执行请求调用并返回格式内容
        /// </summary>
        /// <param name="func"></param>
        /// <param name="mustAuthentication"></param>
        /// <returns></returns>
        [NonAction]
        protected async Task<IActionResult> Invoke(Func<IContext, Task<object>> func, bool mustAuthentication = false)
        {
            try
            {
                await Invoke().ConfigureAwait(false);
                if (mustAuthentication && _ctx.Session.NotValid)
                {
                    return _ctx.AuthFailedCallback?.Invoke() ?? NotAuthorized();
                }

                var obj = await func(_ctx).ConfigureAwait(false);
                _ctx.Output = obj!;
                ApplyHeaderOutput();
                return _ctx.OutputSerialize(obj);
            }
            catch (Exception e)
            {
                return ErrorResult(400, e);
            }
        }

        /// <summary>
        /// 非开发环境对外统一的异常提示，避免内部异常信息泄露给客户端
        /// </summary>
        protected const string DefaultErrorMessage = "系统异常，稍后可尝试重新提交";

        /// <summary>
        /// 输出统一格式的错误内容（HTTP 200 + 业务错误码，沿用既有约定）
        /// </summary>
        /// <param name="code">业务错误码</param>
        /// <param name="e">异常对象</param>
        /// <returns></returns>
        [NonAction]
        protected IActionResult ErrorResult(int code, Exception e)
        {
            var reply = EngineSupport.Error(code, e);
            ApplyHeaderOutput();
            return ReplySupport.ToActionResult(reply);
        }

        /// <summary>
        /// 输出统一格式的错误内容
        /// </summary>
        /// <param name="code">业务错误码</param>
        /// <param name="message">错误消息</param>
        /// <returns></returns>
        [NonAction]
        protected IActionResult ErrorResult(int code, string message)
        {
            return ErrorResult(code, message, Microsoft.AspNetCore.Http.StatusCodes.Status200OK);
        }

        /// <summary>
        /// 输出未认证内容
        /// </summary>
        /// <returns></returns>
        [NonAction]
        protected IActionResult NotAuthorized()
        {
            return ErrorResult(401, "unauthorized", Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="code"></param>
        /// <param name="message"></param>
        /// <param name="statusCode"></param>
        /// <returns></returns>
        [NonAction]
        private IActionResult ErrorResult(int code, string message, int statusCode)
        {
            ApplyHeaderOutput();
            return ReplySupport.ToActionResult(EngineSupport.Error(code, message, statusCode));
        }

        /// <summary>
        /// 回写业务设置的响应头
        /// </summary>
        [NonAction]
        private void ApplyHeaderOutput()
        {
            EngineSupport.ApplyHeaderOutput(_ctx, Response);
        }
    }
}
