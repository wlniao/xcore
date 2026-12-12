using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Wlniao.Crypto;
using Wlniao.Endpoints;
using Wlniao.Engine;
using Wlniao.Mvc;

namespace Wlniao.XCore.NTest;

/// <summary>
/// Minimal API 端点方案回归：响应封装、错误码、XApi 报文签名与 MVC 约定保持一致。
/// </summary>
[TestFixture]
public class MinimalApiEndpointTests
{
    private sealed class CoreProbeEndpoint : XCoreEndpointBase
    {
        public ApiReply Ping()
        {
            return Json(new Dictionary<string, object> { ["ok"] = true });
        }

        public ApiReply Fail()
        {
            return Error(400, "bad");
        }

        public ApiReply Html()
        {
            return ErrorMsg("oops");
        }

        public async Task<ApiReply> Echo()
        {
            return Json(new Dictionary<string, object> { ["value"] = await PostRequestAsync("q", "") });
        }
    }

    private sealed class ApiControllerProbe : XApiController
    {
        public ApiControllerProbe()
        {
            token = ApiProbeEndpoint.Token;
        }
    }

    private sealed class ApiProbeEndpoint : XApiEndpointBase
    {
        public const string Token = "0123456789abcdef";

        public ApiProbeEndpoint()
        {
            token = Token;
        }

        public ApiReply Success()
        {
            return OutSuccess(new Dictionary<string, object> { ["v"] = 1 });
        }

        public ApiReply CheckCall()
        {
            return Check(_ => Json(new Dictionary<string, object> { ["ok"] = true }));
        }
    }

    private sealed class SecurityProbeController : XCoreController
    {
        public void DisableRequestSecurity()
        {
            RequestSecurity = false;
        }

        public string CallGetRequest(string key) => GetRequest(key);

        public string CallGetRequestSecurity(string key) => GetRequestSecurity(key);

        public bool IsRequestSecurity => RequestSecurity;
    }

    private sealed class EngineProbeEndpoint : EngineEndpointBase
    {
        public EngineProbeEndpoint(IContext ctx) : base(ctx) { }

        public Task<ApiReply> AuthFailProbe() =>
            Invoke(_ => Task.FromResult<object?>(new Dictionary<string, object>()), true);

        public Task<ApiReply> OkProbe(object? value) =>
            Invoke(_ => Task.FromResult(value));
    }

    private sealed class StubContext : IContext
    {
        public bool Continue { get; set; } = true;
        public string Host { get; set; } = "";
        public string Body { get; set; } = "";
        public Dictionary<string, string> Query { get; } = new();
        public Dictionary<string, string> HeaderInput { get; } = new();
        public Dictionary<string, string> HeaderOutput { get; set; } = new();
        public object Output { get; set; } = null!;
        public bool IsHttps => false;
        public string ClientIp => "";
        public string Authorization => "";
        public string ConsumerId { get; set; } = "";
        public string ConsumerSecretKey { get; set; } = "";
        public string ConsumerPublicKey { get; set; } = "";
        public string ConsumerPrivateKey { get; set; } = "";
        public EngineSession Session { get; set; } = new();
        public Func<HttpRequest, Task<ConsumerInfo>> LoadConsumerInfo { get; set; } = null!;
        public Func<HttpRequest, Task<EngineSession>> IdentityAuthentication { get; set; } = null!;
        public Func<HttpRequest, Task<string>> SafetyCertification { get; set; } = null!;
        public Func<IActionResult>? AuthFailedCallback { get; set; }
        public Func<string, IActionResult>? OutputSerializeCallback { get; set; }
        public int OutputSerializeCalls { get; private set; }

        public Task InitAsync(HttpRequest httpRequest) => Task.CompletedTask;
        public Task AuthAsync() => Task.CompletedTask;
        public T InputDeserialize<T>(System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo) where T : new() => new();
        public Dictionary<string, object> InputDeserialize() => new();

        public IActionResult OutputSerialize<T>(T output)
        {
            OutputSerializeCalls++;
            var value = output is Dictionary<string, object> dict ? dict["v"]?.ToString() : output?.ToString();
            return new ContentResult
            {
                Content = "custom:" + value,
                ContentType = "text/custom",
                StatusCode = 202
            };
        }
    }

    private static DefaultHttpContext CreateHttp()
    {
        var http = new DefaultHttpContext();
        http.Response.Body = new MemoryStream();
        return http;
    }

