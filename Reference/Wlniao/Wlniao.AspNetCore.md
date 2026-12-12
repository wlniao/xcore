# Wlniao.AspNetCore · API 参考手册

> 参考手册，不是 `AGENTS.md`。执行约定见项目根 `AGENTS.md`；通用工具见 `Wlniao.XCore.md`；**限流/封禁见 `Wlniao.AspNetCore.RateLimit.md`**。
> 新项目优先用 `dotnet-inspect` 发现 NuGet 包内的 `wlniao-aspnetcore` 技能（名称/版本/简介/路径），再用 `dotnet-package-skills install` 入仓；本文仅给无法使用包内技能的老工具兜底。
> 依据源码版本 **10.0.11**。签名以源码与包内 XML 注释为准，省略部分重载。

## 0. 包与兼容边界

```bash
dotnet add package Wlniao.AspNetCore   # 自动依赖 Wlniao.XCore
```

| 项 | 值 |
|---|---|
| 目标框架 | `net8.0` / `net10.0`（`FrameworkReference Microsoft.AspNetCore.App`） |
| AOT | 程序集标 `IsAotCompatible=true`，但**并非所有 API 都可静态分析**，详见 §4 的标注 |
| 本项目角色 | **只做宿主与 HTTP 编排**：监听、TLS、参数解析、会话、限流、错误页都已有实现，不要重写 |

> ⚠️ AOT 两处硬伤：`AddBusiness` 反射扫程序集（标 `RequiresUnreferencedCode` / `RequiresDynamicCode`）；
> `Json(object)` / `OutSuccess(object)` 按运行时类型序列化，反射禁用的 AOT 下未登记类型抛 `NotSupportedException`。
> `PublishAot` 项目改用显式注册 + 具名 DTO 并登记源生成上下文（详见 §4 与 `Wlniao.XCore.md` §3）。

## 1. 类型选择对照

| 场景 | 唯一选择 | 禁止做法 |
|---|---|---|
| 宿主启动 | `builder.WebHost.UseWlniao()` | 自写 `UseKestrel(...)`、`UseHttps(...)` |
| 服务注册 | `services.AddBusiness()` + 类上标 `[BusinessService]` | 逐个 `AddScoped` 手写注册 |
| 控制器基类 | `XCoreController`（页面/API）、`XApiController`（SM4+SM3 加密通讯）、`EngineController`（引擎流程） | 直接继承 `Controller` |
| 请求参数 | 基类 `GetRequest`/`PostRequest`/`HeaderRequest` 系列 | 直接读 `Request.Query`/`Form`/`Body` |
| 响应输出 | 成功 `Json`/`OutSuccess`；失败 `ErrorMsg`/`OutMessage`；调试 `DebugMessage` | 手拼 `ContentResult` |
| 异常兜底 | `app.UseErrorHandling(...)` | 每个 Action 里 try/catch 包一层 |
| 接口限流 | `app.UseRateLimit(...)` | 自写中间件计数 |
| 会话状态 | `EngineSession.Encode/Decode` | 自拼 JWT/Cookie 结构 |
| 停服维护 | `WebService.ServiceStop(node, code, message)` | 手动 `Environment.Exit` |

## 2. 快速上手

```csharp
// Program.cs
using Wlniao;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseWlniao(o =>
{
    o.Limits.MaxRequestBodySize = 50 * 1024 * 1024;   // 可选：在框架已配好的监听上叠加
});                                                    // 端口 / TLS 由框架接管，勿再 UseKestrel

builder.Services.AddControllers();
builder.Services.AddBusiness();          // 扫描 [BusinessService] 自动注册
builder.Services.AddEngineBusiness();    // 需要 Engine.IContext 时加这行

var app = builder.Build();

app.UseErrorHandling(o => o.StatusCode = 502);        // 全局异常兜底（建议第一个）
app.UseRateLimit(o => o.MaxRequests = 600);           // 0 = 不限流；详见限流专项文档
app.UseRouting();
app.MapControllers();
app.Run();
```

### 两种服务方案：MVC / Minimal API

上面的 `AddControllers()` + `MapControllers()` 是 **MVC 方案**；`EngineController`、`XCoreController`、`XApiController` 的公开 API 保持不变，既有控制器无需改动。

**Minimal API 方案**使用并行基类（命名空间 `Wlniao.Endpoints`）：

