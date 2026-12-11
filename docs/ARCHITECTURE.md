# 蚀日血契：蚀日 Symbiosis of Ash: Eclipse — 技术架构

> 9:16 竖屏越肩掩体射击 ARPG，战斗对标《胜利女神：妮姬》（NIKKE）。
> 引擎：Unity 6000.6.12f1（代码与 Unity 2022.3 兼容）；C# 语言版本锁定 9.0。
> 本文档描述**全新战斗架构**。旧「共生融合战斗核心 / 横向射击 / 2.5D 横向立绘」已退役，以本文为准。

---

## 1. 分层与依赖规则（不变的硬约束）

```
Assets/StreamingAssets/Config/*.json   数据（策划改这里）
          │ 启动加载 + 校验
┌─────────▼─────────────┐      ┌─────────────────────┐
│ SOA.Runtime           │─────▶│ SOA.Core（纯 C#）    │
│ 输入 / 机位 / 空间查询 │ 只读  │ 规则 / 状态机 / 数值 │
│ / 表现 / 弹簧阻尼求解  │ 调用  └──────────▲──────────┘
└─────────▲─────────────┘                 │
          │                     ┌──────────┴──────────┐
┌─────────┴─────────────┐       │ SOA.Tests.EditMode  │
│ SOA.Editor（菜单工具） │       │ + tools/CoreTests    │
└───────────────────────┘       └─────────────────────┘
```

**硬性规则**

1. `SOA.Core` 的 asmdef 为 `noEngineReferences: true`，**禁止引用 UnityEngine / UnityEditor**。所有玩法规则、数值、状态机写在这里。
2. `SOA.Runtime` 只做三件事：读输入、做空间查询（距离 / 射线 / 准星命中）填进 Core、把 Core 的结果表现出来（含逐帧弹簧阻尼求解）。不在 MonoBehaviour 里写规则判断。
3. Runtime 之间不互相持有规则状态，统一通过 `GameBootstrap.Session`（`GameSession`）访问。
4. 新增敌怪 / 关卡 → 只改 JSON；新增一种战斗手感档 → 在 `rules.json` 的 `combat` 段加参数。
5. Core 只发布事件（`EventBus`）；剧情 / 演出 / 音效订阅事件，不反向改战斗代码。
6. 运行时动态材质一律走 `ShaderLibrary.Lit / Unlit / Sprite`，禁止运行时 `Shader.Find`。
7. 角色 / 敌怪资产**纯透明底**，**无写死掩体与地面阴影**；掩体与阴影由 Runtime 程序化生成。

---

## 2. 战斗核心模块（`Core/Combat`，本次新建）

### 2.1 战斗状态机 CombatStanceMachine（`Core/Combat/Stance`）

- 枚举 `CombatStance { Aiming, Cover }`，**队伍级**状态（全队一键蹲伏整体切换）。
- `EnterCover()` / `EnterAiming()` / `Toggle()`；切换时发布 `StanceChanged`。
- **Aiming**：探身，角色核心武器朝纵深远景自动开火。
- **Cover**：背身低头缩入掩体，停火，伤害转由掩体承受（见 2.2）。

### 2.2 掩体耐久 CoverState（`Core/Combat/Cover`）

- `Max` / `Durability` / `Shattered` / `Ratio`。
- `Absorb(amount)`：仅在 Cover 态由 `GameSession.DamagePlayer` 调用，扣减耐久并返回实际吸收量（溢出转主角）；归零发布 `CoverShattered`（只一次），小队失去掩体保护。
- **耐久分级状态机（阶段B 夜间新增）**：`CoverTier { Intact, Damaged, Critical, Shattered }`，按 `Ratio` 与 `combat.cover.damagedRatio`(0.6)/`criticalRatio`(0.25) 阈值判定；跨级发布 `CoverTierChanged{from,to}`。阈值配反会在构造时自动排序。HUD 掩体条据此离散配色（完好青 / 受损琥珀 / 濒破红呼吸脉冲 / 碎裂暗红），濒破时触发边缘红脉冲预警。
- `Reset()` 重置耐久并复位分级；可选 `Regen`（脱战 / 阶段间恢复）。

### 2.3 准星偏转 AimDeflection（`Core/Combat/Aim`）

