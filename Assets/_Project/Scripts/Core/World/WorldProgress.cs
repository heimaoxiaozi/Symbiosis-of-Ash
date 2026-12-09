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
