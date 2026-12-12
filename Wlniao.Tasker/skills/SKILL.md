---
name: wlniao-tasker
description: 使用 Wlniao.Tasker 的 Redis 常驻循环、MQTT 接入，以及与 XCore 内部日志节流的边界时必须遵守的语义区分和停机约定。
metadata:
  version: 10.0.11
---

# Wlniao.Tasker

依赖 `Wlniao.XCore`、`MQTTnet 5.2.0.1603`、`StackExchange.Redis 3.4.35`，目标 `net8.0` / `net10.0`。开启 Trim/AOT 分析器但未声明 `IsAotCompatible`。未列重载、`Trigger()` / `Subscribe()` / `Mqtt.Start` 的正式签名以源码或包内 XML 注释为准。

## MUST

1. `Wlniao.Tasker/Redis.cs` 的 `Trigger()` / `Subscribe()` 才是常驻循环：`Task.Run` + `Task.Delay`，`nextconnect` 1 秒节流。常驻逻辑只建立一次，不要另起 `Timer` 轮询。
2. `Caching.Redis` 是懒创建 + 每次调用按需重试；失败后 `_instance` 仍保留，**没有定时器后台重连**。看到 `connect failed` 先按日志前缀确定调用方，不要把 Tasker 常驻任务误判为 `Caching.Redis` 断连。
3. XCore `Caching.Redis` 的失败日志由内部 `RedisErrorLog`（`internal static class`，按 `Caching.Redis.Get` / `RedisClient.Connect` 等 key 限频）节流；**包消费者不能调用 `RedisErrorLog.Topic`**。业务侧按自身需要记录日志，不要把它当对外 API。
4. `WLN_REDIS_ERROR_LOG_INTERVAL`（秒，默认 `180`）由 XCore 的 `RedisErrorLog` 读取，只约束 `Caching.Redis` 的失败日志；Tasker 的 `Trigger()` / `Subscribe()` 常驻循环不读取该键。`<1` 或非法值回退默认，节流只影响日志，不改重试与返回值语义。
5. `MQTTnet` 由本包引入，业务侧不要重复引入冲突版本。`Mqtt.Start` 当前是无限循环且无 `CancellationToken`；优雅停机需自行处理或等待后续版本。

## 快速上手

```bash
# 仅约束 XCore Caching.Redis 的失败日志节流，Tasker 常驻循环不读取
WLN_REDIS_ERROR_LOG_INTERVAL=300
```

```csharp
// 常驻订阅/触发只在启动时建立一次：Trigger() / Subscribe()
// 不要：new Timer(_ => { /* Redis 轮询 */ }, null, 0, 1000);
// 不要：RedisErrorLog.Topic(...) —— XCore 内部 internal 类型，包外无法编译
```

## 配置键与默认值

| 键 | 默认 |
|---|---|
| `WLN_REDIS_ERROR_LOG_INTERVAL` | `180` 秒；`<1` / 非法回退 `180`；仅 XCore `Caching.Redis` 读取，Tasker 常驻循环不读取 |

## 反例 → 正例

| 错误 | 正确 |
|---|---|
| 自建 `Timer` 轮询 Redis | 用 `Trigger()` / `Subscribe()` 常驻循环 |
| 业务侧调用 `RedisErrorLog.Topic(...)` 做日志节流 | 它是 XCore 内部 `internal` 类型，包外不可调用；按需要自行记录日志 |
| 把 Tasker 的 `connect failed` 当成 `Caching.Redis` 断连 | 先看日志前缀与调用归属 |
| 业务侧另引 MQTTnet 冲突版本 | 复用 Tasker 引入的版本 |
| 假设 `Mqtt.Start` 可取消 | 自行处理无 `CancellationToken` 的停机路径 |

## 自检

- [ ] 常驻逻辑是否只在 `Trigger()` / `Subscribe()`，没有另起 `Timer`？
- [ ] 是否避免在业务侧调用 XCore 内部 `RedisErrorLog`（internal）？
- [ ] 是否按日志前缀区分 Tasker 与 `Caching.Redis` 的连接失败？
- [ ] MQTT 停机路径是否处理了 `CancellationToken` 缺失？