- 纯函数：输入归一化准星偏移（x/y ∈ [-1,1]）与**安全扇形角**（`maxYawDeg` / `maxPitchDeg`），输出每单位夹取后的 yaw / pitch。
- Runtime 据此平滑转动角色上半身 / 武器轴线，使弹道**斜向屏幕上方远景**并跟随准星，越界夹取到扇形边界，避免穿模。

### 2.4 爆裂连携 BurstController（`Core/Combat/Burst`）

- 枚举 `BurstStage { None, I, II, III, Full }` + 能量 `Gauge`。
- 连携窗口：`TryAdvance(stage)` 在窗口内依次 I→II→III 衔接，集满后进入 `Full`（发布 `FullBurstTriggered`）；`Tick(dt)` 推进 / 回落窗口；每步发布 `BurstStageAdvanced`。
- 每名角色在配置里固定担当一个阶位（`companions.json` 的 `burstStage`、主角为 `combat.hero.burstStage`）：铁证 I、泣环 II、烬 III。`GameSession.BurstOwnerOf(stage)` / `CanBurstBy(owner)` / `TryBurstBy(owner)` / `TryBurstNext()` 负责“谁、何时可以按”，担当者必须在随行小队且能战斗。
- **取代旧的共生融合大招**。
- 每场遭遇开始（`EncounterStarted`）由 `GameSession.ResetCombatState()` 统一重置：起身回 Aiming、掩体修满、Burst 能量与连携清零。

### 2.5 后坐力 / 弹簧阻尼参数 RecoilProfile（`Core/Combat/Feel`，纯数据）

- 结构体字段：`kickAmplitude`、`stiffness`（回正刚度 / 衰减率）、`delay`（多部位相位延迟）、`damping`（阻尼系数）。
- 分 `burstFire`（连射：小幅高频）与 `heavy`（重击 / 冲击波：大幅低频 + 长回弹 + 镜头微震）两档，来自 `rules.json` 的 `combat.recoil`。
- Core 只持有参数、`SpringDamper`（纯逻辑半隐式欧拉积分器）与 `RecoilProfile.Pick`；逐帧弹簧求解由 Runtime 的 `RecoilShaker` 应用到部位（阶段 B 已落地：经 `CombatFeedbackBus.RecoilRequested(heavy)` 触发，连射/重击分档，支持 `delay`）。

### 2.5.1 主角开火与 Burst 充能（`combat.fire`）

- `shotDamage`、`autoFireInterval`、`autoAimRadius`、`burstGainOnDealt`、`burstGainOnHit` 均来自 `rules.json` 的 `combat.fire`（阶段 B 从 `PlayerActor` 序列化字段迁入，Runtime 不再写死），`ConfigDatabase.ValidateCombat` 校验范围。

### 2.5.2 单武器（`WeaponDef`）与伙伴自动攻击

- `WeaponDef { type, nameZh, attackInterval, damageMul, recoilTier }`；`WeaponRules.BaseShotDamage = combat.fire.shotDamage × damageMul`，`RecoilProfile.IsHeavy(recoilTier, fullBurst)`（Full Burst 一律 heavy）。
- 烬：战损突击步枪（0.5s、×1.0、连射档）；泣环：紫电荆棘环刃（1.1s、×1.6、连射档）；铁证：熔渣火箭筒（1.8s、×2.6、重击档，爆炸溅射半径 2.6m、爆心 ×0.5 衰减到边缘一半，规则在 `Core/Combat/Feel/SplashRules`）。
- Runtime：`CompanionAgent.UpdateWeapon` 站桩向纵深最近敌人自动攻击，伤害经 `PlayerActor.DealDamage`（统一 Full Burst 增伤与 Burst 充能）；`CombatFeedbackBus.RaiseRecoil(source, heavy)` 只让开火者自己的 `RecoilShaker` 挫动。Cover 态全员不攻击、不放招。

### 2.5.3 越肩战斗姿态表现（Runtime，`ICombatPoseView`）

