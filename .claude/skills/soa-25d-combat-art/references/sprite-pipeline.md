# 立绘生成与入库规范

## 1. 出图要求（给 Gemini / 其他生图工具）

硬性要求：
- **单体**：一张图只画一个角色，全身入画，不裁掉脚和武器尖。
- **无字**：不要标题、注释、编号、水印、签名、色卡。
- **无设定板**：不要多视图、细节框、分栏排版。设定板只能当概念参考，不能裁切后当立绘用。
- **背景**：**纯透明底**（做不到就纯白 / 纯浅灰平涂）；**绝不画掩体、地面、落地阴影、烟雾铺底**——掩体与阴影由引擎运行时程序化生成。
- **姿态（越肩背身纵深）**：角色**背对 / 越肩朝向画面纵深**（后背或 3/4 背朝镜头、持械向前方远景），对标 NIKKE 越肩射击视角，**不再用左右侧身 / `baseFacing`**。持械臂、头部、双腿尽量分开不交叠，便于部位框切分与切层。
- **风格**：暗黑废土成人向，偏真实摄影 / 高质感半写实，轮廓清晰，画风统一。

### 提示词模板（中英双语，可直接复制）

```
Full-body character sprite of [角色描述：外形、服饰、变异特征、核心武器], dark post-apocalyptic mature style,
semi-realistic / photographic high-quality rendering, strong clean silhouette,
OVER-THE-SHOULDER / BACK-FACING view, character seen from behind aiming a weapon toward the distance (into screen depth),
standing in a [combat-ready aiming / crouched-cover] pose with [head / weapon arm / both legs] clearly separated,
single character only, centered, entire body in frame including feet and weapon,
fully TRANSPARENT background, NO cover, NO ground, NO cast shadow, no scenery,
no text, no labels, no watermark, no frame, no concept sheet layout, no multiple views.
```

拿到两张候选时，自己挑：轮廓更完整、肢体分得更开、背景更干净、越肩朝向更准的那张，并告诉用户选了哪张、为什么。

## 2. 去底

两套实现规则相同：
- Unity 内：`SOA → Art → Process Character Sprites`（`Editor/CharacterSpriteProcessor.cs`）。另有 AssetPostprocessor，导入四角不透明的图会自动处理；源 JPG 移进 `<项目>/_to_delete/sprites_source`。
- 云端或命令行：`python tools/remove_bg.py 源图 输出.png`（需要 numpy、scipy、pillow）。

规则：
1. 源图已有透明通道（至少 20% 像素全透明）：保留原 alpha，只把 alpha 小于 64 的噪点清零。
2. 否则按下面几步处理：
   - 取四角中位色作为背景色，从四条边做连通泛洪（色差阈值 34）。
   - 被主体包围、且与背景色几乎相同（色差小于 12）、面积至少占全图 0.08% 的封闭区域，也当作背景，例如腋下、胯下。
   - 边缘 3px 羽化，并去掉背景色溢色。
3. 去掉不与主体相连、面积小于 0.15% 的碎块。
4. 裁切到主体外框，四周留 2% 边距，底部只留 1px，让脚底正好贴着 pivot。

**必须人工检查**：把结果叠到品红底上，加 0.1 间隔网格出预览图，检查发丝和烟雾边缘、封闭镂空是否掏干净、主体有没有被误伤。这张预览也用来目测部位框。

## 3. 命名与存放

| 实体 | 文件名前缀 | 例子 |
|---|---|---|
| 主角 | `hero_` | `hero_ash.png` |
| 伙伴 | `comp_` | `comp_iron_jaw.png` |
| 普通怪 / 精英 | `enemy_` | `enemy_wild_demon.png`（→ `mob_rust_ghoul`） |
| Boss | `boss_` | `boss_rust_tyrant.png` |
| 融合形态 | `fusion_` | `fusion_<伙伴 defId>.png` |

- 路径：`Assets/_Project/Art/Sprites/Characters/`，每张 PNG 都要有 `.meta`（`fileFormatVersion: 2` 加 32 位 guid）。
- 文件名是美术资产名，可以和配置 id 不同，映射只写在 `art.json` 的 `sprite` 字段（相对 `Sprites/` 的路径，例如 `Characters/enemy_cultist.png`）。
- 原图存档：按用户图库命名规则放到 `D:\蚀日血契Image`，例如 `Enemy_Mob_RustGhoul_WildDemon.jpeg`。没命名的零散下载移进该目录的 `_to_delete/`。

## 4. 导入设置（由 CharacterSpriteProcessor 自动设定，手动核对时看这里）

| 项 | 值 |
|---|---|
| Texture Type | Sprite (2D and UI) |
| Alpha Is Transparency | true |
| Mesh Type | Tight |
| Filter Mode | Bilinear |
| Pivot | Bottom Center |
| Max Size | 2048 |

