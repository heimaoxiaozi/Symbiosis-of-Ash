# 蚀日血契 Symbiosis of Ash — MVP 技术架构

> 适用范围：GDD 第六节定义的最小可行原型（MVP）。
> 引擎：当前工程为 Unity 6000.6.12f1（代码保持与 Unity 2022.3 兼容）；C# 语言版本锁定 9.0。
> 分工：Claude 负责 `Scripts/Core`、配置表与测试；Antigravity 负责场景、美术管线、表现层与 `TODO(Antigravity)` 标注处。

---

## 1. 分层与依赖规则

```
┌──────────────────────────────────────────────────────────┐
│ Assets/StreamingAssets/Config/*.json   数据（策划改这里） │
└──────────────┬───────────────────────────────────────────┘
               │ 启动时加载、校验
┌──────────────▼───────────────┐      ┌─────────────────────┐
│ SOA.Runtime（MonoBehaviour）  │─────▶│ SOA.Core（纯 C#）    │
│ 输入 / 镜头 / 感知 / 表现      │ 只读  │ 规则 / 状态机 / AI   │
└──────────────▲───────────────┘ 调用  └──────────▲──────────┘
               │                                  │
┌──────────────┴───────────────┐      ┌───────────┴─────────┐
│ SOA.Editor（菜单工具）         │      │ SOA.Tests.EditMode  │
└──────────────────────────────┘      │ + tools/CoreTests   │
                                      └─────────────────────┘
```

**硬性规则**

1. `SOA.Core` 的 asmdef 设置了 `noEngineReferences: true`，**禁止引用 UnityEngine**。所有玩法规则、数值、状态机、AI 打分写在这里。
2. `SOA.Runtime` 只做三件事：读输入、做空间查询（距离/射线/敌人计数）填进 Core、把 Core 的结果表现出来。不在 MonoBehaviour 里写规则判断。
3. Runtime 之间不互相持有规则状态，统一通过 `GameBootstrap.Session`（`GameSession`）访问。
4. 新增怪物 / 招式 / 食物 / 器官 → 只改 JSON；新增 *种类* 的输入信号 → 在 `ContextKey` 加枚举 + 在 `CompanionAgent.Fill()` 填值。
5. Core 只发布事件（`EventBus`），剧情脚本、音效、演出订阅事件，不改战斗代码。

---

## 2. 目录结构

```
Assets/
  _Project/
    Scripts/
      Core/                         SOA.Core（纯 C#）
        GameSession.cs              一局游戏的逻辑根对象
        Common/                     EventBus + 事件定义、IRandom
        Data/                       Definitions（全部配置结构）、ConfigDatabase（索引+校验）、ConfigMerger
        Roster/                     CompanionInstance（存档级伙伴数据）、CompanionRoster（2+3 编制、放归、传承）
        Bonding/                    三步结缘、投喂与排异
        Combat/UtilityAI/           ResponseCurve、CombatContext、UtilityBrain、PartyCoordinator
        Combat/Fusion/              FusionStateMachine（双阶段共生融合）
        Combat/Damage/              PlayerVitals、WeakPointTracker、DeathRules、Infirmary
        Narrative/                  PrologueController（序章 3 分钟流程状态机）
        World/                      WorldProgress（当前/已解锁生态区、标记位、游玩时长）
        Save/                       Json（零依赖 JSON 读写）、SaveData、SaveSystem（存档序列化+校验）
      Runtime/                      SOA.Runtime
        Bootstrap/                  GameBootstrap、ConfigLoader（兼容 Android StreamingAssets）
        Input/OneThumbInput.cs      单指：拖动移动 / 点射 / 上下划哨音 / 融合态划屏劈砍
        Camera/PortraitCameraRig.cs 9:16 越肩镜头
        Actors/                     PlayerActor、CompanionAgent、EnemyActor
        Combat/WeakPointMarker.cs   红色弱点准星
        UI/DebugHud.cs              调参 HUD（AI 得分、冷却、融合状态）
      Editor/SandboxSceneBuilder.cs 菜单 SOA/Build Combat Sandbox
    Tests/EditMode/                 NUnit，Unity Test Runner 与 dotnet 共用
  StreamingAssets/Config/           rules / companions / skills / diets / organs .json
tools/CoreTests/                    在 Unity 外运行 Core 测试的 NUnitLite 控制台程序（NUnit DLL 在 lib/）
docs/ARCHITECTURE.md
```

