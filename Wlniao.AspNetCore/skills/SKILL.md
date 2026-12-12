---
name: wlniao-aspnetcore
description: 使用 Wlniao.AspNetCore 的宿主、服务注册、MVC/Minimal API、XApi 协议、引擎会话、错误兜底与限流封禁时必须遵守的固定写法。
metadata:
  version: 10.0.11
---

# Wlniao.AspNetCore（含限流/封禁）

自动依赖 `Wlniao.XCore`，目标 `net8.0` / `net10.0`。本包只做宿主与 HTTP 编排：监听、TLS、参数解析、会话、限流、错误页已有实现，不要重写。省略的重载以源码或包内 XML 注释为准。

## MUST

1. 宿主只用 `builder.WebHost.UseWlniao(...)`；禁止自调 `UseKestrel` / `UseHttps`。端口取 `WLN_LISTEN_PORT`，证书存在时自动加开 TLS 监听。
2. 业务类标 `[BusinessService(LifeTime = ...)]` + `services.AddBusiness()`，且**必须实现接口**；未实现接口会被静默跳过。AOT / 单文件发布改用显式 `AddScoped<IOrderService, OrderService>()`，因为 `AddBusiness` 反射扫程序集。
3. 请求参数走基类 `GetRequest` / `PostRequest` / `HeaderRequest` 系列；响应走 `Json` / `JsonStr` / `ErrorMsg` / `OutMessage`；异常统一 `app.UseErrorHandling(...)`，不要每个 Action try/catch。
4. `GetRequest` 是“检测并拦截”，不是过滤后返回；命中字符集（含点号）会置 `RequestSecurity=false` 并原样返回，随后整个响应被 `NoSecurityMessage` 替换。需过滤值用 `GetRequestSecurity`，需原样且不拦截用 `GetRequestNoSecurity`。
5. `ErrorMsg` 仅在请求带 `do=` 时返回 JSON，否则返回 HTML；`UseErrorHandling` 仅在 POST 或带 `do=` 时返回 JSON。AJAX 失败分支要带 `do=1` 或改用 `XApiController.OutMessage`。错误 JSON 为 `{success:false,message}`，安全拦截为 `{success:false,message,data:""}`。
6. `XApiController`、Minimal `XApiEndpointBase` 的 `token` 必须在构造函数赋值（16 字符 SM4 密钥）。协议固定：`sign=SM3(timestamp+data+token)`、`|now-timestamp|<=3600`、响应 `sign=SM3(data+token)`；同 sign 窗口内重放拦截。日志禁止落 `sign`、令牌明文或私钥。
7. 成功响应 `code="0"`（字符串零）且 `data` 是 SM4 密文；失败时 `200/202` 把明文状态码放 `data`，`203+` 放 `code`，`code/data` 不得同时非空。客户端必须先按 `success` 分流。`code=207` 当前不可达，业务要自行校验必要参数。
8. AOT 下 `Json(object)`、`OutSuccess(object)` 按运行时类型序列化；改用字典或登记过的具名 DTO，用 `JsonStr(Json.Serialize(dto, ctx))` 输出。
9. 限流中间件必须在 `UseRouting` / `MapControllers` 之前注册；反向代理部署必须评估 `WLN_RATE_TRUSTED_PROXIES`。动态封禁 key 必须与限流 key 一致（通常是客户端 IP）。

## 高频签名与用法

```csharp
IWebHostBuilder UseWlniao(this IWebHostBuilder builder, Action<KestrelServerOptions>? options = null);
void AddBusiness(this IServiceCollection service, string? assemblyFile = null);
void AddEngineBusiness(this IServiceCollection service);
new BusinessServiceAttribute(ServiceLifetime serviceLifetime = ServiceLifetime.Transient);
IApplicationBuilder UseErrorHandling(this IApplicationBuilder app, Action<ErrorHandlingOptions> configureOptions);
IApplicationBuilder UseRateLimit(this IApplicationBuilder app, Action<RateLimitOptions> configureOptions);

string GetRequest(string key, string defaultValue = "");
string GetRequestSecurity(string key, string defaultValue = "");
string GetRequestNoSecurity(string key, string defaultValue = "");
string PostRequest(string key, string defaultValue = "");
string HeaderRequest(string key, string defaultValue = "");
void OpenUseTime();
ActionResult Json(object data);
ActionResult JsonStr(string jsonStr);
ActionResult ErrorMsg(string? message = null);

IActionResult? Check(Func<Dictionary<string, object>, IActionResult> func);
IActionResult OutSuccess(object obj);
IActionResult OutMessage(string message, string code = null);

protected Task<IActionResult> Invoke(Func<IContext, Task<IActionResult>> func, bool mustAuthentication = false);
protected Task<IActionResult> Invoke(Func<IContext, Task<object>> func, bool mustAuthentication = false);
T InputDeserialize<T>(JsonTypeInfo<T> typeInfo) where T : new();
IActionResult OutputSerialize<T>(T output);
string EngineSession.Encode(string consumerSecretKey, string currentConsumerId = null, int expireSeconds = 7200, bool base64 = false);
void EngineSession.Decode(string authorization, string consumerSecretKey, string currentConsumerId = null); // 失败抛 MessageException("Authorization error", 0)

builder.Services.AddScoped<OrderEndpoint>(); // Scoped/Transient，不要 Singleton
app.MapPost("/api/order/create", ApiEndpoint.Handler<OrderEndpoint>(e => e.Create()));
// IActionResult 改为 ApiReply；EngineEndpointBase 要把 IContext 传给 base(ctx)
```