## 5. 打包

- `CharacterSpriteRegistry`（`Data/CharacterSpriteRegistry.asset`）会进正式包。
- `Art/Concept/` 概念图和 `ConceptArtRegistry` 由 `StripConceptArtOnRelease` 从正式包中剔除，正式内容不能依赖它们。
- 运行时创建材质用 `ActorMaterialFactory` 或 `ShaderLibrary`，**禁止 `Shader.Find`**。

## 6. 角色拆件命名与挂点约定（阶段B：本体与武器 / 飞行物解耦）

挂点层级（BillboardSpriteView 运行时生成，名称固定，美术 / Spine 实现沿用）：

```
<Actor Root>（PlayerActor / CompanionAgent + WeaponPresenter + RecoilShaker）
└─ Visual_25D（BillboardSpriteView）
   ├─ Ground（软投影；阵营光圈默认关）
   └─ RigRoot（Cover 下沉 / 准星位移微倾）
      ├─ BodyRoot → HeadPivot
      │           → WeaponPivot（随准星偏转、独立后坐）→ HandPivot（挥击 / 挥掷动作骨骼）
      │                                               ├─ MuzzlePoint（枪口 / 挥击 / 抛掷起点）
      │                                               └─ WeaponSprite（可选独立武器拆件）
      ├─ FootPivot → FootL / FootR
      └─ BodySprite（本体蒙皮网格）
```

| 拆件 | 文件名 | art.json 字段 | 绘制要求 |
|---|---|---|---|
| 本体 | `Characters/<base>_ots_body.png` | `sprite` | 越肩背身，透明底；**有独立武器 / 飞行物时，本体里不得再画它**（泣环必须空手） |
| 武器 | `Characters/<base>_weapon.png` | `weaponSprite` | 朝右水平绘制，握把在左中、枪口 / 锤头在右端；运行时按“握点 → MuzzlePoint”长度缩放，挂 HandPivot |
| 飞行物 | `Characters/<base>_<name>.png`（如 `qihuan_chakram_blade.png`） | `projectileSprite` | 物体居中、四周留边、正面朝镜头；运行时直径由 ChakramProjectile.size 决定，自旋绕屏幕法线 |
| 姿态·掩体 | `Characters/<base>_cover_hide.png` | `coverSprite` | 与本体**同尺寸、同裁切框**（脚底对齐），Cover 蹲伏过半时整图切换 |
| 姿态·爆发 | `Characters/<base>_burst_overload.png` | `burstSprite` | 同像素尺寸，可不同构图（脚底贴底边、居中缩放放入）；Burst 分段技能 / Full Burst 开火时显示 |
| 姿态·出手 | `Characters/<base>_throw_release.png` | `attackSprite` | 同上；投掷类武器离手（飞行物在空中）时显示，必须空手 |
| 命中爆裂 | `VFX/vfx_<name>.png`（如 `vfx_purple_lightning_burst.png`） | `hitVfxSprite` | 居中、正方形、透明底；运行时面向镜头炸开淡出 |
| 发射点 | — | `rig.muzzle` `[u, v]` | 本体图 UV（原点左下）：枪口 / 锤头触地点 / 投掷手掌；缺省 = rig.hand 框远端 |

- 缺任何拆件都不报错：没有 weaponSprite → 武器视为画在本体里（rig.hand 区域跟随 WeaponPivot）；没有 projectileSprite → 环刃回退为程序化紫色圆环。
- 新拆件放进目录后：`SOA → Art → Process Character Sprites` → `SOA → Build Combat Sandbox`（会重建立绘注册表，带上 weaponTexture / projectileTexture / muzzle）。
- 泣环 5 件套（现行）：`qihuan_idle_ready.png`（本体 / 持刃待机）、`qihuan_cover_hide.png`（掩体防御）、`qihuan_throw_release.png`（空手出手）、`qihuan_chakram_blade.png`（独立环刃）、`VFX/vfx_purple_lightning_burst.png`（命中爆裂）。三张姿态图统一裁成 1661×1981、脚底贴底边，`PoseSprites_MatchBodySize` 测试会检查尺寸一致。
- 烬 4 件套 + 火花：`ash_aim_idle`（本体）、`ash_fire`（开火，与本体同构图）、`ash_burst_overload`（爆发过载）、`ash_cover_hide`（背靠掩体面向玩家）、`VFX/vfx_rifle_hit_spark.png`；统一 1617×1884。
- 同构图（与本体部位框对得上）：待机、出手 / 开火图；不同构图：掩体、爆发图——显示时武器层 / 手 / 头不再按部位框扭动。
- 姿态切换优先级：Cover > 爆发 > 武器离手 / 开火 > 待机；有出手姿态图时手部骨骼挥击角自动收小到 35%（动作靠换图表达）。
- 正式美术到位后同名覆盖即可（保持同尺寸同对齐）。

