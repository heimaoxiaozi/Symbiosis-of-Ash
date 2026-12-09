using System;
using System.Collections;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 单武器攻击表现（按配置 WeaponDef.type 分派三类，规则 / 伤害数值仍由 Core + Actor 决定）：
    ///   AssaultRifle（烬）  ：WeaponPivot 已随准星偏转；开火 = 枪口焰 + 抛壳 + 弹道从 MuzzlePoint 飞向目标，
    ///                        RecoilShaker 让 WeaponPivot 沿枪管高频挫动、本体微幅传导；命中立即结算。
    ///   PowerHammer（铁证） ：战锤不离手，TriggerAttack 蓄力挥砸；挥击瞬间在 MuzzlePoint 正下方生成贴地熔岩冲击波，
    ///                        沿地面推进到目标后才结算命中（重击后坐 + 镜头冲击）。
    ///   ThornChakram（泣环）：本体空手挥掷；出手瞬间从手部 MuzzlePoint 激活独立 ChakramProjectile，弧线飞向目标、
    ///                        命中结算后回旋飞回手部隐藏。环刃在空中时不能再次出手（Busy）。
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
        [SerializeField] float chakramSize = 0.9f;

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

        float Height => _mount != null && _mount.WorldHeight > 0f ? _mount.WorldHeight : 1.8f;

        /// <summary>
        /// 发起一次攻击。onHit 在“真正命中”时回调（步枪立即；战锤冲击波抵达；环刃飞到目标），参数为仍存活的目标或 null。
        /// 返回 false 表示武器占用中，本次未出手（调用方别消耗攻击间隔）。
        /// </summary>
        public bool Attack(EnemyActor target, bool fullBurst, bool critTracer, Action<EnemyActor> onHit)
        {
            if (target == null || Busy) return false;
            var type = _weapon != null ? _weapon.type : WeaponType.AssaultRifle;
            bool heavy = RecoilProfile.IsHeavy(_weapon != null ? _weapon.recoilTier : RecoilTier.BurstFire, fullBurst);
            switch (type)
            {
                case WeaponType.PowerHammer: return SwingHammer(target, fullBurst, heavy, onHit);
                case WeaponType.ThornChakram: return ThrowChakram(target, fullBurst, heavy, onHit);
                default: return FireRifle(target, fullBurst, heavy, critTracer, onHit);
            }
        }

        // ---------------- 枪械射击类 ----------------

        bool FireRifle(EnemyActor target, bool fullBurst, bool heavy, bool crit, Action<EnemyActor> onHit)
        {
            var muzzle = MuzzlePos();
            CombatFeedbackBus.RaiseRecoil(transform, heavy);
            WeaponFx.MuzzleFlash(muzzle, Height * 0.22f, fullBurst);
            var cam = Camera.main;
            var side = cam != null ? cam.transform.right : Vector3.right;
            WeaponFx.ShellEject(muzzle - side * 0.15f, side);
            CombatFeedbackBus.RaiseShotTracer(muzzle, target.transform.position + Vector3.up * 1.0f, crit);
            onHit?.Invoke(target.IsAlive ? target : null);
            return true;
        }

        // ---------------- 近战挥击波类 ----------------

        bool SwingHammer(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _view?.TriggerAttack(target.transform.position);   // 蓄力 → 挥砸（战锤不离手，随 HandPivot 摆动）
            StartCoroutine(HammerImpact(target, fullBurst, heavy, onHit));
            return true;
        }

        IEnumerator HammerImpact(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _swingPending = true;
            float delay = _mount != null ? _mount.AttackImpactDelay : 0.25f;
            yield return new WaitForSeconds(delay);
            CombatFeedbackBus.RaiseRecoil(transform, heavy);
            CombatFeedbackBus.RaiseCameraShake(fullBurst ? 0.22f : 0.14f, 0.16f);
            var from = MuzzlePos();
            var to = target != null ? target.transform.position : from + Vector3.forward * 6f;
            float speed = shockwaveSpeed * (fullBurst ? 1.4f : 1f);
            float width = shockwaveWidth * (fullBurst ? 1.35f : 1f);
            _swingPending = false;   // 挥砸已落地，冲击波自行推进
            WeaponFx.GroundShockwave(from, to, speed, width, fullBurst, () =>
            {
                CombatFeedbackBus.RaiseCameraShake(0.08f, 0.1f);
                onHit?.Invoke(target != null && target.IsAlive ? target : null);
            });
        }

        // ---------------- 投掷回旋类 ----------------

        bool ThrowChakram(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            if (_chakram == null)
                _chakram = ChakramProjectile.CreateFor(transform, _mount != null ? _mount.ProjectileTexture : null, chakramSize);
            if (_chakram.InFlight) return false;
            _view?.TriggerAttack(target.transform.position);   // 空手挥掷动作
            StartCoroutine(ReleaseChakram(target, fullBurst, heavy, onHit));
            return true;
        }

        IEnumerator ReleaseChakram(EnemyActor target, bool fullBurst, bool heavy, Action<EnemyActor> onHit)
        {
            _swingPending = true;
            float delay = (_mount != null ? _mount.AttackImpactDelay : 0.25f) * 0.7f; // 挥臂到最前时出手
            yield return new WaitForSeconds(delay);
            _swingPending = false;
            if (target == null || !target.IsAlive) yield break;
            CombatFeedbackBus.RaiseRecoil(transform, heavy);   // 挥掷节奏回弹
            _chakram.Throw(MuzzlePos, target, onHit, fullBurst ? 1.35f : 1f);
        }

        void OnDestroy()
        {
            if (_chakram != null) Destroy(_chakram.gameObject);
        }
    }
}
