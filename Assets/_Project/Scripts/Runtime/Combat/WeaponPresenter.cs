using System;
using System.Collections;
using System.Linq;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 单武器攻击表现（按配置 WeaponDef.type 分派三类，规则 / 伤害数值仍由 Core + Actor 决定）：
    ///   AssaultRifle（烬）  ：WeaponPivot 已随准星偏转；开火 = 枪口焰 + 抛壳 + 弹道从 MuzzlePoint 飞向目标，
    ///                        RecoilShaker 让 WeaponPivot 沿枪管高频挫动、本体微幅传导；命中立即结算。
    ///   SlagLauncher（铁证）：肩扛火箭筒，开火后坐 + 尾部后喷，火箭拖烟弧线飞向目标，命中火焰爆炸并溅射周围（倍率 Core SplashRules）。
    ///   PowerHammer（旧铁证）：战锤不离手，TriggerAttack 蓄力挥砸；挥击瞬间在 MuzzlePoint 正下方生成贴地熔岩冲击波，
    ///                        沿地面推进到目标后才结算命中（重击后坐 + 镜头冲击）。
    ///   ThornChakram（泣环）：持刃待机（idle_ready）→ 挥臂蓄力 → 出手瞬间切空手挥掷姿态（throw_release），从右手 MuzzlePoint
    ///                        激活独立 ChakramProjectile，弧线飞向目标、命中爆裂（vfx_purple_lightning_burst）结算后回旋飞回手部隐藏，
    ///                        本体恢复持刃待机。环刃在空中时不能再次出手（Busy）。
    /// 挂点缺失（无 IWeaponMountView）时一律从角色胸口位置出手，不报错。
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponPresenter : MonoBehaviour
    {
        [Tooltip("冲击波推进速度（米/秒）")]
        [SerializeField] float shockwaveSpeed = 12f;
        [Tooltip("冲击波宽度（米）")]
        [SerializeField] float shockwaveWidth = 1.6f;
        [Tooltip("环刃直径（米）")]
        [SerializeField] float chakramSize = 0.55f;   // 与待机图里手持环刃等大：出手 / 接刃时无缝；远飞时由透视按深度自然缩小

        WeaponDef _weapon;
        IActorView _view;
        IWeaponMountView _mount;
        ChakramProjectile _chakram;
        bool _swingPending;

        public WeaponDef Weapon => _weapon;

        /// <summary>武器表现是否占用中（环刃在空中 / 战锤挥砸未落地）——占用时调用方不应再次出手。</summary>
        public bool Busy => (_chakram != null && _chakram.InFlight) || _swingPending;

        public void Bind(WeaponDef weapon)
        {
            _weapon = weapon;
            _view = ActorViews.Find(this);
            _mount = GetComponentInChildren<IWeaponMountView>(true);
        }

        Vector3 MuzzlePos()
        {
            if (_mount == null) _mount = GetComponentInChildren<IWeaponMountView>(true);
            if (_mount != null && _mount.MuzzlePoint != null) return _mount.MuzzlePoint.position;
            return transform.position + Vector3.up * 1.1f;   // 兜底：胸口
        }

        Vector3 HoldPos()
        {
            if (_mount != null && _mount.HoldPoint != null) return _mount.HoldPoint.position;
            return MuzzlePos();
        }

        /// <summary>Cover 架势下武器整体收起：不开火、不出手、不放分段技能（职责互斥）。</summary>
        static bool InCover => GameBootstrap.Session != null && GameBootstrap.Session.Stance.InCover;

        float Height => _mount != null && _mount.WorldHeight > 0f ? _mount.WorldHeight : 1.8f;

        // ---------------- 大招特效（只加特效，不换立绘） ----------------

        /// <summary>角色主题色：步枪琥珀 / 战锤熔火 / 环刃紫电。</summary>
        Color BurstColor
        {
            get
            {
                switch (WeaponArchetypes.DeliveryOf(_weapon))
                {
                    case WeaponDelivery.GroundShockwave:
                    case WeaponDelivery.ExplosiveProjectile: return new Color(1f, 0.42f, 0.1f, 1f);
                    case WeaponDelivery.ReturningProjectile: return new Color(0.72f, 0.4f, 1f, 1f);
                    default: return new Color(1f, 0.72f, 0.25f, 1f);
                }
            }
        }

        /// <summary>大招点火：脚下能量环 + 武器爆闪 + 一道向上升起的能量柱 + 火星迸射。Full Burst 开场 power≈1.3，Burst 段出手 power=1。</summary>
        public void PlayBurstIgnite(float power)
        {
            if (!isActiveAndEnabled) return;
            StartCoroutine(BurstIgniteRoutine(power));
        }

        IEnumerator BurstIgniteRoutine(float power)
        {
            // 收敛版：不再全屏白光 / 能量柱。脚下一圈主题色地面环 + 武器处一团主题色爆裂（小）+ 火星向上飘散
            var c = BurstColor;
            var feet = transform.position + Vector3.up * 0.05f;
            var m = MuzzlePos();
            float h = Height;
            var who = WeaponArchetypes.DeliveryOf(_weapon);
            var key = who == WeaponDelivery.GroundShockwave || who == WeaponDelivery.ExplosiveProjectile ? VfxKey.BurstIronjaw : who == WeaponDelivery.ReturningProjectile ? VfxKey.BurstHalo : VfxKey.BurstAsh;
            if (!VfxLibrary.Play(key, m, power)) WeaponFx.HitBurst(m, c, h * 0.25f * power, 0.3f);
            Sfx.Play(SfxId.Zap, 0.45f, null, 0.8f);
            for (int i = 0; i < 4; i++)                                            // 火星：从武器往上飘几颗
            {
                WeaponFx.Debris(m + Vector3.up * 0.2f, new Color(c.r, c.g, c.b, 0.9f), 3, 0.18f, 0.7f);
                yield return new WaitForSecondsRealtime(0.06f);
            }
        }

        float _burstGlowTimer;

        /// <summary>场上启用中的武器表现（Full Burst 开场一起点火用）。</summary>
        public static readonly System.Collections.Generic.List<WeaponPresenter> Active = new System.Collections.Generic.List<WeaponPresenter>();
        void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
        void OnDisable() { Active.Remove(this); }

        /// <summary>Full Burst 期间：武器上持续冒主题色能量光点（武器在动，光跟着武器走）。</summary>
        void Update()
        {
            var s = GameBootstrap.Session;
            if (s == null || !s.Burst.IsFullBurst || InCover || _weapon == null) return;
            _burstGlowTimer -= Time.deltaTime;
            if (_burstGlowTimer > 0f) return;
            _burstGlowTimer = 0.22f;
            var c = BurstColor; c.a = 0.55f;
            WeaponFx.HitBurst(MuzzlePos() + UnityEngine.Random.insideUnitSphere * 0.15f, c, Height * 0.06f, 0.18f);
        }

        /// <summary>
        /// 发起一次攻击。onHit 在“真正命中”时回调（步枪立即；战锤冲击波抵达；环刃飞到目标），参数为仍存活的目标或 null。
        /// 返回 false 表示武器占用中，本次未出手（调用方别消耗攻击间隔）。
        /// </summary>
        public bool Attack(EnemyActor target, bool fullBurst, bool critTracer, Action<EnemyActor> onHit, Action<EnemyActor, float> onSplash = null)
        {
            if (target == null || Busy || InCover) return false;
            // 按“投送模式”分派（Hitscan / 贴地冲击波 / 回旋投射物），而非按角色/武器身份写死分支：
            // 新增武器类型（狙击/霰弹等）只在 Core 的 WeaponArchetypes 登记投送模式即可复用此管线。
            var delivery = WeaponArchetypes.DeliveryOf(_weapon);
            bool heavy = RecoilProfile.IsHeavy(_weapon != null ? _weapon.recoilTier : RecoilTier.BurstFire, fullBurst);
            switch (delivery)
            {
                case WeaponDelivery.GroundShockwave: return SwingHammer(target, fullBurst, heavy, onHit);
                case WeaponDelivery.ExplosiveProjectile: return FireRocket(target, fullBurst, heavy, onHit, onSplash);
                case WeaponDelivery.ReturningProjectile: return ThrowChakram(target, fullBurst, heavy, onHit);
                default: return FireRifle(target, fullBurst, heavy, critTracer, onHit); // Hitscan
            }
        }

        // ---------------- 枪械射击类 ----------------

        bool FireRifle(EnemyActor target, bool fullBurst, bool heavy, bool crit, Action<EnemyActor> onHit)
        {
            var muzzle = MuzzlePos();
            CombatFeedbackBus.RaiseRecoil(transform, heavy);
            Sfx.Play(SfxId.RifleShot, fullBurst ? 1f : 0.8f, null, fullBurst ? 0.95f : 1f);
            // 连射下枪口只留小火光：原来的大火光 + 硬亮核心 + 黄色弹道线每秒 8 次，看起来像从墙头射出一条线
            // 开火姿态图 ash_fire 已自带枪口火光：普通连射不再叠程序火光，只在 Full Burst 加一小团
            if (fullBurst) WeaponFx.MuzzleFlash(muzzle, Height * 0.16f, true);
            var cam = Camera.main;
            var side = cam != null ? cam.transform.right : Vector3.right;
            WeaponFx.ShellEject(muzzle - side * 0.15f, side);
            // 不画弹道线：子弹“直接打在怪物身上”——命中点随机散布在躯干上，火花 + 小爆闪
            var impact = target.AimPoint + new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(-0.4f, 0.4f), 0f) * Mathf.Max(1f, target.ViewHeight * 0.25f);
            // 开火姿态脉冲（ash_fire；Full Burst 时用爆发过载图 ash_burst_overload），缺图自动降级
            // Full Burst 期间也用普通开火姿态（越肩同角度、枪在动）；大招整图只在开场和 Burst 段技能时短暂出现
            // 枪火闪烁：开火图只亮 0.05 秒（攻击间隔 0.12 秒）→ 开火图 / 待机图交替，枪口火光一闪一闪，不再像一张贴图
            _mount?.PulsePose(ActorPose.Attack, 0.05f);
            _mount?.AttackBeat(0.6f);                                   // 每发子弹臀部颠一下，与射速同频
            // 命中：优先成品粒子特效（VfxLibrary），没导入素材时回退 hitVfxSprite / 程序化爆闪
            var hitPos = impact - (cam != null ? cam.transform.forward : Vector3.forward) * 0.35f;
            bool usedVfx = target.IsAlive && VfxLibrary.Play(crit ? VfxKey.RifleCrit : VfxKey.RifleHit, hitPos, fullBurst ? 1.3f : 1f);
            if (target.IsAlive && !usedVfx)
                WeaponFx.SpriteBurst(impact - (cam != null ? cam.transform.forward : Vector3.forward) * 0.3f,
                    _mount != null ? _mount.HitVfxTexture : null, new Color(1f, 0.7f, 0.3f, 1f), (crit ? 1.1f : 0.75f) * (fullBurst ? 1.3f : 1f), 0.14f);
            if (target.IsAlive && !usedVfx)
                WeaponFx.HitBurst(impact - (cam != null ? cam.transform.forward : Vector3.forward) * 0.35f, crit ? new Color(1f, 0.35f, 0.2f, 1f) : new Color(1f, 0.8f, 0.45f, 0.95f), crit ? 0.7f : 0.4f, 0.08f);
            onHit?.Invoke(target.IsAlive ? target : null);
            return true;
        }

        // ---------------- 近战挥击波类 ----------------

        bool SwingHammer(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _view?.TriggerAttack(target.transform.position);   // 蓄力 → 挥砸（战锤不离手，随 HandPivot 摆动）
            _mount?.PulsePose(ActorPose.Attack, (_mount != null ? _mount.AttackImpactDelay : 0.25f) + 0.2f); // 有挥锤姿态图时显示
            StartCoroutine(HammerImpact(target, fullBurst, heavy, onHit));
            return true;
        }

        IEnumerator HammerImpact(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _swingPending = true;
            float delay = _mount != null ? _mount.AttackImpactDelay : 0.25f;
            yield return new WaitForSeconds(delay);
            CombatFeedbackBus.RaiseRecoil(transform, heavy);
            _mount?.AttackBeat(1.4f);                                   // 砸下去那一下：臀部重重一沉
            // 战锤砸地：锤头处熔火爆裂 + 脚前地面冲击环（原来只有远处落点有特效，近处看不出在攻击）
            var head = MuzzlePos();
            if (!VfxLibrary.Play(VfxKey.HammerSwing, head, fullBurst ? 1.3f : 1f))
                WeaponFx.HitBurst(head, new Color(1f, 0.5f, 0.15f, 1f), Height * 0.35f, 0.25f);
            WeaponFx.Debris(head, new Color(1f, 0.55f, 0.2f, 1f), 10, 0.3f, 1.2f);
            Sfx.Play(SfxId.HammerImpact, fullBurst ? 1f : 0.85f, null, fullBurst ? 0.9f : 1f);
            CombatFeedbackBus.RaiseCameraShake(fullBurst ? 0.22f : 0.14f, 0.16f);
            var from = MuzzlePos();
            var to = target != null ? target.transform.position : from + Vector3.forward * 6f;
            float speed = shockwaveSpeed * (fullBurst ? 1.4f : 1f);
            float width = shockwaveWidth * (fullBurst ? 1.35f : 1f);
            _swingPending = false;   // 挥砸已落地，冲击波自行推进
            WeaponFx.ImpactShockwave(from, to, speed, width, fullBurst, () =>
            {
                CombatFeedbackBus.RaiseCameraShake(0.08f, 0.1f);
                VfxLibrary.Play(VfxKey.HammerImpact, to + Vector3.up * 0.2f, (target != null ? Mathf.Clamp(target.ViewHeight / 3f, 1f, 2.5f) : 1f) * (fullBurst ? 1.3f : 1f));   // 远处落点：按目标体型放大，远景也看得见
                onHit?.Invoke(target != null && target.IsAlive ? target : null);
            });
        }

        // ---------------- 爆炸投射类（铁证 熔渣火箭筒） ----------------

        [Tooltip("火箭飞行速度（米/秒）")]
        [SerializeField] float rocketSpeed = 30f;
        [Tooltip("火箭弹道上拱高度（米）")]
        [SerializeField] float rocketArc = 0.9f;

        bool FireRocket(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit, Action<EnemyActor, float> onSplash)
        {
            _view?.TriggerAttack(target.transform.position);
            _mount?.PulsePose(ActorPose.Attack, 0.45f);                 // 开火后坐姿态（空膛发红）
            _mount?.AttackBeat(1.2f);
            CombatFeedbackBus.RaiseRecoil(transform, heavy);
            CombatFeedbackBus.RaiseCameraShake(fullBurst ? 0.16f : 0.1f, 0.12f);
            Sfx.Play(SfxId.HammerImpact, fullBurst ? 0.95f : 0.8f, null, 1.25f);   // 发射：短促的闷爆

            var muzzle = MuzzlePos();
            var exhaust = HoldPos();                                     // art.json holdPoint = 火箭筒尾部排气口
            float h = Height;
            // 炮口火光 + 尾部后喷火焰与烟（不画进立绘，透明烟火去底会脏）
            WeaponFx.MuzzleFlash(muzzle, h * 0.3f, fullBurst);
            WeaponFx.HitBurst(exhaust, new Color(1f, 0.55f, 0.18f, 0.95f), h * 0.32f, 0.16f);
            WeaponFx.SmokePuff(exhaust, h * 0.45f, 1.1f);
            WeaponFx.SmokePuff(muzzle, h * 0.25f, 0.7f);

            var to = target.AimPoint;
            float size = h * (fullBurst ? 0.16f : 0.12f);
            float life = Mathf.Clamp(Vector3.Distance(muzzle, to) / Mathf.Max(1f, rocketSpeed), 0.15f, 1.2f);
            WeaponFx.Projectile(muzzle, to, rocketSpeed, new Color(1f, 0.5f, 0.15f, 1f), size, rocketArc,
                () => RocketExplode(to, target, fullBurst, onHit, onSplash));
            StartCoroutine(RocketSmokeTrail(muzzle, to, life, size));
            return true;
        }

        /// <summary>沿火箭同一条弹道（与 WeaponFx.Projectile 相同的抛物线）留下一串灰烟。</summary>
        IEnumerator RocketSmokeTrail(Vector3 from, Vector3 to, float life, float size)
        {
            float t = 0f;
            while (t < life)
            {
                float k = t / life;
                var p = Vector3.Lerp(from, to, k) + Vector3.up * (4f * rocketArc * k * (1f - k));
                WeaponFx.SmokePuff(p, size * 2.6f, 0.6f);
                yield return new WaitForSeconds(0.035f);
                t += 0.035f;
            }
        }

        void RocketExplode(Vector3 at, EnemyActor target, bool fullBurst, Action<EnemyActor> onHit, Action<EnemyActor, float> onSplash)
        {
            float scale = (target != null ? Mathf.Clamp(target.ViewHeight / 3f, 1f, 2.2f) : 1f) * (fullBurst ? 1.35f : 1f);
            if (!VfxLibrary.Play(VfxKey.HammerImpact, at, scale))      // CFXR3 Fire Explosion B：火焰爆炸
                WeaponFx.HitBurst(at, new Color(1f, 0.55f, 0.15f, 1f), 2.4f * scale, 0.35f);
            WeaponFx.HitBurst(at, new Color(1f, 0.95f, 0.8f, 1f), 1.6f * scale, 0.1f);
            WeaponFx.Debris(at, new Color(0.25f, 0.2f, 0.18f, 1f), 10, 1.2f * scale, 1.2f);
            WeaponFx.Embers(at - Vector3.up * 0.5f, 1.6f * scale, 1.2f * scale, new Color(1f, 0.6f, 0.2f, 1f), 10, 0.09f * scale, 0.9f);
            WeaponFx.SmokePuff(at + Vector3.up * 0.4f, 2.2f * scale, 1.4f);
            Sfx.Play(SfxId.Slam, fullBurst ? 1f : 0.85f, at, 0.85f);
            CombatFeedbackBus.RaiseCameraShake(fullBurst ? 0.14f : 0.08f, 0.12f);

            var direct = target != null && target.IsAlive ? target : null;
            onHit?.Invoke(direct);
            // 溅射：Runtime 只量距离，倍率由 Core SplashRules 决定；直接命中的目标不重复吃溅射
            if (onSplash == null || !SplashRules.HasSplash(_weapon)) return;
            var all = EnemyActor.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var e = i < all.Count ? all[i] : null;
                if (e == null || e == target || !e.IsAlive) continue;
                var d = e.transform.position - at; d.y = 0f;
                float mul = SplashRules.Multiplier(_weapon, d.magnitude);
                if (mul > 0f) onSplash(e, mul);
            }
        }

        // ---------------- 投掷回旋类 ----------------

        void EnsureChakram()
        {
            if (_chakram == null)
                _chakram = ChakramProjectile.CreateFor(transform, _mount != null ? _mount.ProjectileTexture : null, chakramSize,
                    _mount != null ? _mount.HitVfxTexture : null);
        }

        bool ThrowChakram(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            EnsureChakram();
            if (_chakram.InFlight) return false;
            _view?.TriggerAttack(target.transform.position);   // 持刃蓄力 → 挥臂
            StartCoroutine(ReleaseChakram(target, fullBurst, heavy, onHit));
            return true;
        }

        IEnumerator ReleaseChakram(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _swingPending = true;
            float delay = (_mount != null ? _mount.AttackImpactDelay : 0.25f) * 0.7f; // 挥臂到最前时出手
            yield return new WaitForSeconds(delay);
            _swingPending = false;
            if (target == null || !target.IsAlive || InCover) yield break;   // 挥臂途中蹲伏：收刃不出手
            ReleaseNow(target, fullBurst ? 1.35f : 1f, heavy, onHit);
        }

        bool ReleaseNow(EnemyActor target, float speedScale, bool heavy, Action<EnemyActor> onHit)
        {
            Action<EnemyActor> zapHit = e =>
            {
                Sfx.Play(SfxId.Zap, 0.6f, e != null ? e.transform.position : (Vector3?)null);
                if (e != null) VfxLibrary.Play(VfxKey.ChakramHit, e.AimPoint, Mathf.Clamp(e.ViewHeight / 4f, 0.8f, 2f));
                onHit?.Invoke(e);
            };
            // 接住飞回的环刃：换回持刃图，臀部再颠一下（投掷类出手间隔长，只颠出手那一下几乎看不到）
            if (!_chakram.Throw(MuzzlePos, target, zapHit, speedScale, () => { _mount?.SetHandEmpty(false); _mount?.AttackBeat(1f); }, HoldPos)) return false;
            {
                _mount?.SetHandEmpty(true);                     // 出手瞬间：本体切空手挥掷姿态，手心只留紫电残光
                Sfx.Play(SfxId.ChakramThrow, 0.8f);
                _mount?.AttackBeat(1.3f);                       // 掷出那一下：整个身体往前送，臀部重重颠一下（≥1 走长回弹）
                CombatFeedbackBus.RaiseRecoil(transform, heavy); // 挥掷节奏回弹
                WeaponFx.HitBurst(MuzzlePos(), new Color(0.75f, 0.45f, 1f, 0.9f), chakramSize * 0.55f, 0.16f);
            }
            return true;
        }

        // ---------------- Burst 分段技能（数值来自 Core BurstSkillRules / rules.json，这里只做表现与空间查询） ----------------

        /// <summary>
        /// 释放 Burst 分段技能：I 铁证破盾重击（加强版挥砸冲击波）；II 泣环紫电环刃群控爆裂（环刃命中点半径内全体）；
        /// III 烬全速爆发（极短间隔连射）。onHit 对每个被命中的敌人各回调一次（伤害 / 暴露弱点由调用方按 plan 结算）。
        /// 不受普通攻击的 Busy 限制（环刃在空中时等它飞回再出手）。
        /// </summary>
        public void BurstStrike(BurstStrikePlan plan, EnemyActor target, Action<EnemyActor> onHit)
        {
            if (!plan.IsValid || target == null || InCover) return;
            PlayBurstIgnite(1f);                                   // Burst 段出手：该角色身上点火
            var delivery = WeaponArchetypes.DeliveryOf(_weapon);
            switch (delivery)
            {
                case WeaponDelivery.GroundShockwave:
                    _view?.TriggerAttack(target.transform.position);
                    _mount?.PulsePose(ActorPose.Burst, (_mount != null ? _mount.AttackImpactDelay : 0.25f) + 0.35f);
                    CombatFeedbackBus.RaiseCameraShake(0.12f, 0.2f);   // 蓄力预兆
                    StartCoroutine(HammerImpact(target, true, true, e =>
                    {
                        if (e != null) WeaponFx.HitBurst(e.transform.position + Vector3.up * 1.1f, new Color(1f, 0.55f, 0.15f, 1f), shockwaveWidth * 1.8f, 0.3f); // 破盾碎裂
                        CombatFeedbackBus.RaiseHitStop(0.06f);
                        onHit?.Invoke(e);
                    }));
                    break;
                case WeaponDelivery.ReturningProjectile:
                    StartCoroutine(BurstChakram(plan, target, onHit));
                    break;
                case WeaponDelivery.ExplosiveProjectile:
                    // 破盾重击：一发大号火箭（Full Burst 规格的爆炸），命中顿帧
                    FireRocket(target, true, true, e => { CombatFeedbackBus.RaiseHitStop(0.06f); onHit?.Invoke(e); }, null);
                    break;
                default: // Hitscan
                    StartCoroutine(BurstRifle(plan, target, onHit));
                    break;
            }
        }

        IEnumerator BurstChakram(BurstStrikePlan plan, EnemyActor target, Action<EnemyActor> onHit)
        {
            EnsureChakram();
            float wait = 0f;
            while ((_chakram.InFlight || _swingPending) && wait < 2f) { wait += Time.deltaTime; yield return null; } // 等普通出手 / 飞回
            if (_chakram.InFlight || _swingPending) yield break;
            if (target == null || !target.IsAlive) target = NearestTo(transform.position, 40f);
            if (target == null) yield break;
            _view?.TriggerAttack(target.transform.position);
            _swingPending = true;
            yield return new WaitForSeconds((_mount != null ? _mount.AttackImpactDelay : 0.25f) * 0.7f);
            _swingPending = false;
            if (target == null || !target.IsAlive) target = NearestTo(transform.position, 40f);
            if (target == null || InCover) yield break;
            var hitTex = _mount != null ? _mount.HitVfxTexture : null;
            ReleaseNow(target, 1.5f, true, _ =>
            {
                // 紫电环刃群控爆裂：以环刃命中点为圆心的范围伤害（空间查询在 Runtime，判定公式在 Core）
                var c = _chakram.transform.position;
                WeaponFx.SpriteBurst(c, hitTex, new Color(0.78f, 0.45f, 1f, 1f), plan.radius * 1.7f, 0.5f);
                CombatFeedbackBus.RaiseCameraShake(0.2f, 0.22f);
                CombatFeedbackBus.RaiseHitStop(0.05f);
                foreach (var e in EnemyActor.All.ToArray())
                {
                    if (e == null || !e.IsAlive) continue;
                    var d = e.transform.position - c;
                    if (BurstSkillRules.InRadius(d.x, d.z, plan.radius)) onHit?.Invoke(e);
                }
            });
        }

        IEnumerator BurstRifle(BurstStrikePlan plan, EnemyActor target, Action<EnemyActor> onHit)
        {
            var anchor = target.transform.position;
            _mount?.PulsePose(ActorPose.Burst, plan.hits * plan.interval + 0.4f);   // 烬：爆发过载姿态贯穿整段连射
            for (int i = 0; i < plan.hits; i++)
            {
                if (InCover) yield break;                      // 连射途中蹲伏：立即收枪停火
                if (target == null || !target.IsAlive) target = NearestTo(anchor, 40f);
                if (target == null) yield break;
                anchor = target.transform.position;
                FireRifle(target, true, true, i == plan.hits - 1, onHit);
                CombatFeedbackBus.RaiseCameraShake(0.06f, 0.05f);   // Burst III 过载连射：逐发微震
                if (plan.interval > 0f) yield return new WaitForSeconds(plan.interval);
            }
        }

        static EnemyActor NearestTo(Vector3 pos, float radius)
        {
            EnemyActor best = null;
            float bestD = radius * radius;
            foreach (var e in EnemyActor.All)
            {
                if (e == null || !e.IsAlive) continue;
                float d = (e.transform.position - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        void OnDestroy()
        {
            if (_chakram != null) Destroy(_chakram.gameObject);
        }
    }
}
