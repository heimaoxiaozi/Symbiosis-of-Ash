# 蚀日血契：蚀日 / Symbiosis of Ash: Eclipse

9:16 竖屏 **越肩掩体射击 ARPG**（Unity 6000.6.12f1）。战斗手感与机位逻辑对标《胜利女神：妮姬》（NIKKE）：越肩正背身纵深透视、Aiming / Cover 双态攻防、Burst 连携爆发、准星拖拽瞄准偏转、纯透明底资产 + 后坐力弹簧阻尼物理震动。

- 游戏设计总纲：[`docs/GDD.md`](docs/GDD.md)
- 架构、战斗模块、运行步骤：[`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)
- 玩法数据（含战斗手感参数 `combat`）：`Assets/StreamingAssets/Config/`
- 核心规则代码（纯 C#）：`Assets/_Project/Scripts/Core/`
- 一键灰盒战斗沙盒：Unity 菜单 **SOA → Build Combat Sandbox**
- Unity 外跑核心测试：`dotnet run --project tools/CoreTests -c Release`（NUnitLite，离线可跑）
- 协作规则（Claude / Antigravity 必读）：[`CLAUDE.md`](CLAUDE.md)

> 旧的「2.5D 哥特横向立绘 / 共生融合战斗核心 / 朝右横向射击」设定已整体退役，一律以 `docs/GDD.md` 与 `docs/ARCHITECTURE.md` 的新规范为准。养成 meta 系统（编制 / 结缘 / 养成 / 存档 / 波次结算）当前阶段沿用现有底盘。
