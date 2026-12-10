# 变异种怪物·交火闭环 交付说明（夜间攻坚）

> 分支：`feat/mutant-monsters-behavior`（基于最新 `main` 顶点 `c2fedc2`）
> 验证：`dotnet run --project tools/CoreTests -c Release` → **238 passed / 0 failed**（基线 226 + 新增 12）
> 零 `Shader.Find` 硬编码（运行时材质仍走 `ShaderLibrary`，本次未新增动态材质）。

---

## 0. 本次改动文件清单

**新增（Core 规则层，纯 C#）**
- `Assets/_Project/Scripts/Core/Combat/Encounter/MonsterCombatPlanner.cs`（+ `.meta`）
  怪物交火状态机：推进 → 前摇 → 出手 → 收招 → 硬直，含纵深起手阈值、冷却、霸体/抗打断。
- `Assets/_Project/Tests/EditMode/MonsterCombatPlannerTests.cs`（+ `.meta`）
  12 条单测覆盖纵深阈值、完整时序、循环/一次性、霸体与超甲、硬直、出手期不可取消。

**修改**
- `Core/Data/EncounterDefinitions.cs`：新增 `MonsterAttackStyle` 枚举 + `MonsterCombatDef`，`MonsterDef.combat` 字段。
- `Core/Data/ConfigDatabase.cs`：`ValidateMonsterCombat()` 校验 combat 段范围（attackDepth∈0~1、各时长/冷却/伤害/韧性非负）。
- `Runtime/Actors/EnemyActor.cs`：由 `MonsterCombatPlanner` 驱动——纵深推进、起手/出手姿态切换、出手结算经 `PlayerActor.ReceiveHit`（Cover 态自动由掩体血条承伤）、受击削韧打断、按体型镜头反馈。移除旧的 `attackInterval`/`_cooldown`（冷却改由状态机持有）。
- `Runtime/Rendering/BillboardSpriteView.cs`：新增 `SetAttackPoseHeld(bool)`，由状态机逐帧精确驱动常态↔攻击姿态整图（不靠脉冲计时）。
- `Runtime/UI/CombatHudController.cs`：顶部血条 **仅首领** 显示（精英与普通怪都不再显示），保持 9:16 竖屏清爽。
- `Runtime/Combat/EncounterRunner.cs`：默认遭遇改为 `enc_mutant_sandbox`，并加入遭遇循环表首位。
- `Editor/SandboxSceneBuilder.cs`：SOA → Build Combat Sandbox 构建的场景默认遭遇改为 `enc_mutant_sandbox`。
- `StreamingAssets/Config/encounters.json`：新增 4 类变异种怪物（含 combat 段）+ 新遭遇 `enc_mutant_sandbox`（三波混编）。
- `StreamingAssets/Config/art.json`：新增 4 条怪物美术条目（当前为概念图裁切占位，待去底立绘落盘后补 sprite/attackSprite/rig）。

---

## 1. 四类变异种 · 双姿态贴图映射（待去底立绘落盘后挂接）

> ✅ 2026-12-10 已挂接：8 张已去底入库（`claude/mutant-enemies-art-v2`），每对同尺寸、脚底贴底边、`.meta` alignment 7；
> art.json 4 条已补 `sprite` / `attackSprite` / `rig`，并设 `attackPoseFreeform: true`（正面攻击整图与常态构图不同，显示攻击图时部位骨骼动作归零防撕扯）。
> 首领分段血条刻度已在 `CombatHudController.EnsureBossBarTicks` 铺 5 段（纯表现）。
> 下表为约定好的目标文件名与「常态↔攻击」配对，图片落盘后按『第 5 节·入库步骤』一键挂接，**代码零改动**。

| # | 怪物 | id | 常态图（idle，推进/收招显示） | 攻击图（attack，起手+出手显示） | rig 建议 |
|---|------|----|----|----|----|
| ① | 畸变爬行者（四足爬行→扑击） | `enemy_crawler` | `Characters/enemy_crawler.png` | `Characters/enemy_crawler_attack.png` | Quadruped, worldHeight≈1.3 |
| ② | 骨甲重装变异怪（精英，列阵→盾前推+熔岩爪重砸） | `enemy_bonecarapace` | `Characters/enemy_bonecarapace.png` | `Characters/enemy_bonecarapace_attack.png` | Biped, worldHeight≈2.6 |
| ③ | 骨翼变异飞行怪（高空悬停→翼展喷吐腐液火团） | `enemy_boneflyer` | `Characters/enemy_boneflyer.png` | `Characters/enemy_boneflyer_attack.png` | Hover, worldHeight≈1.8, hoverHeight≈2.6 |
| ④ | 暴吞者（巨型首领，稳步施压→双爪高举全屏大招） | `boss_devourer` | `Characters/boss_devourer.png` | `Characters/boss_devourer_attack.png` | Biped, worldHeight≈4.2 |