---

## 3. 核心模块

### 3.1 GameSession

逻辑根对象，持有：`ConfigDatabase`、`EventBus`、`CompanionRoster`、`PlayerVitals`、`FusionStateMachine`、`WeakPointTracker`、`DeathRules`、`BondingService`、`FeedingService`、`PartyCoordinator`，以及每只伙伴的 `UtilityBrain`。

关键入口：

| 方法 | 作用 |
|---|---|
| `Tick(dt)` | 推进冷却、连携窗口、融合计时、弱点计时（由 GameBootstrap.Update 调用） |
| `GrantCompanion(defId)` | 剧情直接入队（序章铁颚） |
| `ExecuteCompanionSkill(c, skillId, targetId)` | 伙伴出招统一入口：冷却 + 熟练度质变 + 连携窗口 + 弱点暴露 |
| `DamagePlayer(raw, out sacrificed)` | 主角受伤统一入口：融合减伤 → 替死判定 → 倒地 |
| `SelectFusionPartner(c)` | 指定融合对象 |
| `DevourOrgan(c, organId)` | 吞噬领主器官：兼容性/阶位/稳定度检查 → 获得招式 → 换外观部件 |

### 3.2 收容编制 CompanionRoster

- 随行 `activeSlots = 2`，驻守 `baseSlotsMax = 3`，初始解锁 `baseSlotsUnlockedAtStart = 1`，`UnlockBaseSlot()` 对应营地扩建。
- `Capacity = 2 + 已解锁驻守岗`，满员时 `Add()` 返回 `RosterFull`，结缘进度保留。
- `Release(instanceId, currentZone, def, out LegacyCore)`：必须是**随行**伙伴、必须在其 `homeZone`、不能放归最后一只。成功后发布 `CompanionReleased`，世界系统据此生成游荡单位。
- `LegacyCore`：按 `legacyInheritRatio` 折算熟练度，最高传到“成熟”段；`ApplyLegacy()` 只作用于新伙伴已掌握的同名招式。

### 3.3 结缘与投喂

- `BondingService`：救援 / 决斗各计一次，投喂可重复；喂禁忌食物会倒扣共鸣。达到 `resonanceRequired` 后 `Complete()` 入队。
- `FeedingService`：喜好 → 好感+回血；接受 → 小幅好感；禁忌 → 好感与基因稳定度惩罚 + `FeedingRejected` 事件。
- **禁忌优先**：食物任一标签命中禁忌即判排异（例：圣骸骨粉含 `holy`，铁颚拒食，泣环偏好）。

### 3.4 Utility AI

```
招式得分 = weight × Π curve_i(normalize(ctx[input_i], min_i, max_i)) × 补偿 × 哨音修正
补偿：score += (1 - score) × (1 - 1/n) × score        （Dave Mark 补偿，避免考量越多分越低）
```

- **CombatContext**：一只伙伴 × 一个候选目标的快照，按 `ContextKey` 数组索引，零 GC。
- **决策流程**（`CompanionAgent`）：每 0.25s 对感知半径内每个敌人 `Fill()` → `BestScore()` 选目标 → `Decide()` 选招 → 走进射程 → 执行 → `ExecuteCompanionSkill()`。
- 无招可放（全在冷却或分数 < `minScoreToAct`）时返回 `null`，Runtime 执行默认行为：回到三角站位跟随。
- **哨音修正**：上划集火 Engage/Execute ×1.5、Protect ×0.5；下划护主 Protect ×2、Engage ×0.2。也可以在 JSON 里用 `CommandFocus` / `CommandRecall` 做更细的控制。
- **双伙伴连携**：`comboStarter: true` 的招式放出后，另一只伙伴在 1.5s 内 `PartnerSkillJustUsed = 1`。
- **招式三段质变**：`usesToEvolve` 次使用后 初生 → 成熟 → 灾厄，冷却与倍率取当前段，发布 `SkillEvolved`。

