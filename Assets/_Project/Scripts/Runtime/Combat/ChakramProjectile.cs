using System;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 【泣环】紫电荆棘环刃：独立飞行物实体（投掷回旋类武器）。
    ///   出手：从手部 MuzzlePoint 激活，沿纵深弧线（二次贝塞尔）飞向目标，带自旋与紫电拖尾，远近由透视自然缩放；
    ///   命中：回调 onHit（伤害 / 控场由调用方结算）+ 紫电爆闪；
    ///   回旋：按镜像弧线飞回“此刻”的手部位置，抵达后隐藏回收。
    /// 每名投掷者只持有一把：在空中时 InFlight = true，调用方不得再次出手 —— 杜绝“空中悬着一把、又飞出一把”。
    /// 环刃在空中时，本体由 IWeaponMountView.SetHandEmpty 切到空手姿态（qihuan_throw_release），飞回后恢复持刃待机（qihuan_idle_ready），
    /// 场上永远只有一把环刃。
    /// 贴图来自 art.json 的 projectileSprite（qihuan_chakram_blade），命中爆裂来自 hitVfxSprite（vfx_purple_lightning_burst）；
    /// 缺失时分别回退程序化紫色圆环 / 程序化柔光爆闪，不报错。
    /// </summary>
    public class ChakramProjectile : MonoBehaviour
    {
        [SerializeField] float size = 0.9f;            // 环刃直径（米）
        [SerializeField] float outSpeed = 15f;          // 去程速度（米/秒）
        [SerializeField] float returnDuration = 0.42f;  // 回程时长（秒）
        [SerializeField] float arcHeight = 1.4f;        // 弧线拱高（米）
        [SerializeField] float sideCurve = 1.1f;        // 侧向弧度（米），去程与回程相反 → 回旋轨迹
        [SerializeField] float spinDegPerSec = 1260f;
        [SerializeField] float discTilt = 52f;          // 盘面相对镜头的倾角：飞行时呈斜置旋转的圆盘（不是一块正对镜头的贴片）
        [SerializeField] float ghostInterval = 0.03f;   // 残影间隔（秒）

        SpriteRenderer _sr;
        TrailRenderer _trail;
        Material _trailMat;
        Func<Vector3> _handPos, _catchPos;
        EnemyActor _target;
        Action<EnemyActor> _onHit;
        Action _onReturned;
        Texture2D _hitVfx;
        Vector3 _p0, _p1, _p2;
        float _t, _dur, _spin, _speedScale = 1f, _ghostTimer, _sparkTimer, _flightTime;
        BillboardSpriteView _targetView;
        Vector3 _baseScale = Vector3.one;
        enum Phase { Idle, Out, Back }
        Phase _phase = Phase.Idle;

        public bool InFlight => _phase != Phase.Idle;

        /// <summary>为投掷者创建（或复用）一把环刃。贴图为空时用程序化圆环。</summary>
        public static ChakramProjectile CreateFor(Transform owner, Texture2D tex, float worldSize, Texture2D hitVfx = null)
        {
            var go = new GameObject(owner.name + "_ChakramProjectile");
            go.hideFlags = HideFlags.DontSave;
            var p = go.AddComponent<ChakramProjectile>();
            p.size = worldSize;
            p._hitVfx = hitVfx;
            p.Setup(tex);
            go.SetActive(false);
            return p;
        }

        void Setup(Texture2D tex)
        {
            _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sortingOrder = 25;
            _sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (tex != null)
            {
                float ppu = Mathf.Max(tex.width, tex.height) / Mathf.Max(0.1f, size);
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
                sp.name = "Chakram_" + tex.name;
                RuntimeSpriteFactory.Protect(sp);
                _sr.sprite = sp;
                _sr.color = Color.white;
            }
            else
            {
                _sr.sprite = RuntimeSpriteFactory.GetCircleSprite(256, 0.18f); // 回退：程序化紫色圆环（1 单位直径）
                _sr.color = new Color(0.72f, 0.42f, 1f, 1f);
                float w = Mathf.Max(0.01f, _sr.sprite.bounds.size.x);
                transform.localScale = Vector3.one * (size / w);
            }
            _baseScale = transform.localScale;

            _trail = gameObject.AddComponent<TrailRenderer>();
            _trail.time = 0.16f;
            _trail.minVertexDistance = 0.05f;
            _trail.widthMultiplier = size * 0.35f;
            _trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            _trailMat = new Material(ShaderLibrary.Sprite);                 // 走 ShaderLibrary，不用 Shader.Find
            _trail.sharedMaterial = _trailMat;
            _trail.startColor = new Color(0.78f, 0.5f, 1f, 0.85f);
            _trail.endColor = new Color(0.45f, 0.2f, 0.9f, 0f);
            _trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _trail.emitting = false;
        }

        /// <summary>出手（handPos = 出手点 MuzzlePoint；catchPos = 回旋落点 HoldPoint，缺省同出手点）。onReturned：环刃飞回手部隐藏时回调（用于恢复持刃姿态）。在空中时返回 false。</summary>
        public bool Throw(Func<Vector3> handPos, EnemyActor target, Action<EnemyActor> onHit, float speedScale = 1f, Action onReturned = null, Func<Vector3> catchPos = null)
        {
            if (InFlight || target == null || handPos == null) return false;
            _handPos = handPos;
            _catchPos = catchPos ?? handPos;   // 回旋落点：待机图里持刃的位置（HoldPoint），落回即切回持刃图，无缝衔接
            _target = target;
            _onHit = onHit;
            _onReturned = onReturned;
            _speedScale = Mathf.Max(0.1f, speedScale);

            _p0 = handPos();
            _targetView = target.GetComponentInChildren<BillboardSpriteView>();
            _p2 = AimPoint(target);
            BuildArc(_p0, _p2, +1f);
            _dur = Mathf.Clamp(Vector3.Distance(_p0, _p2) / (outSpeed * _speedScale), 0.22f, 0.8f);
            _t = 0f;
            _flightTime = 0f;
            _phase = Phase.Out;
            transform.position = _p0;
            gameObject.SetActive(true);
            _trail.Clear();
            _trail.emitting = true;
            return true;
        }

        /// <summary>目标高度导向：瞄准目标立绘的躯干中心（含悬空高度），飞行怪 / 首领不会打到脚下。</summary>
        Vector3 AimPoint(EnemyActor t)
        {
            float h = _targetView != null && _targetView.WorldHeight > 0.1f ? _targetView.WorldHeight : 2f;
            float hover = _targetView != null ? _targetView.HoverHeight : 0f;
            return t.transform.position + Vector3.up * (hover + h * 0.5f);
        }

        void BuildArc(Vector3 a, Vector3 b, float side)
        {
            var mid = Vector3.Lerp(a, b, 0.5f);
            var right = Vector3.Cross(Vector3.up, (b - a).normalized);
            _p1 = mid + Vector3.up * arcHeight + right * sideCurve * side;
        }

        static Vector3 Bezier(Vector3 a, Vector3 c, Vector3 b, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * c + t * t * b;
        }

        void Update()
        {
            if (_phase == Phase.Idle) return;
            float dt = Time.deltaTime;
            _t += dt;

            if (_phase == Phase.Out)
            {
                // 目标还活着就追踪其当前位置（弧线终点随目标更新）
                if (_target != null && _target.IsAlive) _p2 = AimPoint(_target);
                float k = Mathf.Clamp01(_t / _dur);
                // 出手缓起：离手瞬间不“瞬移”，先加速再全速掠出（避免整块突飞）
                float u = Mathf.Lerp(k, k * k * (3f - 2f * k), 0.55f);
                transform.position = Bezier(_p0, _p1, _p2, u);
                if (k >= 1f)
                {
                    var hit = _target != null && _target.IsAlive ? _target : null;
                    // 命中爆裂：贴图特效（vfx_purple_lightning_burst）+ 受击火花；伤害 / 跳字由 onHit 结算
                    WeaponFx.SpriteBurst(transform.position, _hitVfx, new Color(0.78f, 0.45f, 1f, 1f), size * 2.4f * Mathf.Sqrt(_speedScale));
                    WeaponFx.HitBurst(transform.position, new Color(0.9f, 0.7f, 1f, 1f), size * 0.9f, 0.14f);
                    CombatFeedbackBus.RaiseHitStop(0.025f);                     // 命中顿帧，衔接紫电爆裂与跳字
                    WeaponFx.ElectricArcs(transform.position, new Color(0.7f, 0.4f, 1f, 1f), size * 1.6f, 5);
                    _onHit?.Invoke(hit);
                    _onHit = null;
                    // 回旋：从命中点按反向侧弧飞回手部
                    _p0 = transform.position;
                    BuildArc(_p0, _catchPos(), -1f);
                    _t = 0f;
                    _dur = returnDuration / _speedScale;
                    _phase = Phase.Back;
                }
            }
            else
            {
                float k = Mathf.Clamp01(_t / _dur);
                var hand = _catchPos();
                transform.position = Bezier(_p0, _p1, hand, k * k * (3f - 2f * k)); // 回程缓入缓出，终点跟随手部
                if (k >= 1f) Recall();
            }

            // 斜置圆盘自旋：盘面相对镜头倾斜 discTilt（带轻微章动摆动），在盘面内高速旋转 —— 读得出“回旋的刃盘”
            _flightTime += dt;
            _spin += spinDegPerSec * _speedScale * dt;
            var cam = Camera.main;
            float wobble = Mathf.Sin(_flightTime * 9f) * 8f;
            transform.rotation = (cam != null ? cam.transform.rotation : Quaternion.identity)
                                 * Quaternion.Euler(discTilt + wobble, 0f, wobble * 0.6f)
                                 * Quaternion.Euler(0f, 0f, -_spin);
            // 离手 / 接刃时大小过渡（与手持环刃等大），中段略放大一点更好读；远近由透视按纵深自然缩小
            float grow = Mathf.Min(1f, _flightTime / 0.08f);
            float mid = _phase == Phase.Out ? Mathf.Sin(Mathf.Clamp01(_t / Mathf.Max(0.01f, _dur)) * Mathf.PI) : 0f;
            transform.localScale = _baseScale * Mathf.Lerp(0.75f, 1f, grow) * (1f + 0.18f * mid);

            // 紫电残影 + 沿途电火花
            _ghostTimer -= dt;
            if (_ghostTimer <= 0f)
            {
                _ghostTimer = ghostInterval;
                WeaponFx.Ghost(_sr.sprite, transform.position, transform.rotation, transform.localScale, new Color(0.72f, 0.45f, 1f, 0.45f), 0.14f);
            }
            _sparkTimer -= dt;
            if (_sparkTimer <= 0f)
            {
                _sparkTimer = 0.06f;
                WeaponFx.HitBurst(transform.position + UnityEngine.Random.insideUnitSphere * size * 0.3f, new Color(0.8f, 0.55f, 1f, 0.8f), size * 0.25f, 0.12f);
            }
        }

        void Recall()
        {
            _phase = Phase.Idle;
            _trail.emitting = false;
            _trail.Clear();
            gameObject.SetActive(false);   // 回到手部即隐藏，本体切回持刃待机；场上永远只有这一把
            var cb = _onReturned;
            _onReturned = null;
            cb?.Invoke();
        }

        void OnDisable()
        {
            // 被外部强制关闭（角色销毁 / 场景卸载）时也要让本体恢复持刃姿态
            if (_phase != Phase.Idle) { _phase = Phase.Idle; var cb = _onReturned; _onReturned = null; cb?.Invoke(); }
        }

        void OnDestroy()
        {
            if (_trailMat != null) Destroy(_trailMat);
        }
    }
}