| 原 MVC 基类 | Minimal API 基类 | 职责 |
|---|---|---|
| `Wlniao.Engine.EngineController` | `Wlniao.Endpoints.EngineEndpointBase` | `IContext` 初始化、鉴权、错误码、SKey 加密 |
| `Wlniao.Mvc.XCoreController` | `Wlniao.Endpoints.XCoreEndpointBase` | 请求参数读取、通用响应头、错误页 |
| `Wlniao.Mvc.XApiController` | `Wlniao.Endpoints.XApiEndpointBase` | SM3 签名、时间窗、重放拦截、SM4 报文 |

```csharp
using Wlniao.Endpoints;

builder.Services.AddScoped<OrderEndpoint>();   // 派生自 XCoreEndpointBase 或 XApiEndpointBase
var app = builder.Build();

app.MapPost("/api/order", ApiEndpoint.Handler<OrderEndpoint>(e => e.Create()));
app.MapGet("/api/order", ApiEndpoint.Handler<OrderEndpoint>(e => e.List()));
```

`ApiEndpoint.Handler<T>` 从 DI 解析端点、注入 `HttpContext` 并写出 `ApiReply`；端点方法返回 `ApiReply`（用 `Json` / `JsonStr` / `Error` / `Unauthorized` 构造）。`EngineEndpointBase` 的构造参数需注入 `Wlniao.Engine.IContext`，`XApiEndpointBase` 的派生类必须在构造函数里给 `token` 赋值。两套方案的 HTTP 状态码、数字 `code`、`X-TraceId` / `X-UseTime` / `X-Service` 响应头及加解密/签名约定一致；共用实现位于 `Wlniao.AspNetCore.Shared`，后续修改只需改一处，不要修改既有控制器的公开 API 来适配 Minimal API。

### 从 MVC 迁移到 Minimal API

推荐**渐进式迁移**：保留 `AddControllers()` / `MapControllers()`，逐个把控制器动作改写成端点并显式映射；全部迁移完成后再移除 MVC 注册。两套方案可长期并存，回退只需删掉对应 `MapGet` / `MapPost`。

**1）注册端点并显式映射原路由**

```csharp
builder.Services.AddControllers();                 // 迁移期间保留
builder.Services.AddScoped<OrderEndpoint>();       // Scoped/Transient，不要 Singleton
var app = builder.Build();

app.MapControllers();                              // 旧 MVC 路由继续可用
app.MapPost("/api/order/create", ApiEndpoint.Handler<OrderEndpoint>(e => e.Create()));
```

Minimal API 没有 `{controller}/{action}` 约定，**必须显式写出原路径与原 HTTP 方法**；`do` 查询参数仍会影响 `Method` 与错误输出格式（JSON/HTML）。

**2）类与返回类型对照**

| MVC | Minimal API | 备注 |
|---|---|---|
| `public IActionResult Action()` | `public ApiReply Action()` | 用 `Json` / `JsonStr` / `Error` / `ErrorMsg` / `Unauthorized` 构造 |
| `protected IActionResult Invoke(...)` | `protected Task<ApiReply> Invoke(...)` | 引擎鉴权与错误码自动处理 |
| `Json(obj)` / `JsonStr(str)` | `Json(obj)` / `JsonStr(str)` | 同名 |
| `ErrorResult(code, e)` | `Invoke` 自动处理，或 `Error(code, message)` | HTTP 状态与数字 code 约定不变 |
| `NotAuthorized()` | `Unauthorized()` | HTTP 401 + code 401 |
| `RedirectWait(url, sec)` | `RedirectWait(url, sec)` | 同名 |

请求侧 `GetRequest` / `GetRequestNoSecurity` / `GetRequestSecurity` / `PostRequest` / `PostRequestAsync` / `HeaderRequest` / `GetPostString` / `ClientIP` / `TraceId` / `Method` 等名称保持一致，内部调用同一份 `RequestSupport`。

**3）典型改写**

```csharp
// 原 MVC
public class OrderController : XCoreController
{
    [Route("order/detail")]
    public IActionResult Detail()
    {
        var id = GetRequestNoSecurity("id");
        if (string.IsNullOrEmpty(id)) return ErrorMsg("缺少参数 id");
        OpenUseTime();
        return Json(_svc.Get(id));
    }
}

// 新 Minimal API
public sealed class OrderEndpoint : XCoreEndpointBase
{
    private readonly IOrderService svc;
    public OrderEndpoint(IOrderService svc) => this.svc = svc;

    public ApiReply Detail()
    {
        var id = GetRequestNoSecurity("id");
        if (string.IsNullOrEmpty(id)) return ErrorMsg("缺少参数 id");
        OpenUseTime();
        return Json(svc.Get(id));
    }
}
```

