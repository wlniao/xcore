# 变更记录

本文件记录 XCore / AspNetCore / XCenter / Tasker 四个包的统一版本变更，重点标注**破坏性变更**。版本号与各项目 csproj 保持一致。

## 10.0.11

新增 Minimal API 端点方案、四包随包分发 AI 技能，并恢复共用实现中若干 MVC 原有行为（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.11）。

### 新增

- **Minimal API 端点方案（`Wlniao.Endpoints`）**：与现有 MVC 控制器并行提供 `ApiReply`、`ApiEndpointBase`、`EngineEndpointBase`、`XCoreEndpointBase`、`XApiEndpointBase` 与 `ApiEndpoint.Handler<T>`。保留原 `EngineController` / `XCoreController` / `XApiController` 的全部公开 API 与行为，业务项目可继续用 MVC，也可把同类服务改为 `MapGet` / `MapPost` 映射；错误码、响应头、SM3 签名与 SM4 报文约定与 MVC 一致。
- **共用基础实现（`Wlniao.AspNetCore.Shared`）**：`RequestSupport` / `ReplySupport` / `EngineSupport` / `XApiSupport` 统一承载请求读取、响应转换、引擎初始化/鉴权与 XApi 协议；MVC 控制器与 Minimal API 端点均为薄委托层，协议改动只需改一处。
- **包内 AI 技能**：四包均把自包含的 `skills/<name>/SKILL.md` 打进 nupkg，高频签名、配置、反例与自检都在技能正文里，不再夹带 `reference/` 手册。仓库 `Reference/Wlniao/` 仅给老工具兜底，后续逐步退役。`restore` 后技能落到 `~/.nuget/packages/<包id>/10.0.11/skills/`，可被 `dotnet-inspect` 发现、`dotnet-package-skills install` 入仓到 `.agents/skills/`。
- **技能入仓约定**：包内版本优先于手工 curl 下载的 `Reference/Wlniao/` 副本；发现可自动，激活与入仓保持显式，不引入 build 时自动拷贝的 MSBuild targets。
- **迁移范式文档**：`Reference/Wlniao/Wlniao.AspNetCore.md` 新增「从 MVC 迁移到 Minimal API」，含渐进迁移步骤、类/返回值对照、三类控制器改写示例与迁移检查清单。

### 修复

- 恢复 `EngineController` 错误/未授权路径的 `HeaderOutput` 回写与成功路径的 `IContext.OutputSerialize<T>` 调用，业务自定义序列化不再被绕过。
- 恢复 `XApiController.Check` 与引擎输出回调返回任意 `IActionResult` 的行为，不再静默退化为 `null` 响应体。
- `XCoreController.OnActionExecuted` 不再覆盖派生类设置的 `RequestSecurity`，且成功/错误路径统一输出 `X-UseTime`。
- `RequestSupport` 恢复读取并回显请求头 `X-TraceId`，`TraceId` 属性兼容 `X-TraceId` 与 `wln-trace-id`。
- 端点 JSON 响应补 `; charset=utf-8`；引擎端点错误/未授权响应保持明文 JSON，不再被 SKey 加密成 `text/plain`。
- Minimal API 引擎端点鉴权失败且未配置 `AuthFailedCallback` 时返回 401 `unauthorized`，不再因 `null` 转 `ApiReply` 抛异常而退化成 400 错误包络。
- `XCoreController.GetRequest` / `GetRequestSecurity` 以 `&&` 合并请求安全标记，派生类显式设置的 `RequestSecurity=false` 不再被重置为 `true`。
- Minimal API 引擎端点成功输出改走 `IContext.OutputSerialize<T>`，自定义 `IContext` 的序列化/加密行为与 MVC `EngineController` 一致。

### 其它

- 新增 `Wlniao.XCenter.md` / `Wlniao.Tasker.md`：仅作为老用户 AI 代码助手的兜底材料；包内技能已自包含，不再依赖这些文件。
- `Wlniao.Tasker` 继续依赖 `StackExchange.Redis 3.4.35`，本次不引入主版本/预发布升级。
- 四包版本及内部 `PackageReference` 统一升至 10.0.11；两份 `AGENTS.md`、五份手册与根 README 的版本基线同步，维护流程见 `AGENTS.md` §11。

