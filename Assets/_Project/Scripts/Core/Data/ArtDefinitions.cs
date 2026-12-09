using System.Collections.Generic;

namespace SOA.Core.Data
{
    /// <summary>美术条目指向的配置对象类型。决定 key 如何与其它配置交叉校验。</summary>
    public enum ArtKind
    {
        Protagonist, // key 自由（如 "ash"）
        Companion,   // key = companions.json 中的伙伴 id
        Fusion,      // key = "fusion_" + 伙伴 id
        Monster,     // key = encounters.json 中的怪物 / 首领 id
        Zone,        // key = rules.json zones 中的 zoneId
        Safehouse,   // key 自由（如 "camp_gas_station"）
    }

    /// <summary>
    /// 图片资产 ↔ 配置 id 的唯一映射（StreamingAssets/Config/art.json）。
    /// - 显示名只在各自的配置里（nameZh / nameEn），这里不重复。
    /// - concept 是相对 Assets/_Project/Art/Concept/ 的路径（含扩展名）。
    /// - 裁切为归一化 UV [x, y, w, h]，原点在左下角（Unity 纹理坐标）。
    /// Editor 的 SOA → Rebuild Concept Art Registry 只读取本表生成 ConceptArtRegistry.asset。
    /// </summary>
    public class ArtEntryDef
    {
        public string key;
        public ArtKind kind;
        public string concept;
        public float[] billboardCrop = { 0f, 0f, 1f, 1f };
        public float[] portraitCrop = { 0.15f, 0.45f, 0.7f, 0.5f };
    }
}