```csharp
// 原 MVC：XApiController
public class ApiController : XApiController
{
    public ApiController() => token = "0123456789abcdef";
    public IActionResult Create() => Check(req => OutSuccess(new Dictionary<string, object> { ["id"] = 1 }));
}

// 新 Minimal API：XApiEndpointBase
public sealed class ApiEndpointV2 : XApiEndpointBase
{
    public ApiEndpointV2() => token = "0123456789abcdef";
    public ApiReply Create() => Check(req => OutSuccess(new Dictionary<string, object> { ["id"] = 1 }));
}
```

```csharp
// 原 MVC：EngineController
public sealed class ProfileController : EngineController
{
    public ProfileController(IContext ctx) : base(ctx) { }
    public Task<IActionResult> Get() => Invoke(ctx => Task.FromResult<object>(Load(ctx)));
}

// 新 Minimal API：EngineEndpointBase
public sealed class ProfileEndpoint : EngineEndpointBase
{
    public ProfileEndpoint(IContext ctx) : base(ctx) { }
    public Task<ApiReply> Get() => Invoke(ctx => Task.FromResult<object?>(Load(ctx)));
}
```

`XApiEndpointBase` 的派生类**必须在构造函数中给 `token` 赋值**；`EngineEndpointBase` 的派生类必须把注入的 `IContext` 传给 `base(ctx)`。

**4）迁移检查清单**

- [ ] 显式映射原路径与 HTTP 方法，保留 `do` 参数约定。
- [ ] DI 注册为 `Scoped`/`Transient`，端点实例持有 `HttpContext`，不要注册为 Singleton。
- [ ] `IActionResult` 改为 `ApiReply`；`Check` 的回调签名从 `Func<Dictionary<string,object>, IActionResult>` 改为 `Func<Dictionary<string,object>, ApiReply>`。
- [ ] MVC 中 `Json` / `ClientIP` / `TraceId` 等是 `public`，端点中是 `protected`；外部调用请改为返回响应，或在端点内使用。
- [ ] `OnActionExecuting` / `OnActionExecuted` 中的自定义逻辑移到端点方法内或重写 `ApplyContextHeaders()`；`RequestSecurity` / `ErrorMsg` 需显式判断。
- [ ] AOT 载荷用字典或登记过的 DTO，继续禁用匿名类型。
- [ ] 文件/流式响应用原生 `Results.File` 或自定义 `RequestDelegate`，不要走 `ApiEndpoint.Handler<T>`；无法转换为 `ApiReply` 的 `IActionResult` 会抛 `NotSupportedException`，不再静默丢弃。

```csharp
// Controllers/OrderController.cs
using Microsoft.AspNetCore.Mvc;
using Wlniao;
using Wlniao.Mvc;

public class OrderController : XCoreController
{
    private readonly IOrderService _svc;
    public OrderController(IOrderService svc) => _svc = svc;

    [Route("order/detail")]
    public IActionResult Detail()
    {
        var id = GetRequestNoSecurity("id");          // 见 §4「GetRequest 的安全标记」再决定用哪个
        if (string.IsNullOrEmpty(id)) return ErrorMsg("缺少参数 id");
        OpenUseTime();                                // 响应头输出 X-UseTime
        return Json(_svc.Get(id));                    // 走 XCore.JsonSerializerOptions
    }
}
```

```csharp
// Services/OrderService.cs
using Wlniao;
using Wlniao.Caching;

[BusinessService(LifeTime = ServiceLifetime.Scoped)]
public class OrderService : IOrderService
{
    public string Get(string id) => Cache.Get("order:" + id);
}
```

> AOT 项目：`Json(object)` 是运行时类型序列化，建议改为 `JsonStr(Json.Serialize(dto, MyCtx.Default.Dto))`，
> 或直接 `return Content(Json.Serialize(dto, ...), "application/json")`。

## 3. 三个必须先知道的约定

**① 监听与 TLS 由 `UseWlniao` 决定**
端口取 `WLN_LISTEN_PORT`（默认 5000）；`xcore/server.crt` + `xcore/server.key`（可用 `WLN_TLS_CRT` / `WLN_TLS_KEY` 改路径）同时存在时自动加开 TLS 端口
`WLN_TLS_PORT`（默认同 HTTP 端口，不同则双端口并存，协议 Http1/2/3）。**不要自己再调 `UseKestrel` / `UseHttps`**，否则会与框架监听冲突。

