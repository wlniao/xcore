# Wlniao.XCore · API 参考手册

> 本文是**参考手册**，不是 `AGENTS.md`。执行约定（该做什么、不该做什么）见项目根 `AGENTS.md`。
> 新项目优先用 `dotnet-inspect` 发现 NuGet 包内的 `wlniao-xcore` 技能（名称/版本/简介/路径），再用 `dotnet-package-skills install` 入仓；本文仅给无法使用包内技能的老工具兜底。
> 依据源码版本 **10.0.12**（`dotnet list package --include-transitive` 可核对实际引用版本）。
> 签名以源码与包内 XML 注释为准；本文省略了部分重载，标注「另有重载」处请自行确认。

## 0. 包与兼容边界

```bash
dotnet add package Wlniao.XCore
```

| 项 | 值 |
|---|---|
| 目标框架 | `net8.0` / `net10.0` |
| AOT | `IsAotCompatible=true`、`IsTrimmable=true`（可按 NativeAOT 发布） |
| 第三方依赖 | 无。SM2/SM3/SM4/RSA 均为纯托管实现，不依赖 BouncyCastle |
| 命名空间 | 多数类型在 `Wlniao` 根命名空间，**不在** `Wlniao.XCore` |

> ⚠️ `Wlniao.XCore` 是**程序集名 = 类名**（`Wlniao.XCore` 类是运行环境入口），
> 业务代码里 `Wlniao.XCore.xxx` 解析到的是类而不是命名空间。引用运行环境用 `Wlniao.XCore.ListenPort` 这类写法。

## 1. 类型选择对照

| 场景 | 首选 | 避免 |
|---|---|---|
| IO / 路径 | `Wlniao.IO.PathTool`、`Wlniao.IO.FileEx` | `Directory.GetCurrentDirectory()` 自行拼路径 |
| 运行环境 | `Wlniao.XCore` | `Environment.GetEnvironmentVariable` 直读配置 |
| 配置读取 | `Wlniao.Config` | `ConfigurationManager` / 自读 json |
| 类型转换 | `Wlniao.Convert` | `int.Parse` 裸调（异常/区域差异） |
| 日志输出 | `Wlniao.Log.Loger` | `Console.WriteLine`（生产无落库、无分级） |
| 网络访问 | `Wlniao.Net.ApiClient`、`Wlniao.Net.HttpClientManager` | `new HttpClient()` |
| 时间处理 | `Wlniao.DateTools` | `DateTime.Now`（时区不受 `WLN_TIMEZONE` 控制） |
| 加密解密 | `Wlniao.Encryptor`、`Wlniao.Crypto` | 自拼密钥补位 / 引 BouncyCastle |
| 文字处理 | `Wlniao.Text.StringUtil`、`Wlniao.Text` 其它类 | 自写正则判手机号/邮箱 |
| 字典取值 / 合并 | `Wlniao.DictionaryExtend`、`Wlniao.StringExtend` | 自写 `TryGetValue` + 类型转换 / 分割 |
| 正则 / URL / MIME | `Wlniao.Pattern.Regex`、`Wlniao.Text.UrlHelper`、`Wlniao.MimeMapping` | 自写正则、手写 MIME 表 |
| 缓存 | `Wlniao.Caching.Cache` | 自建静态 `Dictionary` 缓存 |
| JSON | `Wlniao.Json` | `new JsonSerializerOptions()` 各自一套 |

上表是默认选择，不是绝对禁令。确有必要偏离时（例如已用 `int.TryParse` 明确处理失败分支），
在代码处写一行注释说明原因。

## 2. 三个必须先知道的约定

**① `Convert` 与 `System.Convert` 重名**
同时 `using System;` 和 `using Wlniao;` 时，`Convert.ToInt(x)` 会报 CS0104（二义性）。
→ 显式写 `Wlniao.Convert.ToInt(x)`。`Json`、`Config`、`StringUtil` 无此问题。

**② `Config.GetConfigs` 缺项返回空字符串，不是 null**
未命中且未给默认值时返回 `""`。判空用 `string.IsNullOrEmpty`，`== null` 永远不成立。

**③ 配置读取顺序：环境变量（key 全大写） → `xcore.config` → 默认值**
即 `WLN_NODE` 的环境变量会屏蔽配置文件里的同名项。给默认值用 `GetConfigs("key", "默认值")`。

## 3. NativeAOT 与 JSON（最容易踩坑）

`Json.Serialize/Deserialize` 的**反射重载**带 `[RequiresUnreferencedCode]` / `[RequiresDynamicCode]`，
在 NativeAOT / 裁剪下会退化成"静默输出 `{}`"，不报错但数据全丢。

AOT 场景按优先级三选一：

```csharp
// ① 最推荐：自有 source-generated 上下文
[JsonSerializable(typeof(OrderDto))]
internal partial class MyJsonContext : JsonSerializerContext { }

var json = Json.Serialize(dto, MyJsonContext.Default.OrderDto);
var dto2 = Json.Deserialize<OrderDto>(json, MyJsonContext.Default.OrderDto);

// ② 已登记类型直接复用内置上下文（清单见本节下方）
var builtInJson = Json.Serialize(dict, JsonContext.Instance.DictionaryStringString);
var dictBack = Json.Deserialize(builtInJson, JsonContext.Instance.DictionaryStringString);

// ③ 排查期开关：把"静默丢数据"变成"启动即失败"（默认 false）
Json.StrictTrimDiagnostics = true;   // 未覆盖类型直接抛 NotSupportedException，并给出迁移指引
```

`Json.Serialize` 的严格诊断按对象运行时类型（`obj.GetType()`）判断覆盖，`T=object` 不再自动放行；
但嵌套属性类型不递归检查，重要 DTO 仍应显式传 `JsonTypeInfo<T>`。

### 已定义的常用源生成类型（先复用，再自建）

`Wlniao.JsonContext`（命名空间 `Wlniao`）是 XCore 内置上下文，**统一用 `JsonContext.Instance`，不要用生成的 `Default`**（`Default` 缺少中文不转义 / `JsonNode` 选项）。已登记类型与属性名：