可用曲线：`Linear (y=mx+b)`、`Quadratic (y=m·x^k+b)`、`Logistic (m=陡度, threshold=中点；m 取负数即反向)`、`Step (x≥threshold)`；任一曲线可 `invert`。

**新增一个招式的步骤**：在 `skills.json` 加条目（3 个 stage + ≥1 consideration）→ 加到某伙伴 `defaultSkills` 或某器官 `grantsSkillId` → 运行 `dotnet run --project tools/CoreTests -c Release`，确认 `AllConfigFiles_LoadAndValidate` 通过 → 若需要特定表现，在 Animator 里加同名 Trigger。

### 3.5 共生融合状态机

```
           能量满 + 按键              装甲中再按（强行二次引爆）
Charging ───────────────▶ Armor ─────────────────────────▶ Overload
   ▲  │                     │ 计时结束 / 解除                 │ 解除 / 主角倒下 / 伙伴重伤
   │  │ 能量满 + 主角≤20%HP  ▼                                ▼
   │  └──────────────────────────────────────────────────▶ Overload
   │                     Cooldown ◀───────────────────────────┘
   └──────── 冷却结束 ──────┘
```

| 状态 | 输出倍率 | 承伤倍率 | 其他 |
|---|---|---|---|
| Armor | `armorDamageMul` | `1 - armorDamageReduction` | 操作切换为划屏劈砍 |
| Overload | `overloadDamageMul` | 1 | 每秒扣 `overloadHpDrainPerSec × maxHp`；造成伤害 × `overloadLifesteal` 回血 |

能量来源：主角造成伤害 ×0.1、主角受伤 ×0.5、伙伴每次出招 +4（Runtime 中可调）。

### 3.6 弱点、替死、复活

- `WeakPointTracker`：`exposesWeakPoint` 招式命中后暴露 `weakPointDuration` 秒；玩家点中准星 → ×3 暴击并消耗弱点。
- `DeathRules.ApplyDamageToPlayer`：致命伤时，好感 ≥ 40 且可战斗的随行伙伴中好感最高者替死 → 进入重伤（`criticallyInjured`），不可战斗、不可融合，需放进疗养岗 `Infirmary.Treat()`。
- 无人替死 → 倒地 → `ReviveAtCampfire()`：侵蚀层数 +1、理智上限 −15、满血。行囊掉落与跑尸由 Runtime 实现。

### 3.7 序章状态机 PrologueController（`Core/Narrative`）

- 线性 5 阶段：`Phase1_Escape → Phase2_IronjawAmbush → Phase3_FieldRescue → Phase4_FirstFusion → Phase5_GasStationCamp`，不可跳段/回退。
- `Begin()` 进入 Phase1，`Advance()` 推进一阶，`AdvanceFrom(expected)` 幂等推进（同一触发条件被多次满足也只推进一次）。
- 每次切换发布 `ProloguePhaseChanged`；进入最后阶段（加油站篝火）额外发布 `PrologueCompleted`（= 开放世界解锁信号）。剧情演出、镜头、尸潮刷怪、篝火均订阅事件实现，不反向侵入战斗代码。
- 挂在 `GameSession.Prologue` 下统一访问。

### 3.8 存档 SaveSystem（`Core/Save`）

