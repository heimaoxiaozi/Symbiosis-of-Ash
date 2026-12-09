using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using SOA.Core.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace SOA.Runtime
{
    /// <summary>
    /// 从 StreamingAssets/Config 读取 JSON。Android 上 StreamingAssets 在 apk 内，必须走 UnityWebRequest，
    /// 所以统一用协程加载，PC/编辑器同样适用。
    /// </summary>
    public static class ConfigLoader
    {
        static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Converters = { new StringEnumConverter() },
            MissingMemberHandling = MissingMemberHandling.Ignore,
        };

        public static IEnumerator LoadAll(Action<ConfigDatabase> onLoaded, Action<string> onError)
        {
            GameConfig rules = null;
            var parts = new List<GameConfig>();
            string error = null;

            yield return Read(ConfigMerger.RulesFile, c => rules = c, e => error = e);
            foreach (var f in ConfigMerger.ContentFiles)
            {
                if (error != null) break;
                yield return Read(f, parts.Add, e => error = e);
            }
            if (error != null) { onError?.Invoke(error); yield break; }

            ConfigDatabase db;
            try { db = new ConfigDatabase(ConfigMerger.Merge(rules, parts)); }
            catch (Exception ex) { onError?.Invoke(ex.Message); yield break; }

            var problems = db.Validate();
            if (problems.Count > 0) { onError?.Invoke("配置校验失败:\n" + string.Join("\n", problems)); yield break; }
            onLoaded?.Invoke(db);
        }

        static IEnumerator Read(string fileName, Action<GameConfig> ok, Action<string> fail)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "Config", fileName);
            string text;
            if (path.Contains("://") || path.Contains(":///"))
            {
                using (var req = UnityWebRequest.Get(path))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success) { fail($"{fileName}: {req.error}"); yield break; }
                    text = req.downloadHandler.text;
                }
            }
            else
            {
                if (!File.Exists(path)) { fail($"缺少配置文件 {path}"); yield break; }
                text = File.ReadAllText(path);
            }

            try { ok(JsonConvert.DeserializeObject<GameConfig>(text, Settings)); }
            catch (Exception ex) { fail($"{fileName} 解析失败: {ex.Message}"); }
        }
    }
}