- 字典 / 集合：`DictionaryStringString`（`Dictionary<string,string>`）、`DictionaryStringObject`、`DictionaryStringJsonElement`；对应列表 `ListDictionaryStringString`、`ListDictionaryStringObject`、`ListDictionaryStringJsonElement`；另有 `ListObject`、`Object`、`String`、`Int32`、`Int64`、`Boolean`、`DateTime`。
- `Result<T>`：`ResultObject`、`ResultInt32`、`ResultInt64`、`ResultBoolean`、`ResultString`；以及 `ResultDictionaryStringString`、`ResultDictionaryStringObject`、`ResultDictionaryStringJsonElement`、`ResultListDictionaryStringString`、`ResultListDictionaryStringObject`、`ResultListDictionaryStringJsonElement`。

其它 AOT 硬性要求：

- **禁止匿名类型参与序列化**（`new { a = 1 }` 无元数据，AOT 下必丢）→ 用具名 DTO 或 `Dictionary<string, object>`；
- `Cache.Set<T>` / `Cache.Get<T>` 必须传 `JsonTypeInfo<T>`，没有免元数据的泛型重载；
- 反射式 API（`Type.GetProperties` 遍历赋值等）在 AOT 下不可用，改用显式映射。

## 4. 快速上手

```csharp
using Wlniao;
using Wlniao.Caching;
using Wlniao.Log;
using Wlniao.Text;

// 配置：环境变量优先，写入默认值便于运维发现
var node = Config.GetConfigs("WLN_NODE", "xcore");

// 日志：按模块分主题，便于检索
Loger.Topic("order", $"create order node={node}");

// 缓存：统一入口，后端由 WLN_CACHE 决定（auto/redis/file/memory）
Cache.Set("cfg:" + node, "1", 3600);
if (Cache.Exists("cfg:" + node)) { Loger.Debug("cfg cached: " + Cache.Get("cfg:" + node)); }

// 时间：统一走 DateTools，时区由 WLN_TIMEZONE 控制（默认东八区）
var now = DateTools.GetNow();
var todayStart = DateTools.GetDayStart(DateTools.GetUnix());

// 加密：SM4 对称 + SM3 摘要
var cipher = Encryptor.SM4EncryptECBToHex("hello", "1234567890123456");
var plain = Encryptor.SM4DecryptECBFromHex(cipher, "1234567890123456");
var digest = Encryptor.SM3Encrypt("hello");

// IO：相对程序根目录取绝对路径
var logPath = PathTool.Map("logs", "app.log");
FileEx.Append(logPath, "line\n");

// 统一返回（AOT 下用字典/具名类型，别用匿名类型）
var ok = Result<object>.OutSuccess(new Dictionary<string, object> { ["id"] = 1 });
```

## 5. API 手册

### Wlniao.Config 配置

```csharp
string GetConfigs(string key, string defaultValue = null)   // 环境变量 → xcore.config → 默认值；缺项返回 ""
string GetSetting(string key, string defaultValue = null)   // 同上，但缺项时把默认值回写配置文件
string GetEnvironment(string key, string defaultValue = "") // 只读环境变量快照（忽略大小写）
void   ReloadEnvironment()                                 // 运行时新增/修改环境变量后刷新快照
bool   SetConfigs(string key, string value = "")            // 写配置文件，value 为空表示删除
string GetEncrypt(string key, string secret, string defaultValue = null)  // 读 SM4 加密存储的配置项
bool   SetEncrypt(string key, string value, string secret)       // 加密后写入配置
void   Read(string path)                                    // 手动加载配置
bool   Write(Dictionary<string, string> dic, string path)    // 手动落盘
```

### Wlniao.Convert 类型转换（失败返回默认值，不抛异常）

```csharp
int     ToInt(object obj)      // "12"、"12.5"、12.9f → 12（截断，非四舍五入）
int     ToInt(float number)
int     ToInt(double number)
int     ToInt(decimal number)
long    ToLong(object obj)     // 另有 ToLong(string)
double  ToDouble(string str)
decimal ToDecimal(string str)  // 另有 ToDecimal(string, decimal defaultValue)
float   ToFloat(string str, float defaultValue = 0)
bool    ToBool(object obj)     // "1"/"true"/"yes" 等为真；另有 ToBool(string)
byte[]  ToBytes(Stream stream)
int[]   ToIntArray(string myids)    // "1,2,3" → [1,2,3]
Stream  ToStream(byte[] bytes)      // 仅接受 byte[]，无 object 重载
```

### Wlniao.XCore 运行环境与全局开关

```csharp
int    ListenPort          // HTTP 监听端口（WLN_LISTEN_PORT，默认 5000）
string ListenUrls          // 监听地址（WLN_LISTEN_URLS，默认 http://*:{ListenPort}）
string WebNode             // 节点名（WLN_NODE，默认进程名；ProcessPath 为 null 时回退 xcore）
string WebHost             // 对外访问地址（WLN_HOST，默认 http://127.0.0.1:{ListenPort}）
string XServerId           // 服务器 ID（XServerId）
string StartupRoot         // 程序根目录（只读环境变量快照 WLN_STARTUP_ROOT，不读 xcore.config；自动剥掉 /bin）
string StartupTime         // 启动时间（格式化字符串）
string Version             // XCore 版本号
string ProgramVersion      // 当前程序版本号
long   PublishTime         // 当前程序发布时间（Unix）
bool   IsDevTest           // WLN_DEVTEST == true
bool   IsUseHttps          // 可写，默认 true
string Webroxy             // 代理地址（Webroxy）
string SessionSafeKey      // 会话密钥；读配置 SessionSafeKey（配置旧键 SessionEncryptKey 已失效），缺省由 WebNode+进程路径+DB/Redis 密码派生
string SessionEncryptKey   // [Obsolete] 仅属性别名，转发 SessionSafeKey（XCORE0008，下个大版本移除）；不读同名配置键
JsonSerializerOptions JsonSerializerOptions   // 只读快照（中文不转义）；已不可直接赋值
JsonSerializerOptions CreateJsonSerializerOptions()                  // 新建一套框架默认选项
JsonSerializerOptions SetJsonSerializerOptions(Func<JsonSerializerOptions> factory)
                                  // 整体替换全局选项（会同步刷新 AOT 降级缓存）
void ReloadJsonSerializerOptions() // 恢复框架默认选项

bool   AcceptAnyServerCertificate            // 全局 TLS 放行开关，默认 false（收紧）
Func<HttpRequestMessage, X509Certificate2?, X509Chain?, SslPolicyErrors, bool>
       ServerCertificateCustomValidationCallback   // 全库统一的证书校验委托

void   Init()    // 清空配置缓存并重置日志级别（改配置后想立即生效可调用）
void   Info()    // 打印启动横幅与运行信息
```