- Core 只负责**生成/解析 JSON 字符串**；文件读写路径由 Runtime 传入（`File.WriteAllText(path, SaveSystem.ToJson(session))` / `SaveSystem.LoadInto(json, session)`）。
- 序列化内容：Roster 的 2+3 槽位结构（含空岗下标）、每只 `CompanionInstance`（阶位/招式熟练度/visualParts/器官等）、`PlayerVitals`（血量/理智上限/侵蚀度）、`WorldProgress`（当前序章阶段、已通关遭遇 `clearedEncounters`、已击杀首领 `defeatedBosses`、已解锁安全屋 `unlockedSafehouses`）、`PlayerInventory`（魂质/材料/器官背包）与 `PendingCorpseBag`（待跑尸行囊）。新增字段在旧档缺失时默认空集/空库存平稳兼容；引用配置中不存在的 `encounterId`/`organId`/材料按 `Warning` 单条跳过。
- 不依赖任何 JSON 库：内置 `Json`（纯 C# 读写）。数字模型为 `long | double`：整数（无小数点/指数且在 long 范围内）解析为 `long` 无损保全 64 位精度，其余为 `double`（「R」往返、InvariantCulture）。控制字符转义、`\uXXXX`（含 UTF-16 代理对）、确定性 key 顺序；写出 `NaN/Infinity` 降级为 `0` 并可经 `Json.Write(v, pretty, onInvalidNumber)` 诊断回调告警；非法 JSON 抛 `JsonException`。
- **分级校验/加载**（`SaveIssue{Severity,Code,Message}` + `SaveValidationResult`/`SaveLoadResult`）：
  - `ValidateDetailed(save, db?)` 区分 `Error`（版本不支持、roster/player/world 缺失、`instanceId` 冲突、随行越界——破坏整档一致性）与 `Warning`（未知 lineage、越界/重复/未解锁驻守槽、失效 `skillId`/`devouredOrgans`、非标准 `instanceId`、`InstanceSeq` 偏小、未知 `currentZone`/序章阶段——可隔离）。`Validate(save, db?)→List<string>` 为向后兼容包装。
  - `Load(save, session, db?)` / `LoadFromJson(json, session, db?)` → `SaveLoadResult`：有 `Error` 则**拒绝覆盖会话**（`Loaded=false`）；否则尽力恢复、脏数据作为 `Warning` 汇总。`Restore(save, session, out warnings)` 仍是尽力而为的旧接口。
  - `InstanceSeq` 读档后自动取 `max(存档值, 已恢复实例最大序号+1)`；实例 id 契约 `cmp_<非负整数>`，非标准格式记 `Warning` 而非静默当 0（`TryParseInstanceSeq`）。
- `PrologueController.RestorePhase(phase)` 静默恢复；`RestorePhase(phase, true)` / `RestoreAndNotify(phase)` 在读档后广播 `ProloguePhaseChanged`（恢复到加油站篝火阶段时并发 `PrologueCompleted`），供表现层/安全屋解锁同步。

### 3.9 关卡波次与战斗结算（`Core/Combat/Encounter`）

- **数据**：`encounters.json` 提供 `monsters`（含首领，按 `rank` 标记）、`dropTables`（固定掉落 + 权重池）、`encounters`（每场遭遇含 `zoneId`、波次列表、通关条件、可选完成奖励表）。覆盖 Sector 01~05 + 安全屋前哨。结算数值规则落在 `rules.json` 的 `settlement` 段。
- **`WaveController`**（纯状态机）：`Begin()` 装填首波并广播 `EncounterStarted`/`WaveStarted`；Runtime 刷怪并在每次击杀调用 `NotifyMonsterKilled()`，清空当前波广播 `WaveCleared`；波次触发支持 `Immediate`/`OnPreviousCleared`/`AfterDelay`（延迟波由 `Tick(dt)` 到时生成）；通关条件 `AllWavesCleared`/`BossDefeated`/`SurviveDuration`（存活计时由 `Tick` 收口）→ 广播 `EncounterCompleted`；玩家撤退/团灭调用 `Abort(outcome)` → `EncounterFailed`。Core 不做空间查询与数值判断。
- **`CombatRewardResolver`**（确定性）：随机走注入的 `IRandom`，固定种子可复现。`Roll(tableId,rng)`/`RollEncounter(enc,rng)` 判定魂质 + 材料/器官/食物掉落；`Settle(session,enc,outcome,rng)` 按战斗结果折算**奖励保留比例**（胜 1.0 / 撤 0.5 / 灭 0.0），结算**理智**、**腐蚀度**、**理智上限削减**，并在安全屋前哨遭遇胜利时解锁一个驻守岗（广播 `SafehouseReached`），统一广播 `BattleSettled`。
- 统一入口：`GameSession.StartEncounter(id)` / `GameSession.SettleEncounter(id, outcome, rng)`，`GameSession.Rewards` 持有结算器。

