using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 单个伤害飘字组件：挂在 uGUI Text 节点上，按世界坐标投影到屏幕并向上漂浮淡出。
    /// </summary>
    public class FloatingDamageText : MonoBehaviour
    {
        [SerializeField] Text label;
        [SerializeField] float lifetime = 0.85f;
        [SerializeField] float riseSpeed = 95f;
        [SerializeField] float heavyThreshold = 40f; // 超过此伤害按“高伤”分级表现

        RectTransform _rt;
        Vector3 _worldPos;
        Vector2 _screenJitter;
        float _elapsed;
        Color _baseColor;
        Camera _cam;

        // 分级表现参数（弱点/暴击 > 高伤 > 普通），由 Initialize 按类型填入
        float _lifetime;
        float _rise;
        float _popScale;
        float _popTime;

        public void Initialize(Text textComp, Camera cam, Vector3 worldPos, float amount, bool isCritical, bool isPlayerTarget)
        {
            if (textComp != null) label = textComp;
            _rt = GetComponent<RectTransform>();
            _cam = cam != null ? cam : Camera.main;
            _worldPos = worldPos;
            _screenJitter = new Vector2(Random.Range(-26f, 26f), Random.Range(-8f, 16f));
            _elapsed = 0f;

            int rounded = Mathf.RoundToInt(amount);
            // 默认普通档
            _lifetime = lifetime;
            _rise = riseSpeed;
            _popScale = 1.3f;
            _popTime = 0.15f;

            if (label != null)
            {
                if (isCritical)
                {
                    // 弱点暴露命中 / 暴击：暖金大字 + 强弹跳 + 漂得更高更久
                    label.text = $"弱点 -{rounded}";
                    label.fontSize = 52;
                    label.fontStyle = FontStyle.BoldAndItalic;
                    _baseColor = GothicUiTheme.DamageWeak;
                    _lifetime = lifetime * 1.2f;
                    _rise = riseSpeed * 1.25f;
                    _popScale = 1.7f;
                    _popTime = 0.22f;
                }
                else if (isPlayerTarget)
                {
                    // 主角受伤：赤红
                    label.text = $"-{rounded}";
                    label.fontSize = 34;
                    label.fontStyle = FontStyle.Bold;
                    _baseColor = GothicUiTheme.DamageOnPlayer;
                }
                else if (amount >= heavyThreshold)
                {
                    // 高伤：赤橙中字 + 中等弹跳
                    label.text = $"{rounded}";
                    label.fontSize = 40;
                    label.fontStyle = FontStyle.Bold;
                    _baseColor = GothicUiTheme.DamageHeavy;
                    _rise = riseSpeed * 1.1f;
                    _popScale = 1.5f;
                    _popTime = 0.18f;
                }
                else
                {
                    // 普通：骨白小字
                    label.text = $"{rounded}";
                    label.fontSize = 34;
                    label.fontStyle = FontStyle.Bold;
                    _baseColor = GothicUiTheme.DamageNormal;
                }
                label.color = _baseColor;
                // 对比度：加粗描边（3px 近黑），在亮面废墟底图 / 火光上也读得清
                var ol = label.GetComponent<Outline>();
                if (ol != null) { ol.effectColor = new Color(0.03f, 0.01f, 0.02f, 0.95f); ol.effectDistance = new Vector2(3f, -3f); }
            }
            UpdatePosition();
        }

        void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _lifetime)
            {
                Destroy(gameObject);
                return;
            }
            UpdatePosition();

            float t = _elapsed / _lifetime;
            // 入场弹跳：从 _popScale 收到 1，再做一次极轻微的回弹
            float scale;
            if (t < _popTime) scale = Mathf.Lerp(_popScale, 1f, t / _popTime);
            else scale = 1f + 0.04f * Mathf.Sin((t - _popTime) * 10f) * (1f - t);
            if (_rt != null) _rt.localScale = Vector3.one * scale;
            if (label != null)
            {
                var c = _baseColor;
                c.a = t > 0.55f ? Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f) : 1f;
                label.color = c;
            }
        }

        void UpdatePosition()
        {
            if (_rt == null || _cam == null) return;
            var sp = _cam.WorldToScreenPoint(_worldPos);
            if (sp.z < 0f)
            {
                _rt.gameObject.SetActive(false);
                return;
            }
            // 夹在安全边距内：敌人站在画面边缘时跳字不被裁掉一半（边距按文字框宽度的一半 + 2% 屏宽）
            float halfW = _rt.rect.width * _rt.lossyScale.x * 0.5f + Screen.width * 0.02f;
            float halfH = _rt.rect.height * _rt.lossyScale.y * 0.5f + Screen.height * 0.01f;
            float x = Mathf.Clamp(sp.x + _screenJitter.x, halfW, Mathf.Max(halfW, Screen.width - halfW));
            float y = Mathf.Clamp(sp.y + _screenJitter.y + _elapsed * _rise, halfH, Mathf.Max(halfH, Screen.height - halfH));
            _rt.position = new Vector3(x, y, 0f);
        }
    }
}