**对话内 8 张图的顺序 → 目标文件**（去底时按此对应）：
1→crawler 常态, 2→crawler 攻击, 3→bonecarapace 常态, 4→bonecarapace 攻击, 5→boneflyer 常态, 6→boneflyer 攻击, 7→devourer 常态, 8→devourer 攻击。

**缺差分图兜底（已实现）**：没有 `attackSprite` 时 `SetAttackPoseHeld` 无视觉变化，由
`EnemyActor` 的程序化 `TriggerAttack`（挥击/扑咬）+ 起手瞬间的橙色高亮闪烁（`Flash`）兜底预警。
挂接真实差分图后自动升级为整图换姿态，**无需改代码**。

---

## 2. 交火参数 · 纵深起手阈值 + 技能数据表

`combat` 段（`encounters.json`，驱动 `MonsterCombatPlanner`）：

| id | style | attackDepth（起手纵深） | telegraph 前摇 | attack 出手 | recover 收招 | cooldown 冷却 | coverDamage | repeat | poiseMax | 超甲 |
|----|-------|----|----|----|----|----|----|----|----|----|
| `enemy_crawler` | Lunge | **0.55**（推进过半即扑，不必贴掩体） | 0.45 | 0.15 | 0.5 | 1.8 | 12 | 是（循环扑） | 10 | 否（可被集火打断起手） |
| `enemy_bonecarapace` | Smash | **0.70**（推进到中前排蓄力重砸） | 0.90 | 0.25 | 0.8 | 3.5 | 30 | 是 | 60 | **是**（起手免打断，抗单发锁控） |
| `enemy_boneflyer` | Spit | **0.35**（远距悬停即周期喷吐） | 0.60 | 0.15 | 0.4 | 2.2 | 14 | 是（循环吐射） | 6 | 否 |
| `boss_devourer` | BossNova | **0.40**（远景循环施压/全屏大招） | 1.20 | 0.40 | 1.0 | 4.5 | 40 | 是 | 200 | **是** |

**纵深起手语义**：`approachDepth` 0=出生点（最远），1=贴到攻击距离。怪物推进到自己的
`attackDepth` 即驻足起手——**无需抵达掩体**。杂兵在途中被击杀则快速退场；活着进入攻击窗口的
通过 `PlayerActor.ReceiveHit` 结算，Cover 架势下由 `GameSession.Cover` 掩体血条承伤——
于是「清不干净的残兵持续掏空掩体」，逼玩家在集火清场与切 Cover 之间做取舍（点 2 闭环）。

**抗打断（点 3）**：受击经 `ApplyHitPoise`（暴击 12 / 普通 5 削韧）仅能打断「起手前摇」。
精英/Boss `superArmorInTelegraph=true` → 起手期间完全免打断，单发子弹无法锁控；
普通怪累计削破 `poiseMax` 才进入 0.4s 硬直（爬行者 10、飞行怪 6，集火可破，散射不扰）。
> 骨甲重装的「左臂骨盾独立受击 + 破盾削韧」：当前以 Core 的超甲+削韧抽象实现其**抗单发/需累积破韧**语义；
> 独立盾牌碰撞体与破盾表现为 `TODO(Antigravity)` 表现层任务（需真实立绘的盾牌部位框）。

---

## 3. 多怪同屏编队波次 + 血条隐藏

新遭遇 `enc_mutant_sandbox`（zone1，BossDefeated）：

| 波 | 编队 formation | depthBias | spawnStagger | 组成 |
|----|----|----|----|----|
| w1 | Arc 弧形半包围（精英波） | 0.60 | 0.25 | 爬行者 ×4 + 骨甲重装 ×1（爬行群 + 骨甲精英护阵） |
| w2 | Flank 两翼包抄 | 0.50 | 0.30 | 骨翼飞行 ×2 + 爬行者 ×3（飞行+地面混编） |
| w3 | Column 纵列推进（首领波） | 0.65 | 0.40 | 暴吞者 ×1 + 爬行者 ×2（首领 + 杂兵护卫） |

编队解析沿用已合并的 `WaveFormationResolver`（归一化槽位）+ `EncounterRunner` 的 `_spawnEpoch`
错峰协程；整波同时/轻微错峰入场，取代旧的单只顺序刷怪。

**血条隐藏（点 3）**：`CombatHudController.UpdateBossBar` 现仅挑选存活的 **首领**（`IsBoss`）作为顶部威胁条目标；
普通怪与精英均无头顶/世界血条。多首领同屏时取血量最高者。
> 首领「分段」血条的刻度分格为纯表现层叠加（`TODO(Antigravity)`：在 bossBarFill 上铺 tiling 刻度），
> 数值填充 `fillAmount` 已就绪。