### 3.10 奖励入账、库存与跑尸行囊（`Core/Economy` + `GameSession`）

- **`PlayerInventory`**（`GameSession.Inventory`）：魂质 `soulEssences`、材料库存 `materials`（按 itemId 计数）、未吞噬活性器官背包 `organs`（按 organId 计数）。
- **正式入账闭环**：`Settle` 算出 `grantedRewards` 后——非团灭 → `GameSession.GrantRewards()`（魂质→货币、器官→背包、其余→材料）；团灭 → 不入账，整包 `rolledRewards` 记入 `GameSession.PendingCorpseBag`（`CorpseBag`）供跑尸找回，`ReclaimCorpseBag()` 并入库存并清空，**再次团灭覆盖**旧行囊。
- **库存打通**：`DevourOrganFromBackpack()` / `FeedCompanionFromInventory()` 优先消耗真实库存（库存不足返回 `DevourResult.NoStock` / `FeedOutcome.NoStock`，吞噬仅成功才扣）；旧的 `DevourOrgan(c,id)` / `FeedingService.Feed` 保留为不校验库存的向后兼容入口。
- **器官保底**：`RewardBundle.Scale(ratio)` 对 `DropKind.Organ` 在 `ratio>0` 时保底至少 1 个，避免撤退（0.5 倍）稀有器官向下取整清零。
- **胜利推进进度**：`Settle` 在胜利时写 `World.MarkEncounterCleared` / `MarkBossDefeated`，并按权威 `zones` 的 `unlockByEncounterId` 解锁新区。

### 3.11 权威生态区（`rules.json` 的 `zones`）

- `zones` 列表（`zoneId`/`nameZh`/`nameEn`/`recommendedCorruption`/`unlockByEncounterId`）为**唯一权威生态区来源**。`ConfigDatabase.KnownZones()` 优先取 `zones`（未配置时回退伙伴 homeZone，保证最小化单测/旧配置兼容），据此校验伙伴/怪物/遭遇的 `zoneId` 与 `homeZone`。
- `ConfigDatabase.ZonesUnlockedBy(clearedEncounters)` 依据 `unlockByEncounterId` + 已通关遭遇集合算出当前已解锁生态区。

---

## 4. 配置表

| 文件 | 内容 |
|---|---|
| `rules.json` | `roster`（编制规则）、`bonding`（结缘阈值与各行为增量）、`settlement`（结算数值）、`zones`（权威生态区） |
| `companions.json` | 伙伴定义：谱系、定位、食谱组、原生生态区、基础属性、默认招式、融合参数 |
| `skills.json` | 招式：类别、射程、范围、权重、弱点暴露、连携起手、considerations、三段 stages |
| `diets.json` | 食物（标签、营养）与食谱组（喜好/接受/禁忌标签与奖惩） |
| `organs.json` | 领主活性器官：来源 Boss、授予招式、兼容谱系、所需阶位、稳定度消耗、外观部件 |
| `encounters.json` | 怪物/首领、掉落表（固定+权重）、遭遇（生态区、波次、通关条件、完成奖励） |
| `art.json` | 图片资产 ↔ 配置 id 的唯一映射：key、类型（Protagonist / Companion / Fusion / Monster / Zone / Safehouse）、概念图路径、Billboard 与头像裁切。`ConfigDatabase.Validate()` 校验 key 与裁切，并要求每只伙伴、每个首领、每个生态区都有图；Editor 按它生成 `ConceptArtRegistry.asset` |

