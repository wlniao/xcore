# 变更记录

本文件只记录 XCore 的**破坏性变更**与**关键变更**。版本基线以 `Wlniao.XCore.csproj` 为准；其余改动见 git 提交说明。

## 10.0.12

### 破坏性变更

- `Wlniao.Http.Context.Path` 现在返回 URL 解码后的路径，原始串见新增的 `RawPath`；`Query` 保留第一个 `?` 之后的原始串，解析结果见 `QueryParams`。
- `Wlniao.Http.Context.ContentType` 设为 `null`/空串时恢复默认 `text/plain; charset=utf-8`（此前变为 `application/json; charset=utf-8`）。
- `Wlniao.Http` 处理器抛异常时返回 `500 Internal Server Error`，不再以 `200` 输出异常消息；并发槽位改为实例级，超出上限时排队，超时返回 `503`。

### 关键变更

- `DbConnectInfo` 新增 PostgreSQL 支持：`WLN_CONNSTR_PGSQL` 与 `WLN_CONNSTR_TYPE=pgsql`（兼容 `postgresql`）；也可由 `PGSQL_HOST`/`PGSQL_PORT`（默认 `5432`）/`PGSQL_NAME`/`PGSQL_UID`/`PGSQL_PWD`/`PGSQL_SSL`（默认 `prefer`）拼装，账号密码经 `GetEncrypt` 读取。
- `Wlniao.Http` 请求体改为字节优先（`Context.RequestBytes`），任意方法均解析 body；新增 `Headers`/`GetHeader()`、`QueryParams`，支持 chunked 解码、自定义 `ResponseHeaders` 与 `Stop()` 优雅停机。上限与并发可通过 `WLN_HTTP_MAX_REQUEST_SIZE`、`WLN_HTTP_MAX_CONNECTIONS`、`WLN_HTTP_QUEUE_WAIT_MS` 调整。
- 仓库收敛为单一 XCore 包，移除不再维护的附属包及其文档。

## 10.0.10

### 关键变更

- 修复 Redis 连接可达时误报 `connect failed`：`RedisClient` 不再使用带 `CancellationToken` 的 `Socket.ConnectAsync` 重载，改用独立计时任务，3 秒连接超时语义不变。

## 10.0.9

### 关键变更

- Redis 失败日志按类别节流：同一类别默认 180 秒只输出一次，可用 `WLN_REDIS_ERROR_LOG_INTERVAL`（秒）调整；只影响日志频率，不改变连接重试与返回值语义。

## 10.0.8

### 破坏性变更

- `XServer.XApi.Request<T>` 签名由 `object data` 改为预序列化的 `dataJson` + `JsonTypeInfo<T>`；调用方需自行序列化请求体并传入响应载荷的源生成元数据，未登记类型在 AOT 下不再静默输出 `{}`。

### 关键变更

- `RedisClient` TCP 连接超时固定为 3 秒，避免 `Send/ReceiveTimeout` 不约束 `Connect` 导致的长时间阻塞。
- AOT 冒烟工程移除全局 `NoWarn=IL2026;IL3050`，抑制收敛到故意演示反射风险的两个源文件。

## 10.0.7

### 破坏性变更

- `XCore.SessionEncryptKey` 改名为 `XCore.SessionSafeKey`：仅保留 `[Obsolete]` 属性别名转发（`XCORE0008`），配置旧键 `SessionEncryptKey` 已失效，只读 `SessionSafeKey`；未配置时由 `WebNode` + 进程路径 + DB/Redis 密码派生（16 位 hex），多实例部署须显式配置同一值。
- `XCore.WebNode` 默认值由 `xcore` 改为进程名（`ProcessPath` 为 null 时仍回退 `xcore`），影响 `ApiResult.node` 等默认节点名。

## 10.0.6

### 关键变更

- 修复 `RedisClient.ResToBool`：RESP 整数回复按整数值判定，此前 `KeyExists`/`KeyDelete` 恒为 false。
- `JsonContext.SerializerOptions` 改用 `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`，保留中文且嵌套 JSON 引号正常输出。

## 10.0.5

### 破坏性变更

- 会话密钥未配置时改为进程级随机密钥，不再从公开信息推导；多实例部署必须显式配置同一值。
- `SM4DecryptECBFromBase64` / `SM4DecryptCBCFromBase64` 固定按 Base64 解码，纯 hex 字符的 Base64 密文不再被误按 Hex 解码。

### 关键变更

- 新增 `ApiSignGuard`：时间戳双向时间窗、常量时间签名比较与重放拦截；请求日志不落盘 `sign`。
- `RedisClient.Set` 对 `expire ≤ 0` 与 memory/file 对齐（立即过期）；`FileLoger.Topic` 按日志级别过滤文件写入。
- `PathTool.Map` 防 `..` 穿越；`Pattern.Regex.IsMatch` 默认 2 秒匹配超时（防 ReDoS）。
- `IsSafeSqlString` / `GetSafeSqlString` 与无填充 RSA / SHA1 签名相关 API 标记 `[Obsolete]`。

## 10.0.0 及更早

- 基础框架能力建设：配置、日志、加密（SM2/SM3/SM4）、缓存、HTTP 客户端、DNS、日期与字符串工具；版本迭代至 10.0.0。