## 10.0.10

修复 Redis 连接在 .NET 8 上的 `connect failed` 误报（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.10）。

### 修复

- **`connect failed` 误报**：`RedisClient` 连接超时不再使用带 `CancellationToken` 的 `Socket.ConnectAsync` 重载。该重载在 .NET 10 之前存在取消/完成竞态（dotnet/runtime#75889），可达的 Redis 也可能“连接成功但 `Socket.Connected == false`”，被误判为 `Redis connection configuration error: connect failed`。现改为独立计时任务 + 超时关闭 socket，超时语义与 3 秒常量不变。

### 其它

- 四包版本及内部 `PackageReference` 统一升至 10.0.10；文档版本基线同步。

## 10.0.9

Redis 失败日志节流与维护文档同步（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.9）。

### 行为变更

- **Redis 失败日志按类别节流**：`Caching.Redis.Get/Set/KeyDelete/KeyExists` 与 `RedisClient.Connect` 的 Error 日志同一类别在一个窗口内只输出一次，窗口默认 180 秒，可用 `WLN_REDIS_ERROR_LOG_INTERVAL`（秒，`<1` 或非法值回退默认 `180`）调整；被抑制的条数在窗口结束后首次输出时以 `(suppressed N similar messages)` 附带。首次失败仍立即输出；只影响日志频率，不改变连接重试与返回值语义。

### 其它

- 根目录 `AGENTS.md` 新增关键子目录速查与第 10 节开发经验（日志前缀定位、Redis 连接触发方式、本地包构建顺序等）。

## 10.0.8

NativeAOT / 裁剪场景 JSON 数据丢失修复与 API 收紧（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.8）。

### 破坏性变更

- **`TokenApi.Request`（XCenter）签名变更**
  - 原：`Request<T>(string apinode, string url, string token, object data, string traceid = "")`
  - 现：`Request<T>(string apinode, string url, string token, string dataJson, JsonTypeInfo<T> dataInfo, string traceid = "")`
  - `data` 不再支持运行时反射序列化，调用方需先自行序列化请求体，并传入响应载荷的源生成元数据。
  - 迁移示例：
    ```csharp
    var json = Json.Serialize(request, MyJsonContext.Default.RequestDto);
    var rlt = TokenApi.Request<ResultDto>("node", url, token, json, MyJsonContext.Default.ResultDto);
    ```
  - 与 `Wlniao.XServer.XApi.Request` 的用法保持一致；未在源生成上下文登记的类型在 AOT 下会失败，不再静默输出 `{}`。

### 行为变更

- **`XCenter.Context` 静态构造启用 `Json.StrictTrimDiagnostics = true`**：未登记类型的反射式序列化在 AOT / 裁剪下直接抛 `NotSupportedException`，不再静默丢数据；CoreCLR 下行为不变。
- **`Wlniao.Mvc.ResponseJson.Serialize` 自定义 options 分支**：反射禁用时必须命中 `options.TypeInfoResolver`，否则抛 `NotSupportedException`；反射可用时仍回退反射以保持选项语义。
- **`XAppController.OutputSerialize<T>` / `OutputMessage<T>`**：输出优先取源生成元数据（先 XCenter 上下文、再 XCore 上下文），AOT 下未登记类型快速失败。
- **`RedisClient` 增加连接超时**：TCP 连接超时固定为 3 秒（`public const int ConnectTimeoutSeconds`），解决 `Send/ReceiveTimeout` 不约束 `Connect` 导致的长时间阻塞；连接失败日志写入 `xcore` Topic。

### 修复

- **`get_xapp_by_domain` / `get_xapp_by_suite` 在 AOT 下返回空数据**：请求参数由匿名类型改为 `Dictionary<string, object>`，明文不再被序列化为 `{}`；响应反序列化优先使用 `Result<T>` 源生成元数据。
- **`ApiData<T>` / Tasker MQTT / `EmiController` / `EmiJsController`**：出站请求与响应中的匿名类型统一改为已登记的字典类型，避免 AOT 静默丢字段。
- **`AotCompatTest` 全局 `NoWarn` 移除**：IL2026 / IL3050 抑制收敛到两个故意演示反射风险的源文件，避免掩盖真实调用点。

