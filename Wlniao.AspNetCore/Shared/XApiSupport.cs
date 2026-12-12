using System;
using System.Collections.Generic;
using Wlniao.Crypto;
using Wlniao.Endpoints;
using Wlniao.Log;
using Wlniao.Mvc;
using Wlniao.XServer;

namespace Wlniao.AspNetCore.Shared
{
    /// <summary>
    /// XApiController 与 XApiEndpointBase 共用的签名校验与响应报文实现。
    /// </summary>
    internal static class XApiSupport
    {
        internal static ApiReply Check(string token, ApiResult<object> result, RequestSupport request, Func<Dictionary<string, object>, ApiReply> func)
        {
            try
            {
                var sign = request.PostRequest("sign");
                var data = request.PostRequest("data");
                var timestamp = request.PostRequest("timestamp");
                if (string.IsNullOrEmpty(token))
                {
                    result.data = "200";
                    result.message = "通讯密钥未配置，请先配置token";
                }
                else if (string.IsNullOrEmpty(data))
                {
                    result.data = "202";
                    result.message = "缺少参数，data不能为空";
                }
                else if (string.IsNullOrEmpty(sign))
                {
                    result.data = "202";
                    result.message = "缺少参数，sign不能为空";
                }
                else if (string.IsNullOrEmpty(timestamp))
                {
                    result.data = "202";
                    result.message = "缺少参数，timestamp不能为空";
                }
                else if (!ApiSignGuard.IsTimestampValid(Convert.ToLong(timestamp), DateTools.GetUnix()))
                {
                    result.code = "203";
                    result.message = "请求时间戳超出允许窗口";
                }
                else if (!ApiSignGuard.FixedTimeEquals(Encryptor.SM3Encrypt(timestamp + data + token), sign))
                {
                    result.code = "205";
                    result.message = "请求错误，签名验证失败";
                }
                else if (!ApiSignGuard.TryAcceptOnce(sign, DateTools.GetUnix()))
                {
                    result.code = "208";
                    result.message = "请求已处理过，请勿重放";
                }
                else
                {
                    var json = Encryptor.SM4DecryptECBFromHex(data, token);
                    if (string.IsNullOrEmpty(json) && !string.IsNullOrEmpty(data))
                    {
                        result.code = "206";
                        result.message = "数据解密失败，请检查通讯密钥";
                    }
                    else
                    {
                        var req = new Dictionary<string, object>();
                        try
                        {
                            foreach (var kv in Wlniao.Json.DeserializeToDic(json))
                            {
                                req.TryAdd(kv.Key, kv.Value);
                            }
                        }
                        catch (Exception dex)
                        {
                            Loger.Debug("XApi request deserialize: " + dex.Message);
                        }
                        return func?.Invoke(req) ?? new ApiReply(null);
                    }
                }
            }
            catch (Exception ex)
            {
                result.code = "401";
                result.message = "请求处理失败";
                Loger.Error(ex.Message);
            }
            result.sign = ApiSignGuard.SignResponse(result.data?.ToString() ?? string.Empty, token);
            return new ApiReply(ToResultDictionary(result), 200, "application/json; charset=utf-8");
        }

        internal static ApiReply OutSuccess(object obj, bool tips, string token, ApiResult<object> result)
        {
            result.tips = tips;
            return OutSuccess(obj, token, result);
        }

        internal static ApiReply OutSuccess(object obj, string token, ApiResult<object> result)
        {
            result.code = "0";
            result.data = obj;
            result.success = true;
            var txt = obj switch
            {
                null => string.Empty,
                string text => text,
                _ => ResponseJson.Serialize(obj)
            };
            return BuildResult(txt, token, result);
        }

        internal static ApiReply OutSuccess(string str, string token, ApiResult<object> result)
        {
            result.code = "0";
            result.success = true;
            return BuildResult(str ?? string.Empty, token, result);
        }

        internal static ApiReply OutMessage(string message, string code, string token, ApiResult<object> result)
        {
            result.tips = true;
            result.success = false;
            result.message = message;
            if (!string.IsNullOrEmpty(code))
            {
                result.code = code;
            }
            return OutDefault(token, result);
        }

        internal static ApiReply OutDefault(string token, ApiResult<object> result)
        {
            var txt = result.data switch
            {
                null => string.Empty,
                string text => text,
                _ => ResponseJson.Serialize(result.data)
            };
            if (string.IsNullOrEmpty(result.code))
            {
                result.code = "1";
            }
            return BuildResult(txt, token, result);
        }

        internal static ApiReply OutDefault(bool tips, string token, ApiResult<object> result)
        {
            result.tips = tips;
            return OutDefault(token, result);
        }

        private static ApiReply BuildResult(string txt, string token, ApiResult<object> result)
        {
            var enc = Encryptor.SM4EncryptECBToHex(txt, token);
            var dic = new Dictionary<string, object>
            {
                { "node", result.node },
                { "code", result.code },
                { "tips", result.tips },
                { "data", enc },
                { "sign", ApiSignGuard.SignResponse(enc, token) },
                { "success", result.success },
                { "message", string.IsNullOrEmpty(result.message) ? (result.success ? "success" : "unkown error") : result.message }
            };
            if (!string.IsNullOrEmpty(result.debuger))
            {
                dic.Add("debuger", result.debuger);
            }
            return new ApiReply(dic);
        }

        private static Dictionary<string, object> ToResultDictionary(ApiResult<object> result)
        {
            return new Dictionary<string, object>
            {
                { "message", result.message ?? string.Empty },
                { "success", result.success },
                { "tips", result.tips },
                { "code", result.code ?? string.Empty },
                { "traceid", result.traceid ?? string.Empty },
                { "sign", result.sign ?? string.Empty },
                { "data", result.data?.ToString() ?? string.Empty }
            };
        }
    }
}