**② 失败信息不一定返回 JSON，且两个入口的判据不同**

| 入口 | 返回 JSON 的条件 | 否则 |
|---|---|---|
| `ErrorMsg(...)`、`OnActionExecuted` 的安全拦截 | 请求 URL 带 `do` 查询参数（`OnActionExecuting` 里取 `Request.Query["do"]`） | HTML 错误页 |
| `app.UseErrorHandling(...)` | 请求方法为 `POST` **或** 带 `do` 参数 | HTML 错误页 |

即 **POST 但不带 `do=` 时，`ErrorMsg` 返回的依然是 HTML**。前端 AJAX 的失败分支请带 `do=1`，或用 `XApiController.OutMessage`。

两处的 JSON 形状也不一样：`ErrorMsg` 是 `{ success:false, message }`（无 `data`），
安全拦截是 `{ success:false, message, data:"" }`。

**③ `XApiController` 的 `token` 必须在构造函数里赋值**
未赋值时 `Check` 直接失败返回（`data="200"`，message="通讯密钥未配置"）。
校验内容：`sign == SM3(timestamp + data + token)`（常量时间比较），且要求 `|now - timestamp| <= 3600`（双向时间窗，同时拒绝过期与超前时间戳）；
同一 `sign` 在时间窗内只允许出现一次（进程内重放拦截，错误码 `208`）。
响应报文携带 `sign = SM3(data + token)`，客户端 `XApi`/`TokenApi` 会强制校验（失败码 `108`）。
客户端时钟超前超过 1 小时同样会收到 `203`，上线前需保证调用方已对时。

客户端调用 `Wlniao.XServer.TokenApi.Request<T>`（XCenter 包）自 10.0.8 起需传预序列化请求体与源生成元数据：

```csharp
var json = Json.Serialize(request, MyJsonContext.Default.RequestDto);
var rlt = TokenApi.Request<ResultDto>("node", url, token, json, MyJsonContext.Default.ResultDto);
```

旧签名 `Request<T>(..., object data, string traceid = "")` 已移除；不要用匿名类型拼请求体，AOT 下会输出 `{}`。用法与 `XApi.Request<T>` 一致。

### `XApiController` 报文形状（成功与失败不同，客户端要分开解析）

```csharp
IActionResult? Check(Func<Dictionary<string, object>, IActionResult> func)
// 入参：timestamp(Unix 秒) + data(SM4EncryptECBToHex 的 JSON) + sign(SM3(timestamp+data+token))
```

**失败**：走 `XApiSupport.Check` 手拼字典（`ToResultDictionary`），不是序列化 `ApiResult<object>`；`message`/`code`/`traceid`/`sign`/`data` 为 null 时统一输出空字符串 `""`，`success`/`tips` 仍是布尔值。`node`/`debuger`/`ExtendData` 不进报文。
失败码不统一，前两个塞在 `data`、其余塞在 `code`：

| 场景 | 字段 | 值 |
|---|---|---|
| 未配置 token | `data` | `"200"` |
| 缺 data / sign / timestamp | `data` | `"202"` |
| 时间戳超出双向窗口（过期或超前） | `code` | `"203"` |
| 签名错误 | `code` | `"205"` |
| 请求重放（同 sign 窗口内重复） | `code` | `"208"` |
| 响应签名验证失败（客户端侧） | `code` | `"108"` |
| 解密失败 | `code` | `"206"` |
| 其它异常 | `code` | `"401"` |

> `code="207"`（反序列化失败）在当前实现中不可达：入参字典在解密前已初始化为空，
> 反序列化异常被内层 `catch` 吞掉后以空字典进入业务函数——客户端不会收到 207，业务端需自行校验必要参数存在。

**成功**：`OutSuccess(...)` / `OutMessage(...)` / `OutDefault()` 走的是**手拼字典**，不是 `ApiResult`：

```csharp
new Dictionary<string, object>
{
    ["node"] = result.node,          // 这里 node 会输出（与失败报文不同）
    ["code"] = result.code,          // 成功固定 "0"
    ["tips"] = result.tips,
    ["data"] = Encryptor.SM4EncryptECBToHex(txt, token),   // ⚠️ data 是 SM4 密文
    ["success"] = result.success,
    ["message"] = ...,               // 空则按 success 取 "success" / "unkown error"
    ["debuger"] = result.debuger     // 仅非空时才加
}
```