> ✅ **TLS 默认收紧**：`AcceptAnyServerCertificate` 默认 `false`，按标准链校验，
> 过期 / 域名不符 / 自签 / 链不完整都会被拒绝。
> 放行态（`true`）下：任何服务端证书都被接受，仅首次命中时打一条 Warn；
> 收紧态（`false`）下：标准链校验通过即放行，未通过时仅放行内置受信任根 CA / 二级 CA 指纹。
> 配置项解析规则为「只有显式肯定值才放行」：`1/true/yes/on`（不分大小写）放行，
> 空值与无法识别的取值一律收紧 —— 笔误不会误开成全局放行。
> 若业务自行替换了 `ServerCertificateCustomValidationCallback`，本开关不再生效。

```csharp
XCore.AcceptAnyServerCertificate = true;    // 代码方式
// 或配置 WLN_ACCEPT_ANY_CERT=true（环境变量优先，只解析一次，改配置需重启）
```

### Wlniao.Log.Loger 日志

```csharp
void Topic(string topic, string message, LogLevel logLevel = LogLevel.Information, bool consoleLocal = true)  // 文件与控制台均按 logLevel 过滤
                                   // 带主题标签，按模块分主题记录的首选
void Debug(string message)         // 另有 Info / Warn / Error / Fatal(string message)
void Console(string message, ConsoleColor color = ConsoleColor.White)   // 直接写控制台（不进日志后端）
void SetLogger(ILogProvider provider)   // 自定义日志后端
LogLevel LogLevel { get; }         // 只读；级别由 WLN_LOG_LEVEL 决定，运行期改不了
bool   AllowDebug = true;          // Debug 总开关
string LogLocal { get; }           // 本地日志目录
```

### Wlniao.DateTools 时间（时区由 `WLN_TIMEZONE` 控制，默认 8）

返回值都是**无时区（`Kind=Unspecified`）且已按配置时区偏移**的时间。

```csharp
long     GetUnix()                                    // 当前 Unix 秒；另有 GetUnix(string) / GetUnix(DateTime)
DateTime GetNow()                                     // 当前时间（Kind=Unspecified）
DateTime Convert(long unixtime)                       // → 无时区本地时间；另有 Convert(string)
DateTime ConvertToUtc(long unixtime)                  // → UTC；另有 ConvertToUtc(string)
DateTime ConvertGmtToUtc(string gmt)                  // RFC 1123 → UTC
string   ConvertToGMT(long unixtime = 0)              // → RFC 1123 格式
string   Format(string format = "yyyy-MM-dd HH:mm:ss")                        // 当前时间
string   Format(DateTime time, string format = "yyyy-MM-dd HH:mm:ss")
string   FormatUtc(string format = "yyyy-MM-dd HH:mm:ss")                     // 当前 UTC
string   FormatLocal(string format = "yyyy-MM-dd HH:mm:ss")                   // 服务器本地时区（不走配置）
string   FormatTimeZone(int timezone, string format = "yyyy-MM-dd HH:mm:ss")  // 指定时区
string   FormatDate(string format = "yyyy-MM-dd")
string   FormatUnix(long unixtime, string format = "yyyy-MM-dd HH:mm:ss")     // 0/负值返回 ""
string   FormatUnixToUtc(long unixtime, string format = "yyyy-MM-dd HH:mm:ss")
string   FormatUnixToLocal(long unixtime, string format = "yyyy-MM-dd HH:mm:ss")
string   FormatUnixToTimeZone(long unixtime, int timezone, string format = "yyyy-MM-dd HH:mm:ss")
long     GetDayStart(long unixtime)   // 当日起点（按配置时区）
long     GetUtcDayStart(long unixtime)
DayOfWeek GetDayOfWeek()              // 另有 GetDayOfWeek(long)
int      TimeZone                     // 当前时区偏移小时数（首次访问时读配置并缓存）
```

### Wlniao.Encryptor 加解密

```csharp
// —— SM4 对称（密钥不足 16 字节补 '0'，超出截断）——
string SM4EncryptECBToHex(string plainText, string secretKey, bool isPadding = true)
string SM4DecryptECBFromHex(string encText, string secretKey, bool isPadding = true)
string SM4EncryptECBToBase64(string plainText, string secretKey, bool isPadding = true)
string SM4DecryptECBFromBase64(string encText, string secretKey, bool isPadding = true)
string SM4EncryptCBCToHex(string plainText, string secretKey, string iv, bool isPadding = true)
string SM4DecryptCBCFromHex(string encText, string secretKey, string iv, bool isPadding = true)
string SM4EncryptCBCToBase64(string plainText, string secretKey, string iv, bool isPadding = true)
string SM4DecryptCBCFromBase64(string encText, string secretKey, string iv, bool isPadding = true)

// —— SM2 非对称 ——
string SM2EncryptByPublicKey(string plainText, string publicKey, bool base64 = false)
string SM2DecryptByPrivateKey(string encText, string privateKey)
string Sm2SignWithPrivateKey(string text, string privateKey)
bool   Sm2VerifyWithPublicKey(string text, string sign, string publicKey)
// 亦提供 byte[] 重载，跨语言互通时优先用字节重载

// —— 摘要 / HMAC ——
string SM3Encrypt(string str)
string Sha1(string str) / Sha256(string str) / Sha512(string str)
string HmacSM3(string str, string key)
string HmacSHA1(string str, string key) / HmacSHA256Hex(string str, string key)
string Md5Encryptor16(string str) / Md5Encryptor32(string str) / Md5Encryptor32(string str, int time)

// —— RSA ——
string RsaEncryptWithPublic(string data, string publicKey, Encoding encoding = null)
string RsaDecryptWithPrivate(string data, string privateKey, Encoding encoding = null)
string RsaSignWithPrivate(string data, string privateKey, Encoding encoding = null)
bool   RsaVerifyWithPublicKey(string data, string sign, string publicKey, Encoding encoding = null)

// —— AES / Base64 / 短链混淆 ——
string AesEncrypt(string pToEncrypt, string sKey, string IV = "")
string AesDecrypt(string pToDecrypt, string sKey, string sIV = "")
string Base64Encrypt(string str) / Base64Decrypt(string str)
string VerbatimEncrypt(string txt, int crypt = 6338) / VerbatimDecrypt(string txt, int crypt = 6338)  // 可逆混淆，非安全加密
```

