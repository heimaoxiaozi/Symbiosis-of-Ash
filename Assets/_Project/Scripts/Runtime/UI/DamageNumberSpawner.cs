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

        // 跳字防重叠：0.45s 内落在同一处（1.2m 内）的跳字依次往上错开一行、左右交错，不再糊成一团
        readonly System.Collections.Generic.List<(Vector3 pos, float time)> _recent = new System.Collections.Generic.List<(Vector3, float)>();

        Vector3 Destack(Vector3 p)
        {
            float now = Time.unscaledTime;
            for (int i = _recent.Count - 1; i >= 0; i--) if (now - _recent[i].time > 0.45f) _recent.RemoveAt(i);   // 不用 RemoveAll(lambda)：闭包捕获 now，每次生成跳字都分配
            int n = 0;
            foreach (var r in _recent) if ((r.pos - p).sqrMagnitude < 1.44f) n++;
            _recent.Add((p, now));
            if (n == 0) return p;
            float side = (n % 2 == 1 ? 1f : -1f) * 0.22f;
            return p + Vector3.up * (0.42f * n) + Vector3.right * side;
        }

        // 连射跳字合并（规则在 Core）：同一目标 0.3s 内的普通伤害累加成一个数字
        readonly SOA.Core.Combat.DamagePopupCoalescer _coalescer = new SOA.Core.Combat.DamagePopupCoalescer(0.3f);
        readonly System.Collections.Generic.Dictionary<int, Vector3> _lastPos = new System.Collections.Generic.Dictionary<int, Vector3>();
        readonly System.Collections.Generic.List<SOA.Core.Combat.DamagePopupCoalescer.Popup> _flush = new System.Collections.Generic.List<SOA.Core.Combat.DamagePopupCoalescer.Popup>();

        void OnDamagePopup(CombatFeedbackBus.DamagePopupEvent evt)
        {
            if (container == null) return;
            if (evt.targetKey != 0) _lastPos[evt.targetKey] = evt.worldPosition;
            if (!_coalescer.Add(evt.targetKey, evt.amount, Time.unscaledTime, evt.isCritical || evt.isPlayerTarget)) return;
            Spawn(evt);
        }

        void Update()
        {
            if (_coalescer.PendingCount == 0) return;
            _flush.Clear();
            _coalescer.Flush(Time.unscaledTime, _flush);
            foreach (var p in _flush)
            {
                if (!_lastPos.TryGetValue(p.key, out var pos)) continue;
                Spawn(new CombatFeedbackBus.DamagePopupEvent { worldPosition = pos, amount = p.amount });
                _lastPos.Remove(p.key);
            }
        }

        // ---- 跳字对象池：原来每个数字 Instantiate + 0.85s 后 Destroy，连射时每秒十几次 GameObject 创建销毁 ----
        // 池规则在 Core（SOA.Core.RecyclePool，有单元测试）；新建交给 Spawn 里原有的 prefab / 程序化两条路径
        SOA.Core.RecyclePool<FloatingDamageText> _pool;
        readonly System.Collections.Generic.Dictionary<FloatingDamageText, Text> _texts = new System.Collections.Generic.Dictionary<FloatingDamageText, Text>();
        System.Action<FloatingDamageText> _releaseCb;
        const int PoolCapacity = 48;

        SOA.Core.RecyclePool<FloatingDamageText> Pool => _pool ??= new SOA.Core.RecyclePool<FloatingDamageText>(
            () => null,                                   // 池空时返回 null，由 Spawn 自己新建（需要 container / prefab 等上下文）
            p => p != null,                               // 换场景被销毁的跳过（Unity 判空）
            p => { _texts.Remove(p); Destroy(p.gameObject); },
            PoolCapacity);

        void Release(FloatingDamageText inst)
        {
            if (inst == null) return;
            inst.gameObject.SetActive(false);
            Pool.Return(inst);
        }

        void Spawn(CombatFeedbackBus.DamagePopupEvent evt)
        {
            evt.worldPosition = Destack(evt.worldPosition);
            FloatingDamageText inst;
            Text textComp;

            var pooled = Pool.Rent(out bool reused);
            if (reused)
            {
                pooled.gameObject.SetActive(true);
                pooled.transform.SetAsLastSibling();          // 新数字画在最上层
                pooled.Initialize(_texts.TryGetValue(pooled, out var pt) ? pt : null, worldCamera, evt.worldPosition, evt.amount, evt.isCritical, evt.isPlayerTarget);
                return;
            }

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

            if (_releaseCb == null) _releaseCb = Release;
            inst.SetReleaseCallback(_releaseCb);
            _texts[inst] = textComp;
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

            var shader = ShaderLibrary.Sprite;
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

            float dur = crit ? 0.2f : 0.12f;
            float elapsed = 0f;
            float baseW = crit ? 0.24f : 0.13f;   // 弹道光束加粗，竖屏下读得清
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
