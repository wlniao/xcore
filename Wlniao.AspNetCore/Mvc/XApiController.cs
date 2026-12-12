using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Wlniao.AspNetCore.Shared;
using Wlniao.Endpoints;

namespace Wlniao.Mvc
{
    /// <summary>
    /// XApi基础Controller：协议逻辑与 Minimal API 端点共用 XApiSupport
    /// </summary>
    public class XApiController : XCoreController
    {
        /// <summary>
        /// 加密密钥
        /// </summary>
        protected string token = null;
        /// <summary>
        /// 默认返回对象
        /// </summary>
        protected ApiResult<object> result = new() { node = XCore.WebNode, message = "" };
        /// <summary>
        /// 执行请求校验
        /// </summary>
        /// <param name="func"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult? Check(Func<Dictionary<string, object>, IActionResult> func)
        {
            IActionResult? callbackResult = null;
            var reply = XApiSupport.Check(token, result, Support, req =>
            {
                callbackResult = func?.Invoke(req);
                return ReplySupport.ToReply(callbackResult);
            });
            return callbackResult ?? ReplySupport.ToActionResult(reply);
        }
        /// <summary>
        /// 输出数据并标记为成功
        /// </summary>
        /// <param name="obj"></param>
        /// <param name="tips"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutSuccess(object obj, bool tips)
        {
            return ReplySupport.ToActionResult(XApiSupport.OutSuccess(obj, tips, token, result), Encoding.UTF8);
        }
        /// <summary>
        /// 输出数据并标记为成功
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutSuccess(object obj)
        {
            return ReplySupport.ToActionResult(XApiSupport.OutSuccess(obj, token, result), Encoding.UTF8);
        }
        /// <summary>
        /// 输出默认result对象
        /// </summary>
        /// <param name="str"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutSuccess(string str)
        {
            return ReplySupport.ToActionResult(XApiSupport.OutSuccess(str, token, result), Encoding.UTF8);
        }

        /// <summary>
        /// 直接输出提示消息
        /// </summary>
        /// <param name="message"></param>
        /// <param name="code"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutMessage(string message, string code = null)
        {
            return ReplySupport.ToActionResult(XApiSupport.OutMessage(message, code, token, result), Encoding.UTF8);
        }

        /// <summary>
        /// 输出默认result对象
        /// </summary>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutDefault()
        {
            return ReplySupport.ToActionResult(XApiSupport.OutDefault(token, result), Encoding.UTF8);
        }

        /// <summary>
        /// 输出默认result对象
        /// </summary>
        /// <param name="tips"></param>
        /// <returns></returns>
        [NonAction]
        public IActionResult OutDefault(bool tips)
        {
            return ReplySupport.ToActionResult(XApiSupport.OutDefault(tips, token, result), Encoding.UTF8);
        }
    }
}