### 其它

- `Wlniao.XCenter.JsonContext` 补登记 `Dictionary<string, object>`、`List<Dictionary<string, object>>` 及 `ApiResult<T>` 常用变体。
- 同步 `README.md` / `Reference/Wlniao/` / `Todo.md` 与回归测试至 10.0.8。

## 10.0.7

会话密钥属性与配置键改名（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.7）。

### 破坏性变更

- **`XCore.SessionEncryptKey` 改名为 `XCore.SessionSafeKey`**
  - 仅保留 `[Obsolete]` **属性别名** `SessionEncryptKey` 转发到新属性（`XCORE0008`，下个大版本移除），源码可暂不改但会收到编译警告。
  - **配置旧键 `SessionEncryptKey` 已失效**：只读配置 `SessionSafeKey`，不回退旧键；旧键未迁移时会静默走派生密钥，请改名配置。
  - 未配置时由 `WebNode` + 进程路径 + `WLN_CONNSTR_PWD` + `WLN_REDIS_PASS` 派生（`Md5Encryptor16`，16 位大写 hex；Redis 密码经 `GetEncrypt` 读取）。
  - **多实例部署建议显式配置同一 `SessionSafeKey`**；同环境、同 DB/Redis 密码的实例可得到相同派生值，环境差异会导致会话不通。

### 行为变更

- **`XCore.WebNode` 默认值由 `xcore` 改为进程名**（`Path.GetFileNameWithoutExtension(Environment.ProcessPath)`；`ProcessPath` 为 null 时仍回退 `xcore`）。影响 `ApiResult.node`、Loki `service_name` 等默认节点名；可用 `WLN_NODE` 显式指定。

### 其它

- 同步 `README.md` / `Reference/Wlniao/Wlniao.XCore.md` / `Todo.md` 与回归测试至 10.0.7。

## 10.0.6

限流扩展与 Redis 封禁存储（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.6）。

### 新增

- **`RateLimitControl` / `IRateLimitInspector` / `RedisRateLimitBanStore`**
  - 动态封禁与绝对解封时间（`Ban` / `SetUnbanAt` / `GetUnbanAt` / `Unban`），命中沿用 428 + `MessageTpl`
  - 响应后检查器与内置 `NotFoundScanInspector`：滑动窗口统计 404，`MaxTrackedClients` 严格容量上限，过期/超限惰性回收
  - `RedisRateLimitBanStore` 复用现有 `WLN_REDIS_*` 配置，不新增配置项；每条封禁为带 TTL 的 Redis String
  - 专项文档：`Reference/Wlniao/Wlniao.AspNetCore.RateLimit.md`

- **`Wlniao.Middleware.ClientIpResolver`**
  - 统一解析客户端 IP；未配置 `WLN_RATE_TRUSTED_PROXIES` 时保持历史行为，非空配置才启用信任策略
  - `XCoreController.ClientIP` 与 `Engine.Context.ClientIp` 共用该解析器

### 行为变更（历史兼容）

- **`WLN_RATE_TRUSTED_PROXIES` 未配置时恢复历史 XFF 行为**
  - 采信 `X-Forwarded-For` 的第一个有效 IP；这是为兼容既有项目刻意保留，不是默认安全策略
  - 仅配置非空时启用信任策略；显式 `*` 信任全部，具体 IP/CIDR 自右向左取第一个不可信跳；配置存在但全为非法项时仍 fail-closed
  - 反向代理部署应显式配置可信代理列表，不要把默认行为当安全边界

### 修复

- **`RedisClient.ResToBool`（XCore，公共行为变更）**
  - RESP 整数回复（`:1\r\n` / `:0\r\n`）此前一律判为 false，导致 `KeyExists` 对已存在键恒为 false、`KeyDelete` 成功删除也恒为 false（Redis 后端 `Cache.Exists` / `Cache.Del` 同样受影响）；现按整数值 > 0 判定为 true

