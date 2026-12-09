# 概念图资产索引 Concept Art Index

《蚀日血契 Symbiosis of Ash》概念设定图，原图由 Gemini 生成，原始文件保存在本地 `D:\蚀日血契Image`（已按同名规范重命名）。

- 路径基准：`Assets/_Project/Art/Concept/<分类>/<文件名>`
- 命名规则：`<类别前缀>_<区域或编号>_<名称>.<原扩展名>`；前缀 `Char` 角色、`Env` 环境、`Boss` 区域领主、`Enemy` 普通/精英/模块化敌人、`UI` 界面、`Tech` 技术规范
- 这些是**设定参考图**，不是游戏内直接使用的贴图；导入 Unity 后建议 Texture Type 保持 Default、关闭 Mip Maps，不打进包体（正式资源另建 `Art/Sprites` 等目录）
- “关联配置 / 代码”一列对应 `StreamingAssets/Config` 中的 id 或代码类，空白表示尚未建配置

## Characters（角色 / 伙伴 / 融合形态）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 |
|---|---|---|---|
| [`Char_Protagonist_Ash_OverShoulder.jpeg`](Characters/Char_Protagonist_Ash_OverShoulder.jpeg) | 主角·阿什 越肩视角（第 1 区高架废墟，左臂异变） | Protagonist Ash, over-the-shoulder view, Sector 1 overpass, mutated left arm | `PlayerActor / PortraitCameraRig` |
| [`Char_Comp01_Ironjaw.jpeg`](Characters/Char_Comp01_Ironjaw.jpeg) | 伙伴 01 铁颚·重铠骨血猎犬 设定图 | Companion 01 Ironjaw, the Bone Hellhound, Sector I starter | `ironjaw` |
| [`Char_Fusion_Ironjaw_Overload.jpeg`](Characters/Char_Fusion_Ironjaw_Overload.jpeg) | 铁颚共生融合·极限超载（犬颅骨嵌合主角） | Ironjaw fusion overload, hound skull and spine grafted onto protagonist | `ironjaw.fusion` |
| [`Char_Fusion_WeepingHalo_Overload.jpeg`](Characters/Char_Fusion_WeepingHalo_Overload.jpeg) | 泣环共生融合·极限超载（荆棘冠、多眼黑羽破背） | Weeping Halo fusion overload, thorn crown, eyed black wings bursting from back | `weeping_halo.fusion` |
| [`Char_Fusion_AbyssalExecutioner_Overload.jpeg`](Characters/Char_Fusion_AbyssalExecutioner_Overload.jpeg) | 无常煞共生融合·极限超载（无常高帽、勾魂锁链、鬼火） | Abyssal Executioner fusion overload, Wuchang hat, soul-hook chains, ghost fire | `abyssal_executioner.fusion` |

## Environments（环境 / 生态区）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 |
|---|---|---|---|
| [`Env_Sector01_RustOverpass_GasStation.jpeg`](Environments/Env_Sector01_RustOverpass_GasStation.jpeg) | 第 1 区 锈蚀高架与郊区加油站 | Sector 1 Rusted Overpass and suburban gas station | `zone1_rust_overpass` |
| [`Env_Sector02_SporeCathedral.jpeg`](Environments/Env_Sector02_SporeCathedral.jpeg) | 第 2 区 孢子迷雾大教堂 | Sector 2 Spore-Choked Cathedral | `zone2_spore_cathedral` |
| [`Env_Sector03_SubwayUnderworld.jpeg`](Environments/Env_Sector03_SubwayUnderworld.jpeg) | 第 3 区 断裂地铁与幽冥地下街 | Sector 3 broken subway and underworld street | `zone3_subway_underworld` |
| [`Env_Sector04_HeavyFoundry.jpeg`](Environments/Env_Sector04_HeavyFoundry.jpeg) | 第 4 区 酸雨重工与炼钢厂 | Sector 4 Heavy Industrial Foundry | `zone4_acid_foundry` |
| [`Env_Sector05_MotherHiveTower.jpeg`](Environments/Env_Sector05_MotherHiveTower.jpeg) | 第 5 区 黑日母巢巨塔 | Sector 5 The Mother-Hive Tower | `zone5_black_sun_spire` |
| [`Env_Safehouse_CampfireRest.jpeg`](Environments/Env_Safehouse_CampfireRest.jpeg) | 安全屋·篝火休整（驻守笼舍、疗养床） | Safestation base, campfire rest, companion pens and infirmary bed | `camp_gas_station` |