> 摘要编码注意：`Sha1/Sha256/Sha512` 按 **ASCII** 编码计算（含非 ASCII 字符会截断），`SM3Encrypt` / `HmacSM3` / `HmacSHA1` / `Md5Encryptor16/32` 按 **UTF-8** 计算。跨语言对账时务必用字节重载或自行统一编码，不要依赖默认行为。

### Wlniao.Crypto 密钥工具（KeyTool / SM2 实例）

```csharp
var tool = new KeyTool();                       // 生成新密钥对
tool.GenerateKey(out byte[] pubkey, out byte[] privkey);
tool.OutHex(out string pubHex, out string privHex);   // 小写 Hex，公钥 04 开头 130 字符
tool.PublicKey / tool.PrivateKey                // 字节形态

// 由 SM2 私钥推导公钥（Q = dG，GB/T 32918.1）
byte[] KeyTool.GetPublicKeyFromPrivateKey(byte[] privateKey)   // → 04||X||Y 共 65 字节
string KeyTool.GetPublicKeyFromPrivateKey(string privateKey)   // → 小写 Hex 共 130 字符
// 字符串版接受 Hex（奇数长度自动前补 0）或 Base64，解析规则与 KeyType.Generate 一致

KeyTool.ParsePkcs8(byte[] der) / KeyTool.ParseSpki(byte[] der)  // PKCS#8 / SPKI 提取

var sm2 = new SM2(pubkey, privkey);             // 亦支持 (string, string, KeyType) 构造
sm2.Encrypt(data) / sm2.Decrypt(data)           // 默认 C1C2C3，可传 SM2Mode.C1C3C2
sm2.Sign(msg) / sm2.VerifySign(msg, sign)       // 默认 ASN.1 DER；*WithRsAsn1 为 r||s 64 字节
```

> 私钥标量必须落在 `[1, n-1]`，越界（全 0、超出曲线阶）抛 `ArgumentException`，不会得到非法公钥。
> 只拿到对方私钥需要公钥时，**用 `KeyTool.GetPublicKeyFromPrivateKey` 推导**，不要自己拼字节或引入第三方库；
> `SignWithRsAsn1` 名字里虽有 Asn1，返回的其实是去掉 DER 包装后的 r||s 定长拼接（历史命名，勿望文生义）。

### Wlniao.Text.StringUtil 文本

```csharp
string CreateId()                   // 24 位：yyyyMMddHHmmssfff + 7 位数字
string CreateMinId()                // 15 位：yyMMddHHmmss + 3 位数字
string CreateLongId()               // 36 位：yyyyMMddHHmmssffffff + 0000 + 12 位数字，适合订单号
string CreateRndStr(int length)     // 纯数字随机串
string CreateRndStrE(int length)    // 数字+小写字母随机串

bool IsIP(string ip) / IsIPv4(string ip) / IsIPv6(string ip)
bool IsEmail(string str) / IsMobile(string str) / IsIdentity(string str) / IsNumber(string str)
bool IsNullOrEmpty(string str) / HasText(string str)
bool IsChineseLetter(string str) / IsAbcNumberAndChineseLetter(string str) / IsColorValue(string aColor)
bool IsSafeSqlString(string str)  // 已 [Obsolete]：请改用参数化查询
string GetSafeSqlString(string str) / GetSafeSqlString(string str, bool tolower)

string UrlEncode(string str) / UrlEncode(string str, string encoding)
string UrlEncodeSymbol(string str)
string UrlDecode(string str) / UrlDecode(string str, string encoding)
string UTF8ToHexString(string utf8String) / HexStringToUTF8(string hexString)

string CutString(object str, int length)     // 截断并补 "..."
string CutString(string str, int length)
string GetCamelCase(string str) / GetTitleCase(string str) / GetHtmlTitle(string html)
string GetTypeName(string typeFullName) / GetTypeName(Type t) / GetTypeFullName(Type t)
string GetGenericTypeWithArgs(Type t)        // 无反射泛型拼装
```

### Wlniao.Text.Encodings 编码

```csharp
Encoding GetEncoding(string name)   // 未注册 CodePages 时自动注册后重试（GBK/GB2312 已内置封装）
```

### Wlniao.Caching.Cache 缓存（后端 `WLN_CACHE`：auto/redis/file/memory）

```csharp
bool   Set(string key, string value, int expireSeconds = 86400)   // 秒；传 0 = 立即过期
bool   Set<T>(string key, T obj, JsonTypeInfo<T> typeInfo, int expireSeconds = 86400)
string Get(string key)                 // 缺项返回 ""（memory/redis 后端）；file 后端走 FileCache.Get 缺项返回 null
string GetAllowNull(string key)        // 缺项返回 null（file/redis 后端实际直接委托底层，与 Get 行为相同）
T      Get<T>(string key, JsonTypeInfo<T> typeInfo)      // ⚠️ 必须传元数据，无免参重载
bool   Del(string key) / Exists(string key)
void   UseRedis(string connstr = null)                   // 手动切换后端
void   UseRedis(string server, string username, string password)
bool   LocalSet(string key, string value)                // 进程内本地缓存（不受后端影响）
string LocalGet(string key, int expireSeconds = 86400)
string CachePath { get; set; }                           // file 后端目录
```

> Redis 后端的 `Exists` / `Del` 返回值已按 RESP 整数回复（`:1`/`:0`）正确判定；此前 `KeyExists`/`KeyDelete` 对成功场景恒返回 `false`。
>
> `Wlniao.Net.RedisClient.ConnectTimeoutSeconds`（`public const int`，默认 `3` 秒）约束 TCP 连接耗时；`SocketTimeoutSeconds` 只约束收发，池满等待上限为 `GetConnectionMaxWaitSeconds`（5 秒）。连接失败会写入 `xcore` Topic 的 Error 日志。连接超时由独立计时任务实现并关闭 socket，**不使用带 `CancellationToken` 的 `ConnectAsync` 重载**，避免 .NET 10 之前取消/完成竞态把可达 Redis 误报为 `connect failed`。
>
> 失败日志按类别节流：`Caching.Redis.Get/Set/KeyDelete/KeyExists` 与 `RedisClient.Connect` 各用一个窗口，窗口内只输出首条，被抑制条数在下一条以 `(suppressed N similar messages)` 附带。窗口长度由 `WLN_REDIS_ERROR_LOG_INTERVAL` 配置（秒，默认 `180`，`<1` 或非法值回退默认 `180`）。**只限频，不跳过连接重试**：每次缓存调用仍会发起连接尝试。

