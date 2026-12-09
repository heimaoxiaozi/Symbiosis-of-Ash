using System.Collections.Generic;
using System.IO;
using SOA.Core.Data;

namespace SOA.Tests
{
    /// <summary>
    /// 测试统一从真实的 StreamingAssets/Config 读取配置，保证“配置表本身”也被测试覆盖。
    /// Unity 内用 Newtonsoft；Unity 外（tools/CoreTests，dotnet test）用 System.Text.Json。
    /// </summary>
    public static class TestConfig
    {
        static ConfigDatabase _cached;

        public static ConfigDatabase Load()
        {
            if (_cached != null) return _cached;
            var dir = FindConfigDir();
            var rules = Parse(File.ReadAllText(Path.Combine(dir, ConfigMerger.RulesFile)));
            var parts = new List<GameConfig>();
            foreach (var f in ConfigMerger.ContentFiles) parts.Add(Parse(File.ReadAllText(Path.Combine(dir, f))));
            _cached = new ConfigDatabase(ConfigMerger.Merge(rules, parts));
            return _cached;
        }

        static string FindConfigDir()
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null)
            {
                var p = Path.Combine(d.FullName, "Assets", "StreamingAssets", "Config");
                if (Directory.Exists(p)) return p;
                d = d.Parent;
            }
            throw new DirectoryNotFoundException("找不到 Assets/StreamingAssets/Config");
        }

#if UNITY_5_3_OR_NEWER
        static GameConfig Parse(string json) =>
            Newtonsoft.Json.JsonConvert.DeserializeObject<GameConfig>(json,
                new Newtonsoft.Json.Converters.StringEnumConverter());
#else
        static readonly System.Text.Json.JsonSerializerOptions Opts = new System.Text.Json.JsonSerializerOptions
        {
            IncludeFields = true,
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        };
        static GameConfig Parse(string json) => System.Text.Json.JsonSerializer.Deserialize<GameConfig>(json, Opts);
#endif
    }
}
