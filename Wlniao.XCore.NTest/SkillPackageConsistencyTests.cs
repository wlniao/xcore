using System.IO.Compression;
using System.Reflection;
using System.Text.RegularExpressions;

namespace NTest
{
    /// <summary>
    /// 包内 AI 技能一致性回归：
    ///   SKILL.md frontmatter 版本 == csproj Version == 两份 AGENTS / 五份手册 / README / CHANGELOG 基线
    ///   nupkg 只带自包含 SKILL.md，不再夹带 reference/ 手册
    ///   技能正文不再引用 reference/，且没有错误地落到 skills/ 根目录
    /// </summary>
    public class SkillPackageConsistencyTests
    {
        private static readonly Dictionary<string, string> Packages = new()
        {
            ["XCore"] = "wlniao-xcore",
            ["AspNetCore"] = "wlniao-aspnetcore",
            ["XCenter"] = "wlniao-xcenter",
            ["Tasker"] = "wlniao-tasker",
        };

        private static string RepoRoot
        {
            get
            {
                var metadata = typeof(SkillPackageConsistencyTests).Assembly
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "RepoRoot");
                Assert.That(metadata, Is.Not.Null, "测试工程未注入 RepoRoot 程序集元数据");
                return Path.GetFullPath(metadata!.Value!);
            }
        }

        [Test]
        public void SkillVersion_MatchesProjectAndDocBaselines()
        {
            foreach (var pair in Packages)
            {
                var skillPath = Path.Combine(RepoRoot, "Wlniao." + pair.Key, "skills", "SKILL.md");
                var csprojPath = Path.Combine(RepoRoot, "Wlniao." + pair.Key, "Wlniao." + pair.Key + ".csproj");
                Assert.That(File.Exists(skillPath), Is.True, "缺少 " + skillPath);
                Assert.That(File.Exists(csprojPath), Is.True, "缺少 " + csprojPath);

                var frontmatter = Regex.Match(File.ReadAllText(skillPath),
                    @"^  version:\s*([0-9]+\.[0-9]+\.[0-9]+)\s*$", RegexOptions.Multiline);
                Assert.That(frontmatter.Success, Is.True, skillPath + " 的 frontmatter 缺少 metadata.version");

                var projectVersion = Regex.Match(File.ReadAllText(csprojPath), @"<Version>([^<]+)</Version>");
                Assert.That(projectVersion.Success, Is.True, csprojPath + " 缺少 <Version>");
                var expected = projectVersion.Groups[1].Value.Trim();
                Assert.That(frontmatter.Groups[1].Value.Trim(), Is.EqualTo(expected),
                    pair.Value + " 的版本与 Wlniao." + pair.Key + ".csproj 不一致");
            }

            var version = ReadSkillVersion("XCore");
            var required = new Dictionary<string, string>
            {
                ["AGENTS.md"] = "当前统一版本：**" + version + "**",
                ["README.md"] = "**" + version + "** 编写",
                ["CHANGELOG.md"] = "## " + version,
                ["Reference/Wlniao/AGENTS.md"] = "若不是 " + version,
                ["Reference/Wlniao/Wlniao.XCore.md"] = "依据源码版本 **" + version + "**",
                ["Reference/Wlniao/Wlniao.AspNetCore.md"] = "依据源码版本 **" + version + "**",
                ["Reference/Wlniao/Wlniao.AspNetCore.RateLimit.md"] = "依据源码版本 **" + version + "**",
                ["Reference/Wlniao/Wlniao.XCenter.md"] = "依据源码版本 **" + version + "**",
                ["Reference/Wlniao/Wlniao.Tasker.md"] = "依据源码版本 **" + version + "**",
            };

            foreach (var item in required)
            {
                var path = Path.Combine(RepoRoot, item.Key.Replace('/', Path.DirectorySeparatorChar));
                Assert.That(File.Exists(path), Is.True, "缺少 " + path);
                Assert.That(File.ReadAllText(path).Contains(item.Value), Is.True,
                    item.Key + " 未同步版本基线 " + version);
            }
        }

        [Test]
        public void PackedSkills_AreSelfContained()
        {
            var packageDir = LocalPackageDirectory();
            var checkedCount = 0;

            foreach (var pair in Packages)
            {
                var skillPath = Path.Combine(RepoRoot, "Wlniao." + pair.Key, "skills", "SKILL.md");
                var skillText = File.ReadAllText(skillPath);
                Assert.That(skillText.Contains("reference/"), Is.False,
                    skillPath + " 仍在引用包内 reference/，技能应自包含");

                var nupkg = Path.Combine(packageDir, "Wlniao." + pair.Key + "." + ReadSkillVersion(pair.Key) + ".nupkg");
                if (!File.Exists(nupkg))
                {
                    continue;
                }

                checkedCount++;
                using var zip = ZipFile.OpenRead(nupkg);
                var skillEntry = "skills/" + pair.Value + "/SKILL.md";
                Assert.That(zip.GetEntry(skillEntry), Is.Not.Null, nupkg + " 缺少 " + skillEntry);
                Assert.That(zip.GetEntry("skills/SKILL.md"), Is.Null,
                    nupkg + " 的技能落到了 skills/ 根目录，检查 PackagePath");
                Assert.That(zip.Entries.Any(e => e.FullName.StartsWith("skills/" + pair.Value + "/reference/")), Is.False,
                    nupkg + " 仍夹带 reference/ 手册，包内技能应自包含");
            }

            if (checkedCount == 0)
            {
                Assert.Ignore("本地包尚未生成，请先按 AGENTS.md 第 2 节顺序构建四个包。");
            }
        }

        private static string ReadSkillVersion(string package)
        {
            var path = Path.Combine(RepoRoot, "Wlniao." + package, "skills", "SKILL.md");
            var match = Regex.Match(File.ReadAllText(path), @"^  version:\s*([0-9]+\.[0-9]+\.[0-9]+)\s*$", RegexOptions.Multiline);
            Assert.That(match.Success, Is.True, path + " 的 frontmatter 缺少 metadata.version");
            return match.Groups[1].Value.Trim();
        }

        private static string LocalPackageDirectory()
        {
            var drive = Environment.GetEnvironmentVariable("HOMEDRIVE");
            var home = Environment.GetEnvironmentVariable("HOMEPATH");
            if (!string.IsNullOrEmpty(drive) && !string.IsNullOrEmpty(home))
            {
                return Path.Combine(drive, home, ".nuget");
            }
            return Path.Combine(Path.GetPathRoot(Directory.GetCurrentDirectory()) ?? "/", ".nuget");
        }
    }
}
