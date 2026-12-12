---
name: wlniao-xcore
description: 使用 Wlniao.XCore 的配置、转换、时间、缓存、JSON/AOT、加密、HTTP、TLS 与统一返回时必须遵守的固定写法，避免静默丢数据和配置语义陷阱。
metadata:
  version: 10.0.11
---

# Wlniao.XCore

适用 `net8.0` / `net10.0`；无第三方依赖，SM2/SM3/SM4/RSA 均为纯托管实现。多数类型在 `Wlniao` 根命名空间；`Wlniao.XCore` 是类名不是命名空间。动手前用 `dotnet list package --include-transitive` 核对版本，冲突时以源码或包内 XML 注释为准。

## MUST

1. `Convert` 与 `System.Convert` 重名时显式写 `Wlniao.Convert`。转换失败返回默认值，不抛；`ToInt("12.5")` 截断为 `12`。
2. `Config.GetConfigs` 缺项返回 `""`，判空用 `string.IsNullOrEmpty`。读取顺序：环境变量（key 全大写）→ `xcore.config` → 默认值；环境变量会屏蔽同名配置项。
3. AOT/裁剪下 `Json.Serialize/Deserialize` 必须传 `JsonTypeInfo<T>`；禁匿名类型、禁反射式遍历赋值。自有 DTO 用 `[JsonSerializable]` 登记；内置上下文统一用 `JsonContext.Instance`，不要用生成的 `Default` 做输出序列化。`Json.StrictTrimDiagnostics=true` 时未覆盖类型抛 `NotSupportedException`（默认 `false`）。
4. `Cache.Set(key, value, 0)` 是立即过期，不是永久。`Cache.Set<T>` / `Cache.Get<T>` 没有免元数据泛型重载。
5. `DateTools.GetNow()` 返回 `Kind=Unspecified` 且已按 `WLN_TIMEZONE` 偏移的时间；不要与 `DateTime.Now` / `DateTime.UtcNow` 混算，也不要 `.ToUniversalTime()`。
6. `XCore.AcceptAnyServerCertificate` 默认 `false`；只有 `1/true/yes/on` 才放行。自签证书应装 CA 或定向放行，不要全局放行。
7. 日志用 `Loger.Topic("模块名", ...)`；HTTP 用 `ApiClient` / `HttpClientManager`，不要 `new HttpClient()`；证书策略已挂在框架 handler 上，不要再包 `SslStream`。
8. SM2 私钥求公钥用 `KeyTool.GetPublicKeyFromPrivateKey`，不要自拼字节或引 BouncyCastle。`Sha1/Sha256/Sha512` 按 ASCII 计算且没有字节重载，中文摘要用 `SM3Encrypt`。
9. `Result<T>` 用 `Code==200` 判成功；`ApiResult<T>` 用布尔 `success` + 字符串 `code`，两者不是一套东西。`ApiResult<T>.node/debuger/ExtendData` 标了 `[JsonIgnore]`，不进 JSON。

## 高频签名

```csharp
string Config.GetConfigs(string key, string defaultValue = null);
string Config.GetSetting(string key, string defaultValue = null); // 缺项回写默认值
int Wlniao.Convert.ToInt(object obj);
long DateTools.GetUnix(); DateTime DateTools.GetNow();
string Json.Serialize<T>(T obj, JsonTypeInfo<T> jsonTypeInfo);
T Json.Deserialize<T>(string json, JsonTypeInfo<T> jsonTypeInfo);
bool Cache.Set(string key, string value, int expireSeconds = 86400);
bool Cache.Set<T>(string key, T obj, JsonTypeInfo<T> typeInfo, int expireSeconds = 86400);
T Cache.Get<T>(string key, JsonTypeInfo<T> typeInfo);
string ApiClient.Get(string url, string webroxy = null);
Task<string> ApiClient.PostAsync(string url, string postData, string contentType = "application/json", string webroxy = null, CancellationToken cancellationToken = default);
HttpClient HttpClientManager.SharedInstance { get; }
void Loger.Topic(string topic, string message, LogLevel logLevel = LogLevel.Information, bool consoleLocal = true);
string Encryptor.SM4EncryptECBToHex(string plainText, string secretKey, bool isPadding = true);
string Encryptor.SM4DecryptECBFromHex(string encText, string secretKey, bool isPadding = true);
string Encryptor.SM3Encrypt(string str);
byte[] KeyTool.GetPublicKeyFromPrivateKey(byte[] privateKey);
string IO.PathTool.Map(params string[] relativePath);
static Result<T> Result<T>.OutSuccess(T data, int statusCode = 200);
static Result<T> Result<T>.OutMessage(string message, int statusCode, T data = default);
static Pager<T> Pager<T>.PutIn(List<T> source, int page = 1, int size = 10);
```