> ⚠️ 三条容易写错的地方：
> 1. **成功的 `data` 是密文**；失败报文中 `200`/`202` 的 `data` 是明文状态码（`code` 留空），`203+` 状态在 `code`、`data` 留空——**code/data 不得同时非空**（客户端报 `106`）。业务 `Fail` 若带 data 则与成功一样走加密。客户端必须按 `success` 分流；
> 2. 成功时 `code="0"`（字符串零），不是 `"200"`；
> 3. `OutSuccess` 序列化 `data` 按运行时类型解析：反射禁用的 AOT 下未登记类型抛 `NotSupportedException`（建议改传具名 DTO 或登记源生成上下文）。

## 4. API 手册

### 宿主启动 UseWlniao

```csharp
IWebHostBuilder UseWlniao(this IWebHostBuilder builder, Action<KestrelServerOptions>? options = null)
// 内部自动完成：
// 1) 日志过滤为 Error 及以上（隐藏框架噪音）
// 2) UseContentRoot(Directory.GetCurrentDirectory())
// 3) Kestrel 监听 XCore.ListenPort；证书存在时追加 TLS 监听（Http1AndHttp2AndHttp3）
// 4) 输出监听终结点日志（WebService.ListenLogs）
// 传统写法等价：Host.CreateDefaultBuilder(args).ConfigureWebHostDefaults(w => w.UseWlniao())
```

### Wlniao.WebService 宿主状态

```csharp
int  TlsPort                                  // TLS 端口（WLN_TLS_PORT，默认同 ListenPort）
void ListenLogs()                             // 输出监听终结点（UseWlniao 内已调用）
void ServiceStop(string node,
                 string code = "302",
                 string message = "服务器正在维护中 Server maintenance.")
// 以维护模式启动占位服务：所有请求返回固定 JSON，用于带病重启/灰度切换
```

### 服务注册 AddBusiness

```csharp
void AddBusiness(this IServiceCollection service, string? assemblyFile = null)
// 扫描程序集（默认取 AppDomain 已加载的全部程序集；可传 dll 文件名或完整路径）
// 中标注 [BusinessService] 的类，按「类实现的每个接口 → 实现类」逐一注册
// ⚠️ 只按接口注册：没实现任何接口的类不会被注册（也不会报错），务必让业务类实现接口
void AddEngineBusiness(this IServiceCollection service)   // IContext → Context
```

> ⚠️ `AddBusiness` 不是 AOT/裁剪安全的（源码标 `RequiresUnreferencedCode` / `RequiresDynamicCode`）。
> `PublishAot` / 单文件发布会收到 IL2026/IL3050 警告且类型可能被裁掉，改用显式 `AddScoped<IOrderService, OrderService>()`。

```csharp
ServiceLifetime LifeTime   // Transient（默认）/ Scoped / Singleton
new BusinessServiceAttribute(ServiceLifetime serviceLifetime = ServiceLifetime.Transient)
// 用法：[BusinessService(LifeTime = ServiceLifetime.Singleton)]
```

### Wlniao.Mvc.XCoreController 控制器基类

```csharp
// —— 请求参数（均为 protected）——
string GetRequest(string key, string defaultValue = "")          // GET/FORM；检测非法字符并标记，但原样返回
string GetRequestSecurity(string key, string defaultValue = "")  // GET/FORM；返回过滤后的值，同样会标记
string GetRequestNoSecurity(string key, string defaultValue = "")// 原样返回，不做任何标记
string GetRequestDecode(string key, string defaultValue = "")    // 与 GetRequest 同源
int    GetRequestInt(string key)
string PostRequest(string key, string defaultValue = "")         // 表单 / JSON 体 / Query 合并
Task<string> PostRequestAsync(string key, string defaultValue = "")
int    PostRequestInt(string key)
string HeaderRequest(string key, string defaultValue = "")       // 请求头，不区分大小写
string GetPostString()                                           // POST 原始报文
string GetCookies(string key)                                    // Cookie，不区分大小写

// —— 响应输出 ——
void OpenUseTime()                       // 启用耗时统计 → 响应头 X-UseTime
void DebugMessage(string message)        // → 响应头 X-Debug
ActionResult Json(object data)           // 走 XCore.JsonSerializerOptions，中文不转义（反射序列化）
ActionResult Json(object? data, Encoding encoding)
ActionResult JsonStr(string jsonStr)     // 直接输出 JSON 字符串（AOT 友好）
ActionResult JsonStr(string jsonStr, Encoding encoding)
ActionResult ErrorMsg(string? message = null)   // 带 do= 返回 JSON，否则 HTML 错误页
ActionResult RedirectWait(string url, int seconds)   // 带倒计时跳转页

// —— 可覆盖的错误页模板 ——
protected string errorTitle / errorIcon / errorHtml
protected bool   RequestSecurity   // 默认 true；检测到非法字符会置 false，并用拦截文案替换响应
protected string method / errorMsg

// —— 请求信息 ——
string ClientIP      // 与限流共用解析器；未配置 TrustedProxies 时采信 XFF 第一个有效 IP（历史兼容），见限流专项文档 §2
bool   IsHttps       // 兼容 x-forwarded-proto / x-client-scheme / referer
string UrlHost       // 优先 WLN_HOST 配置，带协议头
string UrlDomain
string UrlReferer
string UserAgent
string GetPlatform   // wxwork / weixin / alipay / dingtalk / wlniao / wlnapp / other
string TraceId       // 优先取请求头 X-TraceId（兼容 wln-trace-id），无则生成，并从响应头 X-TraceId 回传
```