- **`JsonContext.SerializerOptions` 编码器**（XCore）：改用 `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`，保留中文且嵌套 JSON 的引号输出为 `\"`
- **`ObserveAsync` 异常边界**：先记录熔断成功再执行检查器，并加外层异常兜底，避免观察逻辑影响已成功响应
- **`NotFoundScanInspector` 窗口增长**：`force` 路径 CAS 重试确保容量硬上限，过期窗口惰性回收

### 其它

- 拆分 `Reference/Wlniao/Wlniao.AspNetCore.RateLimit.md`，精简主手册；同步 `README.md` / `AGENTS.md` / CHANGELOG 至 10.0.6
- 新增限流扩展与条件跳过的 Redis 集成测试；`RedisResToBoolTests` 不纳入发布

## 10.0.5

安全审计修复与行为收紧（XCore / AspNetCore / XCenter / Tasker 同步升至 10.0.5）。

### 新增

- **`ApiSignGuard`（Wlniao.XCore）**
  - 双向时间窗校验 `|now - timestamp| ≤ 3600`（同时拒绝过期与超前时间戳）。
  - 请求签名常量时间比较；同一 `sign` 在时间窗内进程内只接受一次（重放返回 `208`）。
  - 响应完整性签名 `sign = SM3(data + token)`；`XApi`/`TokenApi` 客户端强制校验（失败 `108`）。
  - 出站请求日志不再落盘 `sign`（防日志成为可重放凭据副本）。

- **`RateLimitOptions.CircuitBreakerFallbackMaxRequests`（可选）**
  - 熔断打开期间的本地兜底配额；≤0 时自动取 `max(1, MaxRequests/4)`。
  - 配置项 `WLN_RATE_CB_FALLBACK_MAX`。熔断打开不再等同于「按正常配额放行」，也不再完全跳过限流。

- **`StringUtil.HasSensitiveWords` / `HasSensitiveWordsZhcn`**
  - 布尔判断入口，与同类型 `Is*` 风格一致；需要命中明细时仍用 `CheckSensitiveWords*`（返回 `ApiResult`）。

### 破坏性变更

- **`XApiController` / `TokenApiController` 请求校验收紧**
  - 时间戳改为双向窗口（超前时间戳也会被拒，错误码文案改为「请求时间戳超出允许窗口」）。
  - 新增重放拦截：同一 `sign` 窗口内重复返回 `code=208`。
  - 签名比较改为常量时间；校验失败不再把内部 `ex.Message` 原样回给客户端。
  - 响应报文新增 `sign` 字段；旧版客户端会忽略该字段，**新版客户端对接旧服务端会因缺少 `sign` 返回 `108`**——两端需同步升级。

- **`XCore.SessionEncryptKey` 未配置时改为进程级随机密钥**
  - 不再从 `WebNode`/`WebHost`/`ConnType`/`ConnName` 等可公开信息推导（原推导可离线复算）。
  - **多实例部署必须显式配置同一 `SessionEncryptKey`**，否则各实例会话互不相通；未配置时重启进程会使既有会话失效。
  - （10.0.7 起属性改名 `SessionSafeKey`，未配置时改为环境派生，见上文 10.0.7。）

- **`Engine.Context.InputDeserialize<T>`（SKey 非空）解密失败不再回退明文**
  - 原：解密得到空串时直接把原始 `Body` 当 JSON 解析（客户端发明文即可绕过加密）。
  - 现：解密失败或结果为空抛 `MessageException`（400），禁止明文回退。

- **限流空 clientKey 不再视为白名单**
  - `RemoteIpAddress` 为 null 时落到固定键 `unknown` 参与限流，而不是走白名单分支直接放行。

### 修复

- **`FileLoger.Topic` 按 `logLevel` 过滤文件写入**
  - 原文件写入无视级别，Debug 级敏感明文即使配置了 Information 仍会全部落盘；现文件与控制台一致按级别过滤。

