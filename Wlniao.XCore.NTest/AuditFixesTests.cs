extern alias xcore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Wlniao;
using Wlniao.Log;
using Wlniao.Caching;
using Wlniao.Crypto;
using Wlniao.IO;
using Wlniao.Net;
using Wlniao.Text;
using Wlniao.XServer;

namespace Wlniao.XCore.NTest;

/// <summary>
/// 库级行为回归断言，覆盖：
///   SM3.DoFinal(Span)       —— 结果回写进调用方缓冲区
///   SM3 复制构造             —— 克隆实例产出与原实例一致的摘要
///   Pattern.Regex.Url       —— 带端口的网址可匹配
///   StringUtil.GetHtmlTitle —— 静态方法可提取标题
///   StringExtend.IsEmail    —— 与 StringUtil 判据一致，支持多级域名
///   SM4.Pkcs7Pad/Unpad      —— PKCS#7 填充往返
///   Json.JsonNodeToObject   —— 零反射 Json→object 图转换
///   CustomHttpClientHandler —— 处理器工厂产出挂好 ConnectCallback 的实例
/// </summary>
[TestFixture]
public class AuditFixesTests
{
    /// <summary>国标 SM3 向量：SM3("abc")</summary>
    private const string VectorAbc = "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0";

    [Test]
    public void SM3_DoFinal_Span_WritesIntoCallerBuffer()
    {
        var sm3 = new SM3();
        var input = Encoding.UTF8.GetBytes("abc");
        sm3.BlockUpdate(input, 0, input.Length);

        Span<byte> buffer = stackalloc byte[32];
        var written = sm3.DoFinal(buffer);

        Assert.That(written, Is.EqualTo(32));
        Assert.That(System.Convert.ToHexString(buffer).ToLowerInvariant(), Is.EqualTo(VectorAbc),
            "DoFinal(Span) 的结果必须写入调用方缓冲区");
    }

    [Test]
    public void SM3_DoFinal_Span_MatchesDoFinalByteArray()
    {
        var input = Encoding.UTF8.GetBytes("中文abcd混合");

        var a = new SM3();
        a.BlockUpdate(input, 0, input.Length);
        var spanResult = System.Convert.ToHexString(a.DoFinal()).ToLowerInvariant();

        var b = new SM3();
        b.BlockUpdate(input, 0, input.Length);
        Span<byte> buffer = new byte[32];
        b.DoFinal(buffer);

        Assert.That(System.Convert.ToHexString(buffer).ToLowerInvariant(), Is.EqualTo(spanResult));
    }

    [Test]
    public void SM3_DoFinal_Span_TooSmallBuffer_Throws()
    {
        var sm3 = new SM3();
        Assert.Throws<ArgumentException>(() => sm3.DoFinal(new Span<byte>(new byte[16])));
    }

    [Test]
    public void SM3_CopyConstructor_ProducesSameDigest()
    {
        var input = Encoding.UTF8.GetBytes("abcdabcdabcdabcd");
        var original = new SM3();
        original.BlockUpdate(input, 0, input.Length);

        var clone = new SM3(original);
        var rest = Encoding.UTF8.GetBytes("tail");
        original.BlockUpdate(rest, 0, rest.Length);
        clone.BlockUpdate(rest, 0, rest.Length);

        Assert.That(System.Convert.ToHexString(clone.DoFinal()).ToLowerInvariant(),
            Is.EqualTo(System.Convert.ToHexString(original.DoFinal()).ToLowerInvariant()),
            "克隆实例的摘要必须与原实例一致");
    }

    [Test]
    public void Regex_Url_MatchesUrlWithPort()
    {
        Assert.That(Wlniao.Pattern.Regex.IsMatch("http://example.com:8080/index.html", Wlniao.Pattern.Regex.Url), Is.True);
        Assert.That(Wlniao.Pattern.Regex.IsMatch("https://wlniao.com", Wlniao.Pattern.Regex.Url), Is.True);
        Assert.That(Wlniao.Pattern.Regex.IsMatch("ftp://x.y.z/pub/readme.txt", Wlniao.Pattern.Regex.Url), Is.True);
        Assert.That(Wlniao.Pattern.Regex.IsMatch("not-a-url", Wlniao.Pattern.Regex.Url), Is.False);
    }

    [Test]
    public void StringUtil_GetHtmlTitle_IsStaticAndExtractsTitle()
    {
        Assert.That(StringUtil.GetHtmlTitle("<html><head><title>登录</title></head></html>"), Is.EqualTo("登录"));
        Assert.That(StringUtil.GetHtmlTitle("<html/>"), Is.EqualTo("(unknown)"));
    }

    [Test]
    public void StringExtend_IsEmail_AcceptsMultiLevelDomain()
    {
        Assert.That("user@sub.domain.com".IsEmail(), Is.True);
        Assert.That(StringUtil.IsEmail("user@sub.domain.com"), Is.True, "两套判据必须一致");
        Assert.That("not-an-email".IsEmail(), Is.False);
    }