> ⚠️ **`GetRequest` 是"检测并拦截"，不是"过滤后返回"**：内部会把含 `; | / ( ) [ ] { } % * ! ' . < > "`
> 的参数值判定为不安全，置 `RequestSecurity = false`，然后**原样返回该值**。
> `OnActionExecuted` 发现 `RequestSecurity == false` 时读取配置 `NoSecurityMessage`：
> 未配置或配置为空时使用默认文案 `请求参数包含非法字符`，并把**整个响应**替换成这条文案
> （带 `do=` 是 JSON，否则 HTML），请求等于直接失败。
> 需要过滤后的值时用 `GetRequestSecurity`（仍会触发拦截标记）；需要原样值且不想拦截时用 `GetRequestNoSecurity`。
> **注意点号也在名单里**——邮箱、IP、小数、带 `.html` 的路径都会命中。

### Wlniao.Mvc.XApiController 加密通讯控制器（继承 XCoreController）

```csharp
protected string token = null;                       // 构造时赋值 SM4 通讯密钥（16 字符），一般取自 Config
protected ApiResult<object> result = new() { node = XCore.WebNode, message = "" };
```

`Check(...)` 与报文形状见 §3；`ApiResult<T>` 的字段说明见 `Wlniao.XCore.md` §5。

```csharp
IActionResult OutSuccess(object obj) / OutSuccess(object obj, bool tips) / OutSuccess(string str)
IActionResult OutMessage(string message, string code = null)
IActionResult OutDefault() / OutDefault(bool tips)   // 按 result 当前状态输出
```

```csharp
// 典型用法
public class ApiController : XApiController
{
    private readonly IOrderService _svc;
    public ApiController(IOrderService svc)
    {
        _svc = svc;
        token = Config.GetConfigs("ApiToken");   // 16 字符 SM4 密钥
    }

    [Route("api/order/query")]
    public IActionResult Query() => Check(p =>
    {
        var id = p.TryGetValue("id", out var v) ? v?.ToString() : null;
        return OutSuccess(_svc.Get(id));
    });
}
```

### Wlniao.Engine.EngineController 引擎控制器（构造注入 IContext）

```csharp
protected const bool MustAuthentication = true;
public EngineController(IContext ctx)

protected Task<IActionResult> Invoke(Func<IContext, Task<IActionResult>> func, bool mustAuthentication = false)
protected Task<IActionResult> Invoke(Func<IContext, Task<object>> func, bool mustAuthentication = false)
// 自动链路：InitAsync(解析请求) → AuthAsync(身份认证) → mustAuthentication 校验 Session → func
// 两个重载的差异：Task<object> 重载的返回值经 OutputSerialize（有 SKey 时 SM4 加密）；
//                 Task<IActionResult> 重载直接返回业务构造的 IActionResult，不经 OutputSerialize
// 两个重载都会 catch 全部异常并返回 ErrorResult(400) —— 即 HTTP 200 + {"code":400}，不是 500
// 认证失败：返回 401 JSON，或执行 AuthFailedCallback
```

### Wlniao.Engine.IContext 请求上下文

