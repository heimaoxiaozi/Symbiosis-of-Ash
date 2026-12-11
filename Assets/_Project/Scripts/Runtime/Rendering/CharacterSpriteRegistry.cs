using System;
using System.Collections.Generic;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 游戏内立绘注册表（Assets/_Project/Data/CharacterSpriteRegistry.asset）：art key → 去底立绘 + 分部位绑定。
    /// 由 Editor 按 art.json 的 sprite / rig 字段生成（SOA → Art → Process Character Sprites，
    /// 或 SOA → Rebuild Concept Art Registry），不要手改。
    /// 与概念图注册表分开：正式包会剔除概念图，但立绘是正式资源，必须保留。
    /// </summary>
    [CreateAssetMenu(menuName = "SOA/Character Sprite Registry", fileName = "CharacterSpriteRegistry")]
    public class CharacterSpriteRegistry : ScriptableObject
    {
        [Serializable]
        public class Part
        {
            public Rect rect;
            public Vector2 pivot;
            public Part() { }
            public Part(Rect r, Vector2 p) { rect = r; pivot = p; }
        }

        [Serializable]
        public class Entry
        {
            public string key;
            public Texture2D texture;
            public Locomotion locomotion = Locomotion.Biped;
            public int baseFacing = 1;
            public float worldHeight = 2f;
            public float hoverHeight;
            public Vector2 bodyPivot = new Vector2(0.5f, 0.42f);
            public Part head = new Part();
            public Part hand = new Part();
            public Part footL = new Part();
            public Part footR = new Part();
            [Tooltip("可选：臀部椭圆区域（只晃这一块）；hasHip=false 时沿用整条横带")]
            public bool hasHip;
            [Tooltip("蹲伏整图（coverTexture）显示倍率：蹲伏图里人物占画面比例比待机图小时放大，来自 art.json rig.coverScale")]
            public float coverPoseScale = 1f;
            public Part hip = new Part();
            [Tooltip("可选：正面姿态图（cover / standby）里的胸部椭圆区域与弹跳中心")]
            public bool hasChest;
            public Part chest = new Part();
            [Tooltip("可选：披风飘动区域（背面本体图 / 正面姿态图各一）")]
            public bool hasCape, hasCapeFront;
            public Part cape = new Part();
            public Part capeFront = new Part();
            [Tooltip("可选：待命整图（场上没有敌人时显示，可与 coverTexture 同一张）")]
            public Texture2D standbyTexture;
            [Tooltip("可选：独立武器拆件（挂 WeaponPivot）。为空 = 武器画在本体里")]
            public Texture2D weaponTexture;
            [Tooltip("可选：飞行物拆件（如泣环的荆棘环刃）")]
            public Texture2D projectileTexture;
            [Tooltip("可选：Cover 掩体防御姿态整图（与本体同尺寸同对齐，如 qihuan_cover_hide）")]
            public Texture2D coverTexture;
            [Tooltip("可选：出手 / 空手姿态整图（与本体同尺寸同对齐，如 qihuan_throw_release）")]
            public Texture2D attackTexture;
            [Tooltip("攻击图与本体构图不同（怪物整图攻击姿态）：显示时部位骨骼动作归零")]
            public bool attackPoseFreeform;
            [Tooltip("可选：爆发过载姿态整图（Burst / Full Burst 期间，如 ash_burst_overload）")]
            public Texture2D burstTexture;
            [Tooltip("可选：怪物 3/4 侧身移动图（朝左）与其镜像（朝右）")]
            public Texture2D moveSideTexture;
            public Texture2D moveSideMirrorTexture;
            [Tooltip("可选：怪物出招前摇（预警）图")]
            public Texture2D telegraphTexture;
            [Tooltip("可选：怪物受击硬直图")]
            public Texture2D staggerTexture;
            [Tooltip("可选：命中爆裂特效贴图（如 vfx_purple_lightning_burst）")]
            public Texture2D hitVfxTexture;
            [Tooltip("HoldPoint（UV）：待机图里持握武器的中心，投掷物回旋落点；x < 0 = 用 MuzzlePoint")]
            public Vector2 holdPoint = new Vector2(-1f, -1f);
            [Tooltip("MuzzlePoint（UV）：枪口 / 挥击 / 抛掷起点")]
            public Vector2 muzzle = new Vector2(-1f, -1f); // x < 0 = 未配置，取 hand 部位框远端
        }

        public static CharacterSpriteRegistry Current { get; set; }

        [SerializeField] List<Entry> entries = new List<Entry>();
        Dictionary<string, Entry> _lookup;

        public List<Entry> Entries => entries;

        public void InvalidateCache() => _lookup = null;

        public bool TryGet(string key, out Entry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(key)) return false;
            if (_lookup == null)
            {
                _lookup = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in entries)
                    if (e != null && !string.IsNullOrEmpty(e.key)) _lookup[e.key] = e;
            }
            return _lookup.TryGetValue(key, out entry) && entry.texture != null;
        }

        /// <summary>没有立绘绑定数据时的通用部位布局（概念图裁切或程序化剪影使用）。</summary>
        public static Entry DefaultRig(Locomotion locomotion, float height)
        {
            var e = new Entry { locomotion = locomotion, worldHeight = height };
            switch (locomotion)
            {
                case Locomotion.Quadruped:
                    e.bodyPivot = new Vector2(0.5f, 0.5f);
                    e.head = new Part(new Rect(0.00f, 0.40f, 0.32f, 0.40f), new Vector2(0.30f, 0.60f));
                    e.hand = new Part(new Rect(0.05f, 0.00f, 0.20f, 0.35f), new Vector2(0.15f, 0.35f));
                    e.footL = new Part(new Rect(0.40f, 0.00f, 0.20f, 0.35f), new Vector2(0.50f, 0.35f));
                    e.footR = new Part(new Rect(0.75f, 0.00f, 0.20f, 0.35f), new Vector2(0.85f, 0.35f));
                    break;
                case Locomotion.Hover:
                    e.hoverHeight = 0.3f;
                    e.bodyPivot = new Vector2(0.5f, 0.45f);
                    e.head = new Part(new Rect(0.36f, 0.72f, 0.28f, 0.26f), new Vector2(0.5f, 0.72f));
                    e.hand = new Part(new Rect(0.40f, 0.40f, 0.20f, 0.18f), new Vector2(0.5f, 0.55f));
                    e.footL = new Part(new Rect(0.00f, 0.30f, 0.36f, 0.66f), new Vector2(0.38f, 0.66f));
                    e.footR = new Part(new Rect(0.64f, 0.30f, 0.36f, 0.66f), new Vector2(0.62f, 0.66f));
                    break;
                default:
                    e.head = new Part(new Rect(0.30f, 0.74f, 0.40f, 0.26f), new Vector2(0.50f, 0.75f));
                    e.hand = new Part(new Rect(0.60f, 0.38f, 0.38f, 0.30f), new Vector2(0.62f, 0.64f));
                    e.footL = new Part(new Rect(0.22f, 0.00f, 0.26f, 0.26f), new Vector2(0.35f, 0.26f));
                    e.footR = new Part(new Rect(0.52f, 0.00f, 0.26f, 0.26f), new Vector2(0.65f, 0.26f));
                    break;
            }
            return e;
        }
    }
}