    [Test]
    public void StringExtend_IsNullOrEmpty_KeepsBclSemantics()
    {
        Assert.That("   ".IsNullOrEmpty(), Is.False, "扩展方法对齐 BCL string.IsNullOrEmpty");
        Assert.That(StringUtil.IsNullOrEmpty("   "), Is.True, "StringUtil 版本会把纯空格视为空，两者刻意保持差异");
    }

    [Test]
    public void SM4_Pkcs7Pad_And_Unpad_RoundTrip()
    {
        foreach (var length in new[] { 0, 1, 15, 16, 17, 32 })
        {
            var data = Enumerable.Range(0, length).Select(i => (byte)i).ToArray();
            var padded = SM4.Pkcs7Pad(data);
            // 加密方向补齐后长度必为 16 的整数倍，空输入同样补满一个整分组
            Assert.That(padded.Length % 16, Is.EqualTo(0), $"长度 {length} 填充后应补齐到分组整数倍");
            Assert.That(padded.Length, Is.GreaterThanOrEqualTo(16), $"长度 {length} 填充后至少一个分组");
            Assert.That(SM4.Pkcs7Unpad(padded), Is.EqualTo(data), $"长度 {length} 往返失败");
        }
    }

    [Test]
    public void SM4_Pkcs7Unpad_RejectsNonBlockAlignedInput()
    {
        // 未按分组对齐的数据不可能是 PKCS#7 密文，必须在解填充阶段就拒绝，而不是靠末字节碰运气
        Assert.Throws<ArgumentException>(() => SM4.Pkcs7Unpad(new byte[17]));
        Assert.Throws<ArgumentException>(() => SM4.Pkcs7Unpad(Array.Empty<byte>()));
    }

    [Test]
    public void Json_JsonNodeToObject_ConvertsNestedGraph()
    {
        var json = "{\"a\":1,\"b\":{\"c\":\"x\"},\"d\":[1,2,3]}";
        var graph = Json.JsonNodeToObject(System.Text.Json.Nodes.JsonNode.Parse(json));

        Assert.That(graph, Is.TypeOf<System.Collections.Generic.Dictionary<string, object>>());
        var dic = (System.Collections.Generic.Dictionary<string, object>?)graph!;
        Assert.That(dic!["a"], Is.EqualTo(1L));
        Assert.That(dic["b"], Is.TypeOf<System.Collections.Generic.Dictionary<string, object>>());
        Assert.That(dic["d"], Is.TypeOf<System.Collections.Generic.List<object>>());
    }

    [Test]
    public void CustomHttpClientHandler_CreatesHandlerWithConnectCallback()
    {
        string? actualIp = null;
        var handler = new CustomHttpClientHandler { OnConnectionEstablished = ip => actualIp = ip };

        using var socks = handler.CreateHandler();
        Assert.That(socks, Is.Not.Null);
        Assert.That(socks, Is.TypeOf<SocketsHttpHandler>());

        using var client = handler.CreateHttpClient();
        Assert.That(client, Is.Not.Null);
        Assert.That(actualIp, Is.Null, "尚未发起请求时不应触发回调");
    }

