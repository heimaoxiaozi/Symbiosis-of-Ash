# 越肩朝向、部位切层与后坐力 / 弹簧阻尼动效

> 对标 NIKKE 越肩掩体射击。旧的「横向 `baseFacing` 左右翻转 + 挥击 + 共生融合」动效已退役。
> 以下含目标规范；带「阶段B」标注的为 Runtime 表现层落地项。

## 1. art.json 部位绑定（格式沿用）

每个条目一行。示例：

```json
{"key": "comp_iron_jaw", "kind": "Companion", "concept": "...", "sprite": "Characters/comp_iron_jaw.png",
 "rig": {"locomotion": "Biped", "worldHeight": 2.0, "bodyPivot": [0.5, 0.42],
  "head":  {"rect": [0.42, 0.79, 0.24, 0.21], "pivot": [0.53, 0.80]},
  "hand":  {"rect": [0.76, 0.58, 0.22, 0.26], "pivot": [0.70, 0.74]},
  "footL": {"rect": [0.32, 0.0, 0.18, 0.20], "pivot": [0.42, 0.20]},
  "footR": {"rect": [0.56, 0.0, 0.20, 0.20], "pivot": [0.64, 0.20]}}}
```

| 字段 | 含义 |
|---|---|
| `locomotion` | `Biped` / `Quadruped` / `Hover` |
| `worldHeight` | 世界高度（米）。人形 2.0、主角 2.1、重装 2.2、Boss 3.0+ |
| `bodyPivot` | 躯干旋转中心（UV，原点左下） |
| `head / hand / footL / footR` | `rect` = `[x,y,w,h]`，`pivot` = `[u,v]`（UV） |

> **`baseFacing` 退役**：越肩背身资产不再用左右朝向翻转；朝向由准星安全扇形偏转驱动（见 §3）。阶段 B 会从 `ArtDefinitions` / 校验中移除或忽略该字段（旧档存在时容忍）。

**`hand` 部位 = 持械臂 / 核心武器**：后坐力挫动主要作用在这个部位，务必把武器与持械臂框进去，pivot 放肩 / 肘。

## 2. 层级结构（越肩背身，阶段B 落地）

```
View（镜头在小队正后方略高处，看向纵深远景；立绘背身朝纵深）
├─ Ground（程序化生成：柔和落地阴影 + 阵营底圈；不写进立绘）
└─ RigRoot
   ├─ BodyRoot（呼吸 / 探身—蹲伏姿态 / 后坐挫动传导）
   │   ├─ HeadPivot
   │   ├─ HandPivot（持械臂 / 武器：后坐力弹簧阻尼主受力点）
   │   └─ (可选) 切层子部件
   ├─ FootPivot → FootL / FootR
   └─ SpriteMesh（SkinnedMeshRenderer：整张立绘铺网格，按部位框分配骨骼权重，无接缝）
```

- **掩体与地面阴影由 Runtime 程序化生成**，立绘纯透明底不含它们。
- 外观回退优先级：`CharacterSpriteRegistry` 立绘 → `ConceptArtRegistry` 概念图（仅开发包）→ `RuntimeSpriteFactory` 程序化剪影。

## 3. 朝向与准星偏转（核心变化，阶段B）

- 立绘**背身朝屏幕纵深**；镜头近静态在小队正后方。
- 准星拖动时，Core 的 `AimDeflection` 把归一化准星偏移夹到**安全扇形角**（`combat.aim.maxYawDeg` / `maxPitchDeg`）内，输出每单位 yaw/pitch；Runtime 平滑转动 `BodyRoot` / `HandPivot`，使**武器轴线 / 弹道斜向屏幕上方远景**跟随准星，越界夹到边界避免穿模。
- **不做横向侧身翻转**。

## 4. 动作与驱动方（阶段B 表现）

| 动作 | 触发 | 表现 |
|---|---|---|
| Aiming（探身开火） | `CombatStance = Aiming` | 探出掩体、持械臂朝纵深；核心武器自动连射，`HandPivot` 按 `combat.recoil.burstFire` 做小幅高频后坐挫动并回弹 |
| Cover（蹲伏掩护） | `CombatStance = Cover`（一键全队蹲伏） | 背身低头缩入掩体后、停火；受击由掩体血条承担 |
| 重击 / 冲击波 | 重击技 / Burst | `HandPivot` + `BodyRoot` 按 `combat.recoil.heavy` 做大幅低频挫动 + 较长回弹，配镜头微震；冲击波向远景扇形作用 |
| 受击 | `TriggerHit()` / `Flash` | 暖白自发光提亮（强度 ≤ 1，不死白）+ 顺受力方向后仰挫动回弹 |
| Burst 起手 | `BurstStageAdvanced` / `FullBurstTriggered` | 起身爆发姿态 + 强化特效 |

- **后坐力 / 弹簧阻尼**：以弹簧—阻尼模型驱动各部位的挫动与回弹，参数（`kickAmplitude` / `stiffness` / `delay` / `damping`）来自 `rules.json` 的 `combat.recoil`，连射 (`burstFire`) 与重击 (`heavy`) 分档；Runtime 用 `SpringDamperShaker` 逐帧求解（阶段B 新增）。
- 调手感只改 `combat.recoil` 数值或 `ProceduralAnimProfile`，不改逻辑。

## 5. 将来换 Spine 2D

1. 新写 `SpineActorView : MonoBehaviour, IActorView`，把 move / idle / aim / cover / hit / burst 映射到 Spine 轨道；读 `IActorAnimationIntents` 取语义态。
2. `art.json` 加 Spine 资源字段，同步改 `ArtDefinitions` / 校验并补测试。
3. 刷怪 / 搭场景按条目是否有 Spine 资源选 View。Actor 与 Core 都不用改。