### Wlniao.Caching.FileCache 文件缓存（file 后端的底层实现，带 L1 内存层）

```csharp
bool   Set(string key, string value, int expireSeconds = 86400)
bool   Set<T>(string key, T obj, JsonTypeInfo<T> typeInfo, int expireSeconds = 86400)  // ⚠️ 必须传元数据
string Get(string key)                                  // 缺项返回 null
T      Get<T>(string key, JsonTypeInfo<T> typeInfo)
bool   Del(string key) / Exists(string key)
```

说明：

- L1 内存层：`Get`/`Exists` 优先读内存，未命中才读盘回填；目录由 `WLN_CACHE_PATH` 控制
- **多进程一致性**：L1 条目带文件指纹（写入时间 + 长度）+ 每键代际戳文件（`{缓存文件}.stamp`），框架内 `Set`/`Del` 会更新戳文件；即使同秒、同长度的覆盖写也能让其他进程的陈旧 L1 副本失效并重新读盘。`Del` 会同时删除戳文件
- 主动失效：`void Invalidate(string key)` / `void InvalidateAll()` 只清本进程 L1，可作为外部失效通道（如 Redis pub/sub 订阅回调）的接入点
- 命中统计（诊断/测试用）：`long FileCache.L1HitCount` / `L1MissCount` 为进程级累计值，`ResetL1Statistics()` 清零。回归测试建议用计数断言而非仅断言返回值——只验值正确无法发现"L1 静默未命中、每次读盘"的退化路径

### Wlniao.IO.PathTool / FileEx 文件

```csharp
string PathTool.Map(params string[] relativePath)    // 相对程序根目录 → 绝对路径：PathTool.Map("logs","a.log")
string PathTool.JoinPath(string path1, string path2) // 跨平台拼接，不依赖根目录
bool   PathTool.EnsureDir(string dir)                // 10.0.2 新增：建目录；已存在或空路径返回 false，本次新建返回 true
// ⚠️ EnsureDir 不调 Map：相对路径按进程当前目录解析，要落在程序根目录请先 PathTool.Map(...)

string   FileEx.Read(string absolutePath)                  // 自动识别 BOM/编码
string   FileEx.Read(string absolutePath, Encoding encoding)
string   FileEx.ReadUTF8String(string absolutePath)
string[] FileEx.ReadAllLines(string absolutePath)          // 另有 (string, Encoding) 重载
byte[]   FileEx.ReadByte(string absolutePath)
Encoding FileEx.GetEncoding(string absolutePath)

void FileEx.Write(string absolutePath, string fileContent)                        // 目录不存在会创建
void FileEx.Write(string absolutePath, string fileContent, bool autoCreateDir)
void FileEx.Write(string absolutePath, string fileContent, Encoding encoding)
void FileEx.WriteByte(string absolutePath, byte[] buffer)
void FileEx.WriteStream(string absolutePath, Stream stream)
void FileEx.Append(string absolutePath, string fileContent)
void FileEx.Append(string absolutePath, string fileContent, Encoding encoding)

void FileEx.Delete(string absolutePath)
void FileEx.Move(string sourceFileName, string destFileName)
void FileEx.Copy(string sourceFileName, string destFileName)                      // 另有 (…, bool overwrite)
bool FileEx.Exists(string absolutePath)
// ⚠️ FileEx.Zip / UnZip 已标记 Obsolete 且必然抛 NotImplementedException —— 改用 System.IO.Compression.ZipFile
```

### Wlniao.Net.ApiClient HTTP（同步 + 异步成对）

```csharp
string       Get(string url, string webroxy = null)
Task<string> GetAsync(string url, string webroxy = null, CancellationToken cancellationToken = default)
string       Post(string url, string postData, string contentType = "application/json", string webroxy = null)
Task<string> PostAsync(string url, string postData, string contentType = "application/json", string webroxy = null, CancellationToken cancellationToken = default)
string       Post(string url, Stream stream, string webroxy = null)
Task<string> PostAsync(string url, Stream stream, string webroxy = null)
// 未传 webroxy 时取配置 Webroxy。
// ⚠️ Get 系列不论状态码都返回响应正文，由调用方自行判断；
//    Post 系列非 200 会直接抛 Exception（含状态码与响应正文），需自行 catch
```

### Wlniao.Net.HttpClientManager / CustomHttpClientHandler 连接级管控

```csharp
// —— HttpClientManager：统一 DNS + 证书策略 + 连接池 ——
HttpClient SharedInstance { get; }                        // 进程级共享实例
HttpClient HttpClient { get; }
new HttpClientManager(TimeSpan? dnsRefreshInterval = null, TimeSpan? retireGrace = null)
// dnsRefreshInterval 默认 12 分钟；retireGrace 默认 1 分钟 = 旧实例退役后保留多久再释放，
// 期间在途请求可继续跑完；传 TimeSpan.Zero 表示刷新后立即释放（会掐断在途请求）
void Dispose()
// 共享/实例 HttpClient 均有整体默认 Timeout = 30 秒、ConnectTimeout = 10 秒、
// MaxConnectionsPerServer = 200；CustomHttpClientHandler 默认 PooledConnectionLifetime = 5 分钟

// —— CustomHttpClientHandler：处理器工厂（SocketsHttpHandler 密封，无法继承）——
var handler = new CustomHttpClientHandler
{
    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    ConnectTimeout = TimeSpan.FromSeconds(10),
    OnConnectionEstablished = ip => Loger.Topic("http", $"connect {ip}")   // 拿到实际连接 IP
};
using var client = handler.CreateHttpClient();   // 或 handler.CreateHandler() 自行组装
```

> 工厂产出的处理器已挂框架统一证书策略，**不要在 HTTPS 场景再包一层 `SslStream`**——会造成双重加密。
> 该策略默认收紧（按标准链校验）；确需放行自签证书时再设置 `XCore.AcceptAnyServerCertificate = true`。

