# 概念图资产索引 Concept Art Index

《蚀日血契 Symbiosis of Ash》的概念设定图，原图由 Gemini 生成。本地原始文件在 `D:\蚀日血契Image`，文件名与这里一致。

## 用途与注意事项

- **路径**：`Assets/_Project/Art/Concept/<分类>/<文件名>`，按文件名引用即可。
- **只是设定参考图**：不要直接当游戏贴图或 Sprite 用。Unity 导入设置建议：Texture Type 选 Default，关闭 Mip Maps，Max Size 1024；不要放进 Resources 或 Addressables，以免打进包体。正式资源另建 `Art/Sprites`、`Art/UI` 等目录。
- **命名规则**：`<前缀>_<区域或编号>_<名称>.<原扩展名>`，只用英文字母、数字和下划线。前缀有 `Char`（主角、伙伴）、`Fusion`（融合形态）、`Env`（场景）、`Boss`（区域首领）、`Enemy`（魔怪图鉴、模块化敌人）、`UI`（界面、图标）、`Tech`（技术规范）。
- **关联列**：对应 `StreamingAssets/Config` 里的 id 或代码类。
- **单一事实来源**：图片和配置 id 的对应关系、裁切区域，**只在 `StreamingAssets/Config/art.json` 里维护**；显示名只在各配置的 `nameZh` / `nameEn` 里。本表是给人看的索引；运行时用的 `Data/ConceptArtRegistry.asset` 由菜单 **SOA → Rebuild Concept Art Registry** 按 art.json 生成。CoreTests 会检查 art.json 指向的文件都存在、每只伙伴、每个首领、每个生态区都有图。
- **图上的 Tier**：指异变阶位（I~V），不代表敌我身份。伙伴 04 熔炉巨灵、05 蚀日残影已经在 `companions.json` 里配置。
- **体积**：每张约 3MB，全部约 85MB。如果美术资源继续增加，建议改用 Git LFS。
- 用 Unity 打开工程后，生成的 `.meta` 文件要一起提交。

## Characters（主角、伙伴、融合形态）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 | 备注 |
|---|---|---|---|---|
| [`Char_Protagonist_Ash.jpeg`](Characters/Char_Protagonist_Ash.jpeg) | 主角·阿什（越肩视角，第 1 区高架废墟，左臂异变） | Protagonist Ash, over-the-shoulder view, mutated left arm | `PlayerActor / PortraitCameraRig` | 镜头构图参考：主角位于画面下三分之一 |
| [`Char_Comp01_Ironjaw.jpeg`](Characters/Char_Comp01_Ironjaw.jpeg) | 伙伴 01 铁颚·重铠骨血猎犬 | Companion 01 Ironjaw, the Bone Hellhound (Sector I starter) | `ironjaw` | 标注了锁喉撕咬等招式部位 |
| [`Char_Comp02_WeepingHalo.jpeg`](Characters/Char_Comp02_WeepingHalo.jpeg) | 伙伴 02 泣环·残缺堕落炽天使 | Companion 02 Weeping Halo, the Fallen Seraph (Sector II) | `weeping_halo` | 六翼千眼、荆棘光环、亵渎紫电；附千眼凝视动作稿 |
| [`Char_Comp03_WuchangSha.jpeg`](Characters/Char_Comp03_WuchangSha.jpeg) | 伙伴 03 无常煞·勾魂鬼差 | Companion 03 Wuchang Sha, the Abyssal Executioner (Sector III) | `abyssal_executioner` | 无常高帽、勾魂铁索、无常断头矛、百鬼夜行灯；附勾魂铁索动作稿 |
| [`Char_Comp04_Hellforge.jpeg`](Characters/Char_Comp04_Hellforge.jpeg) | 伙伴 04 熔炉巨灵 / 钢肉修罗 | Companion 04 Hellforge, ironwork and molten slag golem | `hellforge` | 四臂不对称；图上 Tier IV 指异变阶位 |
| [`Char_Comp05_VoidEclipse.jpeg`](Characters/Char_Comp05_VoidEclipse.jpeg) | 伙伴 05 蚀日残影·古神堕天执政官 | Companion 05 Void Eclipse, eldritch fallen archon | `void_eclipse` | 图上 Tier V 指异变阶位 |
| [`Fusion_Form01_Exoskeleton.jpeg`](Characters/Fusion_Form01_Exoskeleton.jpeg) | 融合形态 01：铁颚 × 主角 骨铠外骨骼（犬颅、脊骨嵌合） | Fusion form 01, Ironjaw bone exoskeleton grafted onto the protagonist | `ironjaw.fusion` | 铁颚的融合形态 |
| [`Fusion_Form02_SeraphicVoid.jpeg`](Characters/Fusion_Form02_SeraphicVoid.jpeg) | 融合形态 02：泣环 × 主角 堕天多眼黑羽、荆棘冠 | Fusion form 02, Weeping Halo seraphic void wings and thorn crown | `weeping_halo.fusion` | 泣环的融合形态 |
| [`Fusion_Form03_OverloadAbyss.jpeg`](Characters/Fusion_Form03_OverloadAbyss.jpeg) | 融合形态 03：无常煞 × 主角 无常高帽、勾魂锁链、鬼火 | Fusion form 03, Abyssal Executioner (Wuchang Sha) overload with soul-hook chains | `abyssal_executioner.fusion` | 无常煞的融合形态 |

