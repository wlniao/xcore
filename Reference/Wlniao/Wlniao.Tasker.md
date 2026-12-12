# Wlniao.Tasker · API 参考手册

> 参考手册，不是 `AGENTS.md`。执行约定见项目根 `AGENTS.md`；通用缓存与 Redis 约定见 `Wlniao.XCore.md`。
> 新项目优先用 `dotnet-inspect` 发现 NuGet 包内的 `wlniao-tasker` 技能（名称/版本/简介/路径），再用 `dotnet-package-skills install` 入仓；本文仅给无法使用包内技能的老工具兜底。
> 依据源码版本 **10.0.11**（`dotnet list package --include-transitive` 可核对实际引用版本）。
> 签名以源码与包内 XML 注释为准；本包公开 API 较少，未列出的重载请读源码。

## 0. 包与兼容边界

- 依赖 `Wlniao.XCore`、`MQTTnet 5.2.0.1603`、`StackExchange.Redis 3.4.35`；目标 `net8.0` / `net10.0`。
- 包开启 `EnableTrimAnalyzer` / `EnableAotAnalyzer`，未声明 `IsAotCompatible`。

## 1. Redis：常驻循环与懒连接的区别

- `Wlniao.Tasker/Redis.cs` 的 `Trigger()` / `Subscribe()` 才是常驻循环：`Task.Run` + `Task.Delay`，`nextconnect` 1 秒节流。
- `Caching.Redis` 是懒创建 + 每次调用按需重试，失败后 `_instance` 仍保留，**没有定时器后台重连**。
- 日志前缀是归属线索；看到 `connect failed` 时先确定日志来自哪个调用方，不要混为一谈。

## 2. Redis 失败日志节流（XCore 内部行为）

- XCore `Caching.Redis` 的失败日志由内部 `RedisErrorLog`（`internal static class`，`Wlniao.XCore/Net/RedisClient.cs`）按 `Caching.Redis.Get` / `RedisClient.Connect` 等 key 限频，默认 180 秒。
- `RedisErrorLog.Topic` **不是对外 API**：包消费者无法编译对它的调用；业务侧按自身需要记录日志。
- Tasker 的 `Trigger()` / `Subscribe()` 常驻循环用 `Loger.Topic("Tasker", ...)` / `Loger.Warn` 记录，不经该节流。
- 配置键 `WLN_REDIS_ERROR_LOG_INTERVAL`（秒，`<1` 或非法值回退默认 `180`）只被 XCore `Caching.Redis` 读取；节流只影响日志，不改重试与返回值语义。

## 3. MQTT

- `MQTTnet` 由本包引入，业务侧不要重复引入冲突版本。
- `Mqtt.Start` 当前是无限循环且无 `CancellationToken`（见根目录 `Todo.md`），优雅停机需自行处理或等待后续版本。
- 客户端创建与订阅的具体签名读源码和包内 XML 注释。

## 4. 反例 → 正例

| 常见写法 | 正确写法 | 后果 |
|---|---|---|
| 自建 `Timer` 轮询 Redis | 用 `Trigger()` / `Subscribe()` | 重复连接，节流失效 |
| 业务侧调用 `RedisErrorLog.Topic(...)` | 它是 XCore 内部 `internal` 类型，不可调用；按需自行记录日志 | 包外编译失败 |
| 把 Tasker 的 `connect failed` 当成 `Caching.Redis` 断连 | 先看日志前缀与调用归属 | 误判故障点 |

## 5. 配置项速查（本包新增）

本包未新增独立配置键。`WLN_REDIS_ERROR_LOG_INTERVAL` 属 XCore `Caching.Redis` 失败日志节流，默认 `180` 秒（`<1` / 非法回退 `180`），Tasker 常驻循环不读取。

## 6. 提交前自检

- [ ] 常驻逻辑只在 `Trigger()` / `Subscribe()`，没有另起 `Timer`？
- [ ] 业务侧是否没有调用 XCore 内部 `RedisErrorLog`（internal）？
- [ ] MQTT 停机路径已自行处理 `CancellationToken` 缺失？
