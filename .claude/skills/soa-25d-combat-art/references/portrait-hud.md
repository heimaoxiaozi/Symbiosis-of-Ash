# 竖屏 9:16 战斗 HUD 规范（越肩掩体射击）

> 对标 NIKKE。旧的摇杆移动 / 哨音 / 共生融合键 HUD 已退役。
> 实现文件：`Runtime/UI/CombatHudController.cs`、`GothicUiTheme.cs`、`DamageNumberSpawner.cs`、`FloatingDamageText.cs`、`Runtime/Combat/WeakPointMarker.cs`、`Runtime/Input/OneThumbInput.cs`（阶段B 重写为准星拖拽 + 蹲伏 + Burst）。

状态：✅ 已实现｜🔶 部分｜⬜ 待实现。

## 0. 通用原则（不变）

- **只做表现**：HUD 订阅 `EventBus`（`StanceChanged`、`CoverShattered`、`BurstStageAdvanced`、`FullBurstTriggered`、`WeakPointExposed`），只读 `GameSession`，不在 UI 写规则判断、不硬编码数值。
- **颜色只取 `GothicUiTheme`**，不散落 `new Color(...)`。
- **程序化 Sprite 必须用 `ProceduralSpriteBinding.Bind(...)`**：直接 `img.sprite = RuntimeSpriteFactory.Xxx()` 在场景 / 预制体保存后会丢引用，运行时退化成纯色直角方块（灰底框、准星红方块）。
- **软边一律用 `RuntimeSpriteFactory.Smoothstep(edge0, edge1, x)`（GLSL 语义），禁止 `Mathf.SmoothStep`**（参数含义不同，误用会让圆 / 准星变成实心方块）。
- **世界空间标记**（弱点环、掩体 / 地面光圈）用 SpriteRenderer + 程序化圆环，不用实心 Primitive；受击提亮走「自发光 = 立绘 × 暖白 × 强度≤1」。
- **安全区**：布局在 `Screen.safeArea` 内，适配刘海与底部手势条。
- **单手优先**：可点元素集中下半屏；上半屏只放信息。

## 1. 布局分区

| 区 | 位置 | 内容 |
|---|---|---|
| UI-01 | 左上 | 主角头像、HP、Sanity（含侵蚀段）、腐化徽记（沿用现有 vitals） |
| UI-02 | 右上 | 魂质 / 材料计数、遭遇或波次进度 |
| UI-03 | 屏幕中央偏上 | **准星**（瞄准 / 拖动偏转；弱点暴露时高亮 `TARGET_CRITICAL`） |
| UI-04 | 纵深远景上方 | **掩体血条（CoverDurability）**：Cover 态承伤，碎裂红脉冲 |
| UI-05 | 右下 | **一键蹲伏（Cover）大键**：按下全队缩入掩体，再按 / 松开起身 Aiming |
| UI-06 | 下方居中 | **Burst 连携槽**：I → II → III → Full Burst，窗口内依次点亮可点触发 |
| UI-07 | 左下 | 快捷战术道具（诱饵 / 肾上腺素 / 燃烧瓶等） |

> 不再有虚拟摇杆（角色固定掩体位 / 自动走位）、哨音键、融合 / 超载键、翻滚键、伙伴自动招式监视槽。

## 2. 血条 / 理智条（沿用现有 vitals）

- ✅ 深底 `ObsidianBg` + 铁 / 金描边；HP `HpCrimson`、Sanity `SanityCyan`；侵蚀段 `CorrosionPurple` 覆盖右端。
- 🔶 金属暗纹后续用九宫格贴图替换描边，不改布局。
- ⬜ **掉血延迟缓冲条**：HP 下加一层 `hpDelayFill`，受伤时 HP 立即跳、缓冲层停 0.35~0.5s 后 ~0.4s 追上；回血反向。Sanity 同构。
- 数字小号 `BoneText`，不盖主体。

## 3. 掩体血条（CoverDurability，新）

- 独立于主角 HP。Cover 态下承伤，填充层随 `Durability / MaxDurability` 退行。
- 临界（如 < 25%）边缘红脉冲预警；收到 `CoverShattered` 播一次碎裂特效 + 屏幕边缘红脉冲，并把血条置灰/收起，提示「失去掩体保护」。

## 4. 准星与瞄准偏转

- ✅ UI-03 准星用 `RuntimeSpriteFactory.GetGothicReticleSprite`（经 `ProceduralSpriteBinding`）。
- 准星拖动驱动安全扇形偏转（Core `AimDeflection`）；到达扇形边界时准星加一层夹取提示（轻微描边 / 变色）。
- `WeakPointExposed` 时准星切 `TARGET_CRITICAL` 高亮 + 短提示音 + 边缘红脉冲；点中调用弱点暴击入口。

## 5. Burst 连携槽（I/II/III → Full Burst，新）

| 状态 | 表现 |
|---|---|
| 蓄能中 | 能量环按 `Gauge` 填充，阶位键置灰 |
| 可触发 I/II/III | 对应阶位键亮 `ReadyGreen`，连携窗口内可点；窗口剩余用细环倒计时 |
| 已衔接 | 已点阶位打勾 / 高亮，等待下一阶位 |
| Full Burst | 集满进入 Full Burst：全队强化横幅 + BGM + 短慢动作；`fullBurstLabel` 显示剩余时长 |
| 窗口错过 | 连携中断、能量回落，阶位键复位（给一次轻微失败反馈） |

- 冷却 / 就绪 / 可触发不能只靠颜色：就绪有外扩光环，蓄能有环填充，色弱也能分。

## 6. 弱点提示与伤害飘字（分层，沿用）

1. **世界层**：敌人 `WeakPointMarker` 发光点。
2. **锁定层**：UI-03 中央准星。
3. **飘字层**：`FloatingDamageText` 三色——普通骨白 `(0.95,0.88,0.72)`；暴击 / 弱点猩红 `(1,0.24,0.20)` 更大带回弹；主角受伤粉红 `(0.95,0.35,0.45)`。都有深色描边；暴击加曳光 / 火花。
4. **提示层**：Toast / 横幅，最高但最克制（Boss > 波次 > 一般）。

规则：飘字不挡准星（同目标飘字往外侧偏移）；同帧多飘字错开；字号按伤害取对数放大设上限。

## 7. 验收清单

- [ ] 1080×1920、1170×2532（刘海屏）下元素不出安全区、不重叠。
- [ ] 单手拇指可覆盖蹲伏键、Burst 连携槽、道具键。
- [ ] 扣 / 回血缓冲条方向正确。
- [ ] Aiming / Cover、掩体血条、掩体碎裂、Burst 各阶位与 Full Burst 截图上一眼能分清。
- [ ] 准星与暴击飘字同现时准星不被挡。
- [ ] UI 脚本无规则判断 / 硬编码数值，颜色全来自 `GothicUiTheme`。