## Environments（五大区域与安全屋）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 | 备注 |
|---|---|---|---|---|
| [`Env_Sector01_RuinedStreet.jpeg`](Environments/Env_Sector01_RuinedStreet.jpeg) | 第 1 区 锈蚀高架废墟街道与郊区加油站 | Sector 1 ruined street under rusted overpasses, gas station | `zone1_rust_overpass` | 序章终点：加油站安全屋 |
| [`Env_Sector02_BlightedCathedral.jpeg`](Environments/Env_Sector02_BlightedCathedral.jpeg) | 第 2 区 孢子迷雾大教堂 | Sector 2 blighted, spore-choked cathedral | `zone2_spore_cathedral` |  |
| [`Env_Sector03_SubwayAbyss.jpeg`](Environments/Env_Sector03_SubwayAbyss.jpeg) | 第 3 区 断裂地铁与幽冥地下街 | Sector 3 broken subway abyss | `zone3_subway_underworld` |  |
| [`Env_Sector04_HeavyFoundry.jpeg`](Environments/Env_Sector04_HeavyFoundry.jpeg) | 第 4 区 酸雨重工与炼钢厂 | Sector 4 heavy industrial foundry | `zone4_acid_foundry` |  |
| [`Env_Sector05_MotherHive.jpeg`](Environments/Env_Sector05_MotherHive.jpeg) | 第 5 区 黑日母巢巨塔 | Sector 5 Mother-Hive tower | `zone5_black_sun_spire` |  |
| [`Env_Safestation_Campfire.jpeg`](Environments/Env_Safestation_Campfire.jpeg) | 安全屋·篝火休整（驻守笼舍、疗养床） | Safestation base campfire rest, companion pens and infirmary bed | `camp_gas_station / 驻守岗` | 画面中的笼舍、栖架、病床对应驻守岗：警戒 / 分泌 / 疗养 |

