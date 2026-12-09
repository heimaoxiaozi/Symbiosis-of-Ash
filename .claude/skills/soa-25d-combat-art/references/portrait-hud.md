# 竖屏 9:16 战斗 HUD 规范

实现文件：`Runtime/UI/CombatHudController.cs`（参照概念图 `UI_Combat_HUD_Spec`、`UI_Combat_InGame_Mockup`）、`GothicUiTheme.cs`、`VirtualJoystickWidget.cs`、`DamageNumberSpawner.cs`、`FloatingDamageText.cs`、`Runtime/Combat/WeakPointMarker.cs`、`Runtime/Input/OneThumbInput.cs`。

状态说明：✅ 已实现｜🔶 部分实现｜⬜ 待实现，新需求优先补这一类。

## 0. 通用原则

- **只做表现**：HUD 订阅 `EventBus` 事件（例如 `FusionStateChanged`、`WeakPointExposed`、`SafehouseReached`），只读 `GameSession` 的状态，不在 UI 里写规则判断、不硬编码数值。
- **颜色只取 `GothicUiTheme`**：`ObsidianBg`、`PanelBg`、`IronBorder`、`GoldTrim`、`BoneText`、`MutedText`、`HpCrimson`、`SanityCyan`、`CorrosionPurple`、`FusionAmber`、`OverloadViolet`、`ReadyGreen`、`WarningAmber`、`ErrorCrimson`。不要散落写 `new Color(...)`。
- **程序化 Sprite 必须用 `ProceduralSpriteBinding.Bind(img, kind, ...)`**，不要在编辑器构建期直接 `img.sprite = RuntimeSpriteFactory.Xxx()`：程序化 Sprite 不是资源文件，场景/预制体保存后引用会丢，运行时 Image 退化成纯色直角矩形（摇杆灰底方框、按钮浅灰底、准星红方块）。`GothicUiTheme.CreateButton / ApplyEtchedFrame / ApplyBarFill` 已内置。
- **程序化贴图的软边一律用 `RuntimeSpriteFactory.Smoothstep(edge0, edge1, x)`（GLSL 语义）**，禁止 `Mathf.SmoothStep`：后者是 `(from, to, t)` 插值，参数含义不同，误用会让圆几乎全透明、刻度盘/准星变成实心方块。
- **世界空间标记**（弱点环、地面光圈）用 SpriteRenderer + 程序化圆环，不要用实心 Primitive 球体；受击闪白走「自发光 = 立绘 × 暖白 × 强度≤1」，不整块刷白。
- **安全区**：所有元素布局在 `Screen.safeArea` 以内，适配刘海屏和底部手势条。
- **单手优先**：可点的东西集中在下半屏。上半屏只放信息，不放常用按钮。

## 1. 布局分区

| 区 | 位置 | 内容 |
|---|---|---|
| UI-01 | 左上 | 主角头像框、HP 条、Sanity 条（含侵蚀段）、腐化徽记 |
| UI-02 | 右上 | 魂质、变异提取物计数，安全屋开关 |
| 顶部中央 | 窄横幅 | 序章阶段横幅、遭遇或波次进度条，一次只显示一条 |
| UI-03 | 屏幕中央 | 弱点锁定准星（TARGET_CRITICAL） |
| UI-04/05 | 左下 | 哨音召回或集火、翻滚、虚拟摇杆（摇杆区占安全区高度的 40%） |
| UI-06/07 | 右下 | 普攻射击、共生融合或超载大招键（含解除）、2 个伙伴自动招式冷却监视槽（只展示，不可点） |

## 2. 血条 / 理智条

- ✅ 深色底板（`ObsidianBg`）加铁色或金色描边（`IronBorder` / `GoldTrim`）。HP 用 `HpCrimson`，Sanity 用 `SanityCyan`。
- ✅ 理智上限被侵蚀的部分（`sanityMaxPenalty`）在条的右端用 `CorrosionPurple` 覆盖，表示这段永久不可用。
- 🔶 金属暗纹：现在只是纯色加 Outline。后续用一张九宫格暗纹贴图替换描边，通过 `RuntimeSpriteFactory` 生成或导入正式 UI 素材，不改布局。
- ⬜ **掉血延迟缓冲条**：在 HP 填充层下面加一层 `hpDelayFill`，颜色比 HP 亮、偏白偏金。受伤时 HP 层立即跳到新值，缓冲层停 0.35~0.5 秒后在约 0.4 秒内追上。回血时反过来：缓冲层先到位，HP 层再追。Sanity 条用同样的结构。
- 数字（如 `82 / 120`）用小号 `BoneText`，放在条的右侧或条内，不能盖住条的主体。