- 可选接口 `ICombatPoseView.SetCombatPose(inCover, aimX, aimY)`（`Runtime/Rendering/IActorView.cs`），`BillboardSpriteView` 实现；`PlayerActor.UpdateAim` 与 `CompanionAgent` 每帧推送同一份 Stance 与 `PlayerActor.AimNormalized`（yaw/maxYaw、pitch/maxPitch）。
- Cover：`RigRoot` 平滑下沉 `coverSinkRatio`（默认 0.30×立绘高）、缩放 `coverScale` 0.92、主色压暗 `coverBrightness` 0.72，过渡 `coverBlendTime` 0.16s；Aiming 探身复位。
- 准星跟随：`RigRoot` 水平位移 `aimShiftRatio`、微倾 `aimTiltDegrees`、上抬 `aimLiftRatio`；蹲伏时跟随减弱。挂点名（Ground/RigRoot/BodyRoot/HeadPivot/HandPivot/FootPivot）不变。
- 沙盒站位：烬 (0,0)，铁证左翼 / 泣环右翼 (±2.2, −0.35)；身前 z=1.2 三段无碰撞体前排掩体线 `_CoverLine`（TODO(Antigravity) 换正式掩体模型 + 碎裂表现）。
- 小队立绘：`Art/Sprites/Characters/ash_aim_idle.png`（烬另有 fire / burst_overload / cover 姿态图）、`comp_ironjaw_ots.png`、`qihuan_idle_ready.png`（越肩背身半蹲；泣环另有 cover / throw 姿态图，art.json 的 ash / ironjaw / weeping_halo 指向它们）；旧侧身立绘保留未引用。

### 2.5.4 武器解耦与三类攻击表现（Runtime）

- 挂点：`BillboardSpriteView` 生成 `WeaponPivot`（BodyRoot 下，HandPivot 的父节点）与 `MuzzlePoint`（HandPivot 下），本体网格节点名 `BodySprite`；对外接口 `IWeaponMountView`（WeaponPivot / MuzzlePoint / ProjectileTexture / AttackImpactDelay / SetWeaponRecoil）。
- `WeaponPivot` 随准星偏转（`weaponPitchDegrees` / `weaponYawDegrees`），`RecoilShaker` 把弹簧值交给 `SetWeaponRecoil` 沿枪管反向挫动 + 上挑，本体只按 `bodyTransmission`（0.18）微幅传导。
- **投送模式解耦（阶段B 夜间新增）**：攻击表现不再按武器身份硬分支，而按 `WeaponDelivery { Hitscan, GroundShockwave, ReturningProjectile }` 分派。Core `WeaponArchetypes.DeliveryOf(weapon)` 把 `WeaponType` 映射到投送模式（`WeaponDef.delivery=Auto` 时按 type 推断，否则用显式覆写）；`WeaponPresenter.Attack/BurstStrike` 据此分派。**新增武器类型（已预留 `Sniper` / `Shotgun`，`pellets` 配多发）只需在 `WeaponArchetypes` 登记投送模式即可复用表现管线，无需改 Runtime 分支。**
- `WeaponPresenter`（按投送模式分派）：Hitscan（步枪/狙击/霰弹）= 枪口焰 + 抛壳 + 弹道（MuzzlePoint → 目标，立即结算）；GroundShockwave（战锤）= 蓄力挥砸 → `WeaponFx.GroundShockwave` 贴地推进，抵达才结算；ExplosiveProjectile（火箭筒）= 开火后坐 + 尾部后喷 → 火箭拖烟弧线飞向目标 → 火焰爆炸，直接命中吃满额、周围敌人按 SplashRules 吃溅射；ReturningProjectile（环刃）= 空手挥掷 → `ChakramProjectile` 弧线飞出、命中结算、回旋飞回手部隐藏，在空中时 `Busy`、不会再出手。
- Full Burst：`BurstController.AttackIntervalScale = 1 / combat.burst.fullBurstAttackSpeedMul`（1.5），叠加 1.5× 增伤与 heavy 后坐、特效放大。
- 姿态整图：art.json 可选 `coverSprite` / `burstSprite` / `attackSprite`（与本体同像素尺寸），`BillboardSpriteView.UpdatePoseTexture` 按 Cover > 爆发脉冲 > 武器离手 / 开火脉冲（`SetHandEmpty` / `PulsePose`）> 待机 切换材质贴图；cover / burst 图与本体构图不同，显示时 `_poseRig = 0`，武器层与手 / 头部骨骼不再单独扭动（防双重乱晃）；`hitVfxSprite` 由 `WeaponFx.SpriteBurst` 播放。泣环闭环：持刃待机 → 挥臂 → 出手切空手姿态 + 生成 ChakramProjectile → 命中爆裂 → 飞回隐藏 → 恢复持刃待机。
- Burst 分段技能：`Core/Combat/Burst/BurstSkillRules`（数值 `combat.burst.stageI* / stageII* / stageIII*`）；Runtime 由 `BurstStageListener` 订阅 `BurstStageAdvanced`，担当者调用 `WeaponPresenter.BurstStrike`：I 铁证破盾重击（加强冲击波 + 暴露弱点）、II 泣环紫电环刃群控爆裂（命中点半径内全体）、III 烬全速爆发（极短间隔连射）；命中统一走 `PlayerActor.ApplyBurstHit`。
- 掩体防穿帮：`Core/Combat/Cover/CoverOcclusion`（透视投影：墙顶在角色身上挡到的高度、所需墙高、Cover 下沉比例）+ `combat.cover.occlusionTargetRatio`（0.36，校验限定膝盖 0.28～大腿中段 0.45）/ `coverPeekRatio`；Runtime `CoverLineFitter`（挂在掩体根节点）按低通后的镜头位置缩放墙高，并经 `ICoverOcclusionView` 回传每个角色的下沉深度；启动时校验掩体为不透明队列、角色立绘为 AlphaTest 写深度。
- 泣环双环防穿帮：`SetHandEmpty` 同帧换图；掩体图手持环刃，环刃在空中时不用掩体图；环刃回旋落点为 `rig.holdPoint`（待机图持刃处，`IWeaponMountView.HoldPoint`），直径与手持环刃一致（0.55m），远飞时由透视按深度缩小。
- 烬 Aiming / Cover 互斥：Cover 时准星输入归零（武器回中）、`WeaponPresenter` 拒绝开火 / 出手 / 分段技能，Burst III 连射途中蹲伏立即停火；Aiming 时 ±35° / ±20° 偏转 + RecoilShaker。
- 前景掩体：`_CoverLine_Foreground` 连续墙位于镜头与小队之间（z = −0.95、高 0.95），靠深度遮挡角色下半身；Cover 时立绘下沉 0.48× 身高藏到墙后。镜头 `offset (0, 3.0, −7.8)`、`lookAheadDistance 18`、`lookAtHeight 2.2`，小队间距 ±1.6。