## Enemies_Bosses（区域首领与魔怪图鉴）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 | 备注 |
|---|---|---|---|---|
| [`Boss_Sector01_03_Butcher_Conductor.jpeg`](Enemies_Bosses/Boss_Sector01_03_Butcher_Conductor.jpeg) | 第 1 区 Boss 锈链屠夫 + 第 3 区 Boss 深渊列车长 | Sector I Boss Rust-Chain Butcher + Sector III Boss Abyssal Conductor | `boss_rust_tyrant`（上半）/ `boss_subway_warden`（下半） | 一张图两个 Boss，按上下两半裁切 |
| [`Boss_Sector02_BlightedArchbishop.jpeg`](Enemies_Bosses/Boss_Sector02_BlightedArchbishop.jpeg) | 第 2 区 Boss 堕落大主教（二阶段：孢子爆发） | Sector II Boss The Blighted Archbishop, phase 2 spore eruption | `boss_spore_bishop` |  |
| [`Boss_Sector04_SlagReaper.jpeg`](Enemies_Bosses/Boss_Sector04_SlagReaper.jpeg) | 第 4 区 Boss 熔渣死神·炼钢巨像（二阶段：熔融超载） | Sector IV Boss The Slag Reaper, phase 2 molten overload | `boss_foundry_colossus` |  |
| [`Boss_Sector05_VoidHarbinger.jpeg`](Enemies_Bosses/Boss_Sector05_VoidHarbinger.jpeg) | 第 5 区 次终 Boss 蚀日先驱者 / 虚空古神化身 | Sector V penultimate boss The Void-Eclipse Harbinger | `boss_black_sun_herald` |  |
| [`Boss_Sector05_MotherHiveEmpress.jpeg`](Enemies_Bosses/Boss_Sector05_MotherHiveEmpress.jpeg) | 第 5 区 最终 Boss 蚀日母巢之皇（三阶段） | Sector V apex boss The Mother-Hive Empress, 3 phases | `boss_mother_hive_empress` | 最终 Boss；数值与掉落为占位，尚未编入遭遇 |
| [`Enemy_Bestiary_Common_Sectors1_2.jpeg`](Enemies_Bosses/Enemy_Bestiary_Common_Sectors1_2.jpeg) | 普通魔怪图鉴：食腐尸鬼、爆裂毒瘤魔、绞刑链魔、血泪孢子魔、机械拼接兽、深渊翼魔 | Common bestiary (6 wild demons), sectors 1-2 |  | 区段归属是按命名约定推断的，图上未标注 |
| [`Enemy_Bestiary_Elite_Sectors3_5.jpeg`](Enemies_Bosses/Enemy_Bestiary_Elite_Sectors3_5.jpeg) | 高阶异变精锐图鉴（第 3~5 区，6 种） | Elite mutants bestiary, sectors 3-5 (6 types) |  |  |
| [`Enemy_Modular_ScavengerDemon_Parts.jpeg`](Enemies_Bosses/Enemy_Modular_ScavengerDemon_Parts.jpeg) | 模块化拼接：食腐魔基础躯干 + 寄生酸囊 / 废铁盾 / 骨爪 / 熔炉胸腔 | Modular parts: base scavenger demon + acid sac, scrap shield, bone claw, furnace ribcage | `EnemyActor 模块化拼接` | 对应 GDD 第四节“躯干 + 头部 + 四肢 + 寄生器官”图层组合 |

## UI_Tech（UI 规范、图标与 2.5D 技术图）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 | 备注 |
|---|---|---|---|---|
| [`UI_Combat_HUD_Spec.jpeg`](UI_Tech/UI_Combat_HUD_Spec.jpeg) | 9:16 战斗 HUD 规范（UI-01~07） | 9:16 mobile combat HUD spec, uGUI elements UI-01 to UI-07 | `替换 DebugHud` | 正式 uGUI 实现的首要依据 |
| [`UI_Combat_InGame_Mockup.jpeg`](UI_Tech/UI_Combat_InGame_Mockup.jpeg) | 实机战斗概念图：大教堂融合超载 + 弱点暴击 | In-game combat mockup: fusion overload and weak-point critical in the cathedral | `FusionStateMachine / WeakPointMarker` | 效果参考，不是布局规范；布局以 HUD Spec 为准 |
| [`UI_Squad_ActiveSquad_Screen.jpeg`](UI_Tech/UI_Squad_ActiveSquad_Screen.jpeg) | 编队界面：主角 + 铁颚 + 泣环 | Squad screen: protagonist, Ironjaw, Weeping Halo | `CompanionRoster / loadout` | 技能栏是**随行伙伴的自动技能**（由 Utility AI 释放），不是主角主动技能 |
| [`UI_Organ_Grafting_Ritual.jpeg`](UI_Tech/UI_Organ_Grafting_Ritual.jpeg) | 器官吞噬与三步结缘界面（器官槽、排异风险条） | Organ grafting and 3-step bonding ritual UI | `GameSession.DevourOrgan / BondingService` | 图中“三步结缘印记”的文案与 GDD（救援 / 投喂 / 决斗）不同，以 GDD 为准 |
| [`UI_Icons_Organs_Set01.jpeg`](UI_Tech/UI_Icons_Organs_Set01.jpeg) | 器官 / 素材图标集 第 1 套（9 个） | Organ and material icon set 01 (9 icons) | `organs.json / diets.json` | 需切图后另存到正式 UI 目录 |
| [`Tech_Spine_Ironjaw_Rigging.jpeg`](UI_Tech/Tech_Spine_Ironjaw_Rigging.jpeg) | 铁颚 Spine 2.5D 骨骼分层 + 法线 URP 双光照预览（含可替换变异模块） | Ironjaw Spine 2.5D layer breakdown, normal-map URP lighting preview, swappable mutation modules | `CompanionInstance.visualParts` | 变异模块 A/B 对应吞噬器官后的部件替换 |

## 新增概念图流程

1. 按命名规则重命名，保留原扩展名。
2. 放进对应分类文件夹，本地 `D:\蚀日血契Image` 里也用同一个名字。
3. 在本表对应分类下加一行。
4. 提交并推送。