---

## 4. 验证

```bash
dotnet run --project tools/CoreTests -c Release
```
→ 238 passed。新增 `MonsterCombatPlannerTests` 12 条。改 JSON/Core 后必跑。

---

## 5. 晨检清单（1080×1920 竖屏）

**去底入库（待 8 张图落盘后）**
1. 把 8 张设定图按『第 1 节』顺序存到任意目录。
2. 逐张去底：`python3 tools/remove_bg.py 源图 Assets/_Project/Art/Sprites/Characters/<目标名>.png`
   （目标名见第 1 节表；需 numpy/scipy/pillow，scipy 已装）。
3. QA：各图叠在洋红(255,0,255)底上看边缘残留。
4. 回填 `art.json`：给 4 条怪物条目补 `sprite` + `attackSprite` + `rig`（rig 建议值见第 1 节；
   attackSprite 必须与 sprite **同像素尺寸**，否则 `PoseSprites_MatchBodySize` 会红）。
   字符立绘 `.png.meta` 用 `alignment: 7`（BottomCenter，站地脚点）。
5. 为 8 个新 PNG 各写 `.meta`（`fileFormatVersion: 2` + 32 位 guid）。
6. Unity 内 SOA → Rebuild Concept Art Registry + 重建 CharacterSpriteRegistry。
7. `dotnet run --project tools/CoreTests -c Release` 全绿。

**Build Combat Sandbox + Play 自检**
- [ ] SOA → Build Combat Sandbox，场景默认遭遇为 `enc_mutant_sandbox`。
- [ ] Play：w1 爬行群 + 骨甲精英弧形半包围入场（轻微错峰）。
- [ ] 爬行者推进过半即**驻足起手**（橙色预警 / 攻击姿态），不贴掩体就扑击掏掩体血条。
- [ ] 骨翼飞行怪远距悬停周期吐射；骨甲重装推进到中前排长前摇重砸。
- [ ] 集火爬行者起手可将其打断进硬直；连打骨甲/Boss 起手**不被单发锁控**（超甲）。
- [ ] 顶部血条**仅**暴吞者（首领）出现；爬行者/飞行怪/骨甲精英均无血条。
- [ ] w3 暴吞者 + 杂兵纵列推进；Boss 远景循环大招，掩体承伤明显。
- [ ] 挂接差分图后：起手/出手瞬间本体由常态图换到攻击姿态图，收招/硬直切回常态图。

---

## 6. 实机反馈修复（2026-12-10，`claude/mutant-combat-feel`）

- **首领压迫感**：`boss_devourer` `rig.worldHeight` 4.2 → 5.4（× 首领体型 2.15）；起手时胸口核心蓄能高光（`WeaponFx.CoreCharge`）+ 地鸣镜头震，
  起手 / 出手期间立绘前倾放大（`BillboardSpriteView.SetAirborne` 的 scale），出手瞬间再冲一下。
- **爬行者跳跃感**：`Lunge` 风格推进时一跳一跳（2.4 次/秒，腾空加速、落地减速）；出手为抛物线跃扑（滞空 0.42s、最远 2.4m），落地才爪击结算。
  只改 RigRoot 高度，脚底投影留在地面。
- **攻击特效 + 扣 COVER**：出手按 `style` 出特效，命中才结算伤害——Lunge 爪痕 / Spit 火团弹道 / Smash 贴地熔岩冲击波 + 爪痕 /
  BossNova 冲击波 + 三团熔岩弹幕；落点为本怪正前方掩体迎敌面（`CoverLineFitter.WallZ`）。
  Core 规则：`combat.cover.aimingAbsorbRatio`（0.5）——掩体在小队与敌群之间，Aiming 探身时也替小队挡一半，Cover 时全挡；设 0 恢复旧行为。
- **橙色残留色块**：战斗沙盒移除安全屋篝火（橙色自发光球 + 暖色点光，位于左前方）；有掩体立绘时隐藏灰墙占位块与铁锈顶沿。
- **泣环环刃飞行**：出手缓起（不再整块突飞）、斜置圆盘自旋 + 章动摆动、紫电残影（`WeaponFx.Ghost`）+ 沿途电火花、
  瞄准目标立绘躯干中心（含悬空高度，`BillboardSpriteView.HoverHeight`），命中顿帧衔接紫电爆裂与跳字；离手 / 接刃大小过渡。
- **铁证冲击波不再“橙色圆环乱飞”**：`WeaponFx.GroundShockwave` 改为砸点地面冲击环原地展开（`ImpactRing`）→ 熔岩裂痕沿地面逐段点亮（原地火星）
  → 落点再展开一圈冲击环；没有任何移动的圆环，所有临时物体寿命结束即销毁。怪物重砸 / 首领震波共用同一实现。