    private static string ReadBody(DefaultHttpContext http)
    {
        return Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
    }

    [Test]
    public async Task Handler_ResolvesEndpointAndWritesJson()
    {
        var services = new ServiceCollection();
        services.AddScoped<CoreProbeEndpoint>();
        using var provider = services.BuildServiceProvider();
        var http = CreateHttp();
        http.RequestServices = provider;

        await ApiEndpoint.Handler<CoreProbeEndpoint>(e => e.Ping())(http);

        Assert.That(http.Response.StatusCode, Is.EqualTo(200));
        Assert.That(http.Response.ContentType, Is.EqualTo("application/json; charset=utf-8"));
        Assert.That(ReadBody(http), Does.Contain("\"ok\":true"));
    }

    [Test]
    public async Task Error_KeepsNumericCodeAndHttp200()
    {
        var endpoint = new CoreProbeEndpoint { Http = CreateHttp() };
        var reply = endpoint.Fail();
        await endpoint.WriteAsync(reply);

        Assert.That(endpoint.Http.Response.StatusCode, Is.EqualTo(200));
        var node = JsonNode.Parse(ReadBody((DefaultHttpContext)endpoint.Http))!;
        Assert.That(node["code"]!.GetValue<int>(), Is.EqualTo(400));
        Assert.That(node["message"]!.GetValue<string>(), Is.EqualTo("bad"));
    }

    [Test]
    public async Task ErrorMsg_WithoutDoParameter_ReturnsHtml()
    {
        var endpoint = new CoreProbeEndpoint { Http = CreateHttp() };
        var reply = endpoint.Html();
        await endpoint.WriteAsync(reply);

        Assert.That(endpoint.Http.Response.ContentType, Is.EqualTo("text/html"));
        Assert.That(ReadBody((DefaultHttpContext)endpoint.Http), Does.Contain("oops"));
    }

    [Test]
    public async Task ErrorMsg_WithDoParameter_ReturnsJson()
    {
        var http = CreateHttp();
        http.Request.QueryString = new QueryString("?do=1");
        var endpoint = new CoreProbeEndpoint { Http = http };
        var reply = endpoint.Html();
        await endpoint.WriteAsync(reply);

        Assert.That(http.Response.ContentType, Is.EqualTo("application/json; charset=utf-8"));
        var node = JsonNode.Parse(ReadBody(http))!;
        Assert.That(node["success"]!.GetValue<bool>(), Is.False);
        Assert.That(node["message"]!.GetValue<string>(), Is.EqualTo("oops"));
    }

    [Test]
    public async Task XApi_OutSuccess_KeepsSignFormula()
    {
        var endpoint = new ApiProbeEndpoint { Http = CreateHttp() };
        var reply = endpoint.Success();
        await endpoint.WriteAsync(reply);

        var node = JsonNode.Parse(ReadBody((DefaultHttpContext)endpoint.Http))!;
        Assert.That(node["code"]!.GetValue<string>(), Is.EqualTo("0"));
        var data = node["data"]!.GetValue<string>();
        Assert.That(node["sign"]!.GetValue<string>(), Is.EqualTo(Encryptor.SM3Encrypt(data + ApiProbeEndpoint.Token)));
    }

    [Test]
    public async Task XApi_Check_RejectsMissingDataWithSameCodeAndSign()
    {
        var endpoint = new ApiProbeEndpoint { Http = CreateHttp() };
        var reply = endpoint.CheckCall();
        await endpoint.WriteAsync(reply);

        var node = JsonNode.Parse(ReadBody((DefaultHttpContext)endpoint.Http))!;
        Assert.That(node["data"]!.GetValue<string>(), Is.EqualTo("202"));
        Assert.That(node["message"]!.GetValue<string>(), Is.EqualTo("缺少参数，data不能为空"));
        Assert.That(node["sign"]!.GetValue<string>(), Is.EqualTo(Encryptor.SM3Encrypt("202" + ApiProbeEndpoint.Token)));
    }

    [Test]
    public async Task MvcAndMinimalApi_ShareErrorMsgImplementation()
    {
        var http = CreateHttp();
        var endpoint = new CoreProbeEndpoint { Http = http };
        await endpoint.WriteAsync(endpoint.Html());

        var controller = new XCoreController
        {
            ControllerContext = new ControllerContext { HttpContext = CreateHttp() }
        };
        var result = (ContentResult)controller.ErrorMsg("oops");

        Assert.That(result.ContentType, Is.EqualTo("text/html"));
        Assert.That(result.Content, Is.EqualTo(ReadBody(http)));
    }

