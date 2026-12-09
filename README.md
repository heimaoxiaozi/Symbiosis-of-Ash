# 血肉契约：蚀日 / 蚀日血契 Symbiosis of Ash

9:16 竖屏开放世界 × 异变伙伴协同与血肉融合 ARPG（Unity，MVP 阶段）。

- 游戏设计总纲：[`docs/GDD.md`](docs/GDD.md)
- 架构、模块说明、运行步骤：[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)
- 玩法数据（伙伴 / 招式 / 食谱 / 器官 / 编制规则）：`Assets/StreamingAssets/Config/`
- 核心规则代码（纯 C#）：`Assets/_Project/Scripts/Core/`
- 一键灰盒战斗沙盒：Unity 菜单 **SOA → Build Combat Sandbox**
- Unity 外跑核心测试：`dotnet run --project tools/CoreTests -c Release`（NUnitLite，离线可跑）
- 协作规则（Claude / Antigravity 必读）：[`CLAUDE.md`](CLAUDE.md)
