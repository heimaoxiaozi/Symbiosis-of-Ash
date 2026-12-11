using System;
using System.Collections.Generic;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// MVP 敌人：追主角、近身攻击、受击闪白与飘字反馈、死亡掉落魂质与变异提取物。
    /// 所有敌人注册到静态列表，供伙伴感知层查询。
    /// </summary>
    public class EnemyActor : MonoBehaviour
    {
        public static readonly List<EnemyActor> All = new List<EnemyActor>();
        static int _nextId = 1;

        [SerializeField] float maxHp = 120f;
        [SerializeField] bool isElite;
        [SerializeField] float moveSpeed = 2.5f;
        [SerializeField] float attackRange = 1.6f;
        [SerializeField] float attackDamage = 12f;
        [SerializeField] int soulReward = 35;

        public int Id { get; private set; }
        public float Hp { get; private set; }
        public float MaxHp => maxHp;
        public bool IsElite => isElite;
        public bool IsBoss { get; private set; }
        public string MonsterId { get; private set; }
        public bool IsAlive => Hp > 0f;
        // 跳字合并用的目标标识（Unity 6.6 起 GetInstanceID 已弃用，自己发号）
        static int s_nextPopupKey;
        readonly int _popupKey = ++s_nextPopupKey;
        /// <summary>可被锁定：活着且已落地（首领从天而降的登场演出期间不吃子弹，免得弹道射向画面外）。</summary>
        public bool IsTargetable => IsAlive && _entranceT < 0f;
        public float HpRatio => maxHp <= 0f ? 0f : Hp / maxHp;

        Action<EnemyActor> _onKilled;
        bool _managedByEncounter;

        // ---- 交火状态机（点 1/2）：纵深逼近 → 前摇 → 出手 → 收招，规则在 Core ----
        MonsterCombatDef _combat;                 // 本怪交火参数（可空 → 抵达掩体的默认近战）
        MonsterCombatPlanner _planner;
        float _spawnDistance = -1f;               // 出生时与玩家的水平距离，用于归一化推进纵深
        BillboardSpriteView _spriteView;          // 双姿态贴图切换用（可空）

        public void ConfigureFromMonster(MonsterDef def, bool waveElite, bool waveBoss, Action<EnemyActor> onKilled)
        {
            if (def != null)
            {
                MonsterId = def.id;
                maxHp = Mathf.Max(1f, def.baseHp);
                attackDamage = Mathf.Max(1f, def.baseAttack);
                IsBoss = def.rank == MonsterRank.Boss || waveBoss;
                isElite = IsBoss || def.rank == MonsterRank.Elite || waveElite;
                // 纵深交火（NIKKE 式）：怪物停在掩体外的中远景施压，不贴脸——体型放大后站在画面中段才看得清、有压迫感。
                // 停靠距离 = 与主角的水平距离（米），配合 combat.attackDepth 决定实际停在哪。
                moveSpeed = IsBoss ? 3.0f : (isElite ? 3.4f : 4.4f);
                attackRange = IsBoss ? 15f : (isElite ? 8f : 6f);   // 小怪 / 精英一路压到掩体前方近景才停；首领体型大，停在中景就占满上半屏
                _combat = def.combat;
            }
            // 出手伤害以交火配置的 coverDamage 为准（命中会按架势由掩体或主角承受），缺省回退 baseAttack
            if (_combat != null && _combat.coverDamage > 0f) attackDamage = _combat.coverDamage;
            _planner = new MonsterCombatPlanner(_combat);
            Hp = maxHp;
            _onKilled = onKilled;
            _managedByEncounter = true;
        }

        /// <summary>被打时记录攻击者，给“主角正在挨打”等感知用。</summary>
        public float LastAttackTime { get; private set; } = -99f;

        PlayerActor _player;
        float _flashTimer;
        IActorView _view;
        Renderer[] _renderers;
        Color[] _baseColors;

        void OnEnable()
        {
            Id = _nextId++;
            Hp = maxHp;
            All.Add(this);
            _dying = false;
            _spriteView?.ResetDeath();
        }

        void OnDisable()
        {
            All.Remove(this);
            if (s_boss == this) s_boss = null;
        }

        void Start()
        {
            _player = FindAnyObjectByType<PlayerActor>();
            _view = ActorViews.Find(this);
            _spriteView = _view as BillboardSpriteView;
            if (_planner == null) _planner = new MonsterCombatPlanner(_combat); // 未经 Encounter 配置时的默认近战
            if (_player != null)
            {
                var d = _player.transform.position - transform.position; d.y = 0f;
                _spawnDistance = Mathf.Max(attackRange + 0.01f, d.magnitude);
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].sharedMaterial != null && _renderers[i].sharedMaterial.HasProperty("_Color"))
                    _baseColors[i] = _renderers[i].sharedMaterial.color;
                else
                    _baseColors[i] = Color.white;
            }
            _seed = UnityEngine.Random.value;
            if (IsBoss) BeginBossEntrance();
            else BeginEntrance();
        }

        // ================= 普通 / 精英进场：取消“凭空闪现”——地面怪从纵深巷口缓出滑入，悬浮怪从高空俯冲落位 =================
        [Header("进场 / 走位")]
        [Tooltip("进场起点的明暗（从远景烟尘里显形）")]
        [Range(0f, 1f)] [SerializeField] float entranceStartShade = 0.3f;
        [Tooltip("推进时横向蛇形走位幅度（米），同类怪按个体相位错开")]
        [SerializeField] float weaveAmplitude = 0.35f;
        [Tooltip("起手被打断时硬直姿态图显示时长（秒）")]
        [SerializeField] float staggerPoseSeconds = 0.45f;
        [Tooltip("首领在场时让出躯干通道的横移速度（米/秒）")]
        [SerializeField] float laneClearSpeed = 3.2f;
        [SerializeField] Vector2 streetBoundsX = new Vector2(-7.5f, 7.5f);

        static EnemyActor s_boss;              // 当前在场首领（让位参照）
        float _seed;                           // 个体随机数：错开进场 / 走位 / 动画相位
        MonsterEntrancePlan _enter;
        float _enterClock = -1f, _lastWeave;
        Vector3 _enterFrom, _enterTo, _prevPos;

        void BeginEntrance()
        {
            bool hover = _spriteView != null && _spriteView.IsHover;
            float lateral = Mathf.Clamp(transform.position.x / Mathf.Max(1f, streetBoundsX.y), -1f, 1f);
            _enter = MonsterStaging.PlanEntrance(hover, lateral, ViewHeight, _seed);
            _enterTo = transform.position;
            _enterFrom = _enterTo + new Vector3(_enter.offsetLateral, 0f, _enter.offsetDepth);
            _enterFrom.x = Mathf.Clamp(_enterFrom.x, streetBoundsX.x - 2f, streetBoundsX.y + 2f);
            transform.position = _enterFrom;
            _prevPos = _enterFrom;
            _enterClock = 0f;
            ApplyEntrancePose(0f);
        }

        void ApplyEntrancePose(float u)
        {
            float k = MonsterStaging.EaseOutCubic(u);
            var p = Vector3.Lerp(_enterFrom, _enterTo, k);
            transform.position = p;
            _spriteView?.SetShadeMultiplier(Mathf.Lerp(entranceStartShade, 1f, MonsterStaging.EaseOutCubic(u * 1.3f)));
            if (_enter.kind == MonsterEntranceKind.Dive)
            {
                // 高空俯冲：高度缓出下降，末段略微沉过悬停高度再回弹；俯冲时前倾，落位回正
                float h = _enter.startHeight * (1f - MonsterStaging.EaseOutBack(u, 1.1f));
                float tilt = -14f * (1f - k) * Mathf.Sign(_enterTo.x - _enterFrom.x + 1e-4f);
                _air = Mathf.Max(0f, h);
                _spriteView?.SetAirborne(h, 1f, tilt);
            }
        }

        /// <summary>返回 true 表示仍在进场（本帧不推进、不出招）。</summary>
        bool TickEntrance(float dt)
        {
            if (_enterClock < 0f) return false;
            _enterClock += dt;
            float u = Mathf.Clamp01((_enterClock - _enter.delay) / Mathf.Max(0.05f, _enter.duration));
            ApplyEntrancePose(u);
            // 用实际位移喂步态：起步快、到位前收步，四足 / 两足步频自然缓停
            var v = (transform.position - _prevPos) / Mathf.Max(1e-4f, dt);
            _prevPos = transform.position;
            _view?.SetMoveVelocity(_enter.kind == MonsterEntranceKind.Ground ? v : v * 0.4f);
            if (u >= 1f)
            {
                _enterClock = -1f;
                _spriteView?.SetShadeMultiplier(1f);
                if (_enter.kind == MonsterEntranceKind.Dive) { _air = 0f; _spriteView?.SetAirborne(0f, 1f, 0f); _spriteView?.Squash(0.5f); }
                else _spriteView?.Squash(0.35f);   // 到位一顿：重心落下
            }
            return true;
        }

        /// <summary>首领在场时：本怪若挡在首领躯干前（按镜头纵深换算的屏幕通道），横移到通道外。</summary>
        void ClearBossLane(float dt)
        {
            if (IsBoss || s_boss == null || !s_boss.IsAlive || !s_boss.isActiveAndEnabled) return;
            var cam = Camera.main;
            float camZ = cam != null ? cam.transform.position.z : -6f;
            float myDist = Mathf.Max(1f, transform.position.z - camZ);
            float bossDist = Mathf.Max(1f, s_boss.transform.position.z - camZ);
            if (myDist >= bossDist) return;                                  // 在首领身后：被首领挡，不影响首领可读性
            float bossHalf = s_boss.ViewHeight * 0.3f * (myDist / bossDist);  // 首领躯干半宽投影到本怪纵深
            float half = bossHalf + ViewHeight * 0.28f;
            float tx = MonsterStaging.ClearLaneTargetX(transform.position.x, s_boss.transform.position.x, half, streetBoundsX.x, streetBoundsX.y);
            float nx = Mathf.MoveTowards(transform.position.x, tx, laneClearSpeed * dt);
            if (Mathf.Abs(nx - transform.position.x) > 1e-4f)
            {
                _view?.SetMoveVelocity(new Vector3((nx - transform.position.x) / Mathf.Max(1e-4f, dt), 0f, 0f));
                transform.position = new Vector3(nx, transform.position.y, transform.position.z);
            }
        }

        // ================= 首领登场：从高空砸落到中景街道 → 落地冲击 → 怒吼停顿 → 开始推进 =================
        [Header("首领登场")]
        [Tooltip("起始高度（米）：从画面上方之外落下")]
        [SerializeField] float entranceDropHeight = 28f;
        [Tooltip("下落时长（秒）：前慢后快的重力感")]
        [SerializeField] float entranceFallSeconds = 0.75f;
        [Tooltip("落地后怒吼停顿（秒），之后才开始推进 / 出招")]
        [SerializeField] float entranceRoarSeconds = 1.1f;
        [Tooltip("落点与主角的距离 = 停靠距离 × 该倍数（落在中景、整只看得见）")]
        [SerializeField] float entranceLandRangeMul = 1.45f;
        float _entranceT = -1f, _roarT = -1f;

        void BeginBossEntrance()
        {
            if (_player != null)
            {
                // 落点拉到中景：出生点在远景，直接在 落点 处从天而降，玩家能看清全过程
                var to = transform.position - _player.transform.position; to.y = 0f;
                float landDist = attackRange * entranceLandRangeMul;
                if (to.magnitude > landDist) transform.position = _player.transform.position + to.normalized * landDist + Vector3.up * transform.position.y;
                var d = _player.transform.position - transform.position; d.y = 0f;
                _spawnDistance = Mathf.Max(attackRange + 0.01f, d.magnitude + 8f);   // 落地后仍有一段推进
            }
            _entranceT = 0f;
            s_boss = this;
            _spriteView?.SetAirborne(entranceDropHeight, 1f, 0f);
            CombatFeedbackBus.RaiseBossEntrance(MonsterId);
        }

        /// <summary>返回 true 表示仍在登场演出中（本帧不推进、不出招）。</summary>
        bool TickBossEntrance(float dt)
        {
            if (_entranceT >= 0f)
            {
                _entranceT += dt;
                float k = Mathf.Clamp01(_entranceT / Mathf.Max(0.05f, entranceFallSeconds));
                _air = entranceDropHeight * (1f - k * k);              // 重力加速下落
                _spriteView?.SetAirborne(_air, 1f + 0.08f * (1f - k), 0f);
                _view?.SetMoveVelocity(Vector3.zero);
                if (k >= 1f)
                {
                    _entranceT = -1f;
                    _air = 0f;
                    _roarT = 0f;
                    _spriteView?.Squash(1.4f);   // 巨体砸地：明显压扁再弹起
                    var feet = transform.position;
                    WeaponFx.ImpactRing(feet, new Color(1f, 0.45f, 0.15f, 0.9f), ViewHeight * 0.45f, 0.45f);
                    WeaponFx.HitBurst(feet + Vector3.up * 0.6f, new Color(0.62f, 0.52f, 0.45f, 0.85f), ViewHeight * 0.55f, 0.5f); // 落地扬尘
                    WeaponFx.HitBurst(feet + Vector3.up * ViewHeight * 0.5f, new Color(1f, 0.5f, 0.15f, 0.9f), ViewHeight * 0.35f, 0.3f);
                    CombatFeedbackBus.RaiseCameraShake(0.6f, 0.45f);
                    CombatFeedbackBus.RaiseHitStop(0.06f);
                }
                return true;
            }
            if (_roarT >= 0f)
            {
                _roarT += dt;
                // 怒吼：攻击姿态整图 + 胸口核心亮起 + 体型微微鼓胀
                _spriteView?.SetAttackPoseHeld(_roarT < entranceRoarSeconds * 0.85f);
                float swell = Mathf.Sin(Mathf.Clamp01(_roarT / entranceRoarSeconds) * Mathf.PI);
                _spriteView?.SetAirborne(0f, 1f + 0.06f * swell, 0f);
                if (_roarT < dt * 1.5f) WeaponFx.CoreCharge(transform, Vector3.up * ViewHeight * 0.52f, new Color(1f, 0.45f, 0.12f, 1f), ViewHeight * 0.3f, entranceRoarSeconds);
                if (_roarT >= entranceRoarSeconds) { _roarT = -1f; _spriteView?.SetAttackPoseHeld(false); }
                return true;
            }
            return false;
        }

        void Update()
        {
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) RestoreTint();
            }

            if (_dying) { UpdateDying(Time.deltaTime); return; }
            if (!IsAlive || _player == null || GameBootstrap.Session == null) return;
            float dt = Time.deltaTime;
            if (TickBossEntrance(dt)) return;
            if (TickEntrance(dt)) { UpdateAttackMotion(dt, 0f, true); return; }

            var to = _player.transform.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            Vector3 dir = dist > 1e-3f ? to / dist : transform.forward;

            // 推进纵深 0~1：出生点(最远)→抵达玩家/掩体线。作为交火状态机的空间输入。
            float approachDepth = ComputeApproachDepth(dist);
            float attackDepth = _combat != null ? _combat.attackDepth : 1f;

            _planner.Tick(dt, approachDepth);

            // 起手/出手阶段切换到攻击姿态整图（缺差分图时此调用无视觉变化，由下方程序化挥击 + 预警兜底）
            _spriteView?.SetAttackPoseHeld(_planner.ShowAttackPose);
            _spriteView?.SetTelegraphHeld(_planner.Phase == MonsterCombatPhase.Telegraphing);   // 有前摇图时：起手显示蓄力预警，出手换攻击图

            if (_planner.TelegraphStartedThisTick)
            {
                transform.forward = dir;
                // 前摇预警：缺攻击差分图时的“微抖动 / 高亮”兜底提示（有差分图时换姿态本身即预警）
                // 有攻击差分图：换图即预警，不再叠加泛色 / 部位错位（避免双态切换瞬间的错边残影）；缺图时只做无错位的淡色提示
                if (_spriteView != null && !_spriteView.HasAttackPose)
                    _spriteView.Tint(new Color(1f, 0.55f, 0.15f), Mathf.Max(0.12f, (_combat?.telegraphSeconds ?? 0.6f) * 0.5f));
                OnTelegraphStart();
            }

            if (_planner.StaggeredThisTick)
            {
                _spriteView?.SetAttackPoseHeld(false);
                _spriteView?.PulseStagger(staggerPoseSeconds);   // 有硬直图时：被打断的那一下仰身痛嚎
                TriggerHitFlash(false);
            }

            if (_planner.FiredThisTick)
            {
                _spriteView?.Squash(-0.6f);   // 出手瞬间身体拉长前探，随后弹回
                // 出手结算：转向目标、播放挥击/扑咬、对掩体或主角结算一次伤害、按体型镜头反馈
                LastAttackTime = Time.time;
                transform.forward = dir;
                _view?.TriggerAttack(_player.transform.position);
                // 按攻击风格生成特效，命中（抵达掩体 / 小队）时才结算伤害：掩体在小队与敌群之间，Cover 全额、Aiming 按比例扣 COVER
                PlayAttack(dir);
            }

            // 推进：仅在推进相位且尚未抵达本怪的起手纵深时前移；到位/起手/收招/硬直则驻足施压
            bool reachedStandoff = approachDepth >= attackDepth - 1e-3f;
            bool advancing = _planner.CanAdvance && !reachedStandoff && dist > attackRange && _leapT < 0f;
            float hop = 0f;
            // 起步加速 / 停步减速（不再匀速瞬停）：接近停靠点 2.5m 内逐渐收步
            float remain = Mathf.Max(0f, dist - attackRange);
            // 远景段快速压上（缩短“干看着”的空档），进入交火纵深后恢复正常速度
            float farBoost = Mathf.Lerp(1.6f, 1f, Mathf.Clamp01(approachDepth / 0.45f));
            float wantSpeed = advancing ? moveSpeed * farBoost * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(remain / 2.5f)) : 0f;
            _curSpeed = Mathf.MoveTowards(_curSpeed, wantSpeed, dt * (wantSpeed > _curSpeed ? moveSpeed * 1.6f : moveSpeed * 3f));
            if (_curSpeed > 0.01f && _leapT < 0f)
            {
                float speed = _curSpeed;
                if (Style == MonsterAttackStyle.Lunge)
                {
                    // 四足爬行者：贴地快步窜行（步频带一点急停急走的顿挫），不再全程弹跳；只在跃扑出手时起跳一次
                    // 窜行节奏按个体错开（±15%），速度起伏收小，避免整群同频“一顿一顿”
                    _hopPhase = (_hopPhase + dt * ScurryRate * (0.85f + 0.3f * _seed)) % 1f;
                    float pulse = Mathf.Sin(_hopPhase * Mathf.PI);
                    speed *= 0.88f + 0.24f * pulse;
                    hop = 0f;
                }
                transform.position += dir * speed * dt;
                transform.forward = dir;
                // 横向蛇形走位（同类怪相位错开），立绘按横移速度自然侧倾
                float progress = attackDepth > 1e-3f ? Mathf.Clamp01(approachDepth / attackDepth) : 1f;
                float weave = MonsterStaging.WeaveOffset(Time.time, _seed, weaveAmplitude, progress);
                float dw = weave - _lastWeave;
                _lastWeave = weave;
                var side = new Vector3(dir.z, 0f, -dir.x);
                transform.position += side * dw;
                _view?.SetMoveVelocity(dir * _curSpeed + side * (dw / Mathf.Max(1e-4f, dt)));   // 步频 / 颠簸 / 侧倾随实际速度缓起缓停
            }
            else
            {
                _hopPhase = 0f;
                _view?.SetMoveVelocity(Vector3.zero);
            }
            ClearBossLane(dt);
            if (_knockVel.sqrMagnitude > 1e-4f && _leapT < 0f)
            {
                transform.position += _knockVel * dt;
                _knockVel *= Mathf.Exp(-10f * dt);
            }
            UpdateAttackMotion(dt, hop);
        }

        // ================= 攻击表现：跃扑 / 前倾压迫 / 特效 / 命中结算（规则在 Core，这里只是表现与空间查询） =================

        float _curSpeed;
        const float ScurryRate = 3.2f;   // 爬行者贴地快步的顿挫频率（次/秒，只调速度，不离地）
        const float LeapHeight = 1.15f;  // 扑击腾空高度（米，乘体型）
        const float LeapSeconds = 0.42f; // 扑击滞空时长

        static CoverLineFitter s_cover;
        float _hopPhase, _leapT = -1f, _press, _lungePunch, _crouch;
        Vector3 _knockVel;   // 受击击退速度（弹性衰减，不再瞬移）
        Vector3 _leapFrom, _leapTo;
        Action _leapLand;

        MonsterAttackStyle Style => _combat != null ? _combat.style : MonsterAttackStyle.Melee;

        /// <summary>
        /// 命中 / 弹道 / 火花 / 跳字的落点：立绘可见躯干中心（含悬浮高度与跃扑腾空），而不是固定 1m（首领会打在脚上、
        /// 贴近掩体的怪物会打进墙后看不见）。保证再靠前也落在露出掩体的上半身。
        /// </summary>
        public Vector3 AimPoint
        {
            get
            {
                float hover = _spriteView != null ? _spriteView.HoverHeight : 0f;
                float h = ViewHeight;
                float y = hover + _air + h * (IsBoss ? 0.55f : 0.5f);
                if (s_cover != null) y = Mathf.Max(y, s_cover.WallTop + 0.25f);   // 半遮挡时抬到墙顶之上
                return transform.position + Vector3.up * y;
            }
        }

        [Header("前排停靠（可见性）")]
        [Tooltip("跃扑落点与掩体墙面的最小纵深间隔（米）：落在掩体前方而不是贴墙，保证上半身露出墙顶、可锁定可命中")]
        [SerializeField] float frontRowGap = 3.5f;
        float _air;
        float BodyScale => IsBoss ? 2.15f : (isElite ? 1.45f : 1f);
        public float ViewHeight => _spriteView != null && _spriteView.WorldHeight > 0.1f ? _spriteView.WorldHeight : 2f * BodyScale;

        /// <summary>怪物攻击落点：本怪正前方的掩体迎敌面（掩体在小队与敌群之间）；没有掩体时取主角身前。</summary>
        Vector3 ImpactPoint()
        {
            if (s_cover == null) s_cover = FindAnyObjectByType<CoverLineFitter>();
            float z = s_cover != null ? s_cover.WallZ + 0.25f : _player.transform.position.z + 0.9f;
            float y = s_cover != null ? Mathf.Max(0.5f, s_cover.WallTop * 0.95f) : 0.9f;   // 打在墙顶：低处会被蹲在后面的三人身体挡住，看不到命中
            return new Vector3(Mathf.Clamp(transform.position.x, -2.4f, 2.4f), y, z);
        }

        /// <summary>攻击特效颜色：交火配置 fxTint 优先（如骨翼酸液黄绿），否则用风格默认色。</summary>
        Color FxTint(Color fallback)
        {
            var t = _combat != null ? _combat.fxTint : null;
            return t != null && t.Length >= 3 ? new Color(t[0], t[1], t[2], fallback.a) : fallback;
        }

        void OnTelegraphStart()
        {
            float tele = _combat != null ? _combat.telegraphSeconds : 0.6f;
            // 落点预警圈：在掩体前的命中位置收缩闪烁，收到中心即出手（看到就该蹲）
            // 预警圈放在掩体前方的地面，并且整圈都落在掩体之后（离镜头更远）：
            // 原来首领圈半径 3.2、起始放大 1.7 倍，圆盘一直铺到镜头前，整个下半屏连人带 HUD 被染红
            var warnPos = ImpactPoint(); warnPos.z += IsBoss ? 2.4f : 1.2f;
            var warnColor = IsBoss ? new Color(0.9f, 0.08f, 0.05f, 0.95f) : isElite ? new Color(1f, 0.45f, 0.08f, 0.9f) : new Color(1f, 0.2f, 0.15f, 0.8f);
            if (Style == MonsterAttackStyle.Spit) warnColor = FxTint(warnColor);
            WeaponFx.DangerMarker(warnPos, warnColor, IsBoss ? 1.6f : isElite ? 1.1f : 0.75f, tele);
            Sfx.Play(SfxId.Warning, IsBoss ? 0.9f : 0.5f, null, IsBoss ? 0.8f : 1.1f);
            if (IsBoss) Sfx.Play(SfxId.BossRoar, 0.9f, transform.position);
            else if (isElite || UnityEngine.Random.value < 0.35f) Sfx.Play(SfxId.MonsterGrowl, isElite ? 0.9f : 0.6f, transform.position, isElite ? 0.75f : 1.15f);
            switch (Style)
            {
                case MonsterAttackStyle.Spit:
                {
                    // 酸囊蓄能：嘴下一团黄绿光鼓胀
                    float hover = _spriteView != null ? _spriteView.HoverHeight : 0f;
                    WeaponFx.CoreCharge(transform, Vector3.up * (hover + ViewHeight * 0.42f), FxTint(new Color(1f, 0.5f, 0.15f, 0.9f)), ViewHeight * 0.16f, tele);
                    break;
                }
                case MonsterAttackStyle.BossNova:
                    // 首领起手：胸口核心蓄能高光 + 低频地鸣镜头震
                    WeaponFx.CoreCharge(transform, Vector3.up * ViewHeight * 0.52f, new Color(1f, 0.45f, 0.12f, 1f), ViewHeight * 0.3f, tele + 0.2f);
                    CombatFeedbackBus.RaiseCameraShake(0.16f, tele);
                    break;
                case MonsterAttackStyle.Smash:
                    // 不再在拳头旁边悬一团橙色光球（像凭空冒出的道具）：蓄力只靠举拳姿势 + 地面预警圈 + 低吼
                    break;
            }
        }

        void PlayAttack(Vector3 dir)
        {
            var impact = ImpactPoint();
            float dmg = attackDamage;
            Action hit = () =>
            {
                if (_player == null) return;
                _player.ReceiveHit(dmg);   // Core：Cover 全额由掩体承受；Aiming 按 cover.aimingAbsorbRatio 分担（小队挨打不再喷血，用户要求）
                if (Style != MonsterAttackStyle.Smash && (IsBoss || isElite)) VfxLibrary.Play(VfxKey.ClawRend, impact + Vector3.up * 0.9f - CamForward() * 0.4f, IsBoss ? 1.5f : 1f);   // 首领 / 精英爪击：血红撕裂交叉爪痕（重拳不该有爪痕）
                // 命中闪光：一大一小两层亮橙爆闪，比原来大近一倍，确保在墙顶露得出来
                WeaponFx.HitBurst(impact, new Color(1f, 0.92f, 0.7f, 1f), IsBoss ? 2.4f : isElite ? 1.8f : 1.4f, 0.12f);
                WeaponFx.HitBurst(impact, Style == MonsterAttackStyle.Spit ? FxTint(new Color(1f, 0.6f, 0.25f, 1f)) : new Color(1f, 0.6f, 0.25f, 1f), IsBoss ? 2.6f : isElite ? 1.9f : 1.5f, 0.28f);
                WeaponFx.ImpactRing(impact, new Color(1f, 0.55f, 0.2f, 0.85f), IsBoss ? 1.8f : 1.1f, 0.25f);
                // 掩体被打的实感：水泥碎块飞溅 + 灰尘（首领 / 精英更多更猛）
                WeaponFx.Debris(impact, new Color(0.62f, 0.6f, 0.56f, 1f), IsBoss ? 18 : isElite ? 12 : 7, IsBoss ? 2.2f : 1.3f, IsBoss ? 1.5f : 1f);
                VfxLibrary.Play(VfxKey.CoverHit, impact + Vector3.forward * 0.4f, IsBoss ? 1.6f : isElite ? 1.2f : 0.9f);
                Sfx.Play(SfxId.CoverHit, IsBoss ? 1f : isElite ? 0.85f : 0.65f, null, IsBoss ? 0.8f : 1f);
                WeaponFx.HitBurst(impact + Vector3.up * 0.3f, new Color(0.55f, 0.52f, 0.48f, 0.55f), IsBoss ? 2.6f : 1.4f, 0.5f);
                // 命中小队 / 掩体：不震镜头（受击者自身抖、掩体按耐久下降自己抖）；首领重击仍用顿帧表达分量
                if (IsBoss || isElite) CombatFeedbackBus.RaiseHitStop(IsBoss ? 0.06f : 0.03f);
            };
            float h = ViewHeight;
            switch (Style)
            {
                case MonsterAttackStyle.Lunge:
                {
                    // 跃扑：起跳 → 抛物线扑向掩体 → 落地爪击结算
                    var to = transform.position;
                    // 落点停在掩体前方 frontRowGap 处（不贴墙），爪击特效仍打在掩体迎敌面
                    float landZ = s_cover != null ? s_cover.WallZ + frontRowGap : impact.z + frontRowGap;
                    // 落点横向保持本怪自己的车道（只向中线收 25%），不再整群扑向画面正中；首领在场时再让出首领躯干通道
                    float laneX = Mathf.Lerp(Mathf.Clamp(transform.position.x, streetBoundsX.x + 1f, streetBoundsX.y - 1f), 0f, 0.25f);
                    if (s_boss != null && s_boss != this && s_boss.IsAlive)
                        laneX = MonsterStaging.ClearLaneTargetX(laneX, s_boss.transform.position.x, s_boss.ViewHeight * 0.3f + ViewHeight * 0.3f, streetBoundsX.x + 1f, streetBoundsX.y - 1f);
                    var target = new Vector3(laneX, transform.position.y, Mathf.Max(landZ, Mathf.Min(transform.position.z, landZ + 0.01f)));
                    var flat = target - to; flat.y = 0f;
                    float reach = Vector3.Dot(flat, dir) > 0f ? Mathf.Min(flat.magnitude, 2.4f) : 0f; // 已贴近掩体：原地跃起再扑
                    _leapFrom = to;
                    _leapTo = to + (flat.sqrMagnitude > 1e-4f ? flat.normalized * reach : Vector3.zero);
                    _leapT = 0f;
                    // 落地后爪击掀起一道贴地裂痕冲向掩体，抵达时在掩体迎敌面爪痕 + 结算（怪物站在中景，不再瞬间“隔空”爪到掩体）
                    WeaponFx.ImpactRing(to, new Color(0.55f, 0.5f, 0.45f, 0.6f), 1.2f, 0.35f);          // 起跳扬尘
                    Sfx.Play(SfxId.Leap, 0.6f, to);
                    _leapLand = () =>
                    {
                        WeaponFx.ImpactRing(transform.position, new Color(0.6f, 0.55f, 0.5f, 0.7f), 1.6f, 0.4f);   // 落地扬尘
                        WeaponFx.GroundShockwave(transform.position, impact, 26f, 0.9f, false,
                            () => { WeaponFx.ClawSlash(impact, new Color(0.85f, 0.06f, 0.05f, 1f), 1.6f); WeaponFx.ClawSlash(impact + Vector3.right * 0.25f, new Color(1f, 0.3f, 0.25f, 0.8f), 1.2f); hit(); });
                    };
                    break;
                }
                case MonsterAttackStyle.Spit:
                {
                    float hover = _spriteView != null ? _spriteView.HoverHeight : 0f;
                    var mouth = transform.position + Vector3.up * (hover + h * 0.5f) - dir * 0.2f;
                    var acid = FxTint(new Color(1f, 0.45f, 0.15f, 0.95f));
                    Sfx.Play(SfxId.AcidSpit, 0.7f, transform.position);
                    WeaponFx.Projectile(mouth, impact, 11f, acid, 0.75f, 0.35f, () =>
                    {
                        hit();
                        WeaponFx.HitBurst(impact, acid, 2.2f, 0.3f);                                 // 酸液泼溅
                        Sfx.Play(SfxId.AcidSplash, 0.8f);
                        WeaponFx.Debris(impact, acid, 8, 1.1f, 0.8f);                                // 飞溅液滴
                        WeaponFx.AcidPuddle(impact + Vector3.forward * 0.6f, acid, 0.9f, 2.2f);      // 掩体迎敌面前留下一滩冒泡酸液
                    });
                    break;
                }
                case MonsterAttackStyle.Smash:
                {
                    // 重拳砸地一气呵成：拳落点炸起尘土碎石（成品 Ground Hit）→ 地裂在 0.2 秒内窜到掩体 → 掩体碎裂扣耐久
                    // 原来：橙色光圈 + 慢速冲击波（约 1 秒才到）+ 红色爪痕，三段断开且爪痕跟拳头对不上
                    _lungePunch = 1f;
                    var fist = transform.position + dir * (h * 0.22f);
                    fist.y = transform.position.y + 0.05f;
                    if (!VfxLibrary.Play(VfxKey.BossSlam, fist, Mathf.Clamp(h / 4f, 0.7f, 1.6f)))
                        WeaponFx.ImpactRing(fist, new Color(0.55f, 0.5f, 0.45f, 0.8f), 2.4f, 0.4f);
                    WeaponFx.ImpactRing(fist, new Color(0.62f, 0.56f, 0.48f, 0.7f), 2.8f, 0.35f);        // 扬起的尘土环（土色，不是橙光）
                    WeaponFx.Debris(fist + Vector3.up * 0.2f, new Color(0.45f, 0.4f, 0.35f, 1f), 14, 2f, 1.3f);
                    WeaponFx.SmokePuff(fist + Vector3.up * 0.3f, h * 0.5f, 0.9f);
                    Sfx.Play(SfxId.Slam, 0.95f, transform.position, 0.78f);                                // 低沉的砸地闷响
                    float dist = Vector3.Distance(fist, impact);
                    WeaponFx.GroundShockwave(fist, impact, Mathf.Max(18f, dist / 0.2f), 1.3f, false, () => hit());
                    break;
                }
                case MonsterAttackStyle.BossNova:
                {
                    _lungePunch = 1f;
                    WeaponFx.HitBurst(transform.position + Vector3.up * h * 0.52f, new Color(1f, 0.5f, 0.15f, 1f), h * 0.55f, 0.35f);
                    WeaponFx.ImpactRing(transform.position, new Color(1f, 0.35f, 0.08f, 0.9f), 6f, 0.6f);     // 双拳砸地：大熔光环
                    WeaponFx.Debris(transform.position + Vector3.up * 0.3f, new Color(0.35f, 0.25f, 0.2f, 1f), 22, 3f, 1.8f);
                    CombatFeedbackBus.RaiseCameraShake(0.32f, 0.35f);                                         // 首领砸地：远处震源，镜头大震
                    VfxLibrary.Play(VfxKey.BossSlam, transform.position + Vector3.up * 0.5f, 1f);
                    Sfx.Play(SfxId.Slam, 1f, null, 0.9f);
                    WeaponFx.GroundShockwave(transform.position, impact, 7f, 2.8f, false, hit);
                    // 弹幕：三团熔岩火球砸向掩体线（纯表现，伤害只随冲击波结算一次）
                    for (int i = -1; i <= 1; i++)
                    {
                        var p = impact + new Vector3(i * 1.6f, 0f, 0f);
                        WeaponFx.Projectile(transform.position + Vector3.up * h * 0.75f, p, 9f + i, new Color(1f, 0.4f, 0.1f, 0.95f), 1.1f, 1.2f,
                            () => WeaponFx.AcidPuddle(p + Vector3.forward * 0.7f, new Color(1f, 0.35f, 0.05f, 1f), 1.1f, 2.5f));   // 熔岩火球落地留一滩熔岩
                    }
                    break;
                }
                default:
                    WeaponFx.ClawSlash(impact, new Color(1f, 0.4f, 0.2f, 1f), 1f);
                    hit();
                    break;
            }
        }

        /// <summary>逐帧驱动跃扑抛物线、首领 / 精英前倾压迫，写入立绘的 RigRoot（脚底投影留在地面）。</summary>
        void UpdateAttackMotion(float dt, float hop, bool entering = false)
        {
            if (entering && _enter.kind == MonsterEntranceKind.Dive) return;   // 俯冲期间高度 / 侧倾由进场曲线接管
            float air = hop;
            if (_leapT >= 0f)
            {
                _leapT += dt / LeapSeconds;
                float k = Mathf.Clamp01(_leapT);
                var p = Vector3.Lerp(_leapFrom, _leapTo, 1f - (1f - k) * (1f - k)); // 前冲快、落地收
                transform.position = new Vector3(p.x, _leapFrom.y, p.z);
                air = 4f * LeapHeight * BodyScale * k * (1f - k);
                if (k >= 1f)
                {
                    _leapT = -1f;
                    var land = _leapLand; _leapLand = null;
                    land?.Invoke();
                    _spriteView?.Squash(1f);   // 落地挤压回弹（有重量）
                    WeaponFx.HitBurst(transform.position + Vector3.up * 0.1f, new Color(0.6f, 0.5f, 0.45f, 0.7f), 0.9f, 0.25f); // 落地扬尘
                }
            }

            // 前倾压迫：起手 / 出手时体型微放大（逼近镜头的错觉）并微沉，出手瞬间再冲一下；首领最明显
            bool pressing = _planner != null && _planner.ShowAttackPose && (IsBoss || isElite);
            _press = Mathf.MoveTowards(_press, pressing ? 1f : 0f, dt * 3f);
            _lungePunch = Mathf.MoveTowards(_lungePunch, 0f, dt * 4f);
            float pressAmt = IsBoss ? 0.09f : 0.05f, punchAmt = IsBoss ? 0.12f : 0.07f;
            float scale = 1f + _press * pressAmt + _lungePunch * punchAmt;
            // 扑击前摇伏低：平滑压低（不再一帧瞬切），出手时随跃起释放
            bool crouching = Style == MonsterAttackStyle.Lunge && _planner != null && _planner.Phase == MonsterCombatPhase.Telegraphing;
            _crouch = Mathf.MoveTowards(_crouch, crouching ? 1f : 0f, dt * (crouching ? 3.5f : 8f));
            float cz = _crouch * _crouch * (3f - 2f * _crouch);
            float crouch = -0.08f * ViewHeight * cz;
            if (crouching) scale *= 1f + 0.03f * cz;   // 伏低蓄力时身体微鼓（蓄势感）
            _air = Mathf.Max(0f, air);
            _spriteView?.SetAirborne(air + crouch - _press * 0.03f * ViewHeight, scale, 0f);
        }

        /// <summary>推进纵深 0~1：出生点为 0，贴到攻击距离(attackRange)为 1。喂给交火状态机判定起手时机。</summary>
        float ComputeApproachDepth(float currentDist)
        {
            if (_spawnDistance <= attackRange) return 1f;
            float denom = _spawnDistance - attackRange;
            float traveled = _spawnDistance - currentDist;
            float d = traveled / denom;
            return d < 0f ? 0f : (d > 1f ? 1f : d);
        }

        public void TakeDamage(float amount, bool isCritical = false)
        {
            if (!IsAlive) return;
            Sfx.Play(isCritical ? SfxId.Crit : SfxId.HitFlesh, isCritical ? 0.7f : 0.45f, transform.position);
            // 远距离伤害衰减（规则在 Core）：远景也能打，但贴近掩体才全额
            var sess = GameBootstrap.Session;
            if (_player != null && sess != null && sess.CombatTuning != null && sess.CombatTuning.fire != null)
            {
                var f = sess.CombatTuning.fire;
                var dv = transform.position - _player.transform.position; dv.y = 0f;
                amount *= DamageFalloff.Multiplier(dv.magnitude, f.falloffStart, f.falloffEnd, f.falloffMinMul);
            }
            Hp = Mathf.Max(0f, Hp - amount);

            // 韧性削减：仅能打断“起手前摇”；精英/Boss 霸体免疫单发锁控，普通怪累计削破才硬直
            if (_planner != null && _planner.ApplyHitPoise(isCritical ? 12f : 5f))
            {
                _spriteView?.SetAttackPoseHeld(false);
                _spriteView?.PulseStagger(staggerPoseSeconds);
            }

            // 视觉受击反馈：飘字 + 闪红/闪白 + 轻微击退
            CombatFeedbackBus.RaiseDamagePopup(
                AimPoint + Vector3.up * (ViewHeight * 0.3f),
                amount,
                isCritical,
                false,
                _popupKey);
            TriggerHitFlash(isCritical);
            if (_player != null)
            {
                var push = (transform.position - _player.transform.position);
                push.y = 0f;
                if (push.sqrMagnitude > 0.01f)
                    _knockVel += push.normalized * (isCritical ? 3.2f : 1.3f)   // 冲量：约 0.1s 内滑退 0.35 / 0.14m 再停稳
                                 * MonsterStaging.KnockbackScale(IsBoss ? MonsterRank.Boss : (isElite ? MonsterRank.Elite : MonsterRank.Normal));   // 首领不后退
            }

            if (!IsAlive) Die();
        }

        void TriggerHitFlash(bool critical)
        {
            _flashTimer = critical ? 0.16f : 0.09f;
            if (_view != null)
            {
                var viewFlash = critical ? new Color(1f, 0.35f, 0.25f) : Color.white;
                if (_view is BillboardSpriteView sv) sv.Flash(viewFlash, _flashTimer);
                else if (_view is Billboard25D bb) bb.Flash(viewFlash, _flashTimer);
                else _view.TriggerHit();
                return;
            }
            if (_renderers == null) return;
            var flashCol = critical ? new Color(1f, 0.25f, 0.2f) : Color.white;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = flashCol;
            }
        }

        void RestoreTint()
        {
            if (_view != null) return;
            if (_renderers == null || _baseColors == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null || r.GetComponentInParent<WeakPointMarker>() != null) continue;
                if (r.material != null && r.material.HasProperty("_Color")) r.material.color = _baseColors[i];
            }
        }

        static Vector3 CamForward()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform.forward : Vector3.forward;
        }

        // 死亡演出：白热一闪，残躯焚化成灰（PlayDeath），播完才停用并通知遭遇战
        bool _dying;
        float _deathT, _deathDur, _emberTimer;

        void Die()
        {
            if (_dying) return;
            _dying = true;
            Sfx.Play(SfxId.MonsterDeath, IsBoss ? 1f : isElite ? 0.85f : 0.6f, transform.position, IsBoss ? 0.7f : isElite ? 0.85f : 1.1f);
            if (IsBoss) Sfx.Play(SfxId.BossRoar, 1f, null, 0.8f);

            // 远处的怪在竖屏上只有几十像素：特效按镜头距离补偿放大，否则远处死亡几乎看不见
            var cam = Camera.main;
            float dist = cam != null ? Vector3.Distance(cam.transform.position, AimPoint) : 12f;
            float far = Mathf.Clamp(dist / 12f, 1f, 2.4f);
            float H = ViewHeight;
            float big = IsBoss ? 1.5f : isElite ? 1.2f : 1f;

            // ① 白热爆闪 + 一圈橙色火星爆开（不用血，死亡表现走“焚化成灰”）
            WeaponFx.HitBurst(AimPoint, new Color(1f, 0.95f, 0.85f, 1f), H * 0.9f * far, 0.12f);
            WeaponFx.Embers(transform.position + Vector3.up * H * 0.25f, H * 0.5f, H * 0.5f, new Color(1f, 0.7f, 0.25f, 1f), IsBoss ? 20 : isElite ? 12 : 8, H * 0.035f * far, 0.7f);
            VfxLibrary.Play(VfxKey.MonsterDeath, AimPoint, Mathf.Clamp(H / 4f, 0.8f, 2.5f) * far);
            // ② 焦黑碎块（烧焦的残渣，不是肉块）
            WeaponFx.Debris(AimPoint, new Color(0.12f, 0.09f, 0.08f, 1f), IsBoss ? 18 : isElite ? 10 : 6, H * 0.4f * far, (IsBoss ? 1.5f : 1f) * Mathf.Sqrt(far));

            // 击杀 / 处决镜头微震：按体型收敛，杂兵几乎只是一顿，精英/首领略强，始终不破坏竖屏阅读
            if (IsBoss) { CombatFeedbackBus.RaiseCameraShake(0.5f, 0.4f); CombatFeedbackBus.RaiseHitStop(0.06f); }
            else if (isElite) { CombatFeedbackBus.RaiseCameraShake(0.28f, 0.2f); CombatFeedbackBus.RaiseHitStop(0.035f); }
            else CombatFeedbackBus.RaiseCameraShake(0.14f, 0.18f);

            if (s_boss == this) s_boss = null;
            if (!_managedByEncounter)
            {
                var s = GameBootstrap.Session;
                if (s != null)
                {
                    int souls = soulReward > 0 ? soulReward : (isElite ? 250 : 35);
                    s.Inventory.AddSoul(souls);
                    CombatFeedbackBus.RaiseCurrencyChanged();
                }
            }

            // ④ 残躯焚化：白热 → 灼烧 → 焦黑塌缩，期间不断冒火星；没有立绘视图时直接结束
            _deathDur = IsBoss ? 1.3f : isElite ? 0.9f : 0.7f;
            _deathT = 0f;
            _emberTimer = 0f;
            if (_spriteView != null) _spriteView.PlayDeath(_deathDur);
            else FinishDeath();
        }

        /// <summary>焚化期间每帧调用（Update 里 !IsAlive 分支）：冒火星，结束时化灰并停用。</summary>
        void UpdateDying(float dt)
        {
            _deathT += dt;
            float H = ViewHeight;
            var cam = Camera.main;
            float far = cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, AimPoint) / 12f, 1f, 2.4f) : 1f;
            _emberTimer -= dt;
            if (_emberTimer <= 0f && _deathT > _deathDur * 0.1f)
            {
                _emberTimer = 0.05f;
                float w = H * 0.45f, h = H * Mathf.Lerp(0.9f, 0.3f, _deathT / _deathDur);
                WeaponFx.Embers(transform.position, w, h, new Color(1f, 0.62f, 0.18f, 1f), IsBoss ? 6 : 3, H * 0.035f * far, 1.1f);
            }
            if (_deathT >= _deathDur) FinishDeath();
        }

        void FinishDeath()
        {
            float H = ViewHeight;
            var cam = Camera.main;
            float far = cam != null ? Mathf.Clamp(Vector3.Distance(cam.transform.position, AimPoint) / 12f, 1f, 2.4f) : 1f;
            // 化灰：一大团灰烬往上散 + 黑烟升起
            WeaponFx.Embers(transform.position, H * 0.6f, H * 0.35f, new Color(0.55f, 0.5f, 0.48f, 1f), IsBoss ? 24 : 12, H * 0.04f * far, 1.4f);
            WeaponFx.Embers(transform.position, H * 0.5f, H * 0.3f, new Color(1f, 0.55f, 0.15f, 1f), IsBoss ? 14 : 7, H * 0.03f * far, 0.9f);
            WeaponFx.SmokePuff(transform.position + Vector3.up * H * 0.25f, H * 0.6f * far, IsBoss ? 1.6f : 1.1f);

            _dying = false;
            var cb = _onKilled;
            _onKilled = null;
            gameObject.SetActive(false);
            cb?.Invoke(this);
        }

        static void AddWorldCounter(Core.GameSession s, string key, int delta)
        {
            s.World.flags.TryGetValue(key, out int cur);
            s.World.flags[key] = cur + delta;
        }

        public static int CountNear(Vector3 pos, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (var e in All) if (e.IsAlive && (e.transform.position - pos).sqrMagnitude <= r2) n++;
            return n;
        }
    }
}