    [Test]
    public async Task MvcAndMinimalApi_ShareXApiPayload()
    {
        var http = CreateHttp();
        var endpoint = new ApiProbeEndpoint { Http = http };
        await endpoint.WriteAsync(endpoint.Success());

        var controller = new ApiControllerProbe
        {
            ControllerContext = new ControllerContext { HttpContext = CreateHttp() }
        };
        var result = (ContentResult)controller.OutSuccess(new Dictionary<string, object> { ["v"] = 1 });

        Assert.That(result.Content, Is.EqualTo(ReadBody(http)));
    }

    [Test]
    public void XCoreController_OnActionExecuted_EchoesIncomingTraceId()
    {
        var http = CreateHttp();
        http.Request.Headers["X-TraceId"] = "trace-123";
        var controller = new XCoreController
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        controller.OnActionExecuted(new ActionExecutedContext(
        new ActionContext(http, new RouteData(), new ActionDescriptor()),
        new List<IFilterMetadata>(),
        new object()));

        Assert.That(http.Response.Headers["X-TraceId"].ToString(), Is.EqualTo("trace-123"));
    }

    [Test]
    public void XCoreController_OnActionExecuted_KeepsRequestSecurityFalse()
    {
        var http = CreateHttp();
        var controller = new SecurityProbeController
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        controller.DisableRequestSecurity();
        var context = new ActionExecutedContext(
        new ActionContext(http, new RouteData(), new ActionDescriptor()),
        new List<IFilterMetadata>(),
        new object());
        controller.OnActionExecuted(context);

        Assert.That(context.Result, Is.TypeOf<ContentResult>());
        Assert.That(((ContentResult)context.Result!).ContentType, Is.EqualTo("text/html"));
    }

    [Test]
    public async Task EngineEndpoint_AuthFailedWithoutCallback_Returns401Unauthorized()
    {
        var http = CreateHttp();
        var endpoint = new EngineProbeEndpoint(new Wlniao.Engine.Context()) { Http = http };

        await endpoint.WriteAsync(await endpoint.AuthFailProbe());

        Assert.That(http.Response.StatusCode, Is.EqualTo(401));
        var node = JsonNode.Parse(ReadBody(http))!;
        Assert.That(node["code"]!.GetValue<int>(), Is.EqualTo(401));
        Assert.That(node["message"]!.GetValue<string>(), Is.EqualTo("unauthorized"));
    }

    [Test]
    public async Task EngineEndpoint_AuthFailedWithCallback_HonorsCallback()
    {
        var ctx = new Wlniao.Engine.Context
        {
            AuthFailedCallback = () => new ContentResult
            {
                Content = "denied",
                ContentType = "text/plain",
                StatusCode = 403
            }
        };
        var http = CreateHttp();
        var endpoint = new EngineProbeEndpoint(ctx) { Http = http };

        await endpoint.WriteAsync(await endpoint.AuthFailProbe());

        Assert.That(http.Response.StatusCode, Is.EqualTo(403));
        Assert.That(ReadBody(http), Is.EqualTo("denied"));
    }

    [Test]
    public async Task EngineEndpoint_Output_UsesCustomOutputSerialize()
    {
        var ctx = new StubContext();
        var http = CreateHttp();
        var endpoint = new EngineProbeEndpoint(ctx) { Http = http };

        await endpoint.WriteAsync(await endpoint.OkProbe(new Dictionary<string, object> { ["v"] = 7 }));

        Assert.That(ctx.OutputSerializeCalls, Is.EqualTo(1));
        Assert.That(http.Response.StatusCode, Is.EqualTo(202));
        Assert.That(http.Response.ContentType, Is.EqualTo("text/custom"));
        Assert.That(ReadBody(http), Is.EqualTo("custom:7"));
    }

    [Test]
    public void XCoreController_GetRequest_KeepsExplicitRequestSecurityFalse()
    {
        var http = CreateHttp();
        var controller = new SecurityProbeController
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        controller.DisableRequestSecurity();
        controller.CallGetRequest("missing");
        Assert.That(controller.IsRequestSecurity, Is.False);

        var controller2 = new SecurityProbeController
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        controller2.DisableRequestSecurity();
        controller2.CallGetRequestSecurity("missing");
        Assert.That(controller2.IsRequestSecurity, Is.False);
    }
}