- **`RedisClient.Set` 对 `expire ≤ 0` 的语义与 memory/file 对齐**
  - 原发裸 `SET`（永不过期）；现 `SET + EXPIRE 0`（立即过期），与 `Cache.Set(k,v,0)` 文档一致。

- **`Redis.Instance` 双检锁**、**`Lang` 读写锁**、**`Cache.UseRedis` 写锁**、**`FileCache` StreamWriter dispose**、**`XApi`/`ApiClient(Stream)` 的 HttpRequest/Response dispose**

- **`XStorage` 三处裸 `new HttpClient()` 改为 `HttpClientManager.SharedInstance`**

- **`SM4DecryptECBFromBase64` / `SM4DecryptCBCFromBase64` 固定按 Base64 解码**
  - 原经 `Helper.Decode` 自动判型，纯 hex 字符的 Base64 密文会被误按 Hex 解码。

- **`PathTool.Map` 相对路径归一化**
  - `GetFullPath` 后若逃逸出程序根目录则拒绝（返回根目录），防 `..` 穿越。

- **`Pattern.Regex.IsMatch(input, pattern)` 默认 2 秒匹配超时**（防 ReDoS）；带 timeout 的重载不变。

- **`StringUtil` HTML 截断三处 `string.Replace` 误当正则 → 改为 `Regex.Replace`**（原为 no-op）。

- **`SM2DecryptByPrivateKey` 密文前缀判断**：修正 `encText[0]/[1]` 逻辑错误与长度为 1 时的越界。

- **`RateLimitMiddleware` 熔断打开期间仍强制限流**（配额见 `CircuitBreakerFallbackMaxRequests`）；不再获得「诱发 5 次下游错误即无限流窗口」。

- **AOT 标注补齐**：`Reflection.GetPropertyValue`/`GetAttribute(MemberInfo,…)`/`GetAttributes(MemberInfo,…)` 补 `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`。

- **约定收敛**：产品代码 `DateTime.Now` 基本清零（计时改 `UtcNow`、业务时间改 `DateTools`）；裸 `int.Parse` 改 `Wlniao.Convert.ToInt`；关键路径空 `catch` 补 Debug 日志；`throw new Exception` 改具体类型。

- **`Config.Read` 磁盘 IO 移出锁外**，避免持锁读文件阻塞所有 `GetConfigs`。

### 其它

- `IsSafeSqlString` / `GetSafeSqlString` 标 `[Obsolete]`（字符黑名单不可作安全边界，请用参数化查询）。
- 无填充 RSA / SHA1 签名相关 API 标 `[Obsolete]`。
- 删除整文件被注释的死代码 `Pattern/FileExtentName.cs`；`DateTools.cs` 由 CR-only 单行规范为 CRLF 多行。
- 同步 Reference/Wlniao 文档至 10.0.5；新增回归测试（时间窗/重放/响应签名/SessionEncryptKey/Base64/HasSensitiveWords 等）。

### 历史未发布条目（并入本版）

- **`RateLimitOptions.TrustedProxies`（可选）**
  - 用途：限定哪些直连对端有权提供 `X-Forwarded-For`。此前该头被无条件采信，客户端只需每次伪造一个不同的值即可获得无限限流键、直接绕过限流。
  - 配置项 `WLN_RATE_TRUSTED_PROXIES`（逗号分隔），支持单个 IP、CIDR 网段（IPv4 / IPv6）与通配符 `*`。
  - **未配置时保持历史行为**：无条件采信 `X-Forwarded-For` 的第一个有效 IP（为兼容既有项目，此项不作为默认安全策略）；仅当配置非空时才启用下面的信任策略。
  - 配置后：直连对端不在白名单内时忽略该头，直接按对端地址限流；对端可信时**自右向左**回溯，取第一个不可信的跳作为客户端地址——防止可信代理「追加而不覆盖」时，攻击者预置的伪造最左项被采信。
  - 配置项存在、但没有任何一项能解析为合法 IP / CIDR 时 **fail-closed**（忽略该头并写告警日志），不退回「信任全部」，避免配置笔误反而放大风险。
  - 说明：`RateLimitMiddleware`、`XCoreController.ClientIP`、`Engine.Context.ClientIp` 已统一走 `ClientIpResolver`。