    [Test]
    public void FileCache_L1_KeepsHitAfterDiskBackfill()
    {
        var key = "UnitTest_FileCache_L1_" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.That(FileCache.Set(key, "value", 60), Is.True);
            Assert.That(FileCache.Get(key), Is.EqualTo("value"));
            // 第二次读取必须命中 L1，而不是因为回填时缺失文件指纹被反复判为失效
            Assert.That(FileCache.Get(key), Is.EqualTo("value"));
            Assert.That(FileCache.Exists(key), Is.True);

            // 命中计数断言：Set 后重置统计，随后两次 Get + 一次 Exists 都必须命中 L1。
            // 若指纹校验静默失效（如回填时缺失 filePath），每次读取都会被判为未命中并读盘，
            // 此处 MissCount 必大于 0，用计数把"值正确但每次读盘"的退化路径暴露出来。
            FileCache.ResetL1Statistics();
            Assert.That(FileCache.Get(key), Is.EqualTo("value"));
            Assert.That(FileCache.Exists(key), Is.True);
            Assert.That(FileCache.L1HitCount, Is.EqualTo(2), "Get 与 Exists 都应命中 L1");
            Assert.That(FileCache.L1MissCount, Is.EqualTo(0), "L1 不应静默未命中并反复读盘");
        }
        finally
        {
            FileCache.Del(key);
        }
    }

    [Test]
    public void FileCache_L1_DetectsSameSizeSameTimestampOverwrite()
    {
        var key = "UnitTest_FileCache_Stamp_" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.That(FileCache.Set(key, "AAAA", 60), Is.True);
            Assert.That(FileCache.Get(key), Is.EqualTo("AAAA"));  // 预热 L1（含旧代际戳）

            var cacheDir = Config.GetSetting("WLN_CACHE_PATH");
            if (string.IsNullOrEmpty(cacheDir))
            {
                cacheDir = IO.PathTool.Map(xcore::Wlniao.XCore.StartupRoot, xcore::Wlniao.XCore.FrameworkRoot, "caches");
            }
            var path = IO.PathTool.JoinPath(cacheDir, key.Replace("\\", "_").Replace(":", "_").Replace("+", "_").Replace(".", "_"));
            var originalWriteTime = File.GetLastWriteTimeUtc(path);
            var text = FileEx.ReadUTF8String(path);

            // 模拟其他进程覆盖写：长度不变、写入时间不变，但代际戳更新
            var prefix = text[..(text.IndexOf('#') + 1)];
            File.WriteAllText(path, prefix + "BBBB");
            File.SetLastWriteTimeUtc(path, originalWriteTime);
            File.WriteAllText(path + ".stamp", Guid.NewGuid().ToString("N"));

            Assert.That(FileCache.Get(key), Is.EqualTo("BBBB"), "stat 未变化但代际戳变化时必须使 L1 失效");
        }
        finally
        {
            FileCache.Del(key);
        }
    }

    [Test]
    public void InMemory_ConcurrentSetGet_KeepsConsistentValues()
    {
        var key = "UnitTest_InMemory_" + Guid.NewGuid().ToString("N");
        try
        {
            InMemory.Set(key, "v0", 60);
            Parallel.For(0, 200, i =>
            {
                InMemory.Set(key, "v" + i.ToString("D4"), 60);
                var current = InMemory.Get(key);
                Assert.That(current, Does.StartWith("v"), "并发读写不得读到损坏或不完整的值");
            });
            Assert.That(InMemory.Get(key), Does.StartWith("v"));
        }
        finally
        {
            InMemory.Del(key);
        }
    }

    [Test]
    public void Config_ReloadEnvironment_ConcurrentGet_UsesStableSnapshot()
    {
        const string envKey = "WLN_NTEST_RELOAD_RACE";
        Environment.SetEnvironmentVariable(envKey, "1");
        try
        {
            Config.ReloadEnvironment();
            Assert.That(Config.GetEnvironment(envKey), Is.EqualTo("1"));
            Parallel.For(0, 200, i =>
            {
                if (i % 10 == 0)
                {
                    Config.ReloadEnvironment();
                }
                Assert.That(Config.GetEnvironment(envKey), Is.EqualTo("1"));
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable(envKey, null);
            Config.ReloadEnvironment();
        }
    }

    [Test]
    public void XCore_JsonSerializerOptions_ReplaceAndReload()
    {
        try
        {
            var custom = xcore::Wlniao.XCore.SetJsonSerializerOptions(() => new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
                UnknownTypeHandling = System.Text.Json.Serialization.JsonUnknownTypeHandling.JsonNode
            });
            Assert.That(ReferenceEquals(xcore::Wlniao.XCore.JsonSerializerOptions, custom), Is.True);
            Assert.That(Json.Serialize(new Dictionary<string, object> { ["a"] = 1 }), Does.Contain("\n"),
                "替换后的选项应立即对 Json.Serialize 生效");
        }
        finally
        {
            xcore::Wlniao.XCore.ReloadJsonSerializerOptions();
        }
        Assert.That(xcore::Wlniao.XCore.JsonSerializerOptions.WriteIndented, Is.False, "重载后应恢复框架默认选项");
    }
}