### 2.6 弱点 WeakPointTracker（`Core/Combat/Damage`，沿用）

- `exposesWeakPoint` 条件命中后暴露 `weakPointDuration` 秒；玩家点中准星 → ×N 暴击并消耗弱点。接入越肩纵深准星判定。

### 2.7 配置入口与事件

- `rules.json` 新增 `combat` 段：`cover` / `aim` / `burst` / `recoil`（见第 4 节）。`ConfigDatabase` 解析为 `CombatTuning`，缺省时用安全默认值，存在时校验范围。
- 新事件（`Core/Common/GameEvents.cs`）：`StanceChanged`、`CoverShattered`、`BurstStageAdvanced`、`FullBurstTriggered`。

---

## 3. 现有养成底盘（本阶段保留，不重定位）

> 以下系统已测试覆盖，本次战斗改造**不改动其规则**，仅战斗表现层与之协作。

- `GameSession`：逻辑根对象。本次新增 `Stance` / `Cover` / `Burst` / `CombatTuning` 入口；退役 `Fusion`（阶段 B 清理其全链路引用）。
- `CompanionRoster`：随行 2 + 驻守 3 编制、放归、传承。
- `BondingService` / `FeedingService`：三步结缘、投喂与排异。
- `Combat/Encounter`：`WaveController`（波次状态机，单波可含多种怪物、数量求和统一计数）、`WaveFormationResolver`（阶段B 夜间新增：把数量 + 编队形态 `Scatter/Arc/Line/Column/Flank` + 纵深基准解析为归一化槽位，确定性可测；Runtime `EncounterRunner` 据此映射世界坐标并按 `spawnStagger` 轻微错峰，整波同屏编队、不再杀一只出一只）、`CombatRewardResolver`（确定性结算）。
- `Economy/PlayerInventory` + 跑尸行囊；`Save/SaveSystem`（纯 C# JSON 存档）；`World/WorldProgress`；`Narrative/PrologueController`。
- `Combat/UtilityAI`（`ResponseCurve` / `CombatContext` / `UtilityBrain`）：**降级**——战斗不再用它逐帧自动选招，角色改为自动开火 + 手动 Burst；该打分库与其测试保留，供后续扩展。

---

## 4. 配置表

