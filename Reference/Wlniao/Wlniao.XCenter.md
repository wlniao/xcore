# Wlniao.XCenter · API 参考手册

> 参考手册，不是 `AGENTS.md`。执行约定见项目根 `AGENTS.md`；通用工具见 `Wlniao.XCore.md`；Web 宿主/控制器见 `Wlniao.AspNetCore.md`。
> 新项目优先用 `dotnet-inspect` 发现 NuGet 包内的 `wlniao-xcenter` 技能（名称/版本/简介/路径），再用 `dotnet-package-skills install` 入仓；本文仅给无法使用包内技能的老工具兜底。
> 依据源码版本 **10.0.11**（`dotnet list package --include-transitive` 可核对实际引用版本）。
> 签名以源码与包内 XML 注释为准；本文省略部分重载，标注「另有重载」处请自行确认。

## 0. 包与兼容边界

- 依赖 `Wlniao.XCore` 与 `Wlniao.AspNetCore`；目标 `net8.0` / `net10.0`。
- 包开启 `EnableTrimAnalyzer` / `EnableAotAnalyzer`，未声明 `IsAotCompatible`；AOT 风险靠源生成元数据规避。

## 1. 出站请求：`TokenApi` / `XApi`

自 10.0.8 起两者签名对齐：

```csharp
static ApiResult<T> Request<T>(string apinode, string url, string token,
    string dataJson, JsonTypeInfo<T> dataInfo, string traceid = "")
```

- `data` 不再接受匿名类型或任意 `object`：先用 `Json.Serialize(data, jsonTypeInfo)` 生成请求体，`dataInfo` 传响应载荷 `T` 的源生成元数据。
- 未登记类型在 AOT 下抛 `NotSupportedException`，不再静默返回空数据。
- `token` 在构造函数赋值；签名 `SM3(timestamp + data + token)`、响应签名 `SM3(data + token)`，双向时间窗 `|now - ts| <= 3600`，同 sign 窗口内拒绝重放。
- 日志不要落盘 `sign`、令牌明文或私钥。

## 2. 上下文与输出序列化

- `Wlniao.XCenter.Context` 提供 SaaS / 认证上下文；引用它即启用 `Json.StrictTrimDiagnostics = true`：CoreCLR 行为不变，AOT / 裁剪下未覆盖类型直接抛异常。这是有意的 fail-fast，不要关掉。
- `Context.AppData<T>` / `ApiData<T>` 的请求参数用字典；响应优先用源生成元数据反序列化。
- `XAppController.OutputSerialize<T>` / `OutputMessage<T>` 经 `SerializeOutput` 先查 `Wlniao.XCenter.JsonContext` 再回退 `Wlniao.XCore.JsonContext`；未登记类型快速失败。
- 新增载荷类型时两个 `JsonContext` 都要检查，尤其 `ApiResult<T>` 的载荷类型。

## 3. 反例 → 正例

| 常见写法 | 正确写法 | 后果 |
|---|---|---|
| `TokenApi.Request<T>(..., new { ... }, ...)` | 先 `Json.Serialize(request, MyJsonContext.Default.RequestDto)`，再传 `dataJson` + `JsonTypeInfo<T>` | 10.0.8 起签名已移除，匿名类型 AOT 下输出 `{}` |
| 匿名类型 DTO 参与响应 | 具名 DTO + `[JsonSerializable]` 登记 | 严格诊断下 `NotSupportedException` |
| 为绕开 AOT 异常关掉 `Json.StrictTrimDiagnostics` | 登记类型或改字典参数 | 静默丢数据风险被重新引入 |
| 把 `sign` 写进请求日志 | 用 `Loger.Topic("模块名", ...)` 写必要上下文 | 令牌/签名泄露 |

## 4. 配置项速查（本包新增）

本包使用以下配置键；通用配置见 `Wlniao.XCore.md` §7。会话密钥用 `XCore.SessionSafeKey`，旧键 `SessionEncryptKey` 已失效。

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

## 5. 提交前自检

- [ ] `TokenApi.Request<T>` 传的是 `dataJson` + `JsonTypeInfo<T>`？
- [ ] 出站与响应 DTO 已登记到源生成上下文？
- [ ] 引用 `Context` 后没有关闭 `Json.StrictTrimDiagnostics`？
- [ ] `XAppController` 输出载荷在 XCenter / XCore 两处 `JsonContext` 之一已登记？
- [ ] `token` 在构造函数赋值，日志没有 `sign` / 令牌明文 / 私钥？
