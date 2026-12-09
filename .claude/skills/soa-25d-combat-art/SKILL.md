---
name: soa-25d-combat-art
description: 《蚀日血契：蚀日》9:16 竖屏越肩掩体射击（NIKKE-like）的战斗美术与表现层规范。新增/替换角色/伙伴/怪物/Boss 立绘、写立绘生成提示词、去底入库、配 art.json 部位绑定与切层、调越肩背身纵深朝向与准星偏转、后坐力挫动+多部位弹簧阻尼物理震动，或改竖屏 9:16 战斗 HUD（Aiming/Cover 蹲伏键、掩体血条、Burst 连携槽、弱点提示、伤害飘字）时使用。
---

# 蚀日血契：蚀日 · 越肩掩体射击 战斗美术与表现层

> 战斗对标《胜利女神：妮姬》（NIKKE）：9:16 竖屏越肩正背身纵深透视。
> 旧的「2.5D 哥特横向立绘 / 朝右横向射击 / 共生融合 HUD」规范已退役，以本文件为准。
> 文件夹名 `soa-25d-combat-art` 为历史遗留，不代表仍是 2.5D 横向方案。
> 与仓库 `CLAUDE.md` 架构红线一致；冲突时以 `CLAUDE.md` 为准。回复一律中文。

## 铁律

1. **Core 零改动**：立绘、动效、HUD 都是表现层工作，只动 `Runtime/`、`Editor/`、`StreamingAssets/Config/art.json` 与美术文件。战斗规则 / 数值（Aiming/Cover、掩体耐久、Burst、后坐力参数）走 Core 流程。
2. **角色外观只走 `IActorView`**：Actor 不直接操作 Transform 做动画；接 Spine 2D 就新写一个 `IActorView` 实现，Actor 与 Core 都不用改。
3. **纯透明底、无写死掩体 / 地面阴影**：立绘是干净单体去底图——无字、无边框、无设定板排版、**不含掩体、不含地面阴影**。掩体与阴影由引擎运行时程序化生成。设定板只做概念参考，放 `Art/Concept/`。
4. **可切层**：立绘尽量按部位 / 图层可拆（躯干 / 头 / 持械臂 / 腿），为后坐力挫动与多部位弹簧阻尼预留。
5. **配置 id 不改名**：立绘挂到已有 id 上，显示名只改 `nameZh / nameEn`；图片 ↔ id 映射只在 `art.json`。
6. **不直接删用户文件**：要替换的旧图、源图移进 `_to_delete/`。
7. **新文件必须带 `.meta`**：`Assets/` 下新建 PNG 写 `fileFormatVersion: 2` + 32 位 guid。改完跑 `dotnet run --project tools/CoreTests -c Release`，全绿再开 PR。

## 机位与朝向规范（核心变化）

- **9:16 越肩正背身纵深透视**：镜头在小队正后方略高处，看向屏幕纵深远景；玩家看到角色**后背 / 越肩**，不是横向侧身。
- **弹道 / 武器轴线斜向屏幕上方远景**：开火与重击 / 冲击波沿纵深向远景作用，**非横向侧射**。
- **准星安全扇形偏转**：准星拖动时角色上半身 / 武器在安全扇形角内平滑偏转跟随，越界夹取到边界，避免穿模。
- **近静态机位**：仅受击 / 爆发 / 处决做收敛程序化微震，不破坏竖屏构图。

## 工作流 A：新增 / 替换角色立绘

1. **确认映射**：在 `companions.json` / `encounters.json` 找目标 id 并与用户确认实体。
2. **出图**：用 `references/sprite-pipeline.md` 的提示词模板；越肩背身 / 可轻微 3/4 背，纯透明底、无掩体无阴影。
3. **去底**：Unity 里 `SOA → Art → Process Character Sprites`；云端用 `python tools/remove_bg.py 源图 输出.png`。去底后叠品红底 + 网格人工检查边缘与镂空。
4. **命名入库**：`Assets/_Project/Art/Sprites/Characters/`，`hero_* / comp_* / enemy_* / boss_*`，全小写下划线。
5. **标部位绑定与切层**：在 `art.json` 加 `sprite` 和 `rig`（部位框 / 关节），见 `references/rig-and-animation.md`。
6. **测试**：`ArtConfigTests` 提高立绘数量下限并补映射断言；跑 CoreTests。
7. **交付**：开 PR 合并后同步用户本地；告知 Unity 验证步骤。

## 工作流 B：越肩朝向 + 后坐力 / 弹簧阻尼动效

先读 `references/rig-and-animation.md`。要点：
- 立绘背身朝纵深，准星偏转在安全扇形角内驱动上半身 / 武器轴线。
- 后坐力挫动 + 多部位弹簧阻尼：开火 / 重击 / 受击按弹簧—阻尼模型挫动回弹；连射与重击 / 冲击分档（幅度 / 衰减率 / 延迟 / 阻尼系数，来自 `rules.json` 的 `combat.recoil`）。
- 掩体与地面阴影程序化生成，不写进立绘。

## 工作流 C：竖屏 9:16 战斗 HUD

先读 `references/portrait-hud.md`。颜色从 `GothicUiTheme` 取；HUD 只订阅 `EventBus` 和读 `GameSession`。关键控件：**一键蹲伏（Cover）键、掩体血条、Burst I/II/III → Full Burst 连携槽、弱点提示、伤害飘字、准星**。不再有摇杆移动与融合按钮。

## 参考文件

| 文件 | 何时读 |
|---|---|
| `references/sprite-pipeline.md` | 出图提示词、去底、命名、导入设置 |
| `references/rig-and-animation.md` | `art.json` 部位绑定 / 切层、越肩朝向与准星偏转、后坐力弹簧阻尼、Spine 替换 |
| `references/portrait-hud.md` | HUD 布局：蹲伏键、掩体血条、Burst 连携槽、弱点提示、飘字、准星 |
