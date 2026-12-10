using SOA.Core;
using SOA.Core.Combat;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 掩体体表现：按全队共享掩体耐久分级（<see cref="CoverTier"/>）切换前景掩体立绘。
    /// 纯表现层——只读 <see cref="GameSession.Cover"/> 的 Tier 并订阅 <see cref="CoverTierChanged"/>，
    /// 不写任何规则 / 数值。四张去底图：完好 / 受损 / 濒破 / 碎裂（碎裂＝只剩碎石堆，保护失效）。
    /// 挂点期望在场景的前景掩体根节点（_CoverLine_Foreground）下，持一个 SpriteRenderer。
    /// Sprite 由 Editor（SandboxSceneBuilder）或 Inspector 注入，运行时不做资源加载。
    /// </summary>
    [DisallowMultipleComponent]
    public class CoverBarrierView : MonoBehaviour
    {
        [Header("耐久分级立绘（底部中心对齐，立于地面）")]
        [SerializeField] SpriteRenderer target;     // 显示掩体的 SpriteRenderer（缺省自动取本体/子物体）
        [SerializeField] Sprite intactSprite;       // 完好
        [SerializeField] Sprite damagedSprite;      // 受损
        [SerializeField] Sprite criticalSprite;     // 濒破（炸穿缺口，两截残墙）
        [SerializeField] Sprite shatteredSprite;    // 碎裂（只剩碎石堆，保护失效）

        GameSession _session;
        CoverTier _shown = CoverTier.Intact;

        void Awake()
        {
            if (target == null) target = GetComponentInChildren<SpriteRenderer>(true);
        }

        void OnEnable()
        {
            GameBootstrap.SessionReady += Bind;
            if (GameBootstrap.Session != null) Bind(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= Bind;
            Unbind();
        }

        void Bind(GameSession s)
        {
            Unbind();
            _session = s;
            if (_session == null) return;
            _session.Bus.Subscribe<CoverTierChanged>(OnCoverTierChanged);
            Apply(_session.Cover != null ? _session.Cover.Tier : CoverTier.Intact, force: true);
        }

        void Unbind()
        {
            if (_session == null) return;
            _session.Bus.Unsubscribe<CoverTierChanged>(OnCoverTierChanged);
            _session = null;
        }

        void OnCoverTierChanged(CoverTierChanged e) => Apply(e.to, force: false);

        void Apply(CoverTier tier, bool force)
        {
            if (!force && tier == _shown) return;
            _shown = tier;
            if (target == null) return;
            var sprite = SpriteFor(tier);
            if (sprite != null) target.sprite = sprite;
        }

        Sprite SpriteFor(CoverTier tier)
        {
            switch (tier)
            {
                case CoverTier.Shattered: return shatteredSprite != null ? shatteredSprite : criticalSprite;
                case CoverTier.Critical: return criticalSprite != null ? criticalSprite : damagedSprite;
                case CoverTier.Damaged: return damagedSprite != null ? damagedSprite : intactSprite;
                default: return intactSprite;
            }
        }

        /// <summary>Editor / 工具注入四张分级立绘与目标渲染器。</summary>
        public void Configure(SpriteRenderer renderer, Sprite intact, Sprite damaged, Sprite critical, Sprite shattered)
        {
            target = renderer;
            intactSprite = intact;
            damagedSprite = damaged;
            criticalSprite = critical;
            shatteredSprite = shattered;
            if (target != null && intactSprite != null) target.sprite = intactSprite;
        }
    }
}