### 破坏性变更

- **`EngineController` 未认证响应的 HTTP 状态码统一为 401**
  - 影响：`Invoke(Func<IContext, Task<IActionResult>>, mustAuthentication: true)` 的未认证分支，HTTP 状态码由 `200` 变为 `401`；第二个重载（`Func<IContext, Task<object>>`）原本即为 `401`，本次统一。
  - 响应体格式不变：`{"code":401,"message":"unauthorized"}`，`code` 仍为 JSON **数字**。
  - 若客户端依赖「HTTP 200 + 业务码」判断未登录，需改为按 401 判断。

- **`EngineController` 异常响应消息在非开发环境泛化**
  - 影响：`catch` 分支原样回传 `e.Message`；现仅在 `XCore.IsDevTest` 为真时回传原始消息，否则统一返回「系统异常，稍后可尝试重新提交」。与 `ErrorHandling` 中间件行为一致，避免内部异常信息泄露。
  - **注意**：若有业务代码通过抛出异常向客户端传递提示文案，升级后将看不到该文案，需改为返回业务对象，或调用 `ErrorResult(code, message)` 显式指定文案。
  - 完整异常与堆栈仍写入错误日志。

### 修复

- **`DevProxy`**
  - WebSocket 分支原返回 `new Task<HttpResponseMessage>(null)`（从未启动的 Task），`await` 会永久挂起；现改为等待代理结束后返回。
  - `AcceptWebSocketAsync`、`ConnectAsync`、`SendAsync` 三处缺失的 `await` 已补齐；收发改为严格串行，修复缓冲区复用导致的数据错乱。
  - `HttpClient` 改为静态复用，避免每次请求新建实例造成套接字耗尽。
  - 出站请求显式回填 `Content-Length`，避免退化为 chunked 而不被部分下游接受。
  - 用 `NonDisposingStream` 包装请求体，修复 `HttpRequestMessage.Dispose` 连带释放 `HttpRequest.Body` 的问题。
- **`XCoreController`**
  - `TraceId` 由 `Guid.ToString().Replace('-', '\0')` 改为 `ToString("N")`，不再写入 NUL 控制字符（原实现会产生非法响应头）。
  - 新增 `ReadBodyAsync()`：`EnableBuffering` + 异步读取 + 回退流位置，修复 `GetPostString()` 在 Kestrel（`AllowSynchronousIO=false`）下必然抛异常的问题，并使请求体可被重复读取。
  - `PostRequest()` 的 `.Result` 改为 `GetAwaiter().GetResult()`，异常不再被 `AggregateException` 包装。
- **`EngineController`**
  - 错误响应改为 `JsonObject` 序列化，异常消息含引号、反斜杠、换行时不再破坏 JSON 报文。
  - 异常补充错误日志。
- **`Context`**
  - 请求体读取改为 `EnableBuffering` + 异步 + `finally` 回退位置，替换「读完为空再读同一流」的无效兜底。
  - **初始化幂等控制重做**：原以 `HeaderInput.Count > 0` 判断是否已初始化（请求无头时会重复解析全部内容）；改为私有状态位 `_initState`，并用 `Interlocked.CompareExchange` 抢占置位——本方法在多个 `await` 之后写状态，单纯「读布尔 + 赋值」无法保证并发下只执行一次（实测并发 32 次调用，旧写法会多次执行租户加载回调）。
  - 初始化失败时复位为「未初始化」并**同时恢复 `Continue = true`**。失败分支都会先把 `Continue` 置 `false` 再抛异常，若只复位状态位，重试会在 `if (!Continue)` 处静默早退，返回一个 `ConsumerId`/`SKey` 为空却被视为「已初始化」的 Context——这比直接报错更危险。
  - 流程拆分为 `InitAsync`（幂等控制 + 失败复位）+ `InitCoreAsync`（实际解析），避免幂等逻辑与业务解析混在一个方法里。
  - **两处 `if (!Continue)` 早退路径补上状态位复位**。状态位在方法入口已被抢占置 `1`，早退时若不复位，会留下一个 `ConsumerId`/`SKey` 为空却被视为「已初始化」的实例，后续调用永远跳过初始化。现统一为 `Interlocked.Exchange(ref _initState, 0)`，并固化不变量「状态非 0 ⇔ 完整初始化」。注意：`Continue` 在库内只有三处赋值且均紧接 `throw`（已由 `catch` 统一恢复），因此该早退仅在调用方或业务回调主动中断时触发。
  - 行为提示：初始化失败后在同一实例上重试会**完整重跑**一遍，`LoadConsumerInfo` / `SafetyCertification` 等业务回调会被再次调用；`HeaderInput`、`Query` 使用 `TryAdd`，不会重复写入。
  - `IsHttps`、`ClientIp` 增加 `Request` 为空保护。
