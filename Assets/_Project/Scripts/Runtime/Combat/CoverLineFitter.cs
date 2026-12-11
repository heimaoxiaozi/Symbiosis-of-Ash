using System.Collections.Generic;
using SOA.Core.Combat;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 前景掩体防穿帮（挂在 _CoverLine_Foreground 根节点上）：
    ///   1. 高度对齐：按当前镜头透视，把墙高缩放到“墙顶在小队身上挡到 combat.cover.occlusionTargetRatio（膝盖～大腿中段）”，
    ///      公式在 Core（CoverOcclusion.WallTopFor），这里只做空间查询（镜头 / 角色位置、立绘高度）。
    ///   2. Cover 下沉：把每个角色实际被挡到的比例回传给 ICoverOcclusionView，角色据此算出下沉深度，保证蹲伏后整个人藏到墙后。
    ///   3. 层级校验：掩体为不透明几何（Geometry 队列、写深度），角色为 Alpha Clip（AlphaTest 队列、写深度）——
    ///      同一套深度测试下，离镜头更近的掩体必然盖住角色下半身；若有人把材质改成半透明（不写深度）会在 Console 警告。
    /// 镜头抖动 / 前瞻平滑会被低通，墙高不会跟着抖。
    /// </summary>
    [DisallowMultipleComponent]
    public class CoverLineFitter : MonoBehaviour
    {
        [Tooltip("构建时墙顶（含顶沿）的世界高度（米），缩放以此为基准")]
        [SerializeField] float designTop = 1.05f;
        [Tooltip("墙面所在的世界 Z（镜头与小队之间）")]
        [SerializeField] float wallZ = -0.95f;
        [Tooltip("镜头位置低通（越大越跟手）；用于滤掉镜头抖动")]
        [SerializeField] float cameraSmoothing = 3f;
        [Tooltip("墙高缩放允许范围（防止异常镜头把墙拉得离谱）")]
        [SerializeField] Vector2 scaleClamp = new Vector2(0.3f, 1.6f);

        readonly List<Component> _squad = new List<Component>();
        // 每个队员的立绘接口缓存：原来每帧对每人做 2 次 GetComponentInChildren（立绘骨骼节点多，整棵子树遍历），
        // 改为在 RefreshSquad（每秒一次）里取一次
        readonly Dictionary<Component, (IWeaponMountView mount, ICoverOcclusionView occ)> _views = new Dictionary<Component, (IWeaponMountView, ICoverOcclusionView)>();
        float _refreshAt, _camY, _camZ;
        bool _camInit, _validated;

        public void Configure(float top, float z) { designTop = top; wallZ = z; }

        const string ContactShadowName = "CoverContactShadow";

        void Start()
        {
            // 掩体脚下接触阴影：沿墙根铺一条柔和暗带，压实掩体与地面（世界坐标静止，不随角色 / 镜头抖动）
            // 拆分掩体：每一块脚下各铺一条（块的世界宽度 / 位置）；没有分块时退回整条墙线
            var barrier = GetComponentInChildren<CoverBarrierView>(true);
            bool any = false;
            if (barrier != null)
                foreach (var bsr in barrier.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (bsr == null || bsr.sprite == null || bsr.gameObject.name == ContactShadowName) continue;
                    var b = bsr.bounds;
                    MakeContactShadow(new Vector3(b.center.x, 0.012f, bsr.transform.position.z - 0.12f), b.size.x);
                    any = true;
                }
            if (!any) MakeContactShadow(new Vector3(transform.position.x, 0.012f, wallZ - 0.15f), 6f);
        }

        void MakeContactShadow(Vector3 pos, float span)
        {
            var go = new GameObject(ContactShadowName);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(span * 1.08f, 1.1f, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = ActorMaterialFactory.BlobShadow;
            sr.color = new Color(1f, 1f, 1f, 0.9f);
            sr.sortingOrder = -20;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
        }

        /// <summary>掩体墙所在世界 Z（怪物攻击落点用）。</summary>
        public float WallZ => wallZ;
        /// <summary>当前墙顶世界高度（米）。</summary>
        public float WallTop => designTop * transform.localScale.y;

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var s = GameBootstrap.Session;
            var tune = s != null ? s.CombatTuning.cover : null;
            float ratio = tune != null ? tune.occlusionTargetRatio : 0.36f;
            float peek = tune != null ? tune.coverPeekRatio : 0f;

            var cp = cam.transform.position;
            if (!_camInit) { _camY = cp.y; _camZ = cp.z; _camInit = true; }
            float k = 1f - Mathf.Exp(-cameraSmoothing * Time.unscaledDeltaTime);
            _camY = Mathf.Lerp(_camY, cp.y, k);
            _camZ = Mathf.Lerp(_camZ, cp.z, k);
            if (_camZ >= wallZ - 0.05f) return;   // 镜头跑到墙前面：几何不成立，保持现状

            if (Time.unscaledTime >= _refreshAt) { RefreshSquad(); _refreshAt = Time.unscaledTime + 1f; }

            // 0. 掩体在小队身后（NIKKE 式布局）：角色在前景完整可见，不缩放墙高；
            //    Cover 不往地面里沉（否则脚 / 腿陷进地面、与掩体底部糊成一片）——脚底贴地，靠蹲伏姿态图 + 缩放藏身
            if (WallBehindSquad())
            {
                transform.localScale = Vector3.one;
                foreach (var c in _squad)
                {
                    if (!TryActor(c, _views, out _, out _, out var occView)) continue;
                    occView?.SetCoverSink(0f);
                }
                if (!_validated) { _validated = true; ValidateLayering(); }
                return;
            }

            // 1. 前景掩体：让墙顶在每个角色身上都挡到 ratio × 身高，取平均（三人身高 / 纵深相近）
            float sum = 0f; int n = 0;
            foreach (var c in _squad)
            {
                if (!TryActor(c, _views, out float h, out float z, out _)) continue;
                sum += CoverOcclusion.WallTopFor(_camY, _camZ, ratio * h, wallZ, z);
                n++;
            }
            if (n == 0) return;
            float top = sum / n;
            float sy = Mathf.Clamp(top / Mathf.Max(0.05f, designTop), scaleClamp.x, scaleClamp.y);
            transform.localScale = new Vector3(1f, sy, 1f);
            top = designTop * sy;

            // 2. 每个角色实际被挡到的比例 → Cover 下沉深度
            foreach (var c in _squad)
            {
                if (!TryActor(c, _views, out float h, out float z, out var occView)) continue;
                float occ = CoverOcclusion.ProjectedHeight(_camY, _camZ, top, wallZ, z) / h;
                occView?.SetCoverOcclusion(occ, peek);
            }

            if (!_validated) { _validated = true; ValidateLayering(); }
        }

        bool WallBehindSquad()
        {
            foreach (var c in _squad) if (c != null && c.transform.position.z < wallZ) return true;
            return false;
        }

        void RefreshSquad()
        {
            _squad.Clear();
            // 不用 FindObjectsByType（Unity 6 已弃用带排序参数的重载）：主角单例 + 伙伴静态注册表
            var player = FindAnyObjectByType<PlayerActor>();
            if (player != null) _squad.Add(player);
            foreach (var c in CompanionAgent.Active) if (c != null) _squad.Add(c);
            _views.Clear();
            foreach (var c in _squad)
                _views[c] = (c.GetComponentInChildren<IWeaponMountView>(true), c.GetComponentInChildren<ICoverOcclusionView>(true));
        }

        static bool TryActor(Component c, Dictionary<Component, (IWeaponMountView mount, ICoverOcclusionView occ)> views, out float height, out float z, out ICoverOcclusionView occ)
        {
            height = 0f; z = 0f; occ = null;
            if (c == null || !c.gameObject.activeInHierarchy) return false;
            if (c is CompanionAgent ca && ca.Data == null) return false;   // 空槽（隐藏）不参与
            if (!views.TryGetValue(c, out var v) || (v.mount is Object dead && dead == null))
            {
                // 缓存缺失或立绘组件已被重建：当场重取一次（不必等下一次 RefreshSquad）
                v = (c.GetComponentInChildren<IWeaponMountView>(true), c.GetComponentInChildren<ICoverOcclusionView>(true));
                views[c] = v;
            }
            var mount = v.mount;
            if (mount == null || (mount is Object uo && uo == null) || mount.WorldHeight <= 0.1f) return false;   // 接口引用要按 Unity 规则判空（已销毁）
            height = mount.WorldHeight;
            z = c.transform.position.z;
            occ = v.occ is Object oo && oo == null ? null : v.occ;
            return true;
        }

        /// <summary>层级校验：掩体不透明且先于角色绘制；角色写深度。只校验 + 警告，不改材质。</summary>
        void ValidateLayering()
        {
            int wallBad = 0, actorBad = 0;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name == ContactShadowName) continue;   // 墙根接触阴影是贴地透明片，排序自管，不参与遮挡校验
                r.sortingOrder = WallBehindSquad() ? -10 : 10;          // 身后掩体排在角色之前绘制；前景掩体排在之后
                var m = r.sharedMaterial;
                if (m != null && m.renderQueue > 2450) { wallBad++; Debug.LogWarning($"[SOA] 掩体 {r.name} 材质队列 {m.renderQueue} 为半透明，可能不写深度、挡不住角色下半身"); }
            }
            foreach (var c in _squad)
            {
                if (c == null) continue;
                foreach (var r in c.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = r.sharedMaterial;
                    if (m != null && m.renderQueue > 2500) { actorBad++; Debug.LogWarning($"[SOA] 角色 {c.name} 立绘材质队列 {m.renderQueue} 为半透明，会穿过前景掩体"); }
                }
            }
            Debug.Log($"[SOA] 掩体遮挡校验（{(WallBehindSquad() ? "掩体在小队身后，角色完整可见" : "前景掩体遮挡下半身")}）：墙顶 {designTop * transform.localScale.y:0.00}m（挡到身高 {(GameBootstrap.Session != null ? GameBootstrap.Session.CombatTuning.cover.occlusionTargetRatio : 0.36f):P0}），掩体异常 {wallBad}，角色异常 {actorBad}");
        }
    }
}