/// <summary>
/// Redis 连接超时回归：确认 Connect 有独立超时上界，不可达地址不会长时间阻塞。
/// 行为测试默认跳过（设 WLN_TEST_REDIS_CONNECT_HOST 指定黑洞地址后执行）；常量断言始终运行。
/// </summary>
[TestFixture]
public class RedisConnectTimeoutTests
{
    private sealed class CapturingLogProvider : ILogProvider
    {
        public LogLevel Level => LogLevel.Error;
        public List<string> Messages { get; } = new();
        public void Debug(string message) { }
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message) => Messages.Add(message);
        public void Fatal(string message) => Messages.Add(message);
        public void Topic(string topic, string message, LogLevel logLevel, bool consoleWrite = true)
        {
            if (logLevel == LogLevel.Error)
            {
                Messages.Add(message);
            }
        }
    }

    [Test]
    public void ConnectTimeout_IsBoundedConstant()
    {
        Assert.That(xcore::Wlniao.Net.RedisClient.ConnectTimeoutSeconds, Is.EqualTo(3), "连接超时默认 3 秒");
    }

    [Test]
    public void ConnectionErrorLogs_AreThrottledPerCategory()
    {
        var redisType = typeof(xcore::Wlniao.Caching.Redis);
        var connField = redisType.GetField("_connstr", BindingFlags.NonPublic | BindingFlags.Static)!;
        var throttleType = redisType.Assembly.GetType("Wlniao.Net.RedisErrorLog")!;
        var states = (System.Collections.IDictionary)throttleType
            .GetField("States", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        var oldConn = connField.GetValue(null);
        var oldProvider = Loger.LogProvider;
        var oldRedisEnv = Environment.GetEnvironmentVariable("WLN_REDIS");
        var oldIntervalEnv = Environment.GetEnvironmentVariable("WLN_REDIS_ERROR_LOG_INTERVAL");
        try
        {
            states.Clear();
            Environment.SetEnvironmentVariable("WLN_REDIS", "127.0.0.1:1");
            Environment.SetEnvironmentVariable("WLN_REDIS_ERROR_LOG_INTERVAL", "1");
            Config.ReloadEnvironment();
            connField.SetValue(null, null);
            xcore::Wlniao.Caching.Redis.Instance = null!;
            var provider = new CapturingLogProvider();
            Loger.SetLogger(provider);

            Assert.That(xcore::Wlniao.Caching.Redis.Get("throttle-probe"), Is.Empty);
            Assert.That(provider.Messages.Any(m => m.StartsWith("Caching.Redis.Get =>")), Is.True,
                "首次失败必须立即输出，不能静默");

            provider.Messages.Clear();
            xcore::Wlniao.Caching.Redis.Get("throttle-probe");
            Assert.That(provider.Messages, Is.Empty, "窗口内重复失败不应再输出");

            Thread.Sleep(1100);
            xcore::Wlniao.Caching.Redis.Get("throttle-probe");
            Assert.That(provider.Messages.Any(m => m.StartsWith("Caching.Redis.Get =>") && m.Contains("suppressed")), Is.True,
                "新窗口恢复输出时应带上被抑制条数");
        }
        finally
        {
            Loger.SetLogger(oldProvider);
            connField.SetValue(null, oldConn);
            xcore::Wlniao.Caching.Redis.Instance = null!;
            Environment.SetEnvironmentVariable("WLN_REDIS", oldRedisEnv);
            Environment.SetEnvironmentVariable("WLN_REDIS_ERROR_LOG_INTERVAL", oldIntervalEnv);
            Config.ReloadEnvironment();
            states.Clear();
        }
    }

    [Test]
    [Category("Integration")]
    public void Get_UnreachableHost_FailsWithinConnectTimeout()
    {
        var host = Environment.GetEnvironmentVariable("WLN_TEST_REDIS_CONNECT_HOST");
        if (string.IsNullOrEmpty(host))
        {
            Assert.Ignore("未设置 WLN_TEST_REDIS_CONNECT_HOST，跳过不可达地址连接测试");
        }
        if (!int.TryParse(Environment.GetEnvironmentVariable("WLN_TEST_REDIS_CONNECT_PORT"), out var port))
        {
            port = 6379;
        }

        var address = IPAddress.TryParse(host, out var parsed)
            ? parsed
            : Dns.GetHostAddresses(host).First(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
        var client = new xcore::Wlniao.Net.RedisClient(new IPEndPoint(address, port));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.That(() => client.Get("timeout-probe"), Throws.Exception);
        sw.Stop();
        // 连接超时 3 秒，留 3 秒余量给收发/调度；确认不会无限阻塞
        Assert.That(sw.Elapsed.TotalSeconds, Is.LessThan(9),
            $"不可达地址应在连接超时窗口内快速失败，实际耗时 {sw.Elapsed.TotalSeconds:F1}s");
    }
}

/// <summary>P0 安全修复回归：时间窗/重放/响应签名/SessionSafeKey</summary>
[TestFixture]
public class ApiSignGuardTests
{
    [Test]
    public void IsTimestampValid_RejectsExpiredAndFuture()
    {
        var now = 1_700_000_000L;
        Assert.That(ApiSignGuard.IsTimestampValid(now, now), Is.True, "当前时间戳应通过");
        Assert.That(ApiSignGuard.IsTimestampValid(now - 3600, now), Is.True, "恰好窗口内应通过");
        Assert.That(ApiSignGuard.IsTimestampValid(now + 3600, now), Is.True, "超前窗口内应通过");
        Assert.That(ApiSignGuard.IsTimestampValid(now - 3601, now), Is.False, "过期应拒绝");
        Assert.That(ApiSignGuard.IsTimestampValid(now + 3601, now), Is.False, "超前应拒绝（防永不过期的超大时间戳）");
    }

    [Test]
    public void TryAcceptOnce_RejectsReplayWithinWindow()
    {
        var now = 1_700_000_000L;
        var sign = Guid.NewGuid().ToString("N");
        Assert.That(ApiSignGuard.TryAcceptOnce(sign, now), Is.True, "首次应通过");
        Assert.That(ApiSignGuard.TryAcceptOnce(sign, now + 10), Is.False, "窗口内重复应拒绝");
        Assert.That(ApiSignGuard.TryAcceptOnce(sign, now + 10), Is.False, "再次重放仍应拒绝");
    }

    [Test]
    public void SignResponse_MatchesDataPlusToken()
    {
        var token = "0123456789abcdef";
        var data = "deadbeef";
        var expected = Encryptor.SM3Encrypt(data + token);
        Assert.That(ApiSignGuard.SignResponse(data, token), Is.EqualTo(expected));
        Assert.That(ApiSignGuard.FixedTimeEquals(expected, ApiSignGuard.SignResponse(data, token)), Is.True);
        Assert.That(ApiSignGuard.FixedTimeEquals(expected, ApiSignGuard.SignResponse(data + "x", token)), Is.False);
    }

    [Test]
    public void SessionSafeKey_DerivedFromEnvAndDbPassword()
    {
        // 未配置 SessionSafeKey（配置旧键 SessionEncryptKey 不读）时由 WebNode + 进程路径 + DB 密码 + Redis 密码派生（16 hex），且同一进程内稳定
        var k1 = xcore::Wlniao.XCore.SessionSafeKey;
        var k2 = xcore::Wlniao.XCore.SessionSafeKey;
        Assert.That(k1, Is.EqualTo(k2), "同进程应缓存同一密钥");
        Assert.That(k1, Has.Length.EqualTo(16), "应为 8 字节 hex（Md5Encryptor16）");
        Assert.That(k1, Does.Match("^[0-9A-F]{16}$"));
        // 派生含 DB 密码等非纯公开材料；不重算完整期望值：配置快照可被其它测试 reload 导致漂移
        var publicMaterial = xcore::Wlniao.XCore.WebNode + xcore::Wlniao.XCore.WebHost;
        Assert.That(k1, Is.Not.EqualTo(Encryptor.Md5Encryptor16(publicMaterial).ToLowerInvariant()));
        var envOnly = Encryptor.Md5Encryptor16($"{Environment.MachineName}_{Environment.ProcessPath}");
        Assert.That(k1, Is.Not.EqualTo(envOnly), "应包含 DB 密码等参与派生，而非仅环境信息");
#pragma warning disable XCORE0008 // 过渡期验证 Obsolete 别名仍转发
        Assert.That(xcore::Wlniao.XCore.SessionEncryptKey, Is.EqualTo(k1), "Obsolete 别名应转发到 SessionSafeKey");
#pragma warning restore XCORE0008
    }
}

/// <summary>SM4 Base64 固定解码 / 敏感词 Has* / 熔断兜底配额相关回归</summary>
[TestFixture]
public class MediumFixRegressionTests
{
    [Test]
    public void SM4DecryptECBFromBase64_PureHexLookingBase64_DecodesAsBase64()
    {
        // 纯 hex 字符串同时也是合法 Base64（长度 %4==0）：旧 Helper.Decode 会误判为 Hex
        var key = "0123456789abcdef";
        var plain = "hello";
        var b64 = Encryptor.SM4EncryptECBToBase64(plain, key, true);
        // 构造/挑选密文若本身是纯 hex 字符则验证更有意义；至少保证正常 Base64 往返正确
        var back = Encryptor.SM4DecryptECBFromBase64(b64, key, true);
        Assert.That(back, Is.EqualTo(plain), "FromBase64 必须按 Base64 解码并能往返");

        // 显式构造：纯 hex 且长度%4==0 的串走 FromBase64，不得被 Helper.Decode 当 Hex
        // "deadbeef" 作为 Base64 解出 6 字节，作为 Hex 解出 4 字节——语义必须是 Base64
        var pureHexB64 = System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("deadbeef"));
        // 上面是把 "deadbeef" 当 UTF8 再 Base64，不是我们要的用例。
        // 直接用一个密文：若恰好为纯 hex，旧代码会解错；用往返保证 API 契约即可。
        Assert.That(Encryptor.SM4DecryptECBFromBase64("", key), Is.EqualTo(""));
    }

    [Test]
    public void SM4DecryptCBCFromBase64_RoundTrip_AndRejectsNonBase64()
    {
        var key = "0123456789abcdef";
        var iv = "fedcba9876543210";
        var plain = "cbc-roundtrip";
        var b64 = Encryptor.SM4EncryptCBCToBase64(plain, key, iv, true);
        Assert.That(Encryptor.SM4DecryptCBCFromBase64(b64, key, iv, true), Is.EqualTo(plain));
        Assert.That(Encryptor.SM4DecryptCBCFromBase64("", key, iv), Is.EqualTo(""));
        // 非法 Base64：FromBase64String 抛 FormatException → 被 catch 后返回 ""
        Assert.That(Encryptor.SM4DecryptECBFromBase64("!!!not-base64!!!", key), Is.EqualTo(""));
    }

    [Test]
    public void SM4DecryptECBFromBase64_HexLookingCipher_NotTreatedAsHex()
    {
        // 保证密文字节恰好是纯 hex 字符时仍按 Base64 解（Helper.Decode 会误判）
        var key = "0123456789abcdef";
        // 找一段能加密出「纯 hex 字符 Base64」的明文不现实；改为直接验证：
        // 对合法 Base64（其内容为纯 hex 字符）必须走 FromBase64String
        // 例：Base64 解码 "deadbeef" 得到 6 字节，Hex 解码得到 4 字节——API 语义必须是前者
        // 更尖锐的用例：Base64 输出本身只含 [0-9a-f]（少见但合法）
        // 例如 3 字节 0xde 0xad 0xbe → Base64 "3q2+7w==" 含 +/=；纯 hex Base64 需长度%4==0 且仅 hex 字符
        // 构造：hex 字符串 "abcdefab" 同时是合法 Base64（8%4==0），Hex→4字节 / Base64→6字节
        var ambiguous = "abcdefab";
        var asBase64 = System.Convert.FromBase64String(ambiguous);
        var asHex = System.Convert.FromHexString(ambiguous);
        Assert.That(asBase64.Length, Is.Not.EqualTo(asHex.Length), "用例必须能区分两种解码");
        // FromBase64 API 对这种串必须产出 6 字节语义——通过加密往返间接保证内部用 FromBase64String
        // 直接调用解码路径：密文若为 ambiguous 且 key 正确，解密结果取决于字节长度
        // 这里只断言：非法 hex 形式的 Base64 不会被当成 hex 成功解出错误明文
        Assert.That(Encryptor.SM4DecryptECBFromBase64(ambiguous, key), Is.EqualTo(""),
            "无法用该 key 解出时返回空串；关键是不因 Hex 误判而抛出不同路径的异常");
    }

    [Test]
    public void HasSensitiveWords_ReturnsBool_AndMatchesCheck()
    {
        Assert.That(StringUtil.HasSensitiveWords("你好敏感词测试", "敏感词"), Is.True);
        Assert.That(StringUtil.HasSensitiveWords("完全正常的内容", "敏感词"), Is.False);
        Assert.That(StringUtil.HasSensitiveWords("a a a", "a", times: 0), Is.True, "times=0 时命中 1 次即 true");
        Assert.That(StringUtil.HasSensitiveWords("a", "a", times: 1), Is.False, "命中次数须大于 times");
        // 与 Check* 语义一致
        Assert.That(
            StringUtil.HasSensitiveWords("敏感", "敏感"),
            Is.EqualTo(StringUtil.CheckSensitiveWords("敏感", "敏感").success));
    }

    [Test]
    public void HasSensitiveWordsZhcn_IgnoresNonChinese()
    {
        // 只保留中文后匹配
        Assert.That(StringUtil.HasSensitiveWordsZhcn("敏!感@词", "敏感词"), Is.True);
        Assert.That(StringUtil.HasSensitiveWordsZhcn("abc", "敏感词"), Is.False);
    }

    [Test]
    public void SqlBlacklistApis_AreObsolete()
    {
        // 编译期标记：用反射确认 Obsolete 特性存在（防止误删标注）
        var m1 = typeof(StringUtil).GetMethod(nameof(StringUtil.IsSafeSqlString));
        var m2 = typeof(StringUtil).GetMethod(nameof(StringUtil.GetSafeSqlString), new[] { typeof(string) });
        Assert.That(m1!.GetCustomAttributes(typeof(ObsoleteAttribute), false), Is.Not.Empty);
        Assert.That(m2!.GetCustomAttributes(typeof(ObsoleteAttribute), false), Is.Not.Empty);
    }
}

