using System.Collections.Generic;

namespace SOA.Core.Economy
{
    /// <summary>
    /// 主角持有的资源（纯数据）：魂质货币、食物/材料库存（按 itemId 计数）、
    /// 未吞噬的活性器官背包（按 organId 计数）。投喂消耗材料、吞噬消耗器官背包。
    /// 由 <see cref="GameSession"/> 持有并整体存档。
    /// </summary>
    public class PlayerInventory
    {
        public int soulEssences;
        public readonly Dictionary<string, int> materials = new Dictionary<string, int>(); // 食物/食谱材料
        public readonly Dictionary<string, int> organs = new Dictionary<string, int>();    // 未吞噬活性器官

        public void AddSoul(int n) { if (n > 0) soulEssences += n; }

        /// <summary>扣除魂质；不足或为负返回 false 不扣。</summary>
        public bool SpendSoul(int n)
        {
            if (n < 0 || soulEssences < n) return false;
            soulEssences -= n;
            return true;
        }

        public void AddMaterial(string id, int n) => Add(materials, id, n);
        public int MaterialCount(string id) => Count(materials, id);
        public bool ConsumeMaterial(string id, int n = 1) => Consume(materials, id, n);

        public void AddOrgan(string id, int n) => Add(organs, id, n);
        public int OrganCount(string id) => Count(organs, id);
        public bool ConsumeOrgan(string id, int n = 1) => Consume(organs, id, n);

        public void Clear()
        {
            soulEssences = 0;
            materials.Clear();
            organs.Clear();
        }

        static void Add(Dictionary<string, int> dict, string id, int n)
        {
            if (string.IsNullOrEmpty(id) || n <= 0) return;
            dict[id] = (dict.TryGetValue(id, out var v) ? v : 0) + n;
        }

        static int Count(Dictionary<string, int> dict, string id)
            => id != null && dict.TryGetValue(id, out var v) ? v : 0;

        static bool Consume(Dictionary<string, int> dict, string id, int n)
        {
            if (string.IsNullOrEmpty(id) || n <= 0) return false;
            if (!dict.TryGetValue(id, out var v) || v < n) return false;
            if (v == n) dict.Remove(id);
            else dict[id] = v - n;
            return true;
        }
    }
}
