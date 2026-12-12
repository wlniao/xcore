---
name: wlniao-xcenter
description: 使用 Wlniao.XCenter 的 SaaS 上下文、源生成序列化、XAppController 输出与 TokenApi/XApi 跨服务请求时必须遵守的 AOT 安全写法。
metadata:
  version: 10.0.11
---

# Wlniao.XCenter

依赖 `Wlniao.XCore` 与 `Wlniao.AspNetCore`，目标 `net8.0` / `net10.0`。开启 Trim/AOT 分析器但未声明 `IsAotCompatible`。版本不符先确认差异；省略重载与未列签名以源码或包内 XML 注释为准。

## MUST

1. `TokenApi.Request<T>` / `XApi.Request<T>` 只接受预序列化请求体 `dataJson` + 响应载荷 `T` 的 `JsonTypeInfo<T>`；旧 `object data` 签名已移除，禁匿名类型。
2. `token` 在构造函数赋值。协议固定：请求 `SM3(timestamp + data + token)`、响应 `SM3(data + token)`；双向时间窗 `|now - ts| <= 3600`，同 sign 窗口内拒绝重放。不要自行改写协议。
3. 日志不要落盘 `sign`、令牌明文或私钥；只写必要上下文。
4. 首次访问 `Wlniao.XCenter.Context` 会启用 `Json.StrictTrimDiagnostics=true`。CoreCLR 行为不变；AOT/裁剪下未登记类型直接抛异常。这是有意 fail-fast，不要为了绕开异常关掉。
5. `Context.AppData<T>` / `ApiData<T>` 的请求参数用字典；响应用源生成元数据反序列化。
6. `XAppController.OutputSerialize<T>` / `OutputMessage<T>` 经 `SerializeOutput` 先查 `Wlniao.XCenter.JsonContext`，再回退 `Wlniao.XCore.JsonContext`；未登记类型快速失败。新增载荷类型要检查两个上下文，尤其 `ApiResult<T>` 的载荷类型。
7. 本包使用多枚 `XCenter*` 配置键及 `AllowPermission`、`AuthifyHost`（详见「配置键」段）；会话密钥用 `XCore.SessionSafeKey`，旧键 `SessionEncryptKey` 已失效。

## 配置键

| 键 | 读取方式 |
|---|---|
| `XCenterApp` | `Config.GetSetting` |
| `XCenterToken` | `Config.GetSetting` |
| `XCenterAppToken` | `Config.GetSetting` |
| `XCenterOwner` | 无 Token 时 `Config.GetConfigs`，否则 `Config.GetSetting` |
| `XCenterName` / `XCenterBrand` / `XCenterDomain` | `Config.GetSetting` |
| `XCenterSm4Key` / `XCenterCertSn` / `XCenterPrivkey` / `XCenterServerKey` | `Config.GetSetting` |
| `XCenterEmi` | `Config.GetConfigs` |
| `AllowPermission` | `Config.GetConfigs`（EMI 权限校验） |
| `AuthifyHost` | `Config.GetSetting`，默认 `https://authify.cn` |

## 关键签名

```csharp
static ApiResult<T> Request<T>(
    string apinode,
    string url,
    string token,
    string dataJson,
    JsonTypeInfo<T> dataInfo,
    string traceid = "");
```

`TokenApi` 与 `XApi` 的该签名自 10.0.8 起对齐；`dataInfo` 是响应载荷 `T` 的源生成元数据，不是请求体的元数据。

## 快速上手

```csharp
[JsonSerializable(typeof(QueryReq))]
[JsonSerializable(typeof(ResultDto))]
internal partial class MyJsonContext : JsonSerializerContext { }

var requestJson = Json.Serialize(request, MyJsonContext.Default.QueryReq);
var reply = TokenApi.Request<ResultDto>(
    node, url, token, requestJson, MyJsonContext.Default.ResultDto);
```

## 反例 → 正例

| 错误 | 正确 | 后果 |
|---|---|---|
| `TokenApi.Request<T>(..., new { ... }, ...)` | 先 `Json.Serialize(request, MyJsonContext.Default.RequestDto)`，再传 `dataJson` + `JsonTypeInfo<T>` | 旧签名已移除；匿名类型在 AOT 下输出 `{}` |
| 匿名类型参与响应 | 具名 DTO + `[JsonSerializable]` 登记 | 严格诊断下 `NotSupportedException` |
| 为绕开 AOT 异常关掉 `Json.StrictTrimDiagnostics` | 登记类型或改字典参数 | 重新引入静默丢数据风险 |
| 把 `sign` 写进请求日志 | `Loger.Topic("模块名", ...)` 写必要上下文 | 令牌/签名泄露 |
| `XAppController` 输出载荷只登记一处 JsonContext | 检查 XCenter 与 XCore 两处 | 未登记类型快速失败 |

## 自检

- [ ] `TokenApi.Request<T>` 是否传 `dataJson` + `JsonTypeInfo<T>`？
- [ ] 出站与响应 DTO 是否登记到源生成上下文？
- [ ] 引用 `Context` 后是否没有关闭 `Json.StrictTrimDiagnostics`？
- [ ] `XAppController` 输出载荷是否在 XCenter/XCore 至少一个 `JsonContext` 登记？
- [ ] `token` 是否在构造函数赋值，日志是否不含 `sign` / 令牌明文 / 私钥？