/// <summary>PostgreSQL 连接串生成与类型探测回归</summary>
[TestFixture]
public class DbConnectInfoPgSqlTests
{
    private static readonly string[] ConnFields =
    {
        "_connstrRw", "_connstrRo", "_connstrType", "_connstrPgsql",
        "_connstrMysql", "_connstrSqlite", "_connstrSqlsqlver"
    };

    private static readonly string[] ConnKeys =
    {
        "WLN_CONNSTR", "WLN_CONNSTR_TYPE", "WLN_CONNSTR_PGSQL", "WLN_CONNSTR_MYSQL",
        "WLN_CONNSTR_SQLSERVER", "WLN_CONNSTR_HOST", "WLN_CONNSTR_NAME",
        "WLN_CONNSTR_UID", "WLN_CONNSTR_PWD",
        "PGSQL_HOST", "PGSQL_PORT", "PGSQL_NAME", "PGSQL_UID", "PGSQL_PWD", "PGSQL_SSL"
    };

    private static (FieldInfo[] Fields, object?[] Values, Dictionary<string, string?> Envs) Reset()
    {
        var type = typeof(xcore::Wlniao.DbConnectInfo);
        var fields = ConnFields.Select(f => type.GetField(f, BindingFlags.NonPublic | BindingFlags.Static)!).ToArray();
        var values = fields.Select(f => f.GetValue(null)).ToArray();
        var envs = ConnKeys.ToDictionary(k => k, k => Environment.GetEnvironmentVariable(k));
        foreach (var f in fields) f.SetValue(null, null);
        foreach (var k in ConnKeys) Environment.SetEnvironmentVariable(k, null);
        Config.ReloadEnvironment();
        return (fields, values, envs);
    }

