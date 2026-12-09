using System.Collections.Generic;

namespace SOA.Core.World
{
    /// <summary>
    /// 世界进度（纯数据）：当前所在生态区、已解锁生态区、剧情/营地标记位与游玩时长。
    /// 由 <see cref="GameSession"/> 持有，存档时整体序列化；具体玩法事件由各系统写入。
    /// </summary>
    public class WorldProgress
    {
        public const string StartZone = "zone1_rust_overpass";

        public string currentZone = StartZone;
        public List<string> unlockedZones = new List<string> { StartZone };
        public Dictionary<string, int> flags = new Dictionary<string, int>();
        public double playSeconds;

        // ---- 遭遇/关卡进度（随存档持久化） ----
        public HashSet<string> clearedEncounters = new HashSet<string>();
        public HashSet<string> defeatedBosses = new HashSet<string>();
        public HashSet<string> unlockedSafehouses = new HashSet<string>();

        public void MarkEncounterCleared(string encounterId)
        {
            if (!string.IsNullOrEmpty(encounterId)) clearedEncounters.Add(encounterId);
        }
        public void MarkBossDefeated(string monsterId)
        {
            if (!string.IsNullOrEmpty(monsterId)) defeatedBosses.Add(monsterId);
        }
        public void UnlockSafehouse(string encounterId)
        {
            if (!string.IsNullOrEmpty(encounterId)) unlockedSafehouses.Add(encounterId);
        }
        public bool IsEncounterCleared(string encounterId) => clearedEncounters.Contains(encounterId);
        public bool IsBossDefeated(string monsterId) => defeatedBosses.Contains(monsterId);

        public void EnterZone(string zone)
        {
            currentZone = zone;
            UnlockZone(zone);
        }

        public void UnlockZone(string zone)
        {
            if (!string.IsNullOrEmpty(zone) && !unlockedZones.Contains(zone))
                unlockedZones.Add(zone);
        }

        public bool IsZoneUnlocked(string zone) => unlockedZones.Contains(zone);

        public void SetFlag(string key, int value) => flags[key] = value;
        public int Flag(string key) => flags.TryGetValue(key, out var v) ? v : 0;
    }
}