```csharp
// —— 属性 ——
string Body                                   // POST 原始内容
Dictionary<string, string> Query              // GET/FORM 参数
Dictionary<string, string> HeaderInput        // 请求头
Dictionary<string, string> HeaderOutput       // 输出头（自动写入响应）
object Output                                 // 输出对象（OutputSerialize 时使用）
bool   Continue                               // 是否继续执行预定义流程
bool   IsHttps
string Host / ClientIp / Authorization
string ConsumerId / ConsumerSecretKey / ConsumerPublicKey / ConsumerPrivateKey   // 多租户密钥
EngineSession Session                         // 当前会话

// —— 方法 ——
Task InitAsync(HttpRequest httpRequest)
Task AuthAsync()
T InputDeserialize<T>(JsonTypeInfo<T> typeInfo) where T : new()   // ⚠️ 需元数据（AOT 安全）
Dictionary<string, object> InputDeserialize()                     // Query + Body 合并为字典
IActionResult OutputSerialize<T>(T output)                        // 有 SKey 时自动 SM4 加密，text/plain

// —— 使用方注入的回调 ——
Func<HttpRequest, Task<ConsumerInfo>> LoadConsumerInfo          // 加载租户信息
Func<HttpRequest, Task<EngineSession>> IdentityAuthentication   // 登录认证
Func<HttpRequest, Task<string>> SafetyCertification             // 请求加解密密钥（缺省用 sm2token 头 SM2 解密）
Func<IActionResult>? AuthFailedCallback                         // 自定义认证失败响应
Func<string, IActionResult>? OutputSerializeCallback            // 自定义输出序列化
```

### Wlniao.Engine.EngineSession 统一会话

```csharp
bool IsValid / NotValid          // UserId 非空且未过期 / 反之
long ExpireTime                  // Unix 秒
string UserId / Name / Account / DepartmentIds
Dictionary<string, string> ExtData

string Encode(string consumerSecretKey, string currentConsumerId = null,
              int expireSeconds = 7200, bool base64 = false)     // 会话 → 令牌（密钥为空抛 MessageException("Authorization error", 0)）
void   Decode(string authorization, string consumerSecretKey,
              string currentConsumerId = null)                    // 令牌 → 会话（密钥为空或失败均抛 Wlniao.Runtime.MessageException("Authorization error", 0)）
```

> `EngineSession` / `ConsumerInfo` 未登记到 `Wlniao.JsonContext`，整体序列化需自建 `[JsonSerializable]` 上下文；
> 内部 `ExtData` 用的是 `JsonContext.Instance.DictionaryStringString`（清单见 `Wlniao.XCore.md` §3）。

### Wlniao.Engine.ConsumerInfo 多租户信息

```csharp
string Id / SecretKey / PublicKey / PrivateKey / Domain
```

### Wlniao.Engine.EngineException 内部异常（带状态码）

```csharp
int StatusCode { get; }
new EngineException(string message, int statusCode)
new EngineException(string message, Exception innerException)
```

`IContext.InitAsync` 用它透传状态码（804：加载租户失败；805：安全认证失败）。
`IContext.AuthAsync` 静默捕获 `Wlniao.Runtime.MessageException`（含 `EngineSession.Decode` 的认证失败）；
其它异常会落入通用 `catch` 并写 Debug 日志。`EngineSession.Decode` 在租户密钥为空时也直接抛该异常。
`MessageException` 与 `EngineException` 无继承关系，`catch` 不能互相替代。

### Wlniao.Middleware.UseErrorHandling 异常兜底

```csharp
IApplicationBuilder UseErrorHandling(this IApplicationBuilder app, Action<ErrorHandlingOptions> configureOptions)
// ErrorHandlingOptions.StatusCode = 502（默认）
// POST 或带 do= 的请求返回 JSON，其余返回 HTML 错误页
// ⚠️ X-Wlniao-Debug 异常响应头仅在开发测试态（XCore.IsDevTest）写入，生产环境不输出
```

### Wlniao.Middleware.UseRateLimit 限流

已拆到 **`Wlniao.AspNetCore.RateLimit.md`**：选项、白/黑名单、可信代理、动态封禁与解封时间、响应后检查器、Redis 分布式存储、配置项与自检全部在那里。主手册只保留一行：

```csharp
app.UseRateLimit(o => o.MaxRequests = 600);   // 超限 429，黑名单/动态封禁 428；详见限流专项文档
```

### 其它

```csharp
Task<HttpResponseMessage> DevProxy.Http(HttpRequest request, string target)   // 开发期 HTTP/WebSocket 反向代理
class Mvc.Routing.ContainsKeyConstraint(params string[] keys)                // 路由约束：路由值须为指定键之一
class Mvc.Routing.LocalhostConstraint                                        // ⚠️ 名不副实：无本机判断，实际是路由值为 "swagger" 时拒绝
interface Engine.IRuntime { bool InitStart(); }                              // 启动初始化钩子
```

## 5. 反例 → 正例

