# 2.5D 朝向与分部位程序化动效

## 1. art.json 部位绑定

每个条目一行，保持现有的「一条目一行」格式。示例（黑日侍祭）：

```json
{"key": "mob_spire_acolyte", "kind": "Monster", "concept": "...", "sprite": "Characters/enemy_cultist.png",
 "rig": {"locomotion": "Biped", "baseFacing": 1, "worldHeight": 2.0, "hoverHeight": 0, "bodyPivot": [0.5, 0.42],
  "head":  {"rect": [0.42, 0.79, 0.24, 0.21], "pivot": [0.53, 0.80]},
  "hand":  {"rect": [0.76, 0.58, 0.22, 0.26], "pivot": [0.70, 0.74]},
  "footL": {"rect": [0.32, 0.0, 0.18, 0.20], "pivot": [0.42, 0.20]},
  "footR": {"rect": [0.56, 0.0, 0.20, 0.20], "pivot": [0.64, 0.20]}}}
```

### 字段

| 字段 | 含义 |
|---|---|
| `locomotion` | `Biped`（两足）/ `Quadruped`（四足）/ `Hover`（悬浮，footL/footR 当翅膀或下摆用） |
| `baseFacing` | 原图朝右填 `1`，朝左填 `-1`，只能是这两个值 |
| `worldHeight` | 世界高度（米），大于 0。参考值：人形 2.0、主角 2.1、犬类 1.3~1.45、悬浮伙伴 2.5、Boss 3.0 |
| `hoverHeight` | 悬浮离地高度，只有 Hover 用，例如泣光环 0.35 |
| `bodyPivot` | 躯干旋转中心，UV 坐标，一般在腰部或胸腔 |
| `head / hand / footL / footR` | `rect` = `[x, y, w, h]`，`pivot` = `[u, v]` |

**坐标系**：UV 空间，原点在**左下角**，取值 0~1。在网格预览图上读数时要注意：预览图的纵轴标签已经换算成 `v = 1 - 行比例`。

### 部位怎么选

- **头**：整个头部加上头上的冠饰、兜帽。pivot 放在脖子根部。
- **手**：出招的那只手或那件武器。远程施法选抬起、带特效的那只手；野兽选离镜头近的前爪或嘴。pivot 放在肩或肘。
- **footL / footR**：两只脚，或两组腿（四足动物就是前腿一组、后腿一组）。pivot 放在髋或膝。部位框底边贴 `y = 0`。
- 部位框之间可以略微重叠，网格权重会平滑过渡，但不要把整个躯干框进某个部位。
- 部位框超出 0~1 范围、pivot 不是两个数、缺部位、配了 rig 却没配 sprite，`ConfigDatabase.Validate()` 都会报错，CoreTests 会挂。

## 2. BillboardSpriteView 结构（IActorView 默认实现）

```
View（每帧只绕 Y 轴朝向镜头，再后仰 backTiltDegrees，默认 15°）
├─ Ground（始终水平）：BlobShadow 脚底软阴影 + FactionRing 阵营底圈（Hero / Companion / Enemy 不同色）
└─ RigRoot（localScale.x 负责左右翻转，由 SetFacing × baseFacing 决定）
   ├─ BodyRoot（躯干：颠簸 / 前倾 / 呼吸）
   │   ├─ HeadPivot
   │   ├─ HandPivot
   │   └─ MutationModules（器官变异部件）
   ├─ FootPivot → FootL / FootR
   └─ SpriteMesh（SkinnedMeshRenderer：整张立绘铺在网格上，按部位框分配 5 根骨骼的权重，没有接缝）
```

外观来源按优先级回退：`CharacterSpriteRegistry` 立绘 → `ConceptArtRegistry` 概念图裁切（只在开发包里有）→ `RuntimeSpriteFactory` 程序化剪影。有正式立绘时，`sizeScale` 不生效，大小以 `worldHeight` 为准。

## 3. 动作与驱动方

| 动作 | 由谁触发 | 表现 |
|---|---|---|
| 移动 | `SetMoveVelocity`（移动、翻滚） | 脚交替迈步（摆角、抬脚）、躯干颠簸、向移动方向前倾、摆臂；头朝前注视 |
| 待机 | 速度为 0 时 | 呼吸起伏、头部轻点、警觉微转 |
| 攻击 | `TriggerAttack(targetPos)` | 蓄力（手扬起、头后仰、躯干后仰）→ 挥击（手挥下并前伸、头压低、躯干前压）→ 回位 |
| 受击 | `TriggerHit()` / `Flash(color, dur)` | 白色闪光（0.08 秒，强度 1.6）加各部位错位，然后回弹 |
| 悬浮 | `locomotion = Hover` | 整体上下浮动，footL/footR 当翅膀拍动 |
| 融合 | `_view.Initialize("fusion_" + defId)` | 整体换成融合形态立绘 |

所有数值都在 `ProceduralAnimProfile`：`stepFrequency`、`stepAngle`、`leanAngle`、`breathAmount`、`attackWindup/Strike/Recover`、`attackWindupAngle/StrikeAngle`、`hitJitterAngle`、`hoverBobHeight`、`wingFlapAngle` 等。调手感只改 Profile 的数值，或者给某类怪单独建一个 Profile，不改逻辑。

## 4. Actor 侧接线（已完成，新 Actor 照抄）

- `PlayerActor`、`CompanionAgent`、`EnemyActor` 都通过 `ActorViews.Find(this)` 拿到 `IActorView`。
- 移动和翻滚时调 `SetMoveVelocity`；`FireAt`、`Slash`、`Execute` 和敌人出招时调 `TriggerAttack`；受伤时调 `TriggerHit` 或 `Flash`。
- `EncounterRunner` 刷怪、`SandboxSceneBuilder.AttachBillboard` 搭场景时，都挂 `BillboardSpriteView`，并注入两个 Registry 和 `RenderingShaders`。

## 5. 将来换 Spine 2D

1. 新写 `SpineActorView : MonoBehaviour, IActorView`，把五个方法映射到 Spine 动画轨道：move、idle、attack、hit。
2. 在 `art.json` 条目上加 Spine 资源字段，同时改 `ArtDefinitions` 和 `ConfigDatabase.ValidateArt`，并补测试。
3. 刷怪和搭场景时按条目有没有 Spine 资源来选 View。Actor 和 Core 都不用改。