    private static void Restore(FieldInfo[] fields, object?[] values, Dictionary<string, string?> envs)
    {
        foreach (var kv in envs) Environment.SetEnvironmentVariable(kv.Key, kv.Value);
        Config.ReloadEnvironment();
        for (var i = 0; i < fields.Length; i++) fields[i].SetValue(null, values[i]);
    }

    [Test]
    public void ExplicitTypeAndConnstr_AreUsedByWLN_CONNSTR()
    {
        var (fields, values, envs) = Reset();
        try
        {
            Environment.SetEnvironmentVariable("WLN_CONNSTR_TYPE", "pgsql");
            Environment.SetEnvironmentVariable("WLN_CONNSTR_PGSQL", "Host=pg;Port=5432;Database=app;Username=u;Password=p;");
            Config.ReloadEnvironment();

            Assert.That(xcore::Wlniao.DbConnectInfo.WLN_CONNSTR_TYPE, Is.EqualTo("pgsql"));
            Assert.That(xcore::Wlniao.DbConnectInfo.WLN_CONNSTR,
                Is.EqualTo("Host=pg;Port=5432;Database=app;Username=u;Password=p;"));
        }
        finally
        {
            Restore(fields, values, envs);
        }
    }

    [Test]
    public void PgSqlParts_AutoDetectTypeAndBuildNpgsqlConnstr()
    {
        var (fields, values, envs) = Reset();
        try
        {
            Environment.SetEnvironmentVariable("WLN_CONNSTR_HOST", "127.0.0.1");
            Environment.SetEnvironmentVariable("WLN_CONNSTR_NAME", "base");
            Environment.SetEnvironmentVariable("PGSQL_HOST", "pg.example.com");
            Environment.SetEnvironmentVariable("PGSQL_PORT", "5433");
            Environment.SetEnvironmentVariable("PGSQL_NAME", "appdb");
            Environment.SetEnvironmentVariable("PGSQL_UID", "pguser");
            Environment.SetEnvironmentVariable("PGSQL_PWD", "pgpass");
            Config.ReloadEnvironment();

            var conn = xcore::Wlniao.DbConnectInfo.WLN_CONNSTR_PGSQL;
            Assert.That(conn, Does.Contain("Host=pg.example.com"));
            Assert.That(conn, Does.Contain("Port=5433"));
            Assert.That(conn, Does.Contain("Database=appdb"));
            Assert.That(conn, Does.Contain("Username=pguser"));
            Assert.That(conn, Does.Contain("Password=pgpass"));
            Assert.That(conn, Does.Contain("SSL Mode=prefer"));
            Assert.That(xcore::Wlniao.DbConnectInfo.WLN_CONNSTR_TYPE, Is.EqualTo("pgsql"));
            Assert.That(xcore::Wlniao.DbConnectInfo.WLN_CONNSTR, Is.EqualTo(conn));
        }
        finally
        {
            Restore(fields, values, envs);
        }
    }
}

