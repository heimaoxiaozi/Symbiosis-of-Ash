# 立绘生成与入库规范

## 1. 出图要求（给 Gemini / 其他生图工具）

硬性要求：
- **单体**：一张图只画一个角色，全身入画，不裁掉脚和武器尖。
- **无字**：不要标题、注释、编号、水印、签名、色卡。
- **无设定板**：不要多视图、细节框、分栏排版。设定板只能当概念参考，不能裁切后当立绘用。
- **背景**：优先透明底；做不到就用纯白或纯浅灰平涂背景，不要渐变、地面、烟雾铺满。
- **姿态**：3/4 侧身，身体朝向固定在一侧（记下朝左还是朝右，后面填 `baseFacing`）。手和武器、头部、双脚彼此分开，不要交叠，方便部位框切分。
- **风格**：暗黑哥特、手绘质感、轮廓清晰，与已入库的六张立绘统一。

### 提示词模板（中英双语，可直接复制）

```
Full-body character sprite of [角色描述：外形、服饰、变异特征、武器], dark gothic horror style,
hand-painted texture, strong clean silhouette, 3/4 view facing [left/right],
standing in a [idle combat / prowling] pose with [head / attacking hand or claw / both feet] clearly separated,
single character only, centered, entire body in frame including feet and weapon tips,
plain pure white background (or transparent background), no ground, no shadow on background,
no text, no labels, no watermark, no frame, no concept sheet layout, no multiple views.
```

拿到两张候选时，自己挑：轮廓更完整、四肢分得更开、背景更干净的那张，并告诉用户选了哪张、为什么。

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
