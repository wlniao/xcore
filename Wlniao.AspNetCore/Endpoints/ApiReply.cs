namespace Wlniao.Endpoints
{
    /// <summary>
    /// Minimal API 统一响应封装：保留既有 HTTP 状态码与 Content-Type 约定。
    /// </summary>
    public sealed class ApiReply
    {
        /// <summary>
        /// 响应载荷。字符串按原文输出，其余对象经 JSON 序列化。
        /// </summary>
        public object? Body { get; }

        /// <summary>
        /// HTTP 状态码。
        /// </summary>
        public int StatusCode { get; }

        /// <summary>
        /// 响应 Content-Type。
        /// </summary>
        public string ContentType { get; }

        /// <summary>
        /// 载荷已是最终内容（如 OutputSerializeCallback 已接管序列化/加密），不再执行 TransformJson。
        /// </summary>
        public bool SkipTransform { get; }

        /// <summary>
        /// 创建响应封装。
        /// </summary>
        /// <param name="body">响应载荷</param>
        /// <param name="statusCode">HTTP 状态码</param>
        /// <param name="contentType">响应 Content-Type</param>
        /// <param name="skipTransform">是否跳过最终变换</param>
        public ApiReply(object? body, int statusCode = 200, string contentType = "application/json", bool skipTransform = false)
        {
            Body = body;
            StatusCode = statusCode;
            ContentType = contentType;
            SkipTransform = skipTransform;
        }
    }
}
