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
        [Tooltip("每块从整排掩体立绘里截取的水平段（UV x 起止）：整排立绘由 3 节混凝土隔离墩组成，各块各取一节")]
        [SerializeField] Vector2[] blockSegmentsU = { new Vector2(0.03f, 0.345f), new Vector2(0.345f, 0.657f), new Vector2(0.657f, 0.972f) };
        [Tooltip("每块独立美术的耐久分级立绘：下标 = 块 × 4 + 分级（完好 / 受损 / 濒破 / 碎裂）。有值时优先用它，缺图回退到整排立绘截段")]
        [SerializeField] Sprite[] blockTierSprites;
        [Tooltip("每块（完好态）的世界高度（米）：立绘按此等比缩放；受损 / 碎裂态保持同样的占地宽度，高度随美术自然变矮")]
        [SerializeField] float[] blockHeights = { 1.7f, 2.2f, 1.7f };
        [Tooltip("每块的横向宽度倍率（只压宽度，高度不变）：后排两侧掩体原图太长时收窄")]
        [SerializeField] float[] blockWidthScale = { 1f, 1f, 1f };   // 左 / 中 / 右：两侧墩挡住后排队员约下半身，中墩在后方更高（角色约 3m 高，墩要跟着高）
        [Tooltip("各耐久分级立绘的内容底边 / 顶边（UV y，自下而上）：完好 / 受损 / 濒破 / 碎裂")]
        [SerializeField] Vector2[] tierContentV = { new Vector2(0.197f, 0.72f), new Vector2(0.085f, 0.75f), new Vector2(0.034f, 0.72f), new Vector2(0.034f, 0.6f) };

        // 按“整排立绘”引用缓存各块截图（不用 GetInstanceID：Unity 6 已标记过时，警告即编译错误）
        readonly System.Collections.Generic.Dictionary<Sprite, Sprite[]> _segCache = new System.Collections.Generic.Dictionary<Sprite, Sprite[]>();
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
        float _lastDurability = -1f, _shake, _hitFlash;
        [Tooltip("每次掉耐久至少抖这么多（米）：大掩体每下只掉 2~4%，按比例算几乎看不出来")]
        [SerializeField] float hitShakeMin = 0.05f;
        [Tooltip("受击泛色（短促一闪）")]
        [SerializeField] Color hitFlashColor = new Color(1f, 0.42f, 0.3f, 1f);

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
                {
                    _shake = Mathf.Max(_shake, Mathf.Max(hitShakeMin, Mathf.Min(shakeMax, (_lastDurability - d) / cover.Max * 100f * shakePerPercent)));
                    _hitFlash = 1f;
                }
                _lastDurability = d;
            }
            _shake = Mathf.MoveTowards(_shake * Mathf.Exp(-shakeDecay * Time.deltaTime), 0f, Time.deltaTime * 0.02f);
            float prevFlash = _hitFlash;
            _hitFlash = Mathf.MoveTowards(_hitFlash, 0f, Time.deltaTime / 0.22f);
            if (_hitFlash > 0f || prevFlash > 0f)
            {
                var col = Color.Lerp(Color.white, hitFlashColor, _hitFlash * _hitFlash);
                for (int i = 0; i < ts.Length; i++) if (ts[i] != null) ts[i].color = col;
            }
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
            if (blocks != null && blocks.Length > 0)
            {
                for (int i = 0; i < blocks.Length; i++)
                {
                    var r = blocks[i];
                    if (r == null) continue;
                    float h = i < blockHeights.Length ? blockHeights[i] : 1.8f;
                    var own = BlockSprite(i, (int)tier);
                    if (own != null)
                    {
                        // 独立美术：完好态定高度 → 得到占地宽度；其它分级按同宽缩放（碎成瓦砾时自然变矮，不会忽大忽小）
                        var intact = BlockSprite(i, 0) ?? own;
                        float iw = intact.bounds.size.x, ih = intact.bounds.size.y;
                        float worldW = ih > 1e-4f ? h * iw / ih : h;
                        float ow = own.bounds.size.x;
                        float sc = ow > 1e-4f ? worldW / ow : 1f;
                        r.sprite = own;
                        float wx = i < blockWidthScale.Length && blockWidthScale[i] > 0f ? blockWidthScale[i] : 1f;
                        r.transform.localScale = new Vector3(sc * wx, sc, 1f);
                    }
                    else
                    {
                        var seg = SegmentSprite(sprite, (int)tier, i);
                        r.sprite = seg;
                        float sh = seg.bounds.size.y;
                        float sc = sh > 1e-4f ? h / sh : 1f;
                        r.transform.localScale = new Vector3(sc, sc, 1f);
                    }
                }
            }
            else if (target != null) target.sprite = sprite;
        }

        Sprite BlockSprite(int block, int tier)
        {
            if (blockTierSprites == null) return null;
            for (int t = tier; t >= 0; t--)   // 缺某一级时退回更完好的那一级
            {
                int idx = block * 4 + t;
                if (idx < blockTierSprites.Length && blockTierSprites[idx] != null) return blockTierSprites[idx];
            }
            return null;
        }

        /// <summary>独立美术三块掩体：sprites 长度 = 块数 × 4（完好 / 受损 / 濒破 / 碎裂）。</summary>
        public void SetBlockArt(Sprite[] sprites, float[] heights, float[] widthScale = null)
        {
            blockTierSprites = sprites;
            if (heights != null && heights.Length > 0) blockHeights = heights;
            if (widthScale != null && widthScale.Length > 0) blockWidthScale = widthScale;
            Apply(_session != null && _session.Cover != null ? _session.Cover.Tier : CoverTier.Intact, force: true);
        }

        /// <summary>从整排分级立绘截一节隔离墩（底边对齐地面、底部中心 pivot），缓存复用。</summary>
        Sprite SegmentSprite(Sprite full, int tierIndex, int block)
        {
            if (!_segCache.TryGetValue(full, out var segs) || segs == null)
            {
                segs = new Sprite[Mathf.Max(blockSegmentsU.Length, block + 1)];
                _segCache[full] = segs;
            }
            if (block < segs.Length && segs[block] != null) return segs[block];
            var tex = full.texture;
            var fr = full.rect;
            var u = block < blockSegmentsU.Length ? blockSegmentsU[block] : new Vector2(0f, 1f);
            var v = tierIndex >= 0 && tierIndex < tierContentV.Length ? tierContentV[tierIndex] : new Vector2(0f, 1f);
            var rect = new Rect(fr.x + fr.width * u.x, fr.y + fr.height * v.x, fr.width * (u.y - u.x), fr.height * (v.y - v.x));
            var sp = Sprite.Create(tex, rect, new Vector2(0.5f, 0f), full.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            sp.name = full.name + "_seg" + block;
            if (block < segs.Length) segs[block] = sp;
            return sp;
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
            target = renderers != null && renderers.Length > 0 ? renderers[0] : null;
            intactSprite = intact;
            damagedSprite = damaged;
            criticalSprite = critical;
            shatteredSprite = shattered;
            if (intact != null) Apply(CoverTier.Intact, force: true);   // 编辑器里也先截好，场景预览即是分块效果（运行时会重新截取）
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