| 文件 | 内容 |
|---|---|
| `rules.json` | `roster` / `bonding` / `settlement` / `zones`（现有）+ **`combat`**：`cover`（掩体耐久 + `damagedRatio`/`criticalRatio` 分级阈值）、`aim`（安全扇形角、跟随平滑）、`burst`（连携窗口、Full Burst 时长与倍率）、`recoil`（`burstFire` / `heavy` 两档挫动参数）、`hero.weapon`（`type`/`delivery`/`pellets`/`recoilTier`/`damageMul`/`attackInterval`） |
| `encounters.json` | 怪物 / 掉落表 / 遭遇波次；波次可配 `formation`（编队形态）、`spawnStagger`（同波入场间隔秒）、`depthBias`（纵深基准 0~1）；武器可配 `delivery`（投送模式覆写）、`pellets`（多发） |
| `companions.json` | 角色定义 + **核心武器类型**与**可担当 Burst 阶位**（烬=战损突击步枪、泣环=紫电荆棘环刃、铁证=熔渣火箭筒） |
| `skills.json` | 招式 / 重击：类别、射程、范围、弱点暴露、Burst 贡献；重击 / 冲击波向远景作用 |
| `encounters.json` / `diets.json` / `organs.json` / `art.json` | 沿用现有结构（本阶段不重定位 meta） |

约定：字段 camelCase，枚举写字符串。`combat` 段**可选**，缺省用安全默认；提供时 `ConfigDatabase.Validate()` 校验范围（耐久 > 0、角度 ∈ (0,90]、窗口 > 0、阻尼 ≥ 0 等）。校验失败直接报错不进游戏。

---

## 5. 事件（供剧情 / 演出 / 音效订阅）

战斗相关新增：

| 事件 | 触发时机 | 典型订阅者 |
|---|---|---|
| `StanceChanged` | Aiming ↔ Cover 切换 | 探身 / 蹲伏动画、机位、停火 / 复火 |
| `CoverShattered` | 掩体耐久归零 | 掩体碎裂特效、失保护预警、镜头微震 |
| `CoverTierChanged` | 掩体耐久跨越分级阈值（完好/受损/濒破/碎裂） | HUD 掩体条配色、濒破边缘红脉冲、掩体受损贴图切换 |
| `BurstStageAdvanced` | Burst I/II/III 推进 | 连携 UI、音效、角色起身爆发姿态 |
| `FullBurstTriggered` | 进入 Full Burst | 全队强化演出、BGM、慢动作 |
| `WeakPointExposed` | 弱点暴露 | 红色准星、慢动作提示 |

（现有 meta 事件 `CompanionBonded` / `WaveStarted` / `BattleSettled` 等保持不变。）

---

## 6. 运行与测试

**Unity**
1. Unity Hub 打开本工程（3D URP 模板）。
2. Package Manager 按需添加 `com.unity.nuget.newtonsoft-json`。
3. Player → Active Input Handling = **Both**。
4. 菜单 **SOA → Build Combat Sandbox**，打开生成场景，Game 视图 1080×1920，Play。
5. 操作（新）：拖拽只控制准星（Aim Only，不走位）；角色按各自武器间隔自动开火；点红球=弱点暴击；**一键蹲伏=全队 Cover**；底部三个分阶按钮按 铁证 I → 泣环 II → 烬 III 接力 → Full Burst（快捷键 Space/B、上划 = 交给下一段担当者）。
6. Test Runner → EditMode → Run All。

**Unity 外（CI / 云端会话）**
```
dotnet run --project tools/CoreTests -c Release
```
只需 .NET 8 SDK，离线可跑；返回码 0 = 全部通过。测试直接读取真实 `StreamingAssets/Config`，改 JSON 后跑一遍即可确认配置没坏。

> ⚠️ 云端会话只能验证 **Core（CoreTests）**；Runtime（MonoBehaviour）编译需在 Unity 6.6 内验证。

---

## 7. 美术与表现规范（越肩纵深 + 纯透明底）

