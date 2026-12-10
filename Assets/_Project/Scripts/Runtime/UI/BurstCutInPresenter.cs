using SOA.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// FULL BURST 开场特写（NIKKE 式 cut-in）：触发瞬间画面压暗，三名角色的半身特写依次斜切划过（右 → 左），
    /// 配速度线与一次顿帧，约 1 秒后回到战场。纯表现层：只订阅 EventBus 的 FullBurstTriggered，不改战斗规则。
    /// 特写图放在 Resources/BurstCutIn/cutin_{artKey}.png（白底已去底的 16:9 半身图）。
    /// </summary>
    public class BurstCutInPresenter : MonoBehaviour
    {
        [SerializeField] string[] order = { "ash", "ironjaw", "weeping_halo" };
        [SerializeField] Color[] stripColors =
        {
            new Color(0.36f, 0.2f, 0.08f, 0.96f),    // 烬：暗琥珀（原纯亮色块太像占位色）
            new Color(0.38f, 0.1f, 0.05f, 0.96f),    // 铁证：暗熔火
            new Color(0.2f, 0.09f, 0.36f, 0.96f),    // 泣环：暗紫
        };
        [Tooltip("单条特写从进场到离场的时长（秒，不受顿帧影响）")]
        [SerializeField] float stripDuration = 0.62f;
        [Tooltip("相邻两条特写的出场间隔（秒）")]
        [SerializeField] float stagger = 0.16f;
        [Tooltip("特写条高度（参考分辨率单位）")]
        [SerializeField] float stripHeight = 420f;
        [Range(-30f, 30f)] [SerializeField] float slantDegrees = -9f;
        [Range(0f, 1f)] [SerializeField] float dimAlpha = 0.5f;

        RectTransform _root;
        Image _dim;
        RectTransform[] _strips;
        RectTransform[][] _lines;
        float _t = -1f;
        GameSession _session;

        void OnEnable()
        {
            GameBootstrap.SessionReady += Bind;
            if (GameBootstrap.Session != null) Bind(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= Bind;
            if (_session != null) _session.Bus.Unsubscribe<FullBurstTriggered>(OnFullBurst);
            _session = null;
        }

        void Bind(GameSession s)
        {
            if (_session != null) _session.Bus.Unsubscribe<FullBurstTriggered>(OnFullBurst);
            _session = s;
            _session?.Bus.Subscribe<FullBurstTriggered>(OnFullBurst);
        }

        void OnFullBurst(FullBurstTriggered evt)
        {
            Build();
            _t = 0f;
            _root.gameObject.SetActive(true);
            _root.SetAsLastSibling();
            CombatFeedbackBus.RaiseHitStop(0.1f);
        }

        void Build()
        {
            if (_root != null) return;
            var go = new GameObject("BurstCutIn", typeof(RectTransform));
            _root = go.GetComponent<RectTransform>();
            _root.SetParent(transform, false);
            _root.anchorMin = Vector2.zero; _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;

            _dim = NewImage("Dim", _root, Color.black);
            Stretch(_dim.rectTransform);
            _dim.raycastTarget = false;

            int n = order.Length;
            _strips = new RectTransform[n];
            _lines = new RectTransform[n][];
            for (int i = 0; i < n; i++)
            {
                // 条带本身是色块 + Mask（模板裁切，支持倾斜；用默认 UI 材质，不新建 Shader）
                var stripBg = NewImage("Strip_" + order[i], _root, stripColors[Mathf.Min(i, stripColors.Length - 1)]);
                var strip = stripBg.rectTransform;
                stripBg.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                strip.anchorMin = strip.anchorMax = new Vector2(0.5f, 0.5f);
                strip.sizeDelta = new Vector2(2200f, stripHeight);
                strip.localRotation = Quaternion.Euler(0f, 0f, slantDegrees);

                // 角色主题色的亮光晕：条带中间偏右一团径向亮色（用 Unity 内置圆形 UI 贴图，不新建 Shader）
                var accent = stripColors[Mathf.Min(i, stripColors.Length - 1)];
                var glow = NewImage("Glow", strip, new Color(Mathf.Min(1f, accent.r * 2.6f), Mathf.Min(1f, accent.g * 2.6f), Mathf.Min(1f, accent.b * 2.6f), 0.55f));
                glow.sprite = RuntimeSpriteFactory.GetSoftGlowSprite(128);
                glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                glow.rectTransform.sizeDelta = new Vector2(1500f, stripHeight * 1.6f);
                glow.rectTransform.anchoredPosition = new Vector2(220f, 0f);
                // 上下两道亮边：切角条带的硬边，替代纯色块
                for (int e = 0; e < 2; e++)
                {
                    var edge = NewImage("Edge" + e, strip, new Color(1f, 0.92f, 0.75f, 0.9f)).rectTransform;
                    edge.anchorMin = new Vector2(0f, e); edge.anchorMax = new Vector2(1f, e);
                    edge.pivot = new Vector2(0.5f, e);
                    edge.sizeDelta = new Vector2(0f, 6f);
                    edge.anchoredPosition = Vector2.zero;
                }

                // 速度线：细长亮条，随特写一起横向滑动
                _lines[i] = new RectTransform[12];
                for (int k = 0; k < 12; k++)
                {
                    var l = NewImage("Line" + k, strip, new Color(1f, 1f, 1f, Random.Range(0.18f, 0.45f))).rectTransform;
                    l.anchorMin = l.anchorMax = new Vector2(0.5f, 0.5f);
                    l.sizeDelta = new Vector2(Random.Range(260f, 620f), Random.Range(4f, 10f));
                    l.anchoredPosition = new Vector2(Random.Range(-900f, 900f), Random.Range(-stripHeight * 0.45f, stripHeight * 0.45f));
                    _lines[i][k] = l;
                }

                var art = NewImage("Art", strip, Color.white);
                art.sprite = LoadCutIn(order[i]);
                art.preserveAspect = true;
                var ar = art.rectTransform;
                ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
                ar.sizeDelta = new Vector2(stripHeight * 1.9f * 16f / 9f, stripHeight * 1.9f);   // 比条带高：头部上缘被条带裁切，更有冲击力
                ar.anchoredPosition = new Vector2(120f, -stripHeight * 0.18f);
                ar.localRotation = Quaternion.Euler(0f, 0f, -slantDegrees);                         // 人物本身保持水平
                art.enabled = art.sprite != null;
                _strips[i] = strip;
            }
            _root.gameObject.SetActive(false);
        }

        Image _flash;
        float _flashT = -1f;

        /// <summary>特写结束、回到战场的一瞬：全屏闪白 + 镜头重震 + 三人同时点火（脚下能量环 / 武器爆光 / 能量柱）。</summary>
        void Ignite()
        {
            if (_flash == null)
            {
                _flash = NewImage("IgniteFlash", transform, Color.white);
                Stretch(_flash.rectTransform);
            }
            _flash.transform.SetAsLastSibling();
            _flash.gameObject.SetActive(true);
            _flashT = 0f;
            CombatFeedbackBus.RaiseCameraShake(0.35f, 0.3f);
            foreach (var w in WeaponPresenter.Active.ToArray()) w.PlayBurstIgnite(1.1f);   // 静态注册表（Unity 6 已弃用带排序参数的 FindObjectsByType）
        }

        void UpdateFlash()
        {
            if (_flashT < 0f || _flash == null) return;
            _flashT += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(1f - _flashT / 0.3f);
            _flash.color = new Color(1f, 0.95f, 0.85f, 0.3f * a * a);   // 轻闪（原 0.75 太刺眼）
            if (_flashT >= 0.3f) { _flashT = -1f; _flash.gameObject.SetActive(false); }
        }

        void Update()
        {
            UpdateFlash();
            if (_t < 0f || _root == null) return;
            _t += Time.unscaledDeltaTime;
            int n = _strips.Length;
            float total = stagger * (n - 1) + stripDuration;
            // 压暗：快速淡入，最后 0.2 秒淡出
            float dimK = Mathf.Clamp01(_t / 0.08f) * Mathf.Clamp01((total - _t) / 0.2f);
            _dim.color = new Color(0f, 0f, 0f, dimAlpha * dimK);

            for (int i = 0; i < n; i++)
            {
                float u = (_t - i * stagger) / stripDuration;
                var strip = _strips[i];
                bool on = u > 0f && u < 1f;
                if (strip.gameObject.activeSelf != on) strip.gameObject.SetActive(on);
                if (!on) continue;
                // 进场（快）→ 停留微漂移 → 离场（加速）
                float x;
                if (u < 0.3f) { float k = u / 0.3f; x = Mathf.Lerp(1500f, 40f, 1f - (1f - k) * (1f - k) * (1f - k)); }
                else if (u < 0.75f) x = Mathf.Lerp(40f, -40f, (u - 0.3f) / 0.45f);
                else { float k = (u - 0.75f) / 0.25f; x = Mathf.Lerp(-40f, -1600f, k * k); }
                float y = (n == 1 ? 0f : Mathf.Lerp(stripHeight * 0.9f, -stripHeight * 0.9f, i / (float)(n - 1)));
                strip.anchoredPosition = new Vector2(x, y);
                var lines = _lines[i];
                for (int k = 0; k < lines.Length; k++)
                {
                    var p = lines[k].anchoredPosition;
                    p.x -= Time.unscaledDeltaTime * (1800f + k * 260f);
                    if (p.x < -1200f) p.x += 2400f;
                    lines[k].anchoredPosition = p;
                }
            }
            if (_t >= total)
            {
                _t = -1f;
                _root.gameObject.SetActive(false);
                Ignite();
            }
        }

        static Sprite LoadCutIn(string key)
        {
            var sp = Resources.Load<Sprite>("BurstCutIn/cutin_" + key);
            if (sp != null) return sp;
            var tex = Resources.Load<Texture2D>("BurstCutIn/cutin_" + key);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        static Image NewImage(string name, Transform parent, Color c)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