### Wlniao.Http 轻量 HTTP 服务（IDisposable）

```csharp
new Http(int port = 80)
int ListenPort; int BoundPort { get; }       // BoundPort 在 Start 后可读；传 0 由系统分配
int MaxRequestSize { get; set; }            // 默认 1MB，WLN_HTTP_MAX_REQUEST_SIZE
int MaxConnections { get; set; }            // 默认 100，WLN_HTTP_MAX_CONNECTIONS
int ConnectionQueueWaitMs { get; set; }     // 默认 5000，WLN_HTTP_QUEUE_WAIT_MS
Action<Context> Handler { get; set; }
void Start()                                // 阻塞直到 Stop；监听失败仅记日志后返回
void Stop(TimeSpan timeout = default);      // 默认最多等 5 秒让在途请求结束
void Dispose()

// Context（单次请求）
string Method; string Path; string RawPath; string Query;
Dictionary<string, string> QueryParams;     // 已 URL 解码；同名键取最后一个
Dictionary<string, string> Headers;         // 请求头，键不区分大小写
string GetHeader(string name);
byte[] RequestBytes; string Request;        // Request 是 UTF-8 视图，二进制用 RequestBytes
string AuthToken; string ClientIP; long Time;
int StatusCode; string ReasonPhrase;
string Response; byte[] ResponseBytes;      // ResponseBytes 优先
Dictionary<string, string> ResponseHeaders; // 自定义响应头；Content-Type 请用 ContentType
string ContentType;                         // 默认 text/plain; charset=utf-8；置空恢复默认
```

- 任意方法（含 GET/PUT）都解析请求体；`Transfer-Encoding: chunked` 自动解码， trailer 被忽略。
- `Path` 为 URL 解码结果，原始串在 `RawPath`；`Query` 保留第一个 `?` 后的原始串，`QueryParams` 为解码后的键值对。
- `Token` 请求头键不区分大小写，值直接写入 `AuthToken`。
- 超出字节上限返回 `413`；并发槽位为实例级，满时按 `ConnectionQueueWaitMs` 排队，超时返回 `503`。
- handler 抛异常时返回 `500 Internal Server Error`，异常消息作为响应体；状态行自动补标准 reason phrase。
- 响应头中的 `Content-Type`/`Content-Length`/`Transfer-Encoding`/`Connection`/`Date`/`Server`/`X-UseTime` 由框架控制，`ResponseHeaders` 中同名键会被忽略。

### Wlniao.Net.Dns.DnsTool DNS 查询（IDisposable）

```csharp
new DnsTool()                        // 系统 DNS
new DnsTool(string serverIpOrHost)   // 指定 DNS
new DnsTool(IPAddress[] serverIPs)   // 另有 new DnsTool(IPEndPoint[] servers)

IPAddress  GetIPAddressDefault(string qname)                    // A，失败回退 AAAA
Task<IPAddress> GetIPAddressDefaultAsync(string qname)
IPAddress  GetIPAddress(string qname, DnsRecordType type = DnsRecordType.A)
string     GetCNAME(string qname)
string     GetTXT(string qname)                                 // 多段已自动拼接
string[]   GetTXTs(string qname)
Task<string>   GetTXTAsync(string qname, CancellationToken ct = default)
Task<string[]> GetTXTsAsync(string qname, CancellationToken ct = default)
const int  TimeoutMilliseconds = 15000
```

> 用 `using var dns = new DnsTool();`。长 TXT（DKIM 2048 位公钥等）超出 UDP 512 字节会被上游截断，
> 这类记录建议直接查权威服务器或改用 `GetTXTs` 校验段数。

### Wlniao.Json 序列化

```csharp
string Serialize<T>(T obj, JsonSerializerOptions options = null)          // 中文不转义
string Serialize<T>(T obj, JsonTypeInfo<T> jsonTypeInfo)                  // AOT 安全
T      Deserialize<T>(string json, JsonSerializerOptions options = null)
T      Deserialize<T>(string json, JsonTypeInfo<T> jsonTypeInfo)
List<T> DeserializeToList<T>(string json, JsonTypeInfo<List<T>> jsonTypeInfo)
Dictionary<string, object?> DeserializeToDic(string json)                 // ⚠️ 值是 object?，不是 string
object? JsonNodeToObject(JsonNode? node)                                  // JsonNode 图 → 普通对象
bool   IsCovered(Type type)          // 是否已被内置源生成上下文覆盖
bool   StrictTrimDiagnostics { get; set; }   // 裁剪下把静默丢数据变成异常
```

### `Wlniao.Result<T>` 统一返回包装（Code 为 200 表示成功）

```csharp
// —— 属性 ——
int    Code          // 默认 0
T      Data          // 序列化时 null 忽略
string Message       // 序列化时 null 忽略
bool   Success       // 只读：Code == 200（不序列化）
bool   HasError      // 只读：Code != 200（不序列化）
// —— 实例链式方法 ——
Result<T> SetData(T data)                              // Code=200 且赋值 Data
Result<T> SetMessage(string message)                   // 仅改 Message，不动 Code
Result<T> SetMessage(string message, int statusCode)   // 同时改 Code
Result<T> SetStatusCode(int statusCode)
Result<T> SetSuccess()
// —— 静态快捷方法 ——
static Result<T> OutSuccess(T data, int statusCode = 200)
static Result<T> OutMessage(string message, int statusCode, T data = default)
```

### `Wlniao.ApiResult<T>` API 响应封装（`XApiController` 的默认返回体）

与 `Result<T>` 是两套东西：`Result<T>` 用 `Code == 200` 判成功；`ApiResult<T>` 用布尔 `success` + 字符串 `code`。

```csharp
string message          // 服务端提示消息
bool   success          // 是否成功（默认 false）
bool   tips             // 消息可否直接展示给用户
string code             // 业务状态码（字符串，默认 ""）
string traceid          // 链路追踪 ID
T      data             // 业务数据

// —— 以下三个 [JsonIgnore]，只在服务端内存里可见，不进报文 ——
string node             // 产生消息的节点名，构造时取 XCore.WebNode
string debuger          // 调试消息
Dictionary<string, object> ExtendData

new ApiResult<T>()                                      // node=WebNode, code="", message="", success=false
new ApiResult<T>(string Message, bool Success = false)
new ApiResult<T>(string Node, string Code, string Message, bool Success = false)
```

