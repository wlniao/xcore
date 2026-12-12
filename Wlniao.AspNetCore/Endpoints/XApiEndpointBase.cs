using System;
using System.Collections.Generic;
using Wlniao.AspNetCore.Shared;
using Wlniao.Endpoints;

namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 版的 XApiController：协议校验与报文构造复用共享实现。
    /// </summary>
    public abstract class XApiEndpointBase : XCoreEndpointBase
    {
        /// <summary>
        /// 通讯密钥，派生类必须在构造函数中赋值。
        /// </summary>
        protected string token = null;

        /// <summary>
        /// 默认返回对象。
        /// </summary>
        protected ApiResult<object> result = new ApiResult<object> { node = XCore.WebNode, message = "" };

        /// <summary>
        /// 校验请求签名并调用业务方法。
        /// </summary>
        /// <param name="func">业务方法，参数为解密后的请求字典</param>
        /// <returns>响应封装</returns>
        protected ApiReply Check(Func<Dictionary<string, object>, ApiReply> func)
        {
            return XApiSupport.Check(token, result, Support, func);
        }

        /// <summary>
        /// 输出数据并标记为成功。
        /// </summary>
        /// <param name="obj">业务数据</param>
        /// <param name="tips">服务端提示是否可直接输出</param>
        /// <returns>响应封装</returns>
        protected ApiReply OutSuccess(object obj, bool tips)
        {
            return XApiSupport.OutSuccess(obj, tips, token, result);
        }

        /// <summary>
        /// 输出对象数据并标记为成功。
        /// </summary>
        /// <param name="obj">业务数据</param>
        /// <returns>响应封装</returns>
        protected ApiReply OutSuccess(object obj)
        {
            return XApiSupport.OutSuccess(obj, token, result);
        }

        /// <summary>
        /// 输出字符串数据并标记为成功。
        /// </summary>
        /// <param name="str">业务数据</param>
        /// <returns>响应封装</returns>
        protected ApiReply OutSuccess(string str)
        {
            return XApiSupport.OutSuccess(str, token, result);
        }

        /// <summary>
        /// 直接输出提示消息。
        /// </summary>
        /// <param name="message">提示消息</param>
        /// <param name="code">业务错误码</param>
        /// <returns>响应封装</returns>
        protected ApiReply OutMessage(string message, string code = null)
        {
            return XApiSupport.OutMessage(message, code, token, result);
        }

        /// <summary>
        /// 输出默认 result 对象。
        /// </summary>
        /// <returns>响应封装</returns>
        protected ApiReply OutDefault()
        {
            return XApiSupport.OutDefault(token, result);
        }

        /// <summary>
        /// 输出默认 result 对象并设置 tips。
        /// </summary>
        /// <param name="tips">服务端提示是否可直接输出</param>
        /// <returns>响应封装</returns>
        protected ApiReply OutDefault(bool tips)
        {
            return XApiSupport.OutDefault(tips, token, result);
        }
    }
}