## 快速上手

```csharp
[JsonSerializable(typeof(OrderDto))]
internal partial class MyJsonContext : JsonSerializerContext { }

var node = Config.GetConfigs("WLN_NODE", "xcore");
Loger.Topic("order", $"create order node={node}");
Cache.Set("cfg:" + node, "1", 3600);
var now = DateTools.GetNow();
var json = Json.Serialize(dto, MyJsonContext.Default.OrderDto);
var html = PathTool.Map("logs", "app.log");
var ok = Result<object>.OutSuccess(new Dictionary<string, object> { ["id"] = 1 });
```

## 常用配置键

| 键 | 默认 |
|---|---|
| `WLN_LISTEN_PORT` | `5000` |
| `WLN_HOST` | `http://127.0.0.1:{端口}` |
| `WLN_NODE` | 进程名；`ProcessPath` 为 null 时 `xcore` |
| `WLN_TIMEZONE` | `8` |
| `WLN_CACHE` | `auto`；可选 `auto/redis/file/memory` |
| `WLN_REDIS_HOST` / `WLN_REDIS_PORT` / `WLN_REDIS_DB` / `WLN_REDIS` | 端口 `6379` |
| `WLN_REDIS_ERROR_LOG_INTERVAL` | `180` 秒；`<1`/非法回退 `180`，只限日志不影响重试 |
| `WLN_LOG_TYPE` / `WLN_LOG_LEVEL` / `WLN_LOG_PATH` | — |
| `WLN_DEVTEST` | `true` 为开发测试态 |
| `WLN_ACCEPT_ANY_CERT` | `false` |
| `SessionSafeKey` | 缺省由 WebNode + 进程路径 + DB/Redis 密码派生；旧键 `SessionEncryptKey` 已失效 |

## 反例 → 正例

| 错误 | 正确 |
|---|---|
| `Cache.Get<T>("k")` | 传 `JsonTypeInfo<T>`，否则编译失败 |
| AOT 中 `Json.Deserialize<Dto>(json)` | `Json.Deserialize(json, MyCtx.Default.Dto)` |
| `Json.Serialize(new { Id = 1 })` | 具名 DTO 或 `Dictionary<string, object>` |
| `DateTime.Now`、`int.Parse` | `DateTools.GetNow()`、`Wlniao.Convert.ToInt` |
| `new HttpClient()` | `ApiClient` 或 `HttpClientManager.SharedInstance` |
| `if (Config.GetConfigs("k") == null)` | `string.IsNullOrEmpty(...)` |
| `Convert.ToInt(x)` + `using System;` | `Wlniao.Convert.ToInt(x)` |
| 全局 `AcceptAnyServerCertificate=true` | 装自签 CA 或定向放行 |
| 自拼 SM2 公钥字节 | `KeyTool.GetPublicKeyFromPrivateKey` |
| `Cache.Set("k", v, 0)` 表示永久 | 传足够大的秒数，如 `365*86400` |
| `FileEx.Zip` | `System.IO.Compression.ZipFile` |
| `new Pager<T>().PutIn(...)` | 静态调用 `Pager<T>.PutIn(...)` |

## 自检

- [ ] 新 DTO 是否登记到 `JsonSerializerContext`？`Cache.Get<T>` 是否传了元数据？
- [ ] 是否误用 `DateTime.Now`、`new HttpClient()`、`int.Parse`、`Console.WriteLine`？
- [ ] AOT 发布下是否仍存在反射式序列化或匿名类型？
- [ ] `expireSeconds=0` 是否确认为“立即过期”语义？
- [ ] 对外 HTTPS 是否仍保持证书校验收紧？