## 限流 / 封禁（红线）

- 中间件必须在 `UseRouting` / `MapControllers` 之前；判定顺序 `WhiteKeys` → 黑名单/动态封禁 → `WhitePath` / 限流开关 → 计数。
- `WhiteKeys` 不计数也不会被动态封禁；`WhitePath` 只豁免计数，被封禁客户端仍返回 428。超限 429，封禁 428。
- 默认封禁存储是进程内字典，重启即失效；多实例接 `RedisRateLimitBanStore`（前缀 `wlniao:ratelimit:ban:`），复用 `WLN_REDIS*`。
- `RateLimitControl.SetUnbanAt(ip, futureUtc)` 保留原因；`BanUntil` 必须是未来 UTC，早于当前时间等价于解封。
- 完整 `RateLimitOptions`、检查器 `NotFoundScanInspector`、熔断参数与封禁管理 API 的穷举签名以源码与包内 XML 注释为准。

## 快速上手

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseWlniao(o => o.Limits.MaxRequestBodySize = 50 * 1024 * 1024);
builder.Services.AddControllers();
builder.Services.AddBusiness();
builder.Services.AddEngineBusiness(); // 需要 Engine.IContext 时
var app = builder.Build();
app.UseErrorHandling(o => o.StatusCode = 502);
app.UseRateLimit(o =>
{
    o.TimeWindow = 60;
    o.MaxRequests = 600;
    o.WhitePath = ["/health", "/api/public*"];
});
app.UseRouting();
app.MapControllers();
app.Run();
```

## 常用配置键

| 键 | 默认 |
|---|---|
| `WLN_TLS_PORT` | 同 `WLN_LISTEN_PORT` |
| `WLN_TLS_CRT` / `WLN_TLS_KEY` | `xcore/server.crt` / `xcore/server.key` |
| `NoSecurityMessage` | `请求参数包含非法字符` |
| `WLN_RATE_TIME_SECONDS` | `180` |
| `WLN_RATE_MAX_REQUESTS` | `0` |
| `WLN_RATE_WHITEPATH` | —；逗号分隔，支持 `/api*` |
| `WLN_RATE_WHITEKEYS` / `WLN_RATE_BLACKKEYS` | —；IP 白/黑名单 |
| `WLN_RATE_TRUSTED_PROXIES` | —；未配置时采信 XFF 第一个有效 IP（历史兼容，不是安全策略） |
| `WLN_RATE_CB_FALLBACK_MAX` | `0`；`<=0` 时取 `max(1, MaxRequests/4)` |

## 反例 → 正例

| 错误 | 正确 |
|---|---|
| `UseKestrel` / `UseHttps` | `UseWlniao()` + `WLN_*` |
| `[BusinessService]` 类不实现接口 | 实现接口，否则静默不注册 |
| 直接读 `Request.Query` / `Form` / `Body` | `GetRequest` / `PostRequest` 系列 |
| 认为 POST 一定返回 JSON | 失败请求带 `do=1` 或用 `OutMessage` |
| 客户端统一按 `code` 判断 XApi 结果 | 先按 `success` 分流；成功 `code="0"` 且 `data` 密文 |
| `InputDeserialize<T>()` | `InputDeserialize(MyCtx.Default.T)` |
| 登录态塞 `HttpContext.Items` | `EngineSession.Encode/Decode` |
| AOT 中 `AddBusiness` + `Json(obj)` | 显式注册 + 源生成序列化 |
| 文件/流式响应用 `ApiEndpoint.Handler<T>` | 用 `Results.File` 或自定义 `RequestDelegate` |
| 反向代理不配 `TrustedProxies` | 显式配置 `WLN_RATE_TRUSTED_PROXIES` |
| 多实例仍用进程内封禁存储 | 接 `RedisRateLimitBanStore` |
| `BanUntil` 传过去时间 | 传未来 UTC，否则等价于解封 |

## 自检

- [ ] `Program.cs` 是否只有 `UseWlniao`，没有 `UseKestrel` / `UseHttps`？
- [ ] 新业务类是否标 `[BusinessService]` 并实现接口？AOT 是否改为显式注册？
- [ ] AJAX 失败分支是否带 `do=1`？异常是否走 `UseErrorHandling`？
- [ ] 加密接口是否赋了 `token`，且日志不含 `sign` / 令牌 / 私钥？
- [ ] `PublishAot` 下是否使用登记 DTO/字典而非 `Json(object)` / 匿名类型？
- [ ] 反向代理是否配置 `WLN_RATE_TRUSTED_PROXIES`？多实例是否接 Redis 封禁存储？
