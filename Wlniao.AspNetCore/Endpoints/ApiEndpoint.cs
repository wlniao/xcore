using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 端点委托工厂：统一从 DI 解析端点、注入 HttpContext 并写出响应。
    /// 与 MVC 控制器模式并行存在，不改动任何既有控制器公开 API。
    /// </summary>
    public static class ApiEndpoint
    {
        /// <summary>
        /// 将端点方法转换为 RequestDelegate，可用于 MapGet / MapPost / MapGroup。
        /// </summary>
        /// <typeparam name="T">端点类型，需注册到 DI 容器</typeparam>
        /// <param name="action">端点业务方法</param>
        /// <returns>可直接映射的 RequestDelegate</returns>
        public static RequestDelegate Handler<T>(Func<T, Task<ApiReply>> action) where T : ApiEndpointBase
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }
            return async http =>
            {
                var endpoint = http.RequestServices.GetRequiredService<T>();
                endpoint.Http = http;
                var reply = await action(endpoint).ConfigureAwait(false);
                await endpoint.WriteAsync(reply).ConfigureAwait(false);
            };
        }

        /// <summary>
        /// 将同步端点方法转换为 RequestDelegate。
        /// </summary>
        /// <typeparam name="T">端点类型，需注册到 DI 容器</typeparam>
        /// <param name="action">端点业务方法</param>
        /// <returns>可直接映射的 RequestDelegate</returns>
        public static RequestDelegate Handler<T>(Func<T, ApiReply> action) where T : ApiEndpointBase
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }
            return Handler<T>(endpoint => Task.FromResult(action(endpoint)));
        }
    }
}
