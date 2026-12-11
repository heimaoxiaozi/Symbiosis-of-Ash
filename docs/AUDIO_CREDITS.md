# 音效来源与授权

`Assets/_Project/Resources/Audio/` 下的战斗音效：

| 文件 | 来源 | 授权 |
|---|---|---|
| sfx_monster_growl / sfx_boss_roar / sfx_monster_death / sfx_acid_spit / sfx_acid_splash | rubberduck《80 CC0 creature SFX》《80 CC0 creature SFX #2》（OpenGameArt），剪裁、变调、加混响 | CC0 |
| sfx_cover_hit / sfx_cover_break / sfx_hammer_impact / sfx_slam | rubberduck《75 CC0 breaking / falling / hit sfx》（OpenGameArt），叠加程序合成低频 | CC0 |
| sfx_hit_flesh / sfx_crit | creature #2 的 slime_07 + 木头闷击 + 合成低频（暴击另叠合成高音“叮”） | CC0 + 自制 |
| sfx_rifle_shot | The Free Firearm Sound Library（Ben Jaszczak 等，OpenGameArt）AK-47 全自动连发 C_27P：取连发中段一发 + 末发尾音拼接成 0.45 秒，高通 35Hz、低频 +4dB、压缩限幅、转单声道 44.1kHz（替换原 AR-15 D_32P 0.36 秒版本：太短、像玩具枪） | CC0 |
| sfx_chakram_throw / sfx_zap（泣环扔出 / 命中电击，B 版） | rubberduck《75 CC0 breaking / falling / hit sfx》的 bfh1_metal_hit_01（出鞘“铮”）/ bfh1_metal_hit_02（砍入），叠加程序合成的旋转风声、紫电低鸣、电火花噼啪与低频闷响；生成脚本 `tools/AudioSynth/halo_sfx.py`（替换原纯合成版：哨音 + 薄高频嘶声，像玩具） | CC0 + 自制 |
| sfx_ui_click / sfx_ui_ready | Kenney UI Pack 2.0（click-a；switch-b + switch-a 叠成充满提示音） | CC0 |
| 其余 | 程序合成（tools 无，生成脚本见提交 29a207f 说明） | 自制 |

CC0 无需署名；此处记录仅便于追溯。原始程序合成版本备份在本地 `_to_delete/backup_sfx_synth/`。

# 美术素材来源（Kenney，CC0）

`Assets/_Project/Resources/KenneyUI/`：
- ui_frame：Fantasy UI Borders（Double / Border / panel-border-030），九宫格 28px
- btn_circle / btn_highlight / icon_crosshair / icon_shield / icon_burst：Mobile Controls 1.0（Style A、Highlights A、Icons，Large 2×）
- puff_0..5 / flash_0..2 / smoke_0..2：Smoke Particles（White puff / Flash / Black smoke）
- reticle：Crosshair Pack（Glow / crosshair-051）

全部 Kenney（www.kenney.nl）CC0，可商用，无需署名。原始包在本地 D:\GameResources。

# HUD 按钮美术（自制）

`Assets/_Project/Resources/HudButtons/`：BURST 菱形“蚀日”印记、蹲伏 / 射击铆钉盾牌（底板 / 填充 / 金属框 / 高光 / 发光）。
全部由 `tools/HudArt/gen_buttons.py`（cairocffi）程序绘制，金属框是灰度图，运行时按状态染色。自制，无第三方素材。
