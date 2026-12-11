using System.Collections.Generic;
using SOA.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 底部 HUD 动效（纯表现，挂在 HUD Canvas 上，按节点名找控件，不改 CombatHudController 的逻辑）：
    ///   · 掉血：血条闪白 + 状态带按伤害比例抖一下；血量 &lt; 30% 时血条红色呼吸
    ///   · 掩体：每掉一格，从条尾崩出几块碎片（UI 对象池）
    ///   · FULL BURST：充满的瞬间按键弹一下 + 提示音；READY / Full Burst 期间外圈缓慢旋转、身后光晕呼吸
    /// </summary>
    public class HudJuice : MonoBehaviour
    {
        [SerializeField] float lowHpRatio = 0.3f;
        [SerializeField] int coverSegments = 20;

        Image _hpFill, _coverFill, _burstRing, _glow;
        RectTransform _band, _burstBtn;
        UiButtonPress _burstPress;
        Color _hpBase;
        Vector2 _bandRest;
        float _lastHp = -1f, _flash, _shake, _lastCover = -1f;
        bool _wasReady;
        bool _found;

        readonly List<Image> _shardPool = new List<Image>();
        readonly List<(Image img, Vector2 vel, float spin, float life)> _shards = new List<(Image, Vector2, float, float)>();

        static T FindByName<T>(Transform root, string name) where T : Component
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.GetComponent<T>();
            return null;
        }

        void TryFind()
        {
            if (_found) return;
            _hpFill = FindByName<Image>(transform, "HpFill");
            _coverFill = FindByName<Image>(transform, "CoverFill");
            _band = FindByName<RectTransform>(transform, "Bottom_StatusBand");
            var burst = FindByName<RectTransform>(transform, "UI07_BurstButton");
            _burstBtn = burst;
            if (burst != null)
            {
                _burstRing = FindByName<Image>(burst, "BurstRing");
                _burstPress = burst.GetComponent<UiButtonPress>();
                // 身后光晕：放在按键第一个子节点（最底层），READY 时呼吸
                var go = new GameObject("BurstGlow", typeof(RectTransform), typeof(Image));
                var rt = go.GetComponent<RectTransform>();
                rt.SetParent(burst, false);
                rt.SetAsFirstSibling();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = burst.sizeDelta * 1.8f;
                _glow = go.GetComponent<Image>();
                _glow.sprite = RuntimeSpriteFactory.GetSoftGlowSprite(128);
                _glow.raycastTarget = false;
                _glow.color = new Color(1f, 0.6f, 0.2f, 0f);
            }
            if (_hpFill != null) _hpBase = _hpFill.color;
            if (_band != null) _bandRest = _band.anchoredPosition;
            _found = _hpFill != null || _band != null || _burstBtn != null;
        }

        void Update()
        {
            var s = GameBootstrap.Session;
            if (s == null) return;
            TryFind();
            float dt = Time.unscaledDeltaTime, t = Time.unscaledTime;

            // ---- 血条 ----
            float hp = s.Player.hp, max = Mathf.Max(1f, s.Player.maxHp);
            if (_lastHp >= 0f && hp < _lastHp - 0.01f)
            {
                float frac = (_lastHp - hp) / max;
                _flash = 0.14f;
                _shake = Mathf.Max(_shake, Mathf.Clamp(frac * 120f, 3f, 12f));
            }
            _lastHp = hp;
            if (_hpFill != null)
            {
                Color c = _hpBase;
                if (hp / max < lowHpRatio)
                    c = Color.Lerp(_hpBase, new Color(1f, 0.1f, 0.1f, 1f), 0.5f + 0.5f * Mathf.Sin(t * 7f));   // 低血量红色呼吸
                if (_flash > 0f) { _flash -= dt; c = Color.Lerp(c, Color.white, Mathf.Clamp01(_flash / 0.14f)); }
                _hpFill.color = c;
            }
            if (_band != null)
            {
                // 只在抖动中（以及刚停下的那一帧）写 anchoredPosition：静止时每帧写同一个值也会让整条状态带所在 Canvas 走一次变换脏标记
                bool shaking = _shake > 0.05f;
                _shake = Mathf.MoveTowards(_shake, 0f, dt * 60f);
                if (shaking) _band.anchoredPosition = _bandRest + new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * _shake;
                else if (_band.anchoredPosition != _bandRest) _band.anchoredPosition = _bandRest;
            }

            // ---- 掩体碎格 ----
            var cover = s.Cover;
            float cr = cover.Max > 0f ? cover.Durability / cover.Max : 0f;
            if (_lastCover >= 0f && _coverFill != null)
            {
                int before = Mathf.CeilToInt(_lastCover * coverSegments), now = Mathf.CeilToInt(cr * coverSegments);
                for (int seg = before; seg > now; seg--) SpawnShards(seg / (float)coverSegments);
            }
            _lastCover = cr;
            UpdateShards(dt);

            // ---- FULL BURST ----
            var b = s.Burst;
            bool full = b.IsFullBurst, ready = b.GaugeFull && !full;
            if (ready && !_wasReady)
            {
                _burstPress?.Punch(0.18f);
                Sfx.Play(SfxId.UiReady, 0.7f);
            }
            _wasReady = ready;
            if (_burstRing != null && (ready || full) && !HudSkin.AngularBurst)   // 菱形印记外框不转（转起来像风车）；圆环皮肤才转
                _burstRing.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -t * (full ? 160f : 45f));
            if (_glow != null && HudSkin.AngularBurst && HudSkin.BurstGlowSprite != null && _glow.sprite != HudSkin.BurstGlowSprite)
            {
                _glow.sprite = HudSkin.BurstGlowSprite;                       // 光晕跟着换成菱形
                _glow.rectTransform.sizeDelta = _burstBtn.sizeDelta * 1.25f;
            }
            if (_glow != null)
            {
                float a = ready ? 0.35f + 0.25f * Mathf.Sin(t * 4f) : full ? 0.4f + 0.3f * Mathf.Sin(t * 10f) : 0f;
                var gc = full ? new Color(0.7f, 0.35f, 1f) : new Color(1f, 0.6f, 0.2f);
                _glow.color = new Color(gc.r, gc.g, gc.b, Mathf.MoveTowards(_glow.color.a, a, dt * 3f));
            }
        }

        // 碎片：小方块从当前条尾崩出，受“重力”下落、旋转、淡出（UI 对象池，不每次 new）
        void SpawnShards(float atRatio)
        {
            var bar = _coverFill.rectTransform;
            float x = Mathf.Lerp(-bar.rect.width * 0.5f, bar.rect.width * 0.5f, atRatio) + bar.rect.width * (0.5f - bar.pivot.x);
            for (int i = 0; i < 4; i++)
            {
                Image img = null;
                foreach (var p in _shardPool) if (!p.gameObject.activeSelf) { img = p; break; }
                if (img == null)
                {
                    if (_shardPool.Count >= 32) return;
                    var go = new GameObject("CoverShard", typeof(RectTransform), typeof(Image));
                    img = go.GetComponent<Image>();
                    img.raycastTarget = false;
                    img.rectTransform.SetParent(bar.parent, false);
                    _shardPool.Add(img);
                }
                img.gameObject.SetActive(true);
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = bar.anchorMin + (bar.anchorMax - bar.anchorMin) * 0.5f;
                rt.sizeDelta = new Vector2(Random.Range(7f, 13f), Random.Range(7f, 13f));
                rt.anchoredPosition = bar.anchoredPosition + new Vector2(x, 0f);
                rt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 90f));
                img.color = _coverFill.color;
                _shards.Add((img, new Vector2(Random.Range(-60f, 160f), Random.Range(120f, 260f)), Random.Range(-540f, 540f), 0.55f));
            }
        }

        void UpdateShards(float dt)
        {
            for (int i = _shards.Count - 1; i >= 0; i--)
            {
                var sh = _shards[i];
                sh.life -= dt;
                if (sh.img == null || sh.life <= 0f) { if (sh.img != null) sh.img.gameObject.SetActive(false); _shards.RemoveAt(i); continue; }
                sh.vel.y -= 900f * dt;
                var rt = sh.img.rectTransform;
                rt.anchoredPosition += sh.vel * dt;
                rt.localRotation *= Quaternion.Euler(0f, 0f, sh.spin * dt);
                var c = sh.img.color; c.a = Mathf.Clamp01(sh.life / 0.3f); sh.img.color = c;
                _shards[i] = sh;
            }
        }
    }
}