约定：字段 camelCase，枚举写字符串（如 `"FallenAngel"`、`"Logistic"`）。启动时 `ConfigDatabase.Validate()` 会检查：招式数量 2~4、引用存在、三段齐全、min<max、编制 2+3；并交叉校验遭遇的 `zoneId` 合法、怪物/首领/掉落引用存在、掉落 `chance∈[0,1]` 与数量区间、BossDefeated 条件须有首领波。校验失败直接报错不进游戏。

生态区 id：`zone1_rust_overpass`、`zone2_spore_cathedral`、`zone3_subway_underworld`、`zone4_acid_foundry`、`zone5_black_sun_spire`。

---

## 5. 事件（供剧情 / 演出 / 音效订阅）

| 事件 | 触发时机 | 典型订阅者 |
|---|---|---|
| `CompanionBonded` | 伙伴入队 | 结缘演出、图鉴 |
| `CompanionReleased` | 放归成功 | 世界系统生成游荡单位、放归仪式演出 |
| `SkillEvolved` | 招式质变 | 立绘部件/特效升级提示 |
| `OrganDevoured` | `GameSession.DevourOrgan()` 成功 | 立绘部件替换 |
| `FeedingRejected` | 喂错食物 | 排异动画、好感 UI |
| `FusionStateChanged` | 融合状态切换 | 变身/解体特写、镜头、BGM |
| `WeakPointExposed` | 弱点暴露 | 准星、慢动作提示 |
| `CompanionSacrificed` | 舍命替死 | 挡刀特写 |
| `PlayerRevived` | 篝火重塑 | 左臂异变加深表现、记忆闪回 |
| `ProloguePhaseChanged` | 序章阶段推进 | 插画/配音、镜头、尸潮刷怪、篝火 |
| `PrologueCompleted` | 进入加油站篝火（开放世界解锁） | 无缝切换开放世界、存盘点 |
| `EncounterStarted` | 遭遇开始 | 关卡 UI、BGM、刷怪系统 |
| `WaveStarted` | 某波生成（含精英/首领标记） | 刷怪、预警提示、镜头 |
| `WaveCleared` | 某波清空 | 推进提示、掉落拾取 |
| `EncounterCompleted` | 遭遇通关（胜利） | 结算界面、存盘点、安全屋衔接 |
| `EncounterFailed` | 撤退 / 团灭 | 失败演出、跑尸行囊生成 |
| `BattleSettled` | 结算完成 | 魂质/材料入账 UI、理智/腐蚀度表现 |
| `SafehouseReached` | 安全屋前哨胜利（解锁驻守岗） | 营地扩建演出、存盘点 |

---

## 6. 运行与测试

**Unity**
1. Unity Hub → Add project from disk → 选本文件夹（首次打开会生成 `ProjectSettings/`、`Packages/`、`Library/`）。建议用 3D (URP) 模板版本。
2. Package Manager → Add package by name：`com.unity.nuget.newtonsoft-json`（Runtime 与测试依赖它）。`com.unity.test-framework` 一般已内置。
3. Project Settings → Player → Active Input Handling 设为 **Both**（MVP 用旧 Input API 做触屏/鼠标）。
4. 菜单 **SOA → Build Combat Sandbox**，打开生成的 `Assets/_Project/Scenes/CombatSandbox.unity`，Game 视图设为 1080×1920，Play。
5. 操作：鼠标按住慢拖=移动；点击=射击（点红球=弱点暴击）；快速上/下划=集火/护主哨音；右下按钮=融合 / 再按超载 / 解除。
6. Window → General → Test Runner → EditMode → Run All。