| ❌ 常见写法 | ✅ 正确写法 | 后果 |
|---|---|---|
| `builder.WebHost.UseKestrel(o => o.ListenAnyIP(8080))` | `builder.WebHost.UseWlniao()` + `WLN_LISTEN_PORT` | 与框架监听/TLS 双端口逻辑冲突 |
| `builder.WebHost.UseHttps("a.pfx", "pwd")` | 放 `xcore/server.crt` + `server.key` | 绕过 `WLN_TLS_PORT`、Http3 协商 |
| 手写 `services.AddScoped<IOrderService, OrderService>()` | 类上标 `[BusinessService]` + `AddBusiness()` | 漏注册、生命周期不一致 |
| 业务类标了 `[BusinessService]` 但没实现接口 | 实现接口（如 `IOrderService`） | **静默不注册**，运行期拿不到服务 |
| `Request.Query["id"]` | `GetRequest("id")` | 绕过过滤/编码处理，GET+POST 不统一 |
| `return Content(json, "application/json")` | `return JsonStr(Json.Serialize(dto, ctx))` | 中文转义/null 处理不一致，AOT 下反射路径失效 |
| `throw new Exception("...")` 交给框架 | `return ErrorMsg("...")` / `OutMessage(...)` | 前端拿到 HTML 或 502 |
| 每个 Action 里 try/catch | `app.UseErrorHandling(...)` 一次兜底 | 重复代码、漏捕获 |
| `XApiController` 不赋 `token` | 构造函数里 `token = Config.GetConfigs("ApiToken")` | `Check` 直接失败返回，业务函数不会执行 |
| 认为 POST 就一定拿到 JSON | 失败请求带 `do=1`，或用 `OutMessage` | `ErrorMsg` 只看 `do`，POST 也返 HTML |
| 客户端统一按 `code` 判断加密接口结果 | 先看 `success`：成功 `code="0"` 且 `data` 为密文 | 成功/失败报文形状不同 |
| `ctx.InputDeserialize<T>()` | `ctx.InputDeserialize(MyCtx.Default.T)` | 编译失败（无该重载） |
| 反射式读取 `IContext.Output` | `OutputSerializeCallback` 统一接管 | AOT 下失效 |
| 登录态塞进 `HttpContext.Items` | `EngineSession.Encode/Decode` | 无法跨节点/跨进程 |
| AOT 项目里用 `AddBusiness` + `Json(obj)` | 显式注册 + `JsonStr(Json.Serialize(dto, ctx))` | IL2026/IL3050 警告，运行期丢数据 |

## 6. 配置项速查（本包新增）

| 键 | 默认 | 说明 |
|---|---|---|
| `WLN_TLS_PORT` | 同 `WLN_LISTEN_PORT` | TLS 监听端口 |
| `WLN_TLS_CRT` | `xcore/server.crt` | 服务端证书路径 |
| `WLN_TLS_KEY` | `xcore/server.key` | 服务端私钥路径 |
| `NoSecurityMessage` | `请求参数包含非法字符` | 参数被判定不安全时的拦截文案；未配置或为空也使用默认文案并阻断响应（见 §4 `GetRequest` 说明） |

> 限流配置（`WLN_RATE_*`）见 `Wlniao.AspNetCore.RateLimit.md` §6；
> 其余配置（端口、时区、缓存、日志、TLS 放行开关 `WLN_ACCEPT_ANY_CERT`）见 `Wlniao.XCore.md` §7。

## 7. 提交前自检

- [ ] `Program.cs` 里是否只有 `UseWlniao`，没有额外的 `UseKestrel` / `UseHttps`？
- [ ] 新业务类是否标了 `[BusinessService]` 并实现了接口？
- [ ] 新 Action 是否继承框架控制器基类，参数是否走 `GetRequest`/`PostRequest` 系列？
- [ ] 失败路径是否用 `ErrorMsg` / `OutMessage` 返回，而不是抛异常？
- [ ] AJAX 失败分支是否带了 `do=1`（否则拿到 HTML）？
- [ ] 限流/封禁相关检查（白名单、可信代理、检查器、Redis 存储）见 `Wlniao.AspNetCore.RateLimit.md` §7？
- [ ] 加密通讯接口是否属于 `XApiController` 且 `token` 已赋值？
- [ ] 对外 HTTP 调用是否确认过 `XCore.AcceptAnyServerCertificate` 仍为默认的 `false`？
- [ ] 若启用 `PublishAot`：是否已把 `AddBusiness` 换成显式注册、`Json(obj)` 换成源生成序列化？