- **机位**：9:16 越肩正背身，镜头近静态在小队正后方略高处，看向纵深远景；受击 / 爆发 / 处决仅做收敛程序化微震。
- **朝向**：准星拖动时角色上半身 / 武器在安全扇形角内平滑偏转；弹道 / 冲击波斜向屏幕上方远景，**非横向侧射**。
- **资产**：纯透明底去底 PNG，**无写死掩体、无写死地面阴影**；掩体与阴影运行时程序化生成，支持切层。
- **物理震动**：后坐力挫动 + 弹簧阻尼（幅度 / 衰减率 / 延迟 / 阻尼系数可配置，连射 vs 重击分档）。**阶段 B 已落地**：开火时 `PlayerActor.FireAt` 发 `CombatFeedbackBus.RaiseRecoil(IsFullBurst)`，Runtime 的 `RecoilShaker` 订阅 `RecoilRequested(heavy)`，用 Core 的 `SpringDamper` + `RecoilProfile.Pick(combat, heavy)` 逐帧求解并挫动挂点（`kickAxisLocal`，支持 `delay`）。
- **接入 Spine / 拆件**：表现层通过 `IActorView` 驱动，新写实现即可替换，挂点名沿用。

### 7.1 竖屏 9:16 战斗 HUD（阶段 B 已落地）

- **顶部区**：`bossBarRoot/bossBarFill/bossBarNameText` —— 扫描 `EnemyActor.All` 取 Boss/精英，显示 `HpRatio` 与 `Db.Monster(id).nameZh`；波次/关卡与倒计时信息分区不遮挡战场。
- **中部战场**：上半屏敌人与纵深弹道轨迹；下半屏小队越肩背身站位、准星安全扇形偏转；`coverBarRoot/coverBarFill/coverBarLabel` 展示全队共享 `CoverState` 的 `Ratio`，碎裂（`Shattered`）给出失保护反馈。
- **底部操作与爆裂栏**：`coverBtn`→`ToggleCover()`（Aiming/Cover 一键切）；`burstOwnerButtons[3]` / `burstOwnerLabels[3]` / `burstOwnerFrames[3]` = 三人分阶按钮，点击时按 `BurstOwnerOf(stage)` 解析担当者并调 `PlayerActor.PressBurstBy(owner)`，轮到该段时金色脉动、已触发点亮、未轮到置灰；`burstBtn`（大圆键）→`PressBurst()` = 交给下一段担当者；`burstStagePips`（3 颗）按已达阶位点亮；`fullBurstBanner/fullBurstBannerText` 在 Full Burst（10s、全队 1.5× 增伤）期间提示。
- **NIKKE 式精简（阶段B）**：战斗 HUD 只保留——左上 HP / SAN / 侵蚀；右上波次 / 剩余敌人；顶部 Boss/精英血条；中上弱点准星 / 提示 / 伤害跳字；下半屏掩体线与三人越肩立绘；底部掩体耐久条（COVER）、三角色头像状态槽（= 分阶 Burst 按钮，卡上 `burstOwnerPortraits` 头像 / `burstOwnerRings` 充能环 / `burstOwnerHpFills` HP）、蹲伏键与射击键。
  `SandboxSceneBuilder.StripHud` 解除布线并停用：魂质 / 变异提取物 / 安全屋按钮（UI02）、序章面包屑与推进序章、遭遇名、撤退、遗骸行囊提示条、哨音、自动招式监视槽、旧 Burst 大圆键、摇杆盘；脚底阵营光圈默认关闭；DebugHud 沙盒按钮默认隐藏（F1 切换）。
  镜头：`PortraitCameraRig` 超低机位越肩 `offset (0, 3.6, −8.9)`、`lookAheadDistance 16`、`lookAtHeight 2.0`；立绘后仰 4°；小队间距 ±1.9。
- HUD 字段名与 `Editor/SandboxSceneBuilder.cs` 的 `FindProperty` 布线一一对应，改名需同步。

## 8. 退役与迁移（阶段 B 清理，已完成）

- `Core/Combat/Fusion/FusionStateMachine.cs` 已移入 `_to_delete/`（.gitignore 忽略），其在 `GameSession.DamagePlayer` / `DeathRules` / HUD / 输入 / 测试中的引用统一退役，由 Burst 连携与掩体承伤替代；`GameEvents` 的 `FusionStateChanged` 已移除。Fusion **数据**（`FusionDef` / `CompanionDef.fusion` / `ArtKind.Fusion` / `fusion_*` 美术）作为冻结数据保留不动。
- Runtime 的跟随式镜头、摇杆 + 哨音 + 划屏劈砍输入、横向 `baseFacing` 立绘朝向，已改写为越肩纵深机位、准星拖拽 + 一键蹲伏 + Burst 输入、背身纵深朝向。
