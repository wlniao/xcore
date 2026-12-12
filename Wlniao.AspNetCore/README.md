# xcore
Wlniao.AspNetCore for .NET CORE

## License
![GitHub License](https://img.shields.io/github/license/wlniao/xcore)  
![Package Version](https://img.shields.io/nuget/v/Wlniao.AspNetCore) 
![Pull Count](https://img.shields.io/nuget/dt/Wlniao.AspNetCore) 

## Add Package
```
dotnet add package Wlniao.AspNetCore
```

## 两种服务方案

框架同时支持 MVC 控制器与 Minimal API，既有 `EngineController` / `XCoreController` / `XApiController` 公开 API 不变：

- MVC：`builder.Services.AddControllers()` + `app.MapControllers()`，业务类继承 `Wlniao.Mvc.XCoreController` / `Wlniao.Mvc.XApiController` / `Wlniao.Engine.EngineController`。
- Minimal API：业务类继承 `Wlniao.Endpoints.XCoreEndpointBase` / `XApiEndpointBase` / `EngineEndpointBase`，注册到 DI 后用 `app.MapPost("/path", ApiEndpoint.Handler<T>(e => e.Method()))` 映射。

两套方案共用 `Wlniao.AspNetCore.Shared` 中的请求/响应与协议实现，响应头、错误码、SM3 签名与 SM4 报文约定一致。

已有 MVC 项目可渐进迁移：保留 `AddControllers()` / `MapControllers()`，新增 `builder.Services.AddScoped<XxxEndpoint>()`，用 `app.MapPost("/原路径", ApiEndpoint.Handler<XxxEndpoint>(e => e.Method()))` 逐条映射；返回类型由 `IActionResult` 改为 `ApiReply`，`XApiEndpointBase` 派生类在构造函数设置 `token`，`EngineEndpointBase` 派生类把 `IContext` 传给 `base(ctx)`。完整范式、代码示例与检查清单见 `Reference/Wlniao/Wlniao.AspNetCore.md` 的「从 MVC 迁移到 Minimal API」。

## AI 技能

本包自 10.0.11 起附带自包含的 `skills/wlniao-aspnetcore/SKILL.md`，宿主、控制器、Minimal API 与限流封禁约定都在技能正文里，包内不再夹带 `reference/` 手册。`dotnet restore` 后可用 `dotnet-inspect` 发现、`dotnet-package-skills install` 入仓到 `.agents/skills/`；未引用本包的项目不要装入该技能。约定详见 `Reference/Wlniao/Wlniao.AspNetCore.md`。

## ENV 配置选项
- `WLN_TLS_CRT` TLS服务证书（默认为程序根目录：server.crt）
- `WLN_TLS_KEY` TLS服务私钥（默认为程序根目录：server.key）
- `WLN_TLS_PORT` 服务监听端口（默认：5000），当`WLN_TLS_CRT`与`WLN_TLS_KEY`均存在时，将在本端口开启TLS监听，与`WLN_LISTEN_PORT`不同时将同时开启普通监听及TLS服务

