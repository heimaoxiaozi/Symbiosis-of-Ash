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
        [Tooltip("拆分掩体的全部分块（左 / 中 / 右）：统一切换耐久分级立绘、统一受损抖动。为空时只用 target")]
        [SerializeField] SpriteRenderer[] blocks;
        [SerializeField] Sprite intactSprite;       // 完好
        [SerializeField] Sprite damagedSprite;      // 受损
        [SerializeField] Sprite criticalSprite;     // 濒破（炸穿缺口，两截残墙）
        [SerializeField] Sprite shatteredSprite;    // 碎裂（只剩碎石堆，保护失效）

        [Header("掩体自身受击反馈（只在耐久真正下降 / 分级切换时触发；小队挨打不带动掩体）")]
        [Tooltip("每损失 1% 耐久的抖动幅度（米）")]
        [SerializeField] float shakePerPercent = 0.012f;
        [Tooltip("单次抖动幅度上限（米）")]
        [SerializeField] float shakeMax = 0.09f;
        [Tooltip("分级切换（受损 / 濒破 / 碎裂）时的抖动幅度（米）")]
        [SerializeField] float tierShake = 0.14f;
        [Tooltip("抖动衰减速度（越大越短促）")]
        [SerializeField] float shakeDecay = 16f;

        GameSession _session;
        CoverTier _shown = CoverTier.Intact;
        Vector3[] _rests;
        bool _restCaptured;

        SpriteRenderer[] Targets => blocks != null && blocks.Length > 0 ? blocks : (target != null ? new[] { target } : System.Array.Empty<SpriteRenderer>());
        float _lastDurability = -1f, _shake;

        void Awake()
        {
            if (target == null) target = GetComponentInChildren<SpriteRenderer>(true);
        }

        void LateUpdate()
        {
            var ts = Targets;
            if (ts.Length == 0) return;
            if (!_restCaptured)
            {
                _rests = new Vector3[ts.Length];
                for (int i = 0; i < ts.Length; i++) if (ts[i] != null) _rests[i] = ts[i].transform.localPosition;
                _restCaptured = true;
            }
            var cover = _session != null ? _session.Cover : null;
            if (cover != null)
            {
                float d = cover.Durability;
                if (_lastDurability >= 0f && d < _lastDurability - 1e-3f && cover.Max > 0f)
                    _shake = Mathf.Max(_shake, Mathf.Min(shakeMax, (_lastDurability - d) / cover.Max * 100f * shakePerPercent));
                _lastDurability = d;
            }
            _shake = Mathf.MoveTowards(_shake * Mathf.Exp(-shakeDecay * Time.deltaTime), 0f, Time.deltaTime * 0.02f);
            float t = Time.time;
            for (int i = 0; i < ts.Length; i++)
            {
                if (ts[i] == null || i >= _rests.Length) continue;
                float ph = i * 1.7f;   // 各块相位错开，像真的被砸中而不是整排同步
                ts[i].transform.localPosition = _shake > 1e-4f
                    ? _rests[i] + new Vector3(Mathf.Sin(t * 83f + ph) * _shake, Mathf.Abs(Mathf.Sin(t * 61f + ph)) * _shake * 0.35f, 0f)
                    : _rests[i];
            }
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
            if (!force) _shake = Mathf.Max(_shake, tierShake);
            _shown = tier;
            var sprite = SpriteFor(tier);
            if (sprite == null) return;
            foreach (var r in Targets) if (r != null) r.sprite = sprite;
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
        /// <summary>拆分掩体：多块共用一套分级立绘。</summary>
        public void Configure(SpriteRenderer[] renderers, Sprite intact, Sprite damaged, Sprite critical, Sprite shattered)
        {
            blocks = renderers;
            Configure(renderers != null && renderers.Length > 0 ? renderers[0] : null, intact, damaged, critical, shattered);
            if (blocks != null && intact != null) foreach (var r in blocks) if (r != null) r.sprite = intact;
        }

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