**Unity 外（CI / Antigravity 自动验证）**
```
dotnet run --project tools/CoreTests -c Release
```
只需要 .NET 8 SDK，不需要联网（NUnit DLL 放在 `tools/CoreTests/lib/`）。返回码 0 表示全部通过。测试直接读取真实的 `StreamingAssets/Config`，因此改 JSON 后跑一遍即可确认配置没坏。

---

## 7. 交给 Antigravity 的清单

代码中所有 `TODO(Antigravity)` 处，以及：

- [x] 序章 3 分钟流程**状态机**（Core：`PrologueController`，事件驱动）已就绪；表现层仍需订阅 `ProloguePhaseChanged`/`PrologueCompleted` 做插画、配音、镜头、尸潮刷怪与篝火演出
- [ ] 2.5D 管线：Spine/2D 骨骼立绘 + 法线贴图在 URP 3D 光照下的 Sprite 着色器；`visualParts` → 图层替换
- [ ] 敌人模块化拼接（躯干/头/四肢/寄生器官 + 词缀），在 `EnemyActor` 上叠组件
- [ ] 正式 uGUI：融合按钮、能量条、哨音提示、弱点准星 UI
- [ ] 存档：`CompanionInstance`、`PlayerVitals`、Roster 槽位均为可序列化的纯字段类，可直接用 Newtonsoft 存
- [ ] 安全屋场景与驻守岗功能（警戒 / 素材分泌 / 疗养）
- [ ] 输入迁移到 Input System（EnhancedTouch）

## 8. 已知限制（MVP 有意为之）

- 伙伴移动用直线转向，没有 NavMesh；有遮挡的场景需要换 NavMeshAgent。
- 护盾类招式暂以回血近似；`extraEffect`（击倒、流血、连锁等）只在数据中定义，尚未实现效果。
- 拖动与划屏靠“按住时长”区分，移动起步约有 0.3s 判定延迟，可在 `OneThumbInput` 调 `swipeMaxTime`；后续可改为“屏幕下半区=摇杆、上半区=手势”。
- `DebugHud` 的按钮点击也会被当作一次点射。

## 9. 概念图与包体

- `Art/Concept/` 下的贴图由 `ConceptArtImportPolicy` 统一导入：最大边 1024、无 mipmap、不可读、移动端 ASTC 6x6。
- 运行时通过 `ConceptArtRegistry`（`GameBootstrap` 引用）给 Billboard 和头像当占位图；缺图时自动回退到程序生成的剪影。
- **Development Build 保留，正式包剔除**：`StripConceptArtOnRelease` 在打包处理场景时清空 `GameBootstrap.conceptArtRegistry`，打包后检查包内若仍有 `Art/Concept/` 资源则打包失败。正式包确需保留时加脚本宏 `SOA_KEEP_CONCEPT_ART`。
- 不要把概念图放进 `Resources/`，也不要在其它地方直接引用这些贴图。

## 10. 单指输入分区

`OneThumbInput` 按屏幕分区，不再用按住时长区分移动和划屏：

- **摇杆区**（安全区下方 `joystickZoneRatio`，默认 40%）：按下即出现浮动摇杆，超过死区立刻移动，零判定延迟。短按不移动的话，抬起时仍算一次点击。
- **手势区**（上方）：点击 = 射击 / 点弱点；划屏按位移和平均速度判断（`swipeMinDistance`、`swipeMinSpeed`），上划集火、下划护主，融合态下任意方向 = 劈砍。本区不产生移动。
- 一根手指按下时落在哪个区，整个按住期间都归那个区。支持两根手指：一根移动，一根点射或划屏。
- 落在 uGUI 上（`EventSystem`）或 `DebugHud` 按钮上（`DebugHud.BlocksPointer`）的触点一律忽略。`DebugHud` 只在编辑器和 Development Build 中绘制。
- 仍使用旧版 Input API；以后迁移到 Input System（EnhancedTouch）时只需替换触点读取部分。