## 3. 顶部状态层级（克制）

- 同一时间顶部中央只显示一条横幅。优先级：Boss 战 > 序章阶段 > 波次进度。
- Toast（例如「已找回遗骸行囊」）从顶部安全区下方滑入，停留 2 秒后淡出；多条排队，不叠在一起。
- 顶部不放闪烁特效；需要警示时，只在屏幕边缘做一次红色脉冲。

## 4. 虚拟摇杆

- ✅ 单指输入分区：手指在摇杆区按下立即起步，没有延迟判定，死区为屏幕高度的 1.2%。双击触发翻滚。
- ⬜ **刻度**：外圈加 8 方向细刻度（`MutedText`，低透明度）。拖动时当前方向的刻度高亮成 `GoldTrim`。
- ⬜ **按压反馈**：按下时外圈从 1.0 缩到 0.94，透明度从 0.55 升到 0.9；松开后 0.12 秒弹回。摇杆头跟手，拖到外圈边缘时加一层轻微描边光。
- 跟随式摇杆：在摇杆区任意位置按下，就以按下点为中心出现；松手后淡出。

## 5. 技能 / 共生融合：冷却与就绪

| 状态 | 表现 |
|---|---|
| 冷却中 | 径向填充遮罩（`cooldownFill`）逆时针回退，图标降饱和；剩余秒数只在最后 3 秒显示 |
| 就绪 | 遮罩消失，边框变成 `ReadyGreen`（伙伴招式）或 `FusionAmber`（融合），播一次短促的外扩光环 |
| 融合充能中 | ✅ 圆环 `fusionChargeFill` 按充能比例填充，按钮置灰但仍然可见 |
| 融合中 / 超载 | ✅ `fusionStateLabel` 显示状态；超载用 `OverloadViolet` 边框，按钮切换成「解除」 |
| 不可用（缺伙伴、被禁用） | 整体降到 50% 透明度，加斜线遮罩，点击无反应 |

- 伙伴自动招式槽只做监视、不可点击：`titleText` 显示招式名，`statusText` 显示「冷却 / 就绪 / 释放中」，`borderGlow` 在就绪瞬间闪一次。
- 冷却和就绪的区分不能只靠颜色：就绪要有光环动效，冷却要有遮罩，色弱玩家也分得出。

## 6. 弱点提示与伤害飘字（分层）

从下到上的层级：
1. **世界层**：敌人身上的 `WeakPointMarker`（世界空间的发光点）。
2. **锁定层**：✅ UI-03 中央准星（`RuntimeSpriteFactory.GetGothicReticleSprite`）。收到 `WeakPointExposed` 事件后出现，跟随被锁定的敌人，配 `TARGET_CRITICAL` 文字、一声短提示音，以及屏幕边缘约 0.45 秒的红色脉冲。点准星会调用 `player.TriggerWeakPointShot`。
3. **飘字层**：✅ `FloatingDamageText` 有三种颜色：
   - 普通伤害：骨白 `(0.95, 0.88, 0.72)`。
   - 暴击或打中弱点：猩红 `(1, 0.24, 0.20)`，字号更大，带回弹。
   - 主角受伤：粉红 `(0.95, 0.35, 0.45)`。
   - 飘字都有深色描边。暴击还有更粗的弹道曳光和火花（`DamageNumberSpawner.ShowTracer`）。
4. **提示层**：Toast、横幅，层级最高，但最克制。

规则：飘字不能挡住弱点准星（同一目标的飘字往准星外侧偏移）。同一帧有多个飘字时，错开排列；字号按伤害取对数后放大，设上限。

## 7. 验收清单

- [ ] 在 1080x1920、1170x2532（刘海屏）两种分辨率下，元素都不出安全区、不重叠。
- [ ] 单手持机时，拇指能覆盖左下和右下的所有可点元素。
- [ ] 扣血、回血时，延迟缓冲条的方向正确。
- [ ] 冷却、就绪、融合中、超载、不可用五种状态，截图上一眼能分清。
- [ ] 弱点准星和暴击飘字同时出现时，准星不被遮挡。
- [ ] UI 脚本里没有规则判断和硬编码数值，颜色全部来自 `GothicUiTheme`。
