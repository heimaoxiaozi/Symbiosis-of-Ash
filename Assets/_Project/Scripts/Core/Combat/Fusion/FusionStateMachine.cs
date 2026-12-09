using System;
using SOA.Core.Data;
using SOA.Core.Roster;

namespace SOA.Core.Combat
{
    /// <summary>
    /// 共生融合状态：
    ///   Charging ──(能量满 + 激活)──▶ Armor（外骨骼装甲化）
    ///   Armor ──(再次激活 = 强行二次引爆)──▶ Overload（亵渎血肉剥离）
    ///   Charging ──(能量满 + 主角濒死 + 激活)──▶ Overload
    ///   Armor ──(时间到)──▶ Cooldown
    ///   Overload ──(玩家解除 / 主角倒下 / 伙伴失去战斗力)──▶ Cooldown
    ///   Cooldown ──(时间到)──▶ Charging
    /// </summary>
    public enum FusionState { Charging, Armor, Overload, Cooldown }

    public enum FusionActivateResult { EnteredArmor, EnteredOverload, GaugeNotFull, OnCooldown, CompanionUnfit, AlreadyOverloaded }

    public class FusionStateMachine
    {
        readonly PlayerVitals _owner;
        readonly EventBus _bus;
        CompanionInstance _partner;
        FusionDef _def;

        public FusionState State { get; private set; } = FusionState.Charging;
        public float Gauge { get; private set; }
        public float StateTimer { get; private set; }
        public CompanionInstance Partner => _partner;
        public FusionDef Def => _def;

        public FusionStateMachine(PlayerVitals owner, EventBus bus = null)
        {
            _owner = owner;
            _bus = bus;
        }

        /// <summary>选定融合对象（随行伙伴之一）。融合中不可更换。</summary>
        public bool SetPartner(CompanionInstance partner, FusionDef def)
        {
            if (State == FusionState.Armor || State == FusionState.Overload) return false;
            _partner = partner;
            _def = def;
            return true;
        }

        public bool GaugeFull => _def != null && Gauge >= _def.gaugeMax;

        public void AddGauge(float amount)
        {
            if (_def == null || State != FusionState.Charging) return;
            Gauge = Math.Min(_def.gaugeMax, Gauge + Math.Max(0f, amount));
        }

        /// <summary>玩家按下融合键（单键：首次=装甲化，装甲中再按=极限超载）。</summary>
        public FusionActivateResult Activate()
        {
            if (_partner == null || !_partner.CanFight) return FusionActivateResult.CompanionUnfit;
            switch (State)
            {
                case FusionState.Cooldown: return FusionActivateResult.OnCooldown;
                case FusionState.Overload: return FusionActivateResult.AlreadyOverloaded;
                case FusionState.Armor:
                    Enter(FusionState.Overload, 0f);
                    return FusionActivateResult.EnteredOverload;
                default:
                    if (!GaugeFull) return FusionActivateResult.GaugeNotFull;
                    Gauge = 0f;
                    if (_owner.HpRatio <= _def.overloadTriggerOwnerHp)
                    {
                        Enter(FusionState.Overload, 0f);
                        return FusionActivateResult.EnteredOverload;
                    }
                    Enter(FusionState.Armor, _def.armorDuration);
                    return FusionActivateResult.EnteredArmor;
            }
        }

        /// <summary>玩家主动解除（超载时止损）。</summary>
        public void Disengage()
        {
            if (State == FusionState.Armor || State == FusionState.Overload)
                Enter(FusionState.Cooldown, _def.disengageCooldown);
        }

        public void Tick(float dt)
        {
            switch (State)
            {
                case FusionState.Armor:
                    StateTimer -= dt;
                    if (StateTimer <= 0f) Enter(FusionState.Cooldown, _def.disengageCooldown);
                    break;
                case FusionState.Overload:
                    StateTimer += dt; // 记录超载持续时长（成就/剧情用）
                    _owner.Drain(_owner.maxHp * _def.overloadHpDrainPerSec * dt);
                    if (_owner.IsDead || !_partner.CanFight) Enter(FusionState.Cooldown, _def.disengageCooldown);
                    break;
                case FusionState.Cooldown:
                    StateTimer -= dt;
                    if (StateTimer <= 0f) Enter(FusionState.Charging, 0f);
                    break;
            }
        }

        public float OutgoingDamageMultiplier =>
            State == FusionState.Armor ? _def.armorDamageMul :
            State == FusionState.Overload ? _def.overloadDamageMul : 1f;

        public float IncomingDamageMultiplier =>
            State == FusionState.Armor ? 1f - _def.armorDamageReduction : 1f;

        /// <summary>主角造成伤害后调用；超载时吸血维持，返回回复量。</summary>
        public float OnDamageDealt(float damage)
        {
            if (State == FusionState.Overload)
            {
                float heal = damage * _def.overloadLifesteal;
                _owner.Heal(heal);
                return heal;
            }
            if (State == FusionState.Charging) AddGauge(damage * 0.1f);
            return 0f;
        }

        void Enter(FusionState next, float timer)
        {
            var prev = State;
            State = next;
            StateTimer = timer;
            _bus?.Publish(new FusionStateChanged { from = prev, to = next, companionInstanceId = _partner?.instanceId });
        }
    }
}
