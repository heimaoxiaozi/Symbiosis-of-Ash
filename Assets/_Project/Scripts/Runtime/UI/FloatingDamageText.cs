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

        RectTransform _rt;
        Vector3 _worldPos;
        Vector2 _screenJitter;
        float _elapsed;
        Color _baseColor;
        Camera _cam;

        public void Initialize(Text textComp, Camera cam, Vector3 worldPos, float amount, bool isCritical, bool isPlayerTarget)
        {
            if (textComp != null) label = textComp;
            _rt = GetComponent<RectTransform>();
            _cam = cam != null ? cam : Camera.main;
            _worldPos = worldPos;
            _screenJitter = new Vector2(Random.Range(-28f, 28f), Random.Range(-10f, 18f));
            _elapsed = 0f;

            if (label != null)
            {
                if (isCritical)
                {
                    label.text = $"CRIT! -{Mathf.RoundToInt(amount)}";
                    label.fontSize = 44;
                    _baseColor = new Color(1f, 0.24f, 0.20f, 1f);
                }
                else if (isPlayerTarget)
                {
                    label.text = $"-{Mathf.RoundToInt(amount)}";
                    label.fontSize = 34;
                    _baseColor = new Color(0.95f, 0.35f, 0.45f, 1f);
                }
                else
                {
                    label.text = $"{Mathf.RoundToInt(amount)}";
                    label.fontSize = 32;
                    _baseColor = new Color(0.95f, 0.88f, 0.72f, 1f);
                }
                label.color = _baseColor;
            }
            UpdatePosition();
        }

        void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= lifetime)
            {
                Destroy(gameObject);
                return;
            }
            UpdatePosition();

            float t = _elapsed / lifetime;
            float scale = t < 0.15f ? Mathf.Lerp(1.35f, 1f, t / 0.15f) : 1f;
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
            _rt.position = new Vector3(sp.x + _screenJitter.x, sp.y + _screenJitter.y + _elapsed * riseSpeed, 0f);
        }
    }
}