> ⚠️ `node` / `debuger` / `ExtendData` 标了 `[JsonIgnore]`：给日志和内部流程用，**不会出现在 JSON 里**。
> 想让客户端拿到这类信息，显式放进 `data`。

### `Wlniao.Pager<T>` 数据分页

```csharp
bool   success      // 默认 true
string message      // 未赋值时按 rows/total 自动生成
int    total
int    size         // 默认 10（<=0 视为 10）
int    page         // 从 1 开始
int    skip         // 只读：(page-1)*size
List<T> rows

// ⚠️ 两个都是静态方法，不是实例链式调用
static Pager<T> PutIn(List<T> source, int page = 1, int size = 10)          // 传全量，自动切页
static Pager<T> Format(List<T> data, int total, int page, int size = 0)     // 已切好页，只补元数据
```

### 已集成的常用扩展方法与帮助类（先查这里，别重写）

下列扩展方法都在 `Wlniao` 命名空间，`using Wlniao;` 即可用；写校验、取值、编码前先在这里找。

**字典取值 / 合并**（`DictionaryExtend`；除注明外，`Dictionary<string,string>` 与 `Dictionary<string,object>` 均有）

```csharp
string GetString(key, defaultVal = "", allowEmpty = false)
object GetValue(key, defaultVal = "", allowEmpty = false)          // 仅 Dictionary<string,object>
T      GetValue<T>(key[, Default], JsonTypeInfo<T> typeInfo)       // 仅 Dictionary<string,object>；AOT 安全
int GetInt32 / long GetInt64 / decimal GetDecimal / double GetDouble / float GetFloat / bool GetBoolean
void PutValue(key, value)       // 覆盖写
void PutOnlyEmpty(key, value)   // 仅缺项或空值时写入
Dictionary<string, object> ToDictionary<T>(this T obj, JsonTypeInfo<T> typeInfo)   // AOT 安全
```

`GetString` 默认把空串当缺项返回 `defaultVal`，需保留空串时传 `allowEmpty: true`。

**字符串 / 集合 / 枚举**

```csharp
bool IsMobile() / IsEmail() / IsNotNullAndEmpty()   // StringExtend；IsNullOrEmpty() 与 StringUtil.IsNullOrEmpty() 不同（后者把空格算空）
string[] SplitBy(params string[] separator)         // 去空项，默认按 ","
string RemoveBOM()
IEnumerable<T> DistinctBy(keySelector)              // .NET 6+ BCL 已有同名
string GetDescription(bool nameInstead = true)      // EnumExtend；反射实现，AOT 慎用
```

`StringUtil` 另有 `Ellipsis(s, l, endStr)`（按字节截断补省略号）、`RemoveHtmlTag` / `RemoveHtmlTagWithHold`、`Chs2Pinyin*`；ID / 随机串用 `CreateId` / `CreateMinId` / `CreateLongId` / `CreateRndStr`，框架没有雪花 ID 实现。

**正则 / URL / MIME**

```csharp
Wlniao.Pattern.Regex.IsMatch(input, pattern[, matchTimeout])
Wlniao.Pattern.Regex.Url / Email / Currency / NegativeCurrency / Img    // 现成常量；Url 已防 ReDoS，勿自拼嵌套量词
Wlniao.Text.UrlHelper.IsFullUrl(url) / UrlHasExt(url) / TrimUrlExt(url) / CompareUrlWithoutExt(a, b)
Wlniao.MimeMapping.GetMimeMapping(fileName) / AddMapping(ext, mime)
```

**编码 / 地理 / 运行时**

```csharp
Wlniao.Crypto.Helper.Decode(data)       // 自动识别 Hex / Base64 → byte[]
Wlniao.Crypto.Helper.Encode(bytes, hex = true)
Wlniao.Convert.ToHex(num, chars) / DeHex(str, chars)   // 任意进制互转，chars 为进制字符表（如 "0123456789abcdef"），非字节 Hex
Wlniao.Convert.BytesToHexString / HexStringToBytes / IntToHex(int, mod) / HexToInt
Wlniao.GeoTool.Encode(lat, lng, precision = 12) / Decode(geohash) / GetDistance(lat1, lng1, lat2, lng2)  // 米
Wlniao.Runtime.SysInfo.IsLinux / IsWindows / OSX / IsWeb / IsConsole / IsService / IsWinForm
Wlniao.Runtime.Lang.Get(key[, defaultStr]) / Get(lang, key, defaultStr) / GetLang() / GetLangName(lang) / GetSupportedLang()
```

### Wlniao.Runtime.XCoreException / MessageException 内部异常（带状态码）

```csharp
int StatusCode { get; }
new XCoreException(string message, int statusCode)
new XCoreException(string message, int statusCode, Exception innerException)

new MessageException(string message, int statusCode)                       // 10.0.2 新增
new MessageException(string message, int statusCode, Exception innerException)
```

两者都直接继承 `Exception`，互不继承，`catch` 不能互相替代。
`MessageException` 当前用于 `EngineSession.Decode` 的认证失败（`Authorization error`，`StatusCode=0`）；
`XCoreException` 的既有调用方（Redis 相关）不变。

## 6. 反例 → 正例

