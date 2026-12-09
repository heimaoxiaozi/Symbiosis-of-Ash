using System;
using System.Collections.Generic;

namespace SOA.Core
{
    /// <summary>
    /// 极简同步事件总线。Core 只发布事件，Runtime（表现层/音效/剧情脚本）订阅。
    /// 这样剧情触发（篝火闪回、无线电提示）不需要改战斗代码。
    /// </summary>
    public class EventBus
    {
        readonly Dictionary<Type, List<Delegate>> _handlers = new Dictionary<Type, List<Delegate>>();

        public void Subscribe<T>(Action<T> handler)
        {
            if (!_handlers.TryGetValue(typeof(T), out var list)) _handlers[typeof(T)] = list = new List<Delegate>();
            list.Add(handler);
        }

        public void Unsubscribe<T>(Action<T> handler)
        {
            if (_handlers.TryGetValue(typeof(T), out var list)) list.Remove(handler);
        }

        public void Publish<T>(T evt)
        {
            if (!_handlers.TryGetValue(typeof(T), out var list)) return;
            foreach (var d in list.ToArray()) ((Action<T>)d)(evt);
        }
    }

    // ---- 事件定义（struct，零 GC） ----
    public struct CompanionBonded { public string instanceId; public string defId; }
    public struct CompanionReleased { public string instanceId; public string defId; public string zone; }
    public struct SkillEvolved { public string instanceId; public string skillId; public Data.SkillStage newStage; }
    public struct OrganDevoured { public string instanceId; public string organId; public string visualPartId; }
    public struct FeedingRejected { public string instanceId; public string foodId; }
    public struct WeakPointExposed { public int targetId; public float duration; }

    // ---- NIKKE-like 越肩掩体射击战斗事件（阶段A 新增；供镜头/HUD/音效/演出订阅） ----
    // 全队一键切换 Aiming（探身射击）/ Cover（背身蹲伏）架势。
    public struct StanceChanged { public Combat.CombatStance from; public Combat.CombatStance to; }
    // 掩体耐久清零、保护失效。
    public struct CoverShattered { }
    // 掩体耐久分级变化：完好 / 受损 / 濒破 / 碎裂（供 HUD 血条配色、边缘预警脉冲、掩体受损贴图切换订阅）。
    public struct CoverTierChanged { public Combat.CoverTier from; public Combat.CoverTier to; }
    // Burst 连携阶位推进：None→I→II→III→Full，或窗口超时回落到 None。
    public struct BurstStageAdvanced { public Combat.BurstStage from; public Combat.BurstStage to; }
    // Full Burst 触发（全队爆发增伤窗口开启）。
    public struct FullBurstTriggered { public float duration; }
    public struct CompanionSacrificed { public string instanceId; }
    public struct PlayerRevived { public string campfireId; public int corruptionLevel; }

    // ---- 序章流程事件（供剧情演出 / 镜头 / 刷怪 / 篝火订阅） ----
    public struct ProloguePhaseChanged { public Narrative.ProloguePhase from; public Narrative.ProloguePhase to; }
    public struct PrologueCompleted { public Narrative.ProloguePhase finalPhase; }

    // ---- 关卡波次 / 遭遇 / 结算事件（供刷怪、演出、UI、安全屋订阅） ----
    public struct EncounterStarted { public string encounterId; public string zoneId; }
    public struct WaveStarted { public string encounterId; public string waveId; public int index; public int monsterCount; public bool isElite; public bool isBoss; }
    public struct WaveCleared { public string encounterId; public string waveId; public int index; }
    public struct EncounterCompleted { public string encounterId; public Combat.EncounterOutcome outcome; }
    public struct EncounterFailed { public string encounterId; public Combat.EncounterOutcome outcome; }
    public struct BattleSettled { public string encounterId; public Combat.EncounterOutcome outcome; public int soulEssence; public float sanityDelta; public int corruptionDelta; }
    public struct SafehouseReached { public string encounterId; public string zoneId; public int unlockedBaseSlots; }
    // 再次团灭覆盖了尚未跑尸找回的旧行囊：旧掉落永久丢失，供 UI 提示玩家。
    public struct CorpseBagOverwritten { public string oldEncounterId; public string newEncounterId; }
}