- **`RateLimitMiddleware`**
  - 修复 `options` 传 `null` 时构造抛 `NullReferenceException`。
  - 三个只增不删的 `ConcurrentDictionary` 改为带容量与过期的 `MemoryCache`，消除内存泄漏。
  - **修复下游异常导致整条管道被执行两次**：原 `catch` 内再次调用 `_next`，下游抛异常时会重复执行。现限流判断阶段只产出「放行 / 拒绝」结论（布尔标志），`_next` 在方法内**唯一一次**调用且位于判断 `try` 之外，所有旁路路径（熔断打开、客户端白名单、黑色名单、`MaxRequests<=0`、路径白名单、常规路径）共用这一出口。
  - 下游异常不再被限流中间件吞掉，而是计入熔断失败后原样向上抛出（由 `ErrorHandling` 兜底响应）。
  - 限流状态读取改为取缓存中的唯一实例，收敛并发下 `GetOrCreate` 非原子导致的计数偏差（仍非严格原子，极端并发下限流略松，注释已说明）。
  - **缓存容量压力下的行为变更**：`MemoryCache` 超过 `SizeLimit` 时不会抛异常，而是压缩并淘汰条目（实测 `SizeLimit=100` 连续写入 5000 条，最终存活约 95 条），被淘汰的计数条目会从 0 重来，导致限流静默失效。现条目数达到容量 90% 即切换到容量固定的粗粒度分桶计数（128 桶，每桶每窗口按 `MaxRequests` 配额），存储异常与「写入即被淘汰」同样走该兜底，不再 fail-open。
    - 代价：降级期间同一桶内的客户端共享配额，可能出现误伤；正常规模下不会触发。站点活跃客户端接近 9000 时应调大 `CacheSizeLimit`。
  - 熔断器语义与历史行为保持一致（同时观察限流自身与下游处理），已在 `remarks` 中写明。
  - **修复黑名单判定顺位**：`BlackKeys` 语义为「封禁该标识」，此前因判定条件合并短路（`MaxRequests<=0 || IsWhitePath(...)` 前置），被拉黑的客户端在**限流未启用**或**命中路径白名单**时不再返回 428，封禁被绕过。现判定顺位固定为：客户端白名单 → **黑名单（428）** → 未启用限流 / 路径白名单（放行）→ 限流（熔断打开时用更严兜底配额，否则正常配额，超限 429）。
    - 与历史版本的唯一差异：熔断打开时黑名单**仍然生效**（旧代码会一并放行）。封禁不应依赖限流模块健康状态。
    - 同一标识同时出现在黑白名单时，仍以白名单为准（与历史行为一致）。
  - 响应 `Content-Type` 由非标准的 `text/json` 改为 `application/json`。
- **`ContainsKeyConstraint`**：`_keys` 由 `static` 改为实例 `readonly` 并复制入参，修复多实例互相覆盖。
- **`ErrorHandling`**：`X-Wlniao-Debug` 响应头仅在 `XCore.IsDevTest` 为真时输出，并截断至 200 字符、去除换行。

### 文档

- 修正 `WebService.cs` 文件头（文件名、适用环境）与 `Attributes.cs` 的过时注释；其余文件「适用环境」统一为 `.NET 8.0 / .NET 10.0`。