| ❌ 常见写法 | ✅ 正确写法 | 后果 |
|---|---|---|
| `Cache.Get<T>("k")` | `Cache.Get("k", MyCtx.Default.T)` | 编译失败（无该重载） |
| `Json.Deserialize<Dto>(json)` 用在 AOT 发布 | `Json.Deserialize(json, MyCtx.Default.Dto)` | 静默返回 `{}`，数据全丢 |
| `Json.Serialize(new { Id = 1 })` | 具名 DTO / `Dictionary<string, object>` | AOT 下无元数据 |
| `DateTime.Now` | `DateTools.GetNow()` | 时区不受 `WLN_TIMEZONE` 控制 |
| `int.Parse(s)` | `Convert.ToInt(s)` | 脏数据直接抛异常 |
| `new HttpClient()` | `ApiClient.Get(url)` / `HttpClientManager.SharedInstance` | 连接池/DNS 失效、证书策略不一致 |
| `var v = Config.GetConfigs("k"); if (v == null)` | `if (string.IsNullOrEmpty(v))` | 缺项返回 `""`，判空永不成立 |
| `Convert.ToInt(x)` + `using System;` | `Wlniao.Convert.ToInt(x)` | CS0104 二义性 |
| `new HttpClient(new CustomHttpClientHandler{...})` | `new CustomHttpClientHandler{...}.CreateHttpClient()` | 它已是工厂不是处理器，不编译 |
| 为省事直接打开 TLS 全放行 | 装自签 CA 到信任库，或仅对内网域名定向放行 | 全放行中间人可伪造任意站点 |
| 自拼公钥字节 / 为取公钥引 BouncyCastle | `KeyTool.GetPublicKeyFromPrivateKey(privateKey)` | 手拼易错且无法对齐国标向量 |
| `Cache.Set("k", v, 0)` 想表示"永久" | 传足够大的秒数（如 `365*86400`） | `0` 是"立即过期"，写完就读不到 |
| `FileEx.Zip(path)` | `System.IO.Compression.ZipFile` | 必抛 NotImplementedException |
| `Pager<T>.PutIn(...)` 当成实例方法链式调用 | `Pager<T>.PutIn(list, page, size)` 静态调用 | 编译失败 |

## 7. 配置项速查

| 键 | 默认 | 说明 |
|---|---|---|
| `WLN_LISTEN_PORT` | `5000` | HTTP 监听端口 |
| `WLN_LISTEN_URLS` | `http://*:{端口}` | 监听地址 |
| `WLN_HOST` | `http://127.0.0.1:{端口}` | 对外访问地址 |
| `WLN_NODE` | 进程名（`ProcessPath` 为 null 时为 `xcore`） | 节点名 |
| `WLN_STARTUP_ROOT` | 当前目录 | 程序根目录（`/bin` 之后被截断） |
| `WLN_TIMEZONE` | `8` | 时区偏移小时 |
| `WLN_CACHE` | `auto` | `auto`/`redis`/`file`/`memory` |
| `WLN_CACHE_PATH` | `{StartupRoot}/xcore/caches` | FileCache 目录（L1 文件缓存层） |
| `WLN_REDIS_HOST` / `WLN_REDIS_PORT` / `WLN_REDIS_DB` / `WLN_REDIS` | 端口默认 `6379` | Redis 连接 |
| `WLN_REDIS_USER` / `WLN_REDIS_PASS` | — | Redis 账号密码（SM4 加密存储，经 `GetEncrypt` 读取） |
| `WLN_REDIS_ERROR_LOG_INTERVAL` | `180` | Redis 失败日志节流窗口（秒，`<1` 或非法值回退默认 `180`）；不影响连接重试 |
| `WLN_LOG_TYPE` / `WLN_LOG_LEVEL` / `WLN_LOG_PATH` / `WLN_LOG_LOCAL` / `WLN_LOG_INTERVAL` / `WLN_LOG_SERVER` | — | 日志后端与级别 |
| `WLN_LOG_ORGID` | — | Loki 日志的 OrgId（`WLN_LOG_TYPE=loki` 时） |
| `WLN_DEVTEST` | — | 置 `true` 开发测试态（`XCore.IsDevTest`） |
| `WLN_CONNSTR_TYPE` / `WLN_CONNSTR_NAME` / `WLN_CONNSTR_HOST` / `WLN_CONNSTR_UID` / `WLN_CONNSTR_PWD` / `WLN_CONNSTR_*` | 见 `DbConnectInfo` | 数据库连接（另含 `WLN_CONNSTR_READONLY`/`MYSQL`/`PGSQL`/`SQLITE`/`SQLSERVER`）；`WLN_CONNSTR_TYPE=pgsql`（或 `postgresql`）走 `WLN_CONNSTR_PGSQL`，可直接给连接串，或由 `PGSQL_HOST`/`PGSQL_PORT`（默认 `5432`）/`PGSQL_NAME`/`PGSQL_UID`/`PGSQL_PWD`/`PGSQL_SSL`（默认 `prefer`）拼装 Npgsql 连接串，未显式配置类型时按 `PGSQL_*` 自动探测；`SessionSafeKey` 派生依赖 `PWD`（另依赖 `WLN_REDIS_PASS`、`WebNode`、进程路径） |
| `WLN_HTTP_MAX_REQUEST_SIZE` / `WLN_HTTP_MAX_CONNECTIONS` / `WLN_HTTP_QUEUE_WAIT_MS` | `1048576`（字节）/ `100` / `5000`（毫秒） | 轻量 `Wlniao.Http` 服务：单请求字节上限（超出返回 413）、实例级并发槽位（超出排队，超时返回 503）；非法或 `<=0`（等待时间允许 `0`）回退默认 |
| `WLN_ACCEPT_ANY_CERT` | `false` | 全局 TLS 放行开关（`1/true/yes/on` 才放行） |
| `Webroxy` | — | 出网代理 |
| `XServerId` | — | 服务器标识 |
| `SessionSafeKey` | 由 WebNode+进程路径+DB/Redis 密码派生（缺省时） | 会话加密密钥；只读本键，**旧键 `SessionEncryptKey` 配置不生效**；多实例建议显式配置同一值 |

## 8. 提交前自检

- [ ] 新增了 `DateTime.Now`、`new HttpClient()`、`int.Parse`、`Console.WriteLine`？→ 换成框架类型
- [ ] 新 DTO 参与 JSON 序列化，是否在 `JsonSerializerContext` 里登记了 `[JsonSerializable]`？
- [ ] 用了 `Cache.Get<T>`，是否传了 `JsonTypeInfo<T>`？
- [ ] 对外 HTTPS 调用的服务，是否误把 `XCore.AcceptAnyServerCertificate` 设成了 `true`？
- [ ] 需要「SM2 私钥 → 公钥」时是否用 `KeyTool.GetPublicKeyFromPrivateKey`，而不是自拼公钥字节？
- [ ] 异常路径是否返回 `Result<T>.OutMessage(...)` 而不是抛到框架外？
- [ ] 日志是否用 `Loger.Topic("模块名", ...)`，而不是拼字符串进 `Info`？
- [ ] 分页是否用 `Pager<T>.PutIn(...)` 静态调用，而不是 `new Pager<T>().PutIn(...)`？
- [ ] 设 `expireSeconds` 时是否确认过 `0` 的语义（立即过期，不是永久）？
