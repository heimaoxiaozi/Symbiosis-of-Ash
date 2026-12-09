using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    /// <summary>
    /// 监听 CombatFeedbackBus，在指定 Canvas 容器下生成伤害飘字与简短枪火弹道线。
    /// </summary>
    public class DamageNumberSpawner : MonoBehaviour
    {
        [SerializeField] RectTransform container;
        [SerializeField] FloatingDamageText prefab;
        [SerializeField] Camera worldCamera;

        Font _font;

        void Awake()
        {
            if (worldCamera == null) worldCamera = Camera.main;
            _font = GothicUiTheme.GetDefaultFont();
        }

        void OnEnable()
        {
            CombatFeedbackBus.DamagePopupRequested += OnDamagePopup;
            CombatFeedbackBus.ShotTracerRequested += OnShotTracer;
        }

        void OnDisable()
        {
            CombatFeedbackBus.DamagePopupRequested -= OnDamagePopup;
            CombatFeedbackBus.ShotTracerRequested -= OnShotTracer;
        }

        public void SetContainer(RectTransform rt) => container = rt;
        public void SetPrefab(FloatingDamageText p) => prefab = p;

        void OnDamagePopup(CombatFeedbackBus.DamagePopupEvent evt)
        {
            if (container == null) return;
            FloatingDamageText inst;
            Text textComp;

            if (prefab != null)
            {
                inst = Instantiate(prefab, container);
                textComp = inst.GetComponent<Text>() ?? inst.GetComponentInChildren<Text>();
            }
            else
            {
                var go = new GameObject("DmgPopup", typeof(RectTransform), typeof(Text), typeof(Outline), typeof(FloatingDamageText));
                go.transform.SetParent(container, false);
                textComp = go.GetComponent<Text>();
                textComp.font = _font;
                textComp.alignment = TextAnchor.MiddleCenter;
                textComp.fontStyle = FontStyle.Bold;
                textComp.raycastTarget = false;
                textComp.horizontalOverflow = HorizontalWrapMode.Overflow;
                textComp.verticalOverflow = VerticalWrapMode.Overflow;
                var ol = go.GetComponent<Outline>();
                ol.effectColor = new Color(0.05f, 0.02f, 0.03f, 0.95f);
                ol.effectDistance = new Vector2(2f, -2f);
                inst = go.GetComponent<FloatingDamageText>();
            }

            inst.Initialize(textComp, worldCamera, evt.worldPosition, evt.amount, evt.isCritical, evt.isPlayerTarget);
        }

        void OnShotTracer(CombatFeedbackBus.ShotTracerEvent evt)
        {
            StartCoroutine(ShowTracer(evt.from, evt.to, evt.isCritical));
        }

        IEnumerator ShowTracer(Vector3 from, Vector3 to, bool crit)
        {
            var go = new GameObject("ShotTracer");
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 3;
            Vector3 mid = Vector3.Lerp(from, to, 0.65f) + Vector3.up * (crit ? 0.12f : 0.04f);
            lr.SetPosition(0, from);
            lr.SetPosition(1, mid);
            lr.SetPosition(2, to);
            lr.numCapVertices = 4;

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            var mat = new Material(shader);
            var startCol = crit ? new Color(1f, 0.22f, 0.14f, 1f) : new Color(1f, 0.86f, 0.48f, 0.95f);
            var endCol = crit ? new Color(1f, 0.65f, 0.25f, 0.85f) : new Color(1f, 0.52f, 0.18f, 0.2f);
            mat.color = startCol;
            lr.material = mat;

            // 命中闪光球
            var spark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            spark.name = "HitSpark";
            Destroy(spark.GetComponent<Collider>());
            spark.transform.position = to;
            spark.transform.localScale = Vector3.one * (crit ? 0.55f : 0.24f);
            var sr = spark.GetComponent<Renderer>();
            if (sr != null) sr.sharedMaterial = mat;

            float dur = crit ? 0.18f : 0.095f;
            float elapsed = 0f;
            float baseW = crit ? 0.16f : 0.075f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Clamp01(elapsed / dur);
                lr.startWidth = baseW * k;
                lr.endWidth = baseW * 0.25f * k;
                lr.startColor = new Color(startCol.r, startCol.g, startCol.b, startCol.a * k);
                lr.endColor = new Color(endCol.r, endCol.g, endCol.b, endCol.a * k);
                spark.transform.localScale = Vector3.one * ((crit ? 0.65f : 0.28f) * k);
                yield return null;
            }
            Destroy(spark);
            Destroy(mat);
            Destroy(go);
        }
    }
}