## Enemies_Bosses（敌人 / 领主）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 |
|---|---|---|---|
| [`Boss_Sector01_03_RustChainButcher_AbyssalConductor.jpeg`](Enemies_Bosses/Boss_Sector01_03_RustChainButcher_AbyssalConductor.jpeg) | 第 1 区 Boss 锈链屠夫 / 第 3 区 Boss 深渊列车长 | Sector I Boss Rust-Chain Butcher / Sector III Boss Abyssal Conductor |  |
| [`Boss_Sector02_BlightedArchbishop.jpeg`](Enemies_Bosses/Boss_Sector02_BlightedArchbishop.jpeg) | 第 2 区 Boss 堕落大主教（Tier IV，二阶段孢子爆发） | Sector II Boss The Blighted Archbishop, Tier IV, phase 2 spore eruption | `boss_spore_bishop` |
| [`Boss_Sector04_SlagReaper.jpeg`](Enemies_Bosses/Boss_Sector04_SlagReaper.jpeg) | 第 4 区 Boss 熔渣死神·炼钢巨像（Tier IV） | Sector IV Boss The Slag Reaper, Tier IV |  |
| [`Boss_Sector05_VoidEclipseHarbinger.jpeg`](Enemies_Bosses/Boss_Sector05_VoidEclipseHarbinger.jpeg) | 第 5 区 次终 Boss 蚀日先驱者 / 虚空古神化身 | Sector V penultimate boss The Void-Eclipse Harbinger, Tier V |  |
| [`Boss_Sector05_MotherHiveEmpress.jpeg`](Enemies_Bosses/Boss_Sector05_MotherHiveEmpress.jpeg) | 第 5 区 最终 Boss 蚀日母巢之皇（三阶段） | Sector V apex boss The Mother-Hive Empress, Tier V, 3 phases |  |
| [`Enemy_Elite_Hellforge_SlagGolem.jpeg`](Enemies_Bosses/Enemy_Elite_Hellforge_SlagGolem.jpeg) | 熔炉巨灵 / 钢肉修罗（Tier IV 精英） | Hellforge, ironwork and molten slag golem, Tier IV elite |  |
| [`Enemy_Elite_VoidEclipse_FallenArchon.jpeg`](Enemies_Bosses/Enemy_Elite_VoidEclipse_FallenArchon.jpeg) | 蚀日残影·古神堕天执政官（Tier V 精英） | Void Eclipse, eldritch fallen archon, Tier V elite |  |
| [`Enemy_Bestiary_WildDemons_Sheet.jpeg`](Enemies_Bosses/Enemy_Bestiary_WildDemons_Sheet.jpeg) | 蚀日魔怪图鉴：食腐尸鬼、爆裂毒瘤魔、绞刑链魔、血泪孢子魔、机械拼接兽、深渊翼魔 | Bestiary of the Eclipse: wild demons and abominations (6 types) |  |
| [`Enemy_Elite_Sectors3to5_Sheet.jpeg`](Enemies_Bosses/Enemy_Elite_Sectors3to5_Sheet.jpeg) | 高阶异变精锐魔怪图鉴（第 3~5 区，6 种） | Elite enemies and specialized mutants, Sectors 3-5 (6 types) |  |
| [`Enemy_Modular_ScavengerDemon_Parts.jpeg`](Enemies_Bosses/Enemy_Modular_ScavengerDemon_Parts.jpeg) | 模块化拼接：食腐魔基础躯干 + 寄生酸囊 / 废铁盾 / 骨爪 / 熔炉胸腔 | Modular parts: base scavenger demon + acid sac, scrap shield, bone claw, furnace ribcage | `EnemyActor 模块化拼接` |

## UI_Tech（UI 与技术规范）

| 文件名 File | 中文说明 | English | 关联配置 / 代码 |
|---|---|---|---|
| [`UI_Combat_HUD_Spec.jpeg`](UI_Tech/UI_Combat_HUD_Spec.jpeg) | 9:16 战斗 HUD 规范（UI-01~07：生命理智、魂计数、弱点锁定、哨音、摇杆、伙伴技能、融合按钮） | 9:16 mobile combat HUD spec, uGUI elements UI-01 to UI-07 | `DebugHud 替换目标` |
| [`UI_Combat_FusionOverload_KeyArt.jpeg`](UI_Tech/UI_Combat_FusionOverload_KeyArt.jpeg) | 实机效果图：大教堂融合超载暴击 | In-game key art: fusion overload critical strike in the cathedral | `FusionStateMachine / WeakPointMarker` |
| [`UI_Squad_ActiveSquad_Screen.jpeg`](UI_Tech/UI_Squad_ActiveSquad_Screen.jpeg) | 编队界面（主角 + 铁颚 + 泣环，自动招式与融合属性） | Squad screen: protagonist, Ironjaw, Weeping Halo, auto-skills and fusion stats | `CompanionRoster` |
| [`UI_Evolve_OrganGrafting_BondingRitual.jpeg`](UI_Tech/UI_Evolve_OrganGrafting_BondingRitual.jpeg) | 器官吞噬与三步结缘界面（器官槽、排异风险条） | Organ grafting and 3-step bonding ritual UI, organ sockets, rejection risk bar | `GameSession.DevourOrgan / BondingService` |
| [`UI_Icons_OrganMaterials_Sheet.jpeg`](UI_Tech/UI_Icons_OrganMaterials_Sheet.jpeg) | 器官 / 素材图标集（9 个） | Organ and material icon sheet (9 icons) | `organs.json / diets.json` |
| [`Tech_Comp01_Ironjaw_Spine25D_RiggingSheet.jpeg`](UI_Tech/Tech_Comp01_Ironjaw_Spine25D_RiggingSheet.jpeg) | 铁颚 Spine 2.5D 骨骼分层与 URP 光照预览（含可替换变异模块） | Ironjaw Spine 2.5D skeletal layer breakdown and URP lighting preview, swappable mutation modules | `CompanionInstance.visualParts` |

## 维护

新增概念图：按命名规则重命名 → 放进对应分类文件夹 → 在本表追加一行 → 提交。
