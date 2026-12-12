# xcore
Wlniao.XCenter for .NET CORE

## License
![GitHub License](https://img.shields.io/github/license/wlniao/xcore)  
![Package Version](https://img.shields.io/nuget/v/Wlniao.XCenter) 
![Pull Count](https://img.shields.io/nuget/dt/Wlniao.XCenter) 

## Add Package
```
dotnet add package Wlniao.XCenter
```

## API 变动（10.0.8）

`Wlniao.XServer.TokenApi.Request<T>` 签名已收紧，以适配 NativeAOT / 裁剪发布：

```csharp
// 10.0.8 起
static ApiResult<T> Request<T>(string apinode, string url, string token,
    string dataJson, JsonTypeInfo<T> dataInfo, string traceid = "")
```

- `data` 不再接受匿名类型或任意 `object`，调用方需先用 `Json.Serialize(data, jsonTypeInfo)` 生成请求体；
- `dataInfo` 传响应载荷 `T` 的源生成元数据，与 `Wlniao.XServer.XApi.Request` 用法一致；
- 未登记类型在 AOT 下会抛 `NotSupportedException`，不再静默返回空数据。

迁移示例：

```csharp
var requestJson = Json.Serialize(request, MyJsonContext.Default.RequestDto);
var result = TokenApi.Request<ResultDto>("node", url, token, requestJson, MyJsonContext.Default.ResultDto);
```

另外，引用 `Wlniao.XCenter.Context` 会启用 `Json.StrictTrimDiagnostics = true`：AOT / 裁剪下未登记类型快速失败，CoreCLR 下行为不变。详见根目录 `CHANGELOG.md` 10.0.8。

## AI 技能

本包自 10.0.11 起附带 `skills/wlniao-xcenter/SKILL.md`，覆盖 `TokenApi.Request<T>` 的 `dataJson` + `JsonTypeInfo<T>` 签名、引用 `Context` 后的 AOT 严格诊断与输出序列化约定。随包版本分发，可用 `dotnet-inspect` 发现、`dotnet-package-skills install` 入仓到 `.agents/skills/`。完整签名、配置与反例已内嵌到技能正文；仓库里的 `Reference/Wlniao/Wlniao.XCenter.md` 仅给老工具兜底，不再随包分发。