## 11. 渲染管线与 Shader

- 目标管线是 URP（Universal Renderer、Forward+）。工程里还没装 URP 时自动回退内置管线。
- 菜单 **SOA → Setup Render Pipeline (URP)**：检查 URP 是否安装 → 把工程里的 URP Asset 指定给 Graphics 和全部 Quality 等级 → 按当前管线填写 `Data/RenderingShaders.asset` → 挂到场景里的 `GameBootstrap`。
- 运行时创建材质用 `ShaderLibrary`，Shader 由 `RenderingShaders.asset` 引用，打包一定会带上。打包时 `RenderPipelineSetup.OnProcessScene` 会再检查一遍，漏挂时自动补上。
- Spine 立绘接入时使用 Spine 官方的 URP Shader 包（Universal Renderer 下的 Sprite 光照 Shader，开启 Normal Map 和 Fixed Normal）。不要使用 URP 2D Renderer，因为它不接受 3D 灯光。

## 12. 2.5D 立绘与分部位动效

- **资源**：去底 PNG 放在 `Assets/_Project/Art/Sprites/Characters/`。`art.json` 的条目用 `sprite`（相对 `Art/Sprites/`）和 `rig` 引用它们。新图拖进该目录会自动去底；也可以点菜单 **SOA → Art → Process Character Sprites**，它会执行：去底 → 裁边 → 套用 Sprite 导入规范 → 重建 `Data/CharacterSpriteRegistry.asset`。仓库里的 4 张立绘是用 `tools/remove_bg.py` 处理的，与 Editor 工具使用同一套规则。
- **rig**：`locomotion`（Biped / Quadruped / Hover）、`baseFacing`（原图朝向，1 右 / -1 左）、`worldHeight`、`hoverHeight`、`bodyPivot`，以及 `head / hand / footL / footR` 四个部位的 `rect`（区域）和 `pivot`（关节）。坐标都是立绘内的归一化 UV，原点在左下角。`ConfigDatabase.ValidateArt` 校验范围，`ArtConfigTests` 检查文件是否存在。
- **表现接口**：`IActorView` 由 PlayerActor / CompanionAgent / EnemyActor 驱动，默认实现是 `BillboardSpriteView`：
  - 根节点只做 Y 轴朝向镜头，再后仰 15°，适配俯视镜头，不会被压扁；
  - 脚底有柔和投影和阵营底圈（主角淡金、伙伴幽蓝、敌人暗红）；
  - 整张立绘铺在 12×16 网格上，用 SkinnedMeshRenderer 绑定 BodyRoot / HeadPivot / HandPivot / FootPivot(FootL, FootR) 五个骨骼。部位框内的权重为 1，框外羽化过渡，所以没有接缝、也不会出现重复像素；
  - 动效：
    - 移动：步频驱动左右脚交替（四足为前爪、前腿、后腿按相位错开），配合躯干颠簸和 8~10° 前倾，左右翻转平滑；
    - 待机：呼吸起伏，头部有警觉微转；
    - 攻击：手或前爪“扬起蓄力 → 挥击 / 扑咬前伸 → 回位”，头和躯干同步后仰、前压；
    - 受击：泛白 0.08s，各部位错位后回弹；
    - 悬浮：左右翼对称拍动，整体上下浮动。
  - 所有参数都在 Inspector 的 `ProceduralAnimProfile` 中。
- **外观回退**：没有立绘时用概念图裁切，并套用通用部位布局；没有概念图时用程序化剪影。正式包会剔除概念图，所以正式包里缺立绘的角色会显示剪影。
- **以后接入 Spine**：新写一个实现 `IActorView` 的组件替换 `BillboardSpriteView` 即可，挂点名可以沿用。

