---
name: soa-25d-combat-art
description: 蚀日血契 Symbiosis of Ash 的 2.5D 战斗美术与表现层规范。新增或替换角色/伙伴/怪物/Boss 立绘、写立绘生成提示词、去底入库、配 art.json 部位绑定（头/手/脚）、调 BillboardSpriteView 程序化动效，或改竖屏 9:16 战斗 HUD（血条、理智条、摇杆、技能与融合冷却、弱点提示、伤害飘字）时使用。
---

# 蚀日血契 · 2.5D 战斗美术与表现层

这套流程已在主角【烬】、铁颚、泣光环、锈链屠夫、锈蚀食尸鬼、黑日侍祭六个角色上跑通。新章节、新角色、新怪物照此执行，不要另起一套。

与仓库 `CLAUDE.md` 的架构红线一致；冲突时以 `CLAUDE.md` 为准。回复用户一律中文。

## 铁律

1. **Core 零改动**：立绘、动效、HUD 都是表现层工作，只动 `Runtime/`、`Editor/`、`StreamingAssets/Config/art.json` 和美术文件。规则、数值要改时，单独走 Core 流程。
2. **角色外观只走 `IActorView`**（`Initialize / SetMoveVelocity / TriggerAttack / TriggerHit / SetFacing`）。Actor 不直接操作 Transform 做动画；将来接 Spine 2D 就新写一个 `IActorView` 实现，Actor 与 Core 都不用改。
3. **立绘必须是干净的单体图**：无字、无边框、无设定板排版、单个角色、纯色或透明背景。**拒绝从设定板/三视图里裁切**当正式立绘（设定板只做概念参考，放 `Art/Concept/`）。
4. **配置 id 不改名**：立绘挂到已有 id 上，显示名只改 `nameZh / nameEn`。图片 ↔ id 的映射只在 `art.json` 里维护。
5. **不直接删用户文件**：要替换的旧图、源 JPG 一律移进 `_to_delete/`。
6. **新文件必须带 `.meta`**：`Assets/` 下新建的 PNG 要写 `fileFormatVersion: 2` + 32 位 guid。改完跑 `dotnet run --project tools/CoreTests -c Release`，全绿才算完成，然后开 PR 合进 main。

## 工作流 A：新增 / 替换一个角色立绘

1. **确认映射**：先在 `encounters.json` / `companions.json` 里找到目标 id，并和用户确认对应哪个实体（例如「畸变犬 = 锈蚀食尸鬼 `mob_rust_ghoul`」）。
2. **出图**：缺图时，用 `references/sprite-pipeline.md` 里的 Gemini 提示词模板给用户。Gemini 给两张候选时，自己挑更合适的一张，并说明理由。
3. **去底**：在 Unity 里点 `SOA → Art → Process Character Sprites`；云端会话没有 Unity，就用 `python tools/remove_bg.py 源图 输出.png`，两者规则相同。去底后一定要叠到品红底上加网格预览，人工看一眼边缘和腋下、胯下这类封闭镂空。
4. **命名入库**：放到 `Assets/_Project/Art/Sprites/Characters/`，按实体命名：`hero_*`、`comp_*`、`enemy_*`、`boss_*`、`fusion_*`，全小写加下划线。导入设置由 `CharacterSpriteProcessor` 自动设定：`Sprite (2D and UI)`、`Alpha Is Transparency = true`、`Mesh Type = Tight`、`Filter Mode = Bilinear`、底部居中 pivot、Max Size 2048。
5. **标部位绑定**：在 `art.json` 对应条目加 `sprite` 和 `rig`，写法和怎么目测部位框见 `references/rig-and-animation.md`。
6. **测试**：在 `ArtConfigTests` 里提高立绘数量下限，并补上这个 id 的映射断言；然后跑 CoreTests。
7. **原图存档**：未去底的原图按 `Enemy_/Char_/Boss_/Fusion_` 命名规则存进用户的图库 `D:\蚀日血契Image`。
8. **交付**：开 PR，合并后同步用户本地仓库。最后告诉用户 Unity 里的验证步骤：`Process Character Sprites` → `Rebuild Concept Art Registry`（会重建立绘表）→ `Build Combat Sandbox` → Play。

## 工作流 B：调 2.5D 朝向与分部位动效

先读 `references/rig-and-animation.md`。要点：
- `BillboardSpriteView` 只绕 Y 轴朝向镜头，再加 `backTiltDegrees`（默认 15°）后仰，适配俯视角；脚底有 BlobShadow 软阴影，阵营光圈按 Hero / Companion / Enemy 着色。
- 层级为 `RigRoot / BodyRoot / {HeadPivot, HandPivot}` 加 `FootPivot / {FootL, FootR}`。一张立绘铺在 SkinnedMesh 网格上，按部位框分配骨骼权重，部位之间没有接缝。
- 动效参数都集中在 `ProceduralAnimProfile`，要调手感就改这里的数值，不改动画逻辑。

## 工作流 C：竖屏 9:16 战斗 HUD

先读 `references/portrait-hud.md`。颜色只从 `GothicUiTheme` 取，HUD 只订阅 `EventBus` 和读 `GameSession`，不在 UI 里写规则判断。

## 参考文件

| 文件 | 什么时候读 |
|---|---|
| `references/sprite-pipeline.md` | 写出图提示词、去底、命名、导入设置 |
| `references/rig-and-animation.md` | 写 `art.json` 部位绑定，调朝向和程序化动效，规划 Spine 替换 |
| `references/portrait-hud.md` | 改 HUD 布局、血条/理智条、摇杆、技能与融合冷却、弱点提示、飘字 |