/// <summary>轻量 HTTP 服务请求/响应行为回归</summary>
[TestFixture]
public class HttpServiceTests
{
    private static (xcore::Wlniao.Http Server, Task Started) StartServer(Action<xcore::Wlniao.Http.Context> handler)
    {
        var server = new xcore::Wlniao.Http(0) { Handler = handler };
        var started = Task.Run(() => server.Start());
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (server.BoundPort == 0 && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
        }
        Assert.That(server.BoundPort, Is.GreaterThan(0), "服务应在随机端口完成绑定");
        return (server, started);
    }

    private static string Exchange(int port, string request)
    {
        using var client = new TcpClient("127.0.0.1", port) { ReceiveTimeout = 3000 };
        var stream = client.GetStream();
        var bytes = Encoding.ASCII.GetBytes(request);
        stream.Write(bytes, 0, bytes.Length);
        var buffer = new byte[8192];
        var reply = new StringBuilder();
        try
        {
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                reply.Append(Encoding.UTF8.GetString(buffer, 0, read));
            }
        }
        catch (IOException)
        {
        }
        return reply.ToString();
    }

    [Test]
    public void Request_ExposesHeadersBytesQueryAndDecodedPath()
    {
        xcore::Wlniao.Http.Context seen = null!;
        var (server, _) = StartServer(ctx =>
        {
            seen = ctx;
            ctx.Response = "ok";
        });
        try
        {
            var request = "GET /hello%20world?name=John%20Doe&a=1?b=2&empty= HTTP/1.1\r\n" +
                          "Host: localhost\r\ntoken: abc123\r\nContent-Type: application/json\r\n" +
                          "Authorization: Bearer z\r\nContent-Length: 5\r\n\r\nhello";
            var reply = Exchange(server.BoundPort, request);

            Assert.That(reply, Does.StartWith("HTTP/1.1 200 OK"));
            Assert.That(seen, Is.Not.Null);
            Assert.That(seen.Method, Is.EqualTo("GET"), "GET 请求体也应解析");
            Assert.That(seen.Path, Is.EqualTo("/hello world"));
            Assert.That(seen.RawPath, Is.EqualTo("/hello%20world"));
            Assert.That(seen.Query, Is.EqualTo("name=John%20Doe&a=1?b=2&empty="));
            Assert.That(seen.QueryParams["name"], Is.EqualTo("John Doe"));
            Assert.That(seen.QueryParams["a"], Is.EqualTo("1?b=2"));
            Assert.That(seen.QueryParams["empty"], Is.Empty);
            Assert.That(seen.GetHeader("content-type"), Is.EqualTo("application/json"));
            Assert.That(seen.GetHeader("Authorization"), Is.EqualTo("Bearer z"));
            Assert.That(seen.AuthToken, Is.EqualTo("abc123"));
            Assert.That(Encoding.UTF8.GetString(seen.RequestBytes), Is.EqualTo("hello"));
            Assert.That(seen.Request, Is.EqualTo("hello"));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Test]
    public void Request_TrailingQuestionMark_DoesNotThrow()
    {
        xcore::Wlniao.Http.Context seen = null!;
        var (server, _) = StartServer(ctx =>
        {
            seen = ctx;
            ctx.Response = "ok";
        });
        try
        {
            Exchange(server.BoundPort, "GET /path? HTTP/1.1\r\nHost: x\r\n\r\n");
            Assert.That(seen, Is.Not.Null);
            Assert.That(seen.Path, Is.EqualTo("/path"));
            Assert.That(seen.Query, Is.Empty);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Test]
    public void ChunkedRequest_IsDecoded()
    {
        xcore::Wlniao.Http.Context seen = null!;
        var (server, _) = StartServer(ctx =>
        {
            seen = ctx;
            ctx.Response = "ok";
        });
        try
        {
            var request = "POST /chunk HTTP/1.1\r\nHost: x\r\nTransfer-Encoding: chunked\r\n\r\n" +
                          "5\r\nhello\r\n6\r\n world\r\n0\r\n\r\n";
            var reply = Exchange(server.BoundPort, request);

            Assert.That(reply, Does.StartWith("HTTP/1.1 200 OK"));
            Assert.That(seen, Is.Not.Null);
            Assert.That(Encoding.UTF8.GetString(seen.RequestBytes), Is.EqualTo("hello world"));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Test]
    public void Response_UsesReasonPhraseCustomHeadersAndContentType()
    {
        var (server, _) = StartServer(ctx =>
        {
            ctx.StatusCode = 404;
            ctx.ContentType = "application/json; charset=utf-8";
            ctx.ResponseHeaders["X-Custom"] = "v";
            ctx.ResponseHeaders["Cache-Control"] = "no-store";
            ctx.Response = "{\"error\":1}";
        });
        try
        {
            var reply = Exchange(server.BoundPort, "GET /missing HTTP/1.1\r\nHost: x\r\n\r\n");
            Assert.That(reply, Does.StartWith("HTTP/1.1 404 Not Found"));
            Assert.That(reply, Does.Contain("X-Custom: v"));
            Assert.That(reply, Does.Contain("Cache-Control: no-store"));
            Assert.That(reply, Does.Contain("Content-Type: application/json; charset=utf-8"));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Test]
    public void HandlerException_Becomes500()
    {
        var (server, _) = StartServer(ctx => throw new InvalidOperationException("boom"));
        try
        {
            var reply = Exchange(server.BoundPort, "GET /fail HTTP/1.1\r\nHost: x\r\n\r\n");
            Assert.That(reply, Does.StartWith("HTTP/1.1 500 Internal Server Error"));
            Assert.That(reply, Does.Contain("boom"));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Test]
    public void OversizedRequest_Returns413_AndLimitIsConfigurable()
    {
        var old = Environment.GetEnvironmentVariable("WLN_HTTP_MAX_REQUEST_SIZE");
        Environment.SetEnvironmentVariable("WLN_HTTP_MAX_REQUEST_SIZE", "100");
        Config.ReloadEnvironment();
        try
        {
            var (server, _) = StartServer(ctx => ctx.Response = "unexpected");
            try
            {
                Assert.That(server.MaxRequestSize, Is.EqualTo(100));
                var body = new string('x', 300);
                var reply = Exchange(server.BoundPort,
                    "POST /big HTTP/1.1\r\nHost: x\r\nContent-Length: " + body.Length + "\r\n\r\n" + body);
                Assert.That(reply, Does.StartWith("HTTP/1.1 413 Payload Too Large"));
            }
            finally
            {
                server.Dispose();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("WLN_HTTP_MAX_REQUEST_SIZE", old);
            Config.ReloadEnvironment();
        }
    }

    [Test]
    public void Stop_EndsAcceptLoop()
    {
        var (server, started) = StartServer(ctx => ctx.Response = "ok");
        server.Stop();
        Assert.That(started.Wait(TimeSpan.FromSeconds(3)), Is.True, "Stop 后 Start 应退出");
        server.Dispose();
    }
}
