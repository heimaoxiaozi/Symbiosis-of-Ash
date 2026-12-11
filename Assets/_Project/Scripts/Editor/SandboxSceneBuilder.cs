using System;
using System.IO;
using System.Reflection;
using SOA.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SOA.EditorTools
{
    /// <summary>
    /// 菜单 SOA/Build Combat Sandbox：一键生成 1080x1920 竖屏 2.5D 暗黑哥特战斗沙盒场景与正式 uGUI 预制体。
    /// 包含：
    ///   - URP 3D 废墟地面 + 冷月光方向光 + 安全屋暖篝火点光源（双光源投影）；
    ///   - 2.5D 纸片人 Billboard 角色/伙伴/敌人节点（含法线贴图与可替换变异模块槽位）；
    ///   - 正式 1080x1920 竖屏暗黑哥特 uGUI（战斗 HUD、安全屋 2+3 编队与器官吞噬面板、序章横幅、存读档校验提示条）；
    ///   - 自动配置 Game 视图 1080x1920 竖屏分辨率。
    /// </summary>
    public static class SandboxSceneBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/CombatSandbox.unity";
        const string UiPrefabDir = "Assets/_Project/Prefabs/UI";
        const string HudPrefabPath = UiPrefabDir + "/CombatHudCanvas.prefab";
        const string DamageTextPrefabPath = UiPrefabDir + "/FloatingDamageText.prefab";

        [MenuItem("SOA/Build Combat Sandbox")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 1. 按 art.json 更新概念图注册表与立绘注册表（立绘：Art/Sprites/Characters，去底 + 分部位绑定）
            var conceptRegistry = ConceptArtRegistryBuilder.BuildOrUpdate();
            var spriteRegistry = CharacterSpriteRegistryBuilder.BuildOrUpdate();
            var renderingShaders = AssetDatabase.LoadAssetAtPath<RenderingShaders>(GameBootstrap.RenderingShadersPath);

            // 2. 场景环境：地面、废墟立柱、暗黑体积雾占位、冷暖双光源
            BuildEnvironmentAndDualLights();
            BuildCoverLine();

            // 3. 系统根：GameBootstrap + OneThumbInput + EncounterRunner
            var root = new GameObject("_Game");
            var boot = root.AddComponent<GameBootstrap>();
            var bso = new SerializedObject(boot);
            bso.FindProperty("conceptArtRegistry").objectReferenceValue = conceptRegistry;
            bso.FindProperty("characterSpriteRegistry").objectReferenceValue = spriteRegistry;
            if (renderingShaders != null) bso.FindProperty("renderingShaders").objectReferenceValue = renderingShaders;
            var vfxLib = VfxLibraryBuilder.Rebuild();   // 按已导入的素材包重建成品特效库
            bso.FindProperty("vfxLibrary").objectReferenceValue = vfxLib;
            var grant = bso.FindProperty("grantOnStart");
            grant.arraySize = 2;
            grant.GetArrayElementAtIndex(0).stringValue = "ironjaw";
            grant.GetArrayElementAtIndex(1).stringValue = "weeping_halo";
            bso.ApplyModifiedPropertiesWithoutUndo();
            var input = root.AddComponent<OneThumbInput>();
            var encounterRunner = root.AddComponent<EncounterRunner>();
            var erso = new SerializedObject(encounterRunner);
            erso.FindProperty("defaultEncounterId").stringValue = "enc_mutant_sandbox";
            erso.FindProperty("autoStartOnSessionReady").boolValue = true;
            erso.ApplyModifiedPropertiesWithoutUndo();

            // 3. 主角【烬 / Ash】（2.5D 纸片人 + CharacterController）
            var playerGo = new GameObject("Player_Ash");
            playerGo.transform.position = new Vector3(0f, 0.05f, 0f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.center = new Vector3(0f, 1.0f, 0f);
            cc.height = 2.0f;
            cc.radius = 0.45f;
            var pa = playerGo.AddComponent<PlayerActor>();
            AttachBillboard(playerGo.transform, "ash", ActorFaction.Hero, Billboard25D.Archetype.HumanoidAsh,
                new Color(0.28f, 0.32f, 0.38f), new Color(0.75f, 0.22f, 0.24f), new Color(1f, 0.72f, 0.35f), new Vector2(1.7f, 2.2f));
            playerGo.AddComponent<WeaponPresenter>(); // 战损突击步枪：枪口焰 / 抛壳 / 弹道从 MuzzlePoint 出
            playerGo.AddComponent<RecoilShaker>(); // 后坐力挫动（连射/重击档，参数来自 combat.recoil；TODO(Antigravity) 可改挂枪口骨骼）

            var camGo = Camera.main.gameObject;
            camGo.transform.position = new Vector3(0f, 3.35f, -5.9f); // 贴地超低机位越肩（与 PortraitCameraRig.offset 一致，首帧不跳）
            var mainCam = camGo.GetComponent<Camera>();
            mainCam.backgroundColor = new Color(0.06f, 0.04f, 0.06f, 1f);
            if (camGo.GetComponent<AudioListener>() == null) camGo.AddComponent<AudioListener>();
            new GameObject("_Sfx").AddComponent<Sfx>();   // 战斗音效（程序合成占位音，Resources/Audio）
            SetRef(pa, "input", input);
            SetRef(pa, "cam", mainCam);

            // 镜头
            var rig = camGo.AddComponent<PortraitCameraRig>();
            SetRef(rig, "target", playerGo.transform);
            var rso = new SerializedObject(rig);
            rso.FindProperty("offset").vector3Value = new Vector3(0f, 3.3f, -5.9f);   // 镜头贴近小队、立绘同步缩 6%：屏上大小不变，脚降到约 82% 屏高（不压底部状态带）；   // 越肩略高机位微俯：小队占下半屏，地平线约 38% 屏高，中景敌群露在小队头顶之上
            rso.FindProperty("lookAheadDistance").floatValue = 18f;                   // 平视向纵深
            rso.FindProperty("lookAtHeight").floatValue = -0.5f;
            rso.ApplyModifiedPropertiesWithoutUndo();

            // 4. 两只随行伙伴：越肩横排站位（烬居中视觉核心，铁证左翼、泣环右翼，同依托前排掩体线）
            var c0 = MakeCompanion("Companion_Slot0_Ironjaw", 0, CompanionAgent.FormationSide.Left,
                "ironjaw", Billboard25D.Archetype.QuadrupedIronjaw,
                new Color(0.36f, 0.26f, 0.24f), new Color(0.78f, 0.28f, 0.16f), new Color(1f, 0.22f, 0.16f), new Vector2(2.1f, 1.65f));
            var c1 = MakeCompanion("Companion_Slot1_WeepingHalo", 1, CompanionAgent.FormationSide.Right,
                "weeping_halo", Billboard25D.Archetype.WingedSeraph,
                new Color(0.24f, 0.20f, 0.34f), new Color(0.68f, 0.32f, 0.96f), new Color(0.85f, 0.45f, 1f), new Vector2(2.2f, 2.5f));

            // 5. 绑定遭遇驱动器（由 WaveController 负责按 encounters.json 动态刷怪与重置，不再预置静态死怪）
            SetRef(encounterRunner, "player", pa);

            // 6. 构建正式 1080x1920 竖屏 uGUI 与预制体（含遭遇波次条与战斗结算面板）
            Directory.CreateDirectory(UiPrefabDir);
            var dmgPrefab = CreateFloatingDamagePrefab();
            BuildFormalVerticalUi(input, pa, new[] { c0, c1 }, encounterRunner, mainCam, dmgPrefab);

            // 7. 保留 DebugHud（默认关闭，需要调参时可在 _Game 上勾选启用）
            var debugHud = root.AddComponent<DebugHud>();
            SetRef(debugHud, "player", pa);
            SetRef(debugHud, "encounter", encounterRunner);
            var dso = new SerializedObject(debugHud);
            var arr = dso.FindProperty("companions");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = c0;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = c1;
            dso.ApplyModifiedPropertiesWithoutUndo();
            debugHud.enabled = false;

            // 8. 保存场景 & 尝试将编辑器 Game 视图切为 1080x1920 竖屏
            Directory.CreateDirectory("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            TrySetGameViewPortrait1080x1920();

            Debug.Log("[SOA] 1080x1920 竖屏 2.5D 战斗沙盒场景与 uGUI 预制体已生成：" + ScenePath);
        }

        // ======================= 2.5D 环境与双光源 =======================

        static void BuildEnvironmentAndDualLights()
        {
            var envRoot = new GameObject("_Environment_25D");

            // 地面：保留平面作为 3D 行进基准（怪物 / 角色站在 y=0，碰撞体供点击射线），但不再渲染灰地板 ——
            // 可见的地面与远景全部由 9:16 纵深战场底图（env_ruins_battleground）提供，透视由 BackdropFitter 对齐镜头地平线。
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_RustOverpass";
            ground.transform.SetParent(envRoot.transform, false);
            ground.transform.localScale = new Vector3(7f, 1f, 11f);
            ApplyRuinGroundMaterial(ground);
            ground.GetComponent<MeshRenderer>().enabled = false;

            // 9:16 战损废墟纵深底图（最底层 Background 排序层；原空旷方柱 / 天蓝渐变一并取消）
            var backdropSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Art/Sprites/Environment/env_ruins_battleground.png");
            if (backdropSprite != null)
            {
                var bdGo = new GameObject("Backdrop_RuinsBattleground");
                bdGo.transform.SetParent(envRoot.transform, false);
                var bdSr = bdGo.AddComponent<SpriteRenderer>();
                bdSr.sprite = backdropSprite;
                bdSr.sortingLayerName = "Background";
                bdSr.sortingOrder = -1000;
                bdGo.AddComponent<BackdropFitter>();
            }
            else
            {
                Debug.LogWarning("[SOA Sandbox] 缺少 Art/Sprites/Environment/env_ruins_battleground.png，远景保持镜头底色。");
            }
            // 战场氛围：漂浮火星 + 低浓度尘埃 + 远景火光呼吸（运行时生成，世界坐标静止）
            envRoot.AddComponent<BattlefieldAtmosphere>();

            // 暗黑雾效（降低密度并抬高雾色，让远处不再塌成纯黑，地面层次可读）
            // 远景交给底图自带的烟霾：关闭场景雾（雾会把 90m 外的底图整张刷灰），怪物走在画里的街道上不会发黑
            RenderSettings.fog = false;
            RenderSettings.fogColor = new Color(0.33f, 0.34f, 0.36f, 1f);   // 与底图远处烟霾同色，远处怪物融进画里而不是发黑
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.010f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.26f, 0.28f, 0.34f, 1f);     // 冷月天光
            RenderSettings.ambientEquatorColor = new Color(0.20f, 0.20f, 0.23f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.13f, 0.13f, 1f);  // 地面反照，保证脚下不黑死

            // 主光源：冷月光方向光（Moonlight Cold）
            var moon = Object.FindAnyObjectByType<Light>();
            if (moon == null)
            {
                var moonGo = new GameObject("Light_Moonlight_Cold");
                moon = moonGo.AddComponent<Light>();
                moon.type = LightType.Directional;
            }
            moon.name = "Light_Moonlight_Cold";
            moon.transform.SetParent(envRoot.transform, false);
            moon.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            moon.color = new Color(0.52f, 0.64f, 0.88f, 1f);
            moon.intensity = 1.35f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.70f; // 阴影清晰但不纯黑，脚底站位空间可读

            // 战斗沙盒不放安全屋篝火：原篝火（橙色自发光球 + 暖色点光，位于左前方 (-4.2, 0, -2.5)）会在左侧掩体与
            // 角色脚下留下一大块橙色色块。篝火只属于安全屋场景（CampfireFlicker 组件保留，供安全屋使用）。
        }

        // ======================= 2.5D 角色与怪物 =======================

        /// <summary>从战斗 HUD 移除一组元素：解除 CombatHudController 的字段布线并停用节点。</summary>
        /// <summary>把切角按钮换成圆形底 + 金属描边环（NIKKE 式圆键），点击区域与 Button 不变。</summary>
        static void MakeRoundButton(Button btn, Color ringColor)
        {
            var img = btn.GetComponent<Image>();
            ProceduralSpriteBinding.Bind(img, ProceduralSpriteKind.Circle, 256);
            img.type = Image.Type.Simple;
            img.color = new Color(0.10f, 0.09f, 0.08f, 0.88f);
            var ring = GothicUiTheme.CreatePanel("RoundRing", btn.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, ringColor);
            ProceduralSpriteBinding.Bind(ring, ProceduralSpriteKind.Ring, 256, thickness: 0.09f);
            ring.raycastTarget = false;
            ring.transform.SetSiblingIndex(0);
        }

        static void StripHud(SerializedObject hudSo, GameObject node, params string[] props)
        {
            foreach (var prop in props)
            {
                var p = hudSo.FindProperty(prop);
                if (p != null) p.objectReferenceValue = null;
            }
            if (node != null) node.SetActive(false);
        }

        static void SetArray(SerializedObject so, string prop, Object[] values)
        {
            var p = so.FindProperty(prop);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        // 越肩横排站位：烬居中，铁证 / 泣环分列左右，三人几乎齐平（NIKKE 式横排，允许轻微交叠）
        const float FlankOffsetX = 1.36f;  // 镜头拉近后两翼略收，铁证 / 泣环不被画面边缘切掉太多
        const float RightFlankExtraX = 0.09f; // 泣环（右翼）单独右移约 2% 屏宽（镜像朝左后从 7% 回收 5%）
        const float FlankOffsetZ = 1.3f;   // 前后错落：烬（z 0）前排突击，铁证 / 泣环后排两翼（各自躲在矮墩后）
        // 掩体在小队身后（+Z，小队与敌群之间）：NIKKE 式布局，角色在前景完整可见、背靠掩体朝纵深开火；
        // Cover 时下沉到墙顶线以下（从敌人视角缩回掩体后）。改回负值即恢复“前景掩体遮挡下半身”的旧布局。
        const float CoverLineZ = 2.0f;     // 拆分掩体整体在两翼队员身后（中块再前移 0.55m 到烬的右后方）
        const float CoverHeight = 0.95f;

        /// <summary>
        /// 横贯画面的连续掩体（混凝土墙 + 铁锈顶沿 + 两端沙袋），位于小队身后（小队与敌群之间，NIKKE 式）：
        /// 三名角色在前景完整可见、背靠掩体朝纵深开火；Cover 时立绘下沉到墙顶线以下（CoverLineFitter 按透视算出）。
        /// 不带碰撞体，不挡点击敌人的射线。
        /// 渲染层级（由深度自然保证）：远景 / 敌群 → 掩体（不透明）→ 角色（Alpha Clip，写深度，离镜头更近）→ 弹道 / 特效 → HUD。
        /// 掩体正面已换成分级立绘（CoverBarrierView 按 CoverTier 切换 完好/受损/濒破/碎裂）；灰墙占位块保留作深度遮挡基准。
        /// </summary>
        static void BuildCoverLine()
        {
            var root = new GameObject("_CoverLine_Foreground");
            float span = FlankOffsetX * 2f + 2.6f;                      // 覆盖三人 + 两侧余量
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "CoverWall";
            Object.DestroyImmediate(wall.GetComponent<Collider>());
            wall.transform.SetParent(root.transform, false);
            wall.transform.position = new Vector3(0f, CoverHeight * 0.5f, CoverLineZ);
            wall.transform.localScale = new Vector3(span, CoverHeight, 0.4f);
            ApplyLitColor(wall, new Color(0.24f, 0.22f, 0.21f, 1f), true, true);

            var lip = GameObject.CreatePrimitive(PrimitiveType.Cube);  // 顶沿：铁锈色压条，读得出“掩体线”
            lip.name = "CoverLip";
            Object.DestroyImmediate(lip.GetComponent<Collider>());
            lip.transform.SetParent(root.transform, false);
            lip.transform.position = new Vector3(0f, CoverHeight + 0.05f, CoverLineZ);
            lip.transform.localScale = new Vector3(span + 0.1f, 0.1f, 0.48f);
            ApplyLitColor(lip, new Color(0.42f, 0.24f, 0.16f, 1f), true, true);

            // 掩体耐久分级立绘（完好/受损/濒破/碎裂）：作为掩体可见正面，立在灰墙占位块之前（更靠镜头，自然盖住灰块），
            // 自带沙袋/碎石，故不再生成程序化沙袋球。灰墙占位块保留作深度遮挡与 CoverLineFitter 的蹲伏下沉基准。
            // TODO(Antigravity): 在 Unity 内微调立绘 pivot/缩放/Z 与遮挡（是否移除灰墙占位块），并接碎裂瞬间的碎块飞散表现。
            var intact = LoadBarrierSprite("cover_barrier_intact");
            if (intact != null)
            {
                // 拆分掩体（参考图）：左块（铁证身后）· 中前矮柱（烬右后方）· 右块（泣环身后），前后错落；
                // 三块共用同一套耐久分级立绘，由 CoverBarrierView 统一切图 / 受损抖动。全部在小队身后，深度测试保证人物压在掩体前。
                var barrierGo = new GameObject("CoverBarrierSprite");
                barrierGo.transform.SetParent(root.transform, false);
                // 掩体布局：每人一块，放在各自身前靠怪物一侧（“前”= 靠近怪物），按原图比例、不压扁：
                //   铁证（左）→ L 形断柱；泣环（右）→ 带钢筋断墙；烬（中，最靠玩家）→ 沙袋墙。
                //   人物压在自己的掩体前面，掩体从人物身后、两侧露出。
                var blocks = new[]
                {
                    new { name = "CoverBlock_Ironjaw",     art = "center", x = -FlankOffsetX - 0.52f, z = FlankOffsetZ + 0.6f, h = 2.54f, w = 1f },
                    new { name = "CoverBlock_Ash",         art = "right",  x = 0.05f,                z = 0.75f,               h = 1.97f, w = 0.49f },  // 宽度两次各收窄 30%（1 → 0.7 → 0.49）
                    new { name = "CoverBlock_WeepingHalo", art = "left",   x = FlankOffsetX + 0.24f, z = FlankOffsetZ + 0.6f, h = 1.97f, w = 1f },
                };
                var renderers = new SpriteRenderer[blocks.Length];
                for (int b = 0; b < blocks.Length; b++)
                {
                    var bgo = new GameObject(blocks[b].name);
                    bgo.transform.SetParent(barrierGo.transform, false);
                    var bsr = bgo.AddComponent<SpriteRenderer>();
                    bsr.sprite = intact;
                    bsr.sortingOrder = blocks[b].z < FlankOffsetZ ? 3 : 1;   // 靠镜头的矮掩体排在前（深度测试为主，排序只作兜底）
                    bsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    bsr.receiveShadows = false;
                    bgo.transform.position = new Vector3(blocks[b].x, 0f, blocks[b].z);   // 底部中心 pivot 立于地面；缩放由 CoverBarrierView 按块高度设定
                    renderers[b] = bsr;
                }
                var barrierView = barrierGo.AddComponent<CoverBarrierView>();
                barrierView.Configure(
                    renderers, intact,
                    LoadBarrierSprite("cover_barrier_damaged"),
                    LoadBarrierSprite("cover_barrier_critical"),
                    LoadBarrierSprite("cover_barrier_shattered"));
                string[] tierArt = { "intact", "damaged", "critical", "shattered" };
                var tierSprites = new Sprite[blocks.Length * 4];
                var heights = new float[blocks.Length];
                var widths = new float[blocks.Length];
                for (int b = 0; b < blocks.Length; b++)
                {
                    for (int t = 0; t < 4; t++)
                        tierSprites[b * 4 + t] = LoadBarrierSprite($"cover_{blocks[b].art}_{tierArt[t]}");
                    heights[b] = blocks[b].h;
                    widths[b] = blocks[b].w;
                }
                barrierView.SetBlockArt(tierSprites, heights, widths);
                // 有掩体立绘时隐藏灰墙占位块与铁锈顶沿（只留节点作尺寸基准）：
                // 顶沿是铁锈橙色、比立绘宽一截，会从立绘上沿和两端露出成“橙色残留色块”。
                // 掩体在小队身后，不再需要灰墙做深度遮挡。
                wall.GetComponent<MeshRenderer>().enabled = false;
                lip.GetComponent<MeshRenderer>().enabled = false;
            }
            else
            {
                Debug.LogWarning("[SOA Sandbox] 掩体分级立绘缺失（Art/Sprites/Environment/cover_barrier_*.png），本次仅用灰墙占位块。");
            }

            // 防穿帮：运行时按镜头透视把墙顶对齐到小队膝盖～大腿中段，并回传 Cover 下沉深度；同时校验渲染层级
            root.AddComponent<CoverLineFitter>().Configure(CoverHeight + 0.1f, CoverLineZ);
        }

        /// <summary>从 Art/Sprites/Environment 加载掩体分级立绘（Editor 内按资源路径）。</summary>
        static Sprite LoadBarrierSprite(string fileName)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Project/Art/Sprites/Environment/{fileName}.png");
        }

        static CompanionAgent MakeCompanion(string name, int slot, CompanionAgent.FormationSide side,
            string spriteId, Billboard25D.Archetype arch, Color body, Color accent, Color eye, Vector2 size)
        {
            var go = new GameObject(name);
            float flankX = FlankOffsetX + (side == CompanionAgent.FormationSide.Right ? RightFlankExtraX : 0f);
            go.transform.position = new Vector3((int)side * flankX, 0f, FlankOffsetZ);
            AttachBillboard(go.transform, spriteId, ActorFaction.Companion, arch, body, accent, eye, size);

            var agent = go.AddComponent<CompanionAgent>();
            go.AddComponent<WeaponPresenter>(); // 铁证：挥砸 + 贴地冲击波；泣环：空手挥掷 + 独立回旋环刃
            go.AddComponent<RecoilShaker>(); // 伙伴单武器各自挫动：环刃=连射档，战锤=重击档（combat.recoil；Full Burst 一律 heavy）
            var so = new SerializedObject(agent);
            so.FindProperty("activeSlotIndex").intValue = slot;
            so.FindProperty("side").enumValueIndex = side == CompanionAgent.FormationSide.Left ? 0 : 1;
            so.FindProperty("formationOffset").vector2Value = new Vector2(flankX, FlankOffsetZ); // 两翼在主角后方，前后错落
            so.ApplyModifiedPropertiesWithoutUndo();
            return agent;
        }

        /// <summary>
        /// 挂 2.5D 立绘表现：BillboardSpriteView（竖直 Y 轴朝向 + 后仰 15° + 脚底投影 / 阵营底圈 + 头手脚分部位动效）。
        /// 有立绘时按 art.json 的 rig.worldHeight 取尺寸；size / 颜色只用于缺图时的回退剪影。
        /// </summary>
        static BillboardSpriteView AttachBillboard(Transform parent, string spriteId, ActorFaction faction,
            Billboard25D.Archetype arch, Color body, Color accent, Color eye, Vector2 size)
        {
            var holder = new GameObject("Visual_25D");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = Vector3.zero;
            var view = holder.AddComponent<BillboardSpriteView>();
            var so = new SerializedObject(view);
            so.FindProperty("artKey").stringValue = spriteId;
            so.FindProperty("faction").enumValueIndex = (int)faction;
            so.FindProperty("fallbackArchetype").enumValueIndex = (int)arch;
            so.FindProperty("fallbackBody").colorValue = body;
            so.FindProperty("fallbackAccent").colorValue = accent;
            so.FindProperty("fallbackEye").colorValue = eye;
            so.FindProperty("defaultHeight").floatValue = size.y;
            so.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        // ======================= 正式 1080x1920 竖屏 uGUI =======================

        static FloatingDamageText CreateFloatingDamagePrefab()
        {
            var go = new GameObject("FloatingDamageText", typeof(RectTransform), typeof(Text), typeof(Outline), typeof(FloatingDamageText));
            var txt = go.GetComponent<Text>();
            txt.font = GothicUiTheme.GetDefaultFont();
            txt.fontSize = 34;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            var ol = go.GetComponent<Outline>();
            ol.effectColor = new Color(0.04f, 0.02f, 0.02f, 0.95f);
            ol.effectDistance = new Vector2(2f, -2f);
            var fdt = go.GetComponent<FloatingDamageText>();
            SetRef(fdt, "label", txt);

            var prefabGo = PrefabUtility.SaveAsPrefabAsset(go, DamageTextPrefabPath);
            Object.DestroyImmediate(go);
            return prefabGo != null ? prefabGo.GetComponent<FloatingDamageText>() : null;
        }

        static void BuildFormalVerticalUi(OneThumbInput input, PlayerActor player, CompanionAgent[] companions, EncounterRunner encounterRunner, Camera cam, FloatingDamageText dmgPrefab)
        {
            // EventSystem
            if (Object.FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                es.transform.position = Vector3.zero;
            }

            // Canvas (1080x1920, Scale With Screen Size, Match = 0.5)
            var canvasGo = new GameObject("CombatHudCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;   // 竖屏按宽匹配：19.5:9 等细长屏横向仍是 1080 单位，左下状态带不会和右下拇指键重叠（SafeAreaRoot 运行时按屏幕比例再校正）
            canvasGo.AddComponent<HudSkin>();    // Kenney 换皮：面板雕花边框 + 深色圆键与图标水印 + FULL BURST 高光环
            canvasGo.AddComponent<HudJuice>();   // 底部 HUD 动效：掉血闪白 / 低血呼吸 / 掩体碎格 / FULL BURST 充满弹跳与光晕
            canvasGo.AddComponent<SafeAreaRoot>();
            canvasGo.AddComponent<BurstCutInPresenter>();   // FULL BURST 三人半身特写斜切演出   // 刘海 / 打孔前摄 / 手势条安全区

            var hud = canvasGo.AddComponent<CombatHudController>();
            var safehouse = canvasGo.AddComponent<SafehousePanelController>();
            var settlement = canvasGo.AddComponent<BattleSettlementPanelController>();
            var dmgSpawner = canvasGo.AddComponent<DamageNumberSpawner>();
            SetRef(encounterRunner, "settlementPanel", settlement);

            // 0. 伤害飘字层 + 弱点预警屏幕脉冲层
            var dmgLayer = GothicUiTheme.CreateRect("DamagePopupLayer", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            SetRef(dmgSpawner, "container", dmgLayer);
            SetRef(dmgSpawner, "prefab", dmgPrefab);
            SetRef(dmgSpawner, "worldCamera", cam);

            var wpPulse = GothicUiTheme.CreatePanel("WeakPointPulseOverlay", canvasGo.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                new Color(0.95f, 0.12f, 0.14f, 0f));
            wpPulse.raycastTarget = false;

            // 1. UI-01 左上角：主角【烬 / Ash】头像框 + HP + Sanity + 侵蚀段
            var vitalsPanel = GothicUiTheme.CreatePanel("UI01_VitalsSanity", canvasGo.transform,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f, -182f), new Vector2(540f, 168f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder); // 波次条（到 y −164）之下，留 18px 间距；精简模式运行时收成 372×108
            GothicUiTheme.ApplyEtchedFrame(vitalsPanel);

            var portraitFrame = GothicUiTheme.CreatePanel("AshPortraitFrame", vitalsPanel.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(132f, 132f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim);
            GothicUiTheme.CreateText("AshName", portraitFrame.transform, "烬\nASH", 28, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            // HP Bar（底层缓冲残影条 → 赤红血条 → 文字）
            var hpBg = GothicUiTheme.CreatePanel("HpBarBg", vitalsPanel.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(160f, -20f), new Vector2(-176f, 44f), GothicUiTheme.PanelBg, GothicUiTheme.IronBorder);
            GothicUiTheme.ApplyEtchedFrame(hpBg);
            var hpBuffer = GothicUiTheme.CreatePanel("HpBufferFill", hpBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.HpBuffer);
            hpBuffer.type = Image.Type.Filled;
            hpBuffer.fillMethod = Image.FillMethod.Horizontal;
            hpBuffer.raycastTarget = false;
            GothicUiTheme.ApplyBarFill(hpBuffer);
            var hpFill = GothicUiTheme.CreatePanel("HpFill", hpBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.HpCrimson);
            hpFill.type = Image.Type.Filled;
            hpFill.fillMethod = Image.FillMethod.Horizontal;
            GothicUiTheme.ApplyBarFill(hpFill);
            hpBuffer.rectTransform.SetAsFirstSibling(); // 缓冲残影位于血条下层
            var hpText = GothicUiTheme.CreateText("HpText", hpBg.transform, "HP: 100% / 1200", 24, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            // Sanity Bar + Corrosion Penalty Overlay
            var sanBg = GothicUiTheme.CreatePanel("SanityBarBg", vitalsPanel.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(160f, -74f), new Vector2(-176f, 38f), GothicUiTheme.PanelBg, GothicUiTheme.IronBorder);
            GothicUiTheme.ApplyEtchedFrame(sanBg);
            var sanFill = GothicUiTheme.CreatePanel("SanityFill", sanBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.SanityCyan);
            sanFill.type = Image.Type.Filled;
            sanFill.fillMethod = Image.FillMethod.Horizontal;
            GothicUiTheme.ApplyBarFill(sanFill);
            var sanPenalty = GothicUiTheme.CreatePanel("SanityPenaltyOverlay", sanBg.transform,
                new Vector2(1f, 0f), Vector2.one, new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.CorrosionPurple);
            var sanText = GothicUiTheme.CreateText("SanityText", sanBg.transform, "SAN: 100 / 100", 22, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            var corrBadge = GothicUiTheme.CreatePanel("CorruptionBadge", vitalsPanel.transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(160f, 14f), new Vector2(180f, 32f), GothicUiTheme.CardBg, GothicUiTheme.CorrosionPurple);
            var corrText = GothicUiTheme.CreateText("CorruptionText", corrBadge.transform, "侵蚀 Lv.0", 19, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            // 2. UI-02 右上角：魂质 / 变异提取物计数器 + 安全屋按钮
            var currPanel = GothicUiTheme.CreatePanel("UI02_CurrencyAndCamp", canvasGo.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-28f, -44f), new Vector2(360f, 168f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder);
            GothicUiTheme.ApplyEtchedFrame(currPanel);

            var soulLabel = GothicUiTheme.CreateText("SoulHeader", currPanel.transform, "魂质", 18, TextAnchor.UpperRight, GothicUiTheme.MutedText, true);
            soulLabel.rectTransform.offsetMin = new Vector2(16f, 118f);
            soulLabel.rectTransform.offsetMax = new Vector2(-18f, -10f);
            var soulVal = GothicUiTheme.CreateText("SoulValue", currPanel.transform, "1,420", 34, TextAnchor.UpperRight, GothicUiTheme.GoldTrim, true);
            soulVal.rectTransform.offsetMin = new Vector2(16f, 82f);
            soulVal.rectTransform.offsetMax = new Vector2(-18f, -32f);

            var extLabel = GothicUiTheme.CreateText("ExtractHeader", currPanel.transform, "变异提取物", 17, TextAnchor.MiddleLeft, GothicUiTheme.MutedText, true);
            extLabel.rectTransform.offsetMin = new Vector2(16f, 54f);
            extLabel.rectTransform.offsetMax = new Vector2(-90f, -86f);
            var extVal = GothicUiTheme.CreateText("ExtractValue", currPanel.transform, "12", 24, TextAnchor.MiddleRight, GothicUiTheme.BoneText, true);
            extVal.rectTransform.offsetMin = new Vector2(200f, 54f);
            extVal.rectTransform.offsetMax = new Vector2(-18f, -86f);

            var safehouseBtn = GothicUiTheme.CreateButton("Btn_SafehouseToggle", currPanel.transform, "安全屋 · 编队 / 吞噬", 21,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(-24f, 44f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);

            // 3. 顶部中央：序章五阶段横幅
            var prologuePanel = GothicUiTheme.CreatePanel("Top_PrologueBanner", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -216f), new Vector2(1024f, 86f), GothicUiTheme.ObsidianBg, GothicUiTheme.GoldTrim);
            var prologueTitle = GothicUiTheme.CreateText("PrologueTitle", prologuePanel.transform, "序章 I · 绝望逃亡", 24, TextAnchor.UpperLeft, GothicUiTheme.GoldTrim, true);
            prologueTitle.rectTransform.offsetMin = new Vector2(20f, 40f);
            prologueTitle.rectTransform.offsetMax = new Vector2(-210f, -10f);
            var prologueSub = GothicUiTheme.CreateText("PrologueSub", prologuePanel.transform, "逃亡 → 铁证伏击 → 荒野救援 → 爆裂连携 → 加油站营地", 15, TextAnchor.LowerLeft, GothicUiTheme.MutedText, false);
            prologueSub.rectTransform.offsetMin = new Vector2(20f, 10f);
            prologueSub.rectTransform.offsetMax = new Vector2(-210f, -44f);
            var prologueNextBtn = GothicUiTheme.CreateButton("Btn_AdvancePrologue", prologuePanel.transform, "推进序章 ▸", 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-14f, 0f), new Vector2(180f, 52f), GothicUiTheme.CardBg, GothicUiTheme.GoldTrim, out _);

            // 3.5 顶部遭遇与波次进度条（含撤退按钮）
            var encBar = GothicUiTheme.CreatePanel("Top_EncounterWaveBar", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -22f), new Vector2(400f, 40f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder); // 顶部居中紧凑条带：无首领时贴顶，首领血条出现时由 HUD 平滑让到血条下方（-116）
            GothicUiTheme.ApplyEtchedFrame(encBar);
            var encNameTxt = GothicUiTheme.CreateText("EncounterName", encBar.transform, "一区·锈蚀高架", 22, TextAnchor.MiddleLeft, GothicUiTheme.GoldTrim, true);
            encNameTxt.rectTransform.offsetMin = new Vector2(20f, 6f);
            encNameTxt.rectTransform.offsetMax = new Vector2(-600f, -6f);
            var waveProgTxt = GothicUiTheme.CreateText("WaveProgress", encBar.transform, "WAVE 1/3  ·  剩余 4", 20, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);
            waveProgTxt.rectTransform.offsetMin = new Vector2(12f, 6f);
            waveProgTxt.rectTransform.offsetMax = new Vector2(-12f, -6f);
            var retreatBtn = GothicUiTheme.CreateButton("Btn_Retreat", encBar.transform, "撤退", 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-14f, 0f), new Vector2(148f, 46f), GothicUiTheme.CardBg, GothicUiTheme.WarningAmber, out _);

            // 3.6 遗骸行囊待取回提示条（PendingCorpseBag）
            var corpseBanner = GothicUiTheme.CreatePanel("Top_CorpseBagBanner", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -388f), new Vector2(1024f, 62f), GothicUiTheme.ObsidianBg, GothicUiTheme.WarningAmber);
            var corpseBannerTxt = GothicUiTheme.CreateText("CorpseBagText", corpseBanner.transform, "⚠ 遗骸行囊待取回", 20, TextAnchor.MiddleLeft, GothicUiTheme.WarningAmber, true);
            corpseBannerTxt.rectTransform.offsetMin = new Vector2(20f, 6f);
            corpseBannerTxt.rectTransform.offsetMax = new Vector2(-210f, -6f);
            var corpseReclaimBtn = GothicUiTheme.CreateButton("Btn_ReclaimCorpseHud", corpseBanner.transform, "取回遗物", 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-14f, 0f), new Vector2(168f, 42f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);
            corpseBanner.gameObject.SetActive(false);

            // 4. UI-03 中央区域：弱点锁定准星（TARGET_CRITICAL）
            var reticleRoot = GothicUiTheme.CreateRect("UI03_WeakPointReticle", canvasGo.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(150f, 150f)); // 220 过大会整个盖住怪物与飘字
            var reticleHitImg = reticleRoot.gameObject.AddComponent<Image>();
            reticleHitImg.color = new Color(1f, 1f, 1f, 0f); // 只做点击热区，不可见
            var reticleBtn = reticleRoot.gameObject.AddComponent<Button>();
            reticleBtn.targetGraphic = reticleHitImg;

            var reticleRing = GothicUiTheme.CreatePanel("ReticleRing", reticleRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                new Color(1f, 0.24f, 0.20f, 0.85f));
            ProceduralSpriteBinding.Bind(reticleRing, ProceduralSpriteKind.GothicReticle, 512); // 缺 Sprite 会变成红色实心方块
            reticleRing.raycastTarget = false;

            var reticleLbl = GothicUiTheme.CreateText("CritLabel", reticleRoot, "弱点锁定 ×3.0", 22, TextAnchor.LowerCenter, new Color(1f, 0.3f, 0.22f, 1f), true);
            reticleLbl.fontSize = 18;
            reticleLbl.rectTransform.anchoredPosition = new Vector2(0f, -96f);

            // 5. UI-04 / UI-05 左下角：哨音指令 + 一键蹲伏（Cover）+ 准星偏转摇杆
            var whistleBtn = GothicUiTheme.CreateButton("UI04_WhistleBtn", canvasGo.transform, "哨音\n(战术指令)", 22,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(44f, 340f), new Vector2(170f, 84f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out var whistleLbl);

            // 蹲伏键已与射击键合并成一个切换键（射击 FIRE ↔ 蹲伏 COVER，默认自动攻击），不再单独生成 UI05_CoverBtn。
            Button coverBtn = null;
            Image coverOverlay = null;

            var stickOuter = GothicUiTheme.CreatePanel("UI05_VirtualJoystick", canvasGo.transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(48f, 64f), new Vector2(248f, 248f), new Color(0.12f, 0.11f, 0.11f, 0.80f), GothicUiTheme.IronBorder);
            // 深色圆盘底座。程序化 Sprite 不是资源文件，场景保存后引用会丢，必须用 Binding 在运行时补回，否则会退化成灰底方框
            ProceduralSpriteBinding.Bind(stickOuter, ProceduralSpriteKind.Circle, 512);
            var stickDial = GothicUiTheme.CreatePanel("JoystickDial", stickOuter.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.MetalEdge);
            ProceduralSpriteBinding.Bind(stickDial, ProceduralSpriteKind.JoystickDial, 512); // 外圈刻度 + 内侧暗纹
            stickDial.raycastTarget = false;
            var stickKnob = GothicUiTheme.CreatePanel("JoystickKnob", stickOuter.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(96f, 96f), GothicUiTheme.GoldTrim);
            ProceduralSpriteBinding.Bind(stickKnob, ProceduralSpriteKind.Circle, 256); // 摇杆中心圆头
            stickKnob.raycastTarget = false;
            var joyWidget = stickOuter.gameObject.AddComponent<VirtualJoystickWidget>();
            SetRef(joyWidget, "inputTarget", input);
            SetRef(joyWidget, "outerRing", stickOuter.rectTransform);
            SetRef(joyWidget, "knob", stickKnob.rectTransform);

            // 6. UI-06 / UI-07 右下角：普攻按钮 + Burst 连携大招键（I/II/III → Full Burst）+ 2 个随行伙伴自动招式监视槽（不可点击）
            var fireBtn = GothicUiTheme.CreateButton("Btn_BasicAttack", canvasGo.transform, "射击\nFIRE", 24,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-53f, 54f), new Vector2(200f, 200f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out var fireLbl); // 最右下角：大拇指自然落点
            MakeRoundButton(fireBtn, GothicUiTheme.GoldTrim);
            // 射击 / 蹲伏合一键：默认自动攻击（射击 FIRE），点一下全队蹲回掩体（蹲伏 COVER），再点起身继续射击
            var fireOverlay = GothicUiTheme.CreatePanel("AimStateOverlay", fireBtn.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(176f, 176f), new Color(0f, 0f, 0f, 0f));
            ProceduralSpriteBinding.Bind(fireOverlay, ProceduralSpriteKind.Circle, 256);
            fireOverlay.raycastTarget = false;
            fireOverlay.transform.SetSiblingIndex(1);
            fireLbl.fontSize = 34;
            fireBtn.gameObject.AddComponent<HoldToAimButton>().Configure(player, fireLbl, fireOverlay);

            var burstBase = GothicUiTheme.CreatePanel("UI07_BurstButton", canvasGo.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-65f, 294f), new Vector2(176f, 176f), GothicUiTheme.ObsidianBg, GothicUiTheme.FusionAmber); // 右下圆键上方：FULL BURST 单键（全队三段齐发）
            var burstFill = GothicUiTheme.CreatePanel("BurstGaugeFill", burstBase.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10f, -10f), GothicUiTheme.FusionAmber);
            ProceduralSpriteBinding.Bind(burstBase, ProceduralSpriteKind.Circle, 512);
            burstBase.color = new Color(0.07f, 0.05f, 0.05f, 0.9f);
            // 充能显示为一圈发光环（参考图），不再是整块实心橙色扇形
            ProceduralSpriteBinding.Bind(burstFill, ProceduralSpriteKind.Ring, 512, thickness: 0.13f);
            burstFill.type = Image.Type.Filled;
            burstFill.fillMethod = Image.FillMethod.Radial360;
            burstFill.raycastTarget = false;
            var burstRing = GothicUiTheme.CreatePanel("BurstRing", burstBase.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.GoldTrim);
            ProceduralSpriteBinding.Bind(burstRing, ProceduralSpriteKind.Ring, 512, thickness: 0.14f);
            burstRing.raycastTarget = false;
            var burstBtn = burstBase.gameObject.AddComponent<Button>();
            burstBtn.targetGraphic = burstBase;
            var burstColors = burstBtn.colors;
            burstColors.highlightedColor = new Color(1.12f, 1.08f, 1.0f, 1f);
            burstColors.pressedColor = new Color(0.82f, 0.78f, 0.74f, 1f);
            burstColors.fadeDuration = 0.08f;
            burstBtn.colors = burstColors;
            burstBase.gameObject.AddComponent<UiButtonPress>(); // Burst 键走统一按压反馈
            var burstLbl = GothicUiTheme.CreateText("BurstStageLabel", burstBase.transform, "BURST\n0%", 26, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            // 2 个随行伙伴自动招式监视槽（EQUIPPED AUTO-SKILLS，纯展示不可点击）
            var autoMonitorRoot = GothicUiTheme.CreateRect("UI06_EquippedAutoSkillsMonitor", canvasGo.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-286f, 68f), new Vector2(340f, 212f));
            var monitorCg = autoMonitorRoot.gameObject.AddComponent<CanvasGroup>();
            monitorCg.interactable = false;
            monitorCg.blocksRaycasts = false;

            var monitorHeader = GothicUiTheme.CreateText("AutoSkillsTag", autoMonitorRoot, "自动招式 · AI", 16, TextAnchor.UpperRight, GothicUiTheme.MutedText, true);
            monitorHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            monitorHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            monitorHeader.rectTransform.pivot = new Vector2(1f, 1f);
            monitorHeader.rectTransform.anchoredPosition = new Vector2(0f, 0f);
            monitorHeader.rectTransform.sizeDelta = new Vector2(0f, 24f);

            var monitorSlots = new CombatHudController.AutoSkillMonitorSlot[2];
            for (int i = 0; i < 2; i++)
            {
                var card = GothicUiTheme.CreatePanel($"AutoSkillMonitor_{i}", autoMonitorRoot,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -28f - i * 92f), new Vector2(0f, 82f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder);
                var cdFill = GothicUiTheme.CreatePanel("CdFill", card.transform,
                    Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.02f, 0.04f, 0.65f));
                cdFill.type = Image.Type.Filled;
                cdFill.fillMethod = Image.FillMethod.Horizontal;
                cdFill.raycastTarget = false;
                var borderGlow = card;

                var titleTxt = GothicUiTheme.CreateText("Title", card.transform, $"随行伙伴 {i + 1} 自动招式", 20, TextAnchor.UpperLeft, GothicUiTheme.BoneText, true);
                titleTxt.rectTransform.offsetMin = new Vector2(14f, 38f);
                titleTxt.rectTransform.offsetMax = new Vector2(-14f, -8f);
                var statusTxt = GothicUiTheme.CreateText("Status", card.transform, "READY", 18, TextAnchor.LowerRight, GothicUiTheme.ReadyGreen, true);
                statusTxt.rectTransform.offsetMin = new Vector2(14f, 8f);
                statusTxt.rectTransform.offsetMax = new Vector2(-14f, -42f);

                monitorSlots[i] = new CombatHudController.AutoSkillMonitorSlot
                {
                    root = card.gameObject,
                    titleText = titleTxt,
                    statusText = statusTxt,
                    cooldownFill = cdFill,
                    borderGlow = borderGlow
                };
            }

            // 7. 事件提示条（Toast，紧凑切角战术提示条，宽度收窄，弱点暴露等短促收起）
            var toastImg = GothicUiTheme.CreatePanel("EventToastBanner", canvasGo.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(-110f, 400f), new Vector2(600f, 48f), GothicUiTheme.ObsidianBg, GothicUiTheme.GoldTrim); // 下方状态带之上、角色脚下空地：不再压住首领头胸 / 弱点
            GothicUiTheme.ApplyEtchedFrame(toastImg); // 锐角切边 + 金属描边的战术提示条质感
            var toastTxt = GothicUiTheme.CreateText("ToastText", toastImg.transform, "", 22, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);

            // 7.3 首领 / 精英敌人血条（上半屏纵深威胁，默认隐藏）
            var bossBar = GothicUiTheme.CreatePanel("Top_BossHpBar", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -14f), new Vector2(860f, 100f), new Color(0f, 0f, 0f, 0f)); // 顶部居中（参考图）：根节点全透明、无描边——
            // 半透明底 + Outline 会把整块底板再描一层红色副本，看起来就是一大块红框
            var bossName = GothicUiTheme.CreateText("BossName", bossBar.transform, "BOSS:", 34, TextAnchor.UpperCenter, new Color(1f, 0.38f, 0.32f, 1f), true);
            bossName.rectTransform.offsetMin = new Vector2(16f, 50f);
            bossName.rectTransform.offsetMax = new Vector2(-16f, 0f);
            bossName.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            // 名字两侧的细红装饰线
            for (int side = -1; side <= 1; side += 2)
            {
                var line = GothicUiTheme.CreatePanel(side < 0 ? "BossDecoL" : "BossDecoR", bossBar.transform,
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f),
                    new Vector2(side * 330f, -26f), new Vector2(150f, 3f), new Color(0.85f, 0.2f, 0.18f, 0.85f));
                line.raycastTarget = false;
                var chev = GothicUiTheme.CreateText(side < 0 ? "BossChevL" : "BossChevR", bossBar.transform, side < 0 ? "‹" : "›", 44,
                    TextAnchor.MiddleCenter, new Color(0.9f, 0.22f, 0.2f, 0.95f), true);
                chev.rectTransform.anchorMin = chev.rectTransform.anchorMax = new Vector2(0.5f, 0f);
                chev.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                chev.rectTransform.anchoredPosition = new Vector2(side * 405f, 26f);
                chev.rectTransform.sizeDelta = new Vector2(40f, 50f);
            }
            var bossHpBg = GothicUiTheme.CreatePanel("BossHpBg", bossBar.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(740f, 32f), new Color(0.06f, 0.03f, 0.03f, 0.95f));
            GothicUiTheme.ApplyEtchedFrame(bossHpBg);
            var bossFill = GothicUiTheme.CreatePanel("BossHpFill", bossHpBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-8f, -8f), GothicUiTheme.ErrorCrimson);
            bossFill.type = Image.Type.Filled;
            bossFill.fillMethod = Image.FillMethod.Horizontal;
            GothicUiTheme.ApplyBarFill(bossFill);
            bossBar.gameObject.SetActive(false);

            // 7.4 底部宽幅战术状态带（参考图）：深色金属面板 + 橙 / 深灰装甲线，左下至中下横向铺开（x 39～769，y 22～244），
            //     上层“队伍总血量 HP: 1104 / 1200”+ 橙红血条，下层“掩体耐久 COVER [完好]: 247 / 300”+ 20 格青色分段条。
            //     右侧留给 FULL BURST（x 839 起）与射击 / 蹲伏键（x 827 起），不重叠。
            var band = GothicUiTheme.CreatePanel("Bottom_StatusBand", canvasGo.transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(39f, 163f), new Vector2(730f, 222f), new Color(0.06f, 0.055f, 0.06f, 0.94f));   // 垂直居中对齐右侧两颗圆键的中间（射击键顶 254 / FULL BURST 键底 294 → 中线 274）
            GothicUiTheme.ApplyEtchedFrame(band);
            band.color = new Color(0.62f, 0.6f, 0.6f, 0.96f);
            var bandTopLine = GothicUiTheme.CreatePanel("ArmorLineTop", band.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(-60f, 4f), new Color(0.95f, 0.45f, 0.12f, 0.95f));
            bandTopLine.raycastTarget = false;
            var hpSection = GothicUiTheme.CreatePanel("HpSection", band.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(-24f, 94f), new Color(0.22f, 0.07f, 0.05f, 0.85f));
            hpSection.raycastTarget = false;
            var coverSection = GothicUiTheme.CreatePanel("CoverSection", band.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(-24f, 98f), new Color(0.04f, 0.12f, 0.16f, 0.85f));
            coverSection.raycastTarget = false;

            // 上层：队伍总血量
            var teamHpBg = GothicUiTheme.CreatePanel("Mid_TeamHpBar", hpSection.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(-28f, 34f), new Color(0.05f, 0.03f, 0.03f, 0.98f));
            var teamHpBuffer = GothicUiTheme.CreatePanel("HpBufferFill", teamHpBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-6f, -6f), GothicUiTheme.HpBuffer);
            teamHpBuffer.type = Image.Type.Filled;
            teamHpBuffer.fillMethod = Image.FillMethod.Horizontal;
            teamHpBuffer.raycastTarget = false;
            GothicUiTheme.ApplyBarFill(teamHpBuffer);
            var teamHpFill = GothicUiTheme.CreatePanel("HpFill", teamHpBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-6f, -6f), new Color(0.96f, 0.32f, 0.16f, 1f));
            teamHpFill.type = Image.Type.Filled;
            teamHpFill.fillMethod = Image.FillMethod.Horizontal;
            GothicUiTheme.ApplyBarFill(teamHpFill);
            var teamHpText = GothicUiTheme.CreateText("HpText", hpSection.transform, "队伍总血量 HP: 1200 / 1200", 30, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);
            teamHpText.rectTransform.anchorMin = new Vector2(0f, 1f);
            teamHpText.rectTransform.anchorMax = new Vector2(1f, 1f);
            teamHpText.rectTransform.pivot = new Vector2(0.5f, 1f);
            teamHpText.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            teamHpText.rectTransform.sizeDelta = new Vector2(0f, 42f);
            teamHpText.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.9f);

            // 下层：掩体耐久（20 格青色分段条）
            var coverBar = GothicUiTheme.CreatePanel("Mid_CoverDurabilityBar", coverSection.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(-28f, 34f), new Color(0.02f, 0.04f, 0.05f, 0.98f));
            var coverFill = GothicUiTheme.CreatePanel("CoverFill", coverBar.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(-6f, -6f), GothicUiTheme.SanityCyan);
            coverFill.type = Image.Type.Filled;
            coverFill.fillMethod = Image.FillMethod.Horizontal;
            GothicUiTheme.ApplyBarFill(coverFill);
            for (int seg = 1; seg < 20; seg++)
            {
                var tick = GothicUiTheme.CreatePanel($"CoverTick_{seg}", coverBar.transform,
                    new Vector2(seg / 20f, 0f), new Vector2(seg / 20f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(5f, 0f),
                    new Color(0.02f, 0.04f, 0.05f, 1f));
                tick.raycastTarget = false;
            }
            var coverLbl = GothicUiTheme.CreateText("CoverLabel", coverSection.transform, "掩体耐久 COVER [完好]: 300 / 300", 28, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);
            coverLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            coverLbl.rectTransform.anchorMax = new Vector2(1f, 1f);
            coverLbl.rectTransform.pivot = new Vector2(0.5f, 1f);
            coverLbl.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            coverLbl.rectTransform.sizeDelta = new Vector2(0f, 42f);
            coverLbl.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.9f);

            // 7.6 Burst 分阶指示灯 I/II/III（Burst 按钮上方）+ Full Burst 增伤横幅（默认隐藏）
            var burstPips = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var pip = GothicUiTheme.CreatePanel($"BurstPip_{i}", canvasGo.transform,
                    new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                    new Vector2(-190f + i * 46f, 300f), new Vector2(36f, 36f), GothicUiTheme.IronBorder, GothicUiTheme.GoldTrim);
                var pipRt = pip.rectTransform; // 移到掩体条上方居中
                pipRt.anchorMin = pipRt.anchorMax = new Vector2(0f, 0f);
                pipRt.pivot = new Vector2(0.5f, 0.5f);
                // 右下圆形簇（对标参考图）：I 在射击键左下，II / III 沿左侧竖排，FULL BURST 大圆在右下
                Vector2[] pipCenters = { new Vector2(826f, 352f), new Vector2(726f, 236f), new Vector2(726f, 104f) };
                pipRt.anchoredPosition = pipCenters[i];
                pipRt.sizeDelta = new Vector2(112f, 112f);
                ProceduralSpriteBinding.Bind(pip, ProceduralSpriteKind.Circle, 128);
                pip.raycastTarget = false;
                string[] pipOwner = { "铁证", "泣环", "烬" };
                GothicUiTheme.CreateText($"PipLbl_{i}", pip.transform, $"BURST {(i == 0 ? "I" : i == 1 ? "II" : "III")}\n{pipOwner[i]}", 18, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);
                var pipRing = GothicUiTheme.CreatePanel($"PipRing_{i}", pip.transform,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.FusionAmber);
                ProceduralSpriteBinding.Bind(pipRing, ProceduralSpriteKind.Ring, 256, thickness: 0.08f);
                pipRing.raycastTarget = false;
                burstPips[i] = pip;
                pip.gameObject.SetActive(false);   // 单键 FULL BURST：不再显示 BURST I/II/III 分阶按钮
            }
            // 7.7 底部三角色头像状态槽 = 分阶 Burst 按钮（NIKKE 式）：按场上站位排列 —— 左 铁证(I) · 中 烬(III) · 右 泣环(II)
            //     每张卡：圆形头像（从正式立绘截头部）+ Burst 充能环 + 名字 / 阶位 + HP 条 + 底部就绪条；点卡片 = 该角色接力触发 Burst。
            var burstOwnerBtns = new Button[3];
            var burstOwnerLbls = new Text[3];
            var burstOwnerBars = new Image[3];
            var burstOwnerPortraits = new Image[3];
            var burstOwnerRings = new Image[3];
            var burstOwnerHp = new Image[3];
            string[] defaultOwnerNames = { "铁证", "泣环", "烬" };
            float[] cardX = { 39f, 236f, 433f };   // 下标 = 阶位 I / II / III：左下一排（铁证 · 泣环 · 烬，对标参考图）
            for (int i = 0; i < 3; i++)
            {
                string roman = i == 0 ? "I" : i == 1 ? "II" : "III";
                var ob = GothicUiTheme.CreateButton($"UI08_SquadCard_{roman}", canvasGo.transform,
                    $"{defaultOwnerNames[i]} · BURST {roman}", 18,
                    new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(cardX[i], 56f), new Vector2(178f, 236f), GothicUiTheme.CardBg, GothicUiTheme.GoldTrim, out var obLbl);
                // 参考图卡片：上方方形立绘头像铺满，底部【名字】压在头像上，下方青色 HP 条 + 橙色 Burst 充能条，顶部一条状态色带
                var portraitBox = GothicUiTheme.CreateRect("PortraitBox", ob.transform,
                    Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                portraitBox.offsetMin = new Vector2(6f, 40f);
                portraitBox.offsetMax = new Vector2(-6f, -8f);
                portraitBox.gameObject.AddComponent<RectMask2D>();
                var portrait = GothicUiTheme.CreatePanel("Portrait", portraitBox,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(190f, 190f), GothicUiTheme.PanelBg);
                portrait.preserveAspect = true;
                portrait.raycastTarget = false;
                var nameShade = GothicUiTheme.CreatePanel("NameShade", portraitBox,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 34f), new Color(0f, 0f, 0f, 0.55f));
                nameShade.raycastTarget = false;
                var lrt = obLbl.rectTransform;
                lrt.SetParent(portraitBox, false);
                lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 0f); lrt.pivot = new Vector2(0.5f, 0f);
                lrt.anchoredPosition = new Vector2(0f, 2f); lrt.sizeDelta = new Vector2(0f, 32f);
                obLbl.fontSize = 22;
                obLbl.text = $"【{defaultOwnerNames[i]}】";

                // Burst 充能条（橙，原充能环改为横向填充条，HUD 控制器照常写 fillAmount / 颜色）
                var ringBg = GothicUiTheme.CreatePanel("BurstBarBg", ob.transform,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(-20f, 9f), new Color(0.05f, 0.04f, 0.03f, 0.95f));
                ringBg.raycastTarget = false;
                var ring = GothicUiTheme.CreatePanel("BurstRing", ringBg.transform,
                    Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.FusionAmber);
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Horizontal;
                ring.fillAmount = 0f;
                ring.raycastTarget = false;

                // HP 条（青）
                var cardHpBg = GothicUiTheme.CreatePanel("HpBg", ob.transform,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 24f), new Vector2(-20f, 10f), new Color(0.05f, 0.04f, 0.03f, 0.95f));
                cardHpBg.raycastTarget = false;
                var cardHpFill = GothicUiTheme.CreatePanel("HpFill", cardHpBg.transform,
                    Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.SanityCyan);
                cardHpFill.type = Image.Type.Filled;
                cardHpFill.fillMethod = Image.FillMethod.Horizontal;
                GothicUiTheme.ApplyBarFill(cardHpFill);
                cardHpFill.raycastTarget = false;

                // 顶部状态色带：轮到该段时金色脉动、已触发点亮、未轮到灰
                var bar = GothicUiTheme.CreatePanel("ReadyBar", ob.transform,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, 0f), new Vector2(0f, 6f), GothicUiTheme.IronBorder);
                bar.raycastTarget = false;
                ob.gameObject.AddComponent<UiButtonPress>();
                burstOwnerBtns[i] = ob;
                ob.gameObject.SetActive(false);    // 底部头像卡已移除（改为宽幅状态带）
                burstOwnerLbls[i] = obLbl;
                burstOwnerBars[i] = bar;
                burstOwnerPortraits[i] = portrait;
                burstOwnerRings[i] = ring;
                burstOwnerHp[i] = cardHpFill;
            }

            var fullBurst = GothicUiTheme.CreatePanel("FullBurstBanner", canvasGo.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 300f), new Vector2(780f, 64f), GothicUiTheme.ObsidianBg, GothicUiTheme.OverloadViolet);
            GothicUiTheme.ApplyEtchedFrame(fullBurst);
            var fullBurstTxt = GothicUiTheme.CreateText("FullBurstText", fullBurst.transform, "FULL BURST", 26, TextAnchor.MiddleCenter, GothicUiTheme.OverloadViolet, true);
            fullBurst.gameObject.SetActive(false);

            // 8. 安全屋面板（SQUAD + EVOLVE / MUTATE + MAP / BAG + 存读档校验反馈条）
            BuildSafehousePanel(canvasGo.transform, safehouse, input, hud, encounterRunner);

            // 9. 战斗结算摘要面板（BattleSettlementResult）
            BuildSettlementPanel(canvasGo.transform, settlement, input, encounterRunner, safehouse);

            // 绑定 CombatHudController 字段
            var hso = new SerializedObject(hud);
            hso.FindProperty("player").objectReferenceValue = player;
            var compArr = hso.FindProperty("companions");
            compArr.arraySize = companions.Length;
            for (int i = 0; i < companions.Length; i++) compArr.GetArrayElementAtIndex(i).objectReferenceValue = companions[i];
            hso.FindProperty("encounterRunner").objectReferenceValue = encounterRunner;
            hso.FindProperty("safehousePanel").objectReferenceValue = safehouse;
            hso.FindProperty("worldCamera").objectReferenceValue = cam;

            hso.FindProperty("ashPortraitImage").objectReferenceValue = portraitFrame;
            // 血量改由底部“队伍总血量”条显示；左上 ASH 状态框整体隐藏，释放左上角视野
            hso.FindProperty("hpFill").objectReferenceValue = teamHpFill;
            hso.FindProperty("hpBufferFill").objectReferenceValue = teamHpBuffer;
            hso.FindProperty("hpText").objectReferenceValue = teamHpText;
            vitalsPanel.gameObject.SetActive(false);
            hso.FindProperty("sanityFill").objectReferenceValue = sanFill;
            hso.FindProperty("sanityPenaltyOverlay").objectReferenceValue = sanPenalty.rectTransform;
            hso.FindProperty("sanityText").objectReferenceValue = sanText;
            hso.FindProperty("corruptionBadgeText").objectReferenceValue = corrText;

            hso.FindProperty("soulEssenceText").objectReferenceValue = soulVal;
            hso.FindProperty("mutagenicExtractText").objectReferenceValue = extVal;
            hso.FindProperty("safehouseToggleBtn").objectReferenceValue = safehouseBtn;

            hso.FindProperty("prologueBannerRoot").objectReferenceValue = prologuePanel.gameObject;
            hso.FindProperty("prologueBannerTitle").objectReferenceValue = prologueTitle;
            hso.FindProperty("prologueBannerSub").objectReferenceValue = prologueSub;
            hso.FindProperty("prologueAdvanceDebugBtn").objectReferenceValue = prologueNextBtn;

            hso.FindProperty("encounterBarRoot").objectReferenceValue = encBar.gameObject;
            hso.FindProperty("encounterNameText").objectReferenceValue = encNameTxt;
            hso.FindProperty("waveProgressText").objectReferenceValue = waveProgTxt;
            hso.FindProperty("retreatBtn").objectReferenceValue = retreatBtn;

            hso.FindProperty("corpseBagBannerRoot").objectReferenceValue = corpseBanner.gameObject;
            hso.FindProperty("corpseBagBannerText").objectReferenceValue = corpseBannerTxt;
            hso.FindProperty("corpseBagReclaimBtn").objectReferenceValue = corpseReclaimBtn;

            hso.FindProperty("weakPointReticleRoot").objectReferenceValue = reticleRoot;
            hso.FindProperty("weakPointReticleRing").objectReferenceValue = reticleRing;
            hso.FindProperty("weakPointCritLabel").objectReferenceValue = reticleLbl;
            hso.FindProperty("weakPointTapBtn").objectReferenceValue = reticleBtn;

            hso.FindProperty("whistleBtn").objectReferenceValue = whistleBtn;
            hso.FindProperty("whistleBtnLabel").objectReferenceValue = whistleLbl;
            hso.FindProperty("coverBtn").objectReferenceValue = coverBtn;
            hso.FindProperty("coverStateOverlay").objectReferenceValue = coverOverlay;

            hso.FindProperty("basicAttackBtn").objectReferenceValue = null;   // 射击键改为射击 / 蹲伏切换（HoldToAimButton），不再走点击单发
            hso.FindProperty("burstBtn").objectReferenceValue = burstBtn;
            hso.FindProperty("burstGaugeFill").objectReferenceValue = burstFill;
            hso.FindProperty("burstRingBorder").objectReferenceValue = burstRing;
            hso.FindProperty("burstStageLabel").objectReferenceValue = burstLbl;

            var pipsProp = hso.FindProperty("burstStagePips");
            pipsProp.arraySize = burstPips.Length;
            for (int i = 0; i < burstPips.Length; i++) pipsProp.GetArrayElementAtIndex(i).objectReferenceValue = burstPips[i];
            hso.FindProperty("fullBurstBanner").objectReferenceValue = fullBurst.gameObject;
            SetArray(hso, "burstOwnerButtons", burstOwnerBtns);
            SetArray(hso, "burstOwnerLabels", burstOwnerLbls);
            SetArray(hso, "burstOwnerFrames", burstOwnerBars);
            SetArray(hso, "burstOwnerPortraits", burstOwnerPortraits);
            SetArray(hso, "burstOwnerRings", burstOwnerRings);
            SetArray(hso, "burstOwnerHpFills", burstOwnerHp);
            hso.FindProperty("fullBurstBannerText").objectReferenceValue = fullBurstTxt;

            hso.FindProperty("coverBarRoot").objectReferenceValue = coverBar.gameObject;
            hso.FindProperty("coverBarFill").objectReferenceValue = coverFill;
            hso.FindProperty("coverBarLabel").objectReferenceValue = coverLbl;
            hso.FindProperty("bossBarRoot").objectReferenceValue = bossBar.gameObject;
            hso.FindProperty("bossBarFill").objectReferenceValue = bossFill;
            hso.FindProperty("bossBarNameText").objectReferenceValue = bossName;

            var slotsProp = hso.FindProperty("companionAutoSkillSlots");
            slotsProp.arraySize = monitorSlots.Length;
            for (int i = 0; i < monitorSlots.Length; i++)
            {
                var elem = slotsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("root").objectReferenceValue = monitorSlots[i].root;
                elem.FindPropertyRelative("titleText").objectReferenceValue = monitorSlots[i].titleText;
                elem.FindPropertyRelative("statusText").objectReferenceValue = monitorSlots[i].statusText;
                elem.FindPropertyRelative("cooldownFill").objectReferenceValue = monitorSlots[i].cooldownFill;
                elem.FindPropertyRelative("borderGlow").objectReferenceValue = monitorSlots[i].borderGlow;
            }

            hso.FindProperty("toastRoot").objectReferenceValue = toastImg.gameObject;
            hso.FindProperty("toastText").objectReferenceValue = toastTxt;
            hso.FindProperty("toastBg").objectReferenceValue = toastImg;
            hso.FindProperty("weakPointPulseOverlay").objectReferenceValue = wpPulse;
            // ---- NIKKE 式战斗画面精简：局外 / 流程 / 测试元素不进战斗 HUD ----
            // 解除布线（控制器对这些字段都判空，置空后不再显示 / 刷新），节点本身停用。
            // 安全屋、序章推进、撤退等仍可通过结算面板 / DebugHud（F1）进入，养成底盘不受影响。
            StripHud(hso, currPanel.gameObject, "soulEssenceText", "mutagenicExtractText", "safehouseToggleBtn");          // 魂质 / 变异提取物 / 安全屋·编队/吞噬
            StripHud(hso, prologuePanel.gameObject, "prologueBannerRoot", "prologueBannerTitle", "prologueBannerSub", "prologueAdvanceDebugBtn"); // 序章面包屑 / 推进序章
            StripHud(hso, encNameTxt.gameObject, "encounterNameText");                                                  // 遭遇名（只留波次 / 剩余敌人）
            StripHud(hso, retreatBtn.gameObject, "retreatBtn");                                                         // 撤退
            StripHud(hso, corpseBanner.gameObject, "corpseBagBannerRoot", "corpseBagBannerText", "corpseBagReclaimBtn"); // 遗骸行囊提示条
            StripHud(hso, whistleBtn.gameObject, "whistleBtn", "whistleBtnLabel");                                      // 哨音
            StripHud(hso, autoMonitorRoot.gameObject);                                                                  // 自动招式监视槽（改由三角色头像槽）
            hso.FindProperty("companionAutoSkillSlots").arraySize = 0;
            // FULL BURST 大圆键保留：右下角显示共享充能 %，点击 = 交给下一段担当者（与三张头像卡等价）
            StripHud(hso, stickOuter.gameObject);                                                                       // 摇杆盘：Aim Only 直接在下方准星区拖拽

            hso.ApplyModifiedPropertiesWithoutUndo();

            // 保存为正式 uGUI 预制体（保留场景内对象连接）
            PrefabUtility.SaveAsPrefabAsset(canvasGo, HudPrefabPath);
        }

        static void BuildSafehousePanel(Transform canvasRoot, SafehousePanelController ctrl, OneThumbInput input, CombatHudController hud, EncounterRunner encounterRunner)
        {
            var overlay = GothicUiTheme.CreatePanel("SafehousePanelOverlay", canvasRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                new Color(0.04f, 0.03f, 0.04f, 0.94f));

            var window = GothicUiTheme.CreatePanel("SafehouseWindow", overlay.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1010f, 1780f), GothicUiTheme.PanelBg, GothicUiTheme.GoldTrim);

            // 顶部标题栏 + 3 页签切换（SQUAD / EVOLVE / MAP&BAG）+ 关闭
            var header = GothicUiTheme.CreatePanel("Header", window.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 148f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder);
            var title = GothicUiTheme.CreateText("Title", header.transform, "SYMBIOSIS OF ASH · 安全屋营地", 30, TextAnchor.UpperCenter, GothicUiTheme.GoldTrim, true);
            title.rectTransform.offsetMin = new Vector2(20f, 86f);
            title.rectTransform.offsetMax = new Vector2(-120f, -14f);

            var closeBtn = GothicUiTheme.CreateButton("Btn_Close", header.transform, "返回战斗 ✕", 22,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-16f, -14f), new Vector2(168f, 54f), GothicUiTheme.ErrorCrimson, GothicUiTheme.BoneText, out _);

            var squadTabBtn = GothicUiTheme.CreateButton("Tab_Squad", header.transform, "SQUAD · 2+3 编队", 21,
                new Vector2(0f, 0f), new Vector2(0.333f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 12f), new Vector2(-20f, 56f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);
            var mutateTabBtn = GothicUiTheme.CreateButton("Tab_Mutate", header.transform, "EVOLVE · 器官与结缘", 21,
                new Vector2(0.333f, 0f), new Vector2(0.666f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 12f), new Vector2(-20f, 56f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var mapBagTabBtn = GothicUiTheme.CreateButton("Tab_MapBag", header.transform, "MAP / BAG · 行囊选关", 21,
                new Vector2(0.666f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 12f), new Vector2(-20f, 56f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);

            // ---- SQUAD 页内容 ----
            var squadRoot = GothicUiTheme.CreateRect("SquadTabRoot", window.transform,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 20f), new Vector2(-48f, -380f));

            var squadVlg = squadRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            squadVlg.spacing = 12f;
            squadVlg.childControlWidth = true;
            squadVlg.childControlHeight = false;
            squadVlg.childForceExpandWidth = true;

            AddSectionHeader(squadRoot, "ACTIVE SQUAD · 随行出战（上限 2 只，点击切换当前编辑对象）");
            var activeContainer = CreateVerticalListContainer("ActiveSlotsList", squadRoot, 200f);

            AddSectionHeader(squadRoot, "SAFEHOUSE BASE SLOTS · 安全屋驻守岗（最多 3 岗：警戒 / 分泌 / 疗养）");
            var baseContainer = CreateVerticalListContainer("BaseSlotsList", squadRoot, 250f);

            var unlockSlotBtn = GothicUiTheme.CreateButton("Btn_UnlockBaseSlot", squadRoot, "+ 扩建安全屋驻守岗 (UnlockBaseSlot)", 20,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 48f),
                GothicUiTheme.CardBg, GothicUiTheme.GoldTrim, out _);
            var ulLe = unlockSlotBtn.gameObject.AddComponent<LayoutElement>();
            ulLe.preferredHeight = 48f;

            var autoSkillsHeader = AddSectionHeader(squadRoot, "EQUIPPED AUTO-SKILLS · 随行伙伴自动招式（AI 自动释放）");
            var autoSkillsContainer = CreateVerticalListContainer("AutoSkillsList", squadRoot, 420f);

            // ---- EVOLVE / MUTATE 页内容 ----
            var mutateRoot = GothicUiTheme.CreateRect("MutateTabRoot", window.transform,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 20f), new Vector2(-48f, -380f));
            var mutateVlg = mutateRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            mutateVlg.spacing = 12f;
            mutateVlg.childControlWidth = true;
            mutateVlg.childControlHeight = false;
            mutateVlg.childForceExpandWidth = true;

            // 伙伴切换行（含概念图头像缩略框）
            var compSelector = GothicUiTheme.CreatePanel("CompanionSelector", mutateRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 86f),
                GothicUiTheme.ObsidianBg, GothicUiTheme.GoldTrim);
            compSelector.gameObject.AddComponent<LayoutElement>().preferredHeight = 86f;
            var prevCompBtn = GothicUiTheme.CreateButton("Btn_PrevComp", compSelector.transform, "◀ 上一只", 20,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(12f, 0f), new Vector2(142f, 52f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var compPortrait = GothicUiTheme.CreatePanel("TargetCompPortrait", compSelector.transform,
                new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(168f, 0f), new Vector2(70f, 70f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim);
            var nextCompBtn = GothicUiTheme.CreateButton("Btn_NextComp", compSelector.transform, "下一只 ▶", 20,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-12f, 0f), new Vector2(142f, 52f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var targetCompTitle = GothicUiTheme.CreateText("TargetCompTitle", compSelector.transform, "铁证 (Ironjaw) · 阶位 1", 22, TextAnchor.MiddleCenter, GothicUiTheme.BoneText, true);
            targetCompTitle.rectTransform.offsetMin = new Vector2(246f, 4f);
            targetCompTitle.rectTransform.offsetMax = new Vector2(-162f, -4f);

            // 基因稳定度 / 排异风险条
            var riskPanel = GothicUiTheme.CreatePanel("RejectionRiskBarPanel", mutateRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 76f),
                GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder);
            riskPanel.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;
            var riskText = GothicUiTheme.CreateText("RiskText", riskPanel.transform, "基因稳定度 100% | 排异风险值 0% (STABLE)", 20, TextAnchor.UpperCenter, GothicUiTheme.BoneText, true);
            riskText.rectTransform.offsetMin = new Vector2(12f, 38f);
            riskText.rectTransform.offsetMax = new Vector2(-12f, -6f);
            var stabBg = GothicUiTheme.CreatePanel("StabilityBg", riskPanel.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(-28f, 24f), GothicUiTheme.PanelBg, GothicUiTheme.IronBorder);
            var stabFill = GothicUiTheme.CreatePanel("StabilityFill", stabBg.transform,
                Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, GothicUiTheme.ReadyGreen);
            stabFill.type = Image.Type.Filled;
            stabFill.fillMethod = Image.FillMethod.Horizontal;

            AddSectionHeader(mutateRoot, "ORGAN GRAFTING · 领主活性器官背包（点击吞噬解锁招式与外观部件）");
            var organsContainer = CreateVerticalListContainer("OrgansList", mutateRoot, 290f);

            AddSectionHeader(mutateRoot, "ECOLOGICAL FEEDING · 生态投喂（喜好增好感 / 禁忌触发排异）");
            var foodsContainer = CreateVerticalListContainer("FoodsList", mutateRoot, 320f);

            // 三步结缘印记区域
            var bondPanel = GothicUiTheme.CreatePanel("BondingRitualPanel", mutateRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 152f),
                GothicUiTheme.ObsidianBg, GothicUiTheme.GoldTrim);
            bondPanel.gameObject.AddComponent<LayoutElement>().preferredHeight = 152f;
            var bondText = GothicUiTheme.CreateText("BondingProgressText", bondPanel.transform, "三步结缘印记（目标：无常煞）", 20, TextAnchor.UpperCenter, GothicUiTheme.GoldTrim, true);
            bondText.rectTransform.offsetMin = new Vector2(14f, 82f);
            bondText.rectTransform.offsetMax = new Vector2(-14f, -10f);

            var bondRescueBtn = GothicUiTheme.CreateButton("Btn_BondRescue", bondPanel.transform, "① 战地救援", 19,
                new Vector2(0f, 0f), new Vector2(0.25f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 14f), new Vector2(-16f, 54f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var bondFeedBtn = GothicUiTheme.CreateButton("Btn_BondFeed", bondPanel.transform, "② 生态投喂", 19,
                new Vector2(0.25f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 14f), new Vector2(-16f, 54f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var bondDuelBtn = GothicUiTheme.CreateButton("Btn_BondDuel", bondPanel.transform, "③ 强者决斗", 19,
                new Vector2(0.5f, 0f), new Vector2(0.75f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 14f), new Vector2(-16f, 54f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);
            var bondCompleteBtn = GothicUiTheme.CreateButton("Btn_BondComplete", bondPanel.transform, "缔结血契入队", 19,
                new Vector2(0.75f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 14f), new Vector2(-16f, 54f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);

            // ---- MAP / BAG 行囊与区域遭遇选关页 ----
            var mapBagRoot = GothicUiTheme.CreateRect("MapBagTabRoot", window.transform,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 20f), new Vector2(-48f, -380f));
            var mapVlg = mapBagRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            mapVlg.spacing = 12f;
            mapVlg.childControlWidth = true;
            mapVlg.childControlHeight = false;
            mapVlg.childForceExpandWidth = true;

            AddSectionHeader(mapBagRoot, "BAG · 当前真实行囊（PlayerInventory：魂质、材料/食物与活性器官）");
            var bagCard = GothicUiTheme.CreatePanel("BagSummaryCard", mapBagRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 250f),
                GothicUiTheme.CardBg, GothicUiTheme.IronBorder);
            bagCard.gameObject.AddComponent<LayoutElement>().preferredHeight = 250f;
            var bagSummaryTxt = GothicUiTheme.CreateText("BagSummaryText", bagCard.transform, "魂质：1,420", 20, TextAnchor.UpperLeft, GothicUiTheme.BoneText, false);
            bagSummaryTxt.rectTransform.offsetMin = new Vector2(20f, 14f);
            bagSummaryTxt.rectTransform.offsetMax = new Vector2(-20f, -14f);

            var corpseCard = GothicUiTheme.CreatePanel("CorpseBagCard", mapBagRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 76f),
                GothicUiTheme.ObsidianBg, GothicUiTheme.WarningAmber);
            corpseCard.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;
            var corpseStatusTxt = GothicUiTheme.CreateText("CorpseBagStatusText", corpseCard.transform, "遗骸行囊：当前无待取回遗物", 19, TextAnchor.MiddleLeft, GothicUiTheme.MutedText, true);
            corpseStatusTxt.rectTransform.offsetMin = new Vector2(18f, 8f);
            corpseStatusTxt.rectTransform.offsetMax = new Vector2(-230f, -8f);
            var reclaimCorpseBtn = GothicUiTheme.CreateButton("Btn_ReclaimCorpseBag", corpseCard.transform, "取回遗骸行囊", 19,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-14f, 0f), new Vector2(200f, 48f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);

            AddSectionHeader(mapBagRoot, "SECTOR MAP · 五大生态区与安全屋前哨（显示通关与区域解锁状态）");
            var encSelectContainer = CreateVerticalListContainer("EncounterSelectList", mapBagRoot, 560f);

            // ---- 底部：存读档与 SaveLoadResult 反馈条 ----
            var footer = GothicUiTheme.CreatePanel("SaveFooterBar", window.transform,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 198f), GothicUiTheme.ObsidianBg, GothicUiTheme.IronBorder);

            var saveBanner = GothicUiTheme.CreatePanel("SaveValidationBanner", footer.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(-28f, 88f), GothicUiTheme.CardBg, GothicUiTheme.GoldTrim);
            var saveBannerText = GothicUiTheme.CreateText("SaveBannerText", saveBanner.transform, "存档系统就绪：点击下方按钮测试 SaveSystem.ToJson / LoadFromJson", 19, TextAnchor.MiddleLeft, GothicUiTheme.BoneText, false);
            saveBannerText.rectTransform.offsetMin = new Vector2(16f, 8f);
            saveBannerText.rectTransform.offsetMax = new Vector2(-16f, -8f);

            var saveBtn = GothicUiTheme.CreateButton("Btn_SaveJson", footer.transform, "保存存档 (ToJson)", 20,
                new Vector2(0f, 0f), new Vector2(0.25f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 18f), new Vector2(-18f, 64f), GothicUiTheme.ParchmentCard, GothicUiTheme.ReadyGreen, out _);
            var loadBtn = GothicUiTheme.CreateButton("Btn_LoadJson", footer.transform, "读取存档 (Load)", 20,
                new Vector2(0.25f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 18f), new Vector2(-18f, 64f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim, out _);
            var warnBtn = GothicUiTheme.CreateButton("Btn_TestWarning", footer.transform, "测试 Warning 读档", 19,
                new Vector2(0.5f, 0f), new Vector2(0.75f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 18f), new Vector2(-18f, 64f), GothicUiTheme.CardBg, GothicUiTheme.WarningAmber, out _);
            var errBtn = GothicUiTheme.CreateButton("Btn_TestError", footer.transform, "测试 Error 读档", 19,
                new Vector2(0.75f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 18f), new Vector2(-18f, 64f), GothicUiTheme.CardBg, GothicUiTheme.ErrorCrimson, out _);

            // 绑定 SafehousePanelController 引用
            var sso = new SerializedObject(ctrl);
            sso.FindProperty("inputSystem").objectReferenceValue = input;
            sso.FindProperty("combatHud").objectReferenceValue = hud;
            sso.FindProperty("encounterRunner").objectReferenceValue = encounterRunner;
            sso.FindProperty("panelRoot").objectReferenceValue = overlay.gameObject;
            sso.FindProperty("squadTabBtn").objectReferenceValue = squadTabBtn;
            sso.FindProperty("mutateTabBtn").objectReferenceValue = mutateTabBtn;
            sso.FindProperty("mapBagTabBtn").objectReferenceValue = mapBagTabBtn;
            sso.FindProperty("closeBtn").objectReferenceValue = closeBtn;
            sso.FindProperty("squadTabRoot").objectReferenceValue = squadRoot.gameObject;
            sso.FindProperty("mutateTabRoot").objectReferenceValue = mutateRoot.gameObject;
            sso.FindProperty("mapBagTabRoot").objectReferenceValue = mapBagRoot.gameObject;

            sso.FindProperty("activeSlotsContainer").objectReferenceValue = activeContainer;
            sso.FindProperty("baseSlotsContainer").objectReferenceValue = baseContainer;
            sso.FindProperty("autoSkillsHeaderText").objectReferenceValue = autoSkillsHeader;
            sso.FindProperty("autoSkillsContainer").objectReferenceValue = autoSkillsContainer;
            sso.FindProperty("unlockBaseSlotBtn").objectReferenceValue = unlockSlotBtn;

            sso.FindProperty("targetCompanionPortrait").objectReferenceValue = compPortrait;
            sso.FindProperty("targetCompanionTitle").objectReferenceValue = targetCompTitle;
            sso.FindProperty("prevCompanionBtn").objectReferenceValue = prevCompBtn;
            sso.FindProperty("nextCompanionBtn").objectReferenceValue = nextCompBtn;
            sso.FindProperty("stabilityFillBar").objectReferenceValue = stabFill;
            sso.FindProperty("stabilityRiskText").objectReferenceValue = riskText;
            sso.FindProperty("organsListContainer").objectReferenceValue = organsContainer;
            sso.FindProperty("foodsListContainer").objectReferenceValue = foodsContainer;
            sso.FindProperty("bondingProgressText").objectReferenceValue = bondText;
            sso.FindProperty("bondRescueBtn").objectReferenceValue = bondRescueBtn;
            sso.FindProperty("bondFeedBtn").objectReferenceValue = bondFeedBtn;
            sso.FindProperty("bondDuelBtn").objectReferenceValue = bondDuelBtn;
            sso.FindProperty("bondCompleteBtn").objectReferenceValue = bondCompleteBtn;

            sso.FindProperty("bagSummaryText").objectReferenceValue = bagSummaryTxt;
            sso.FindProperty("corpseBagStatusText").objectReferenceValue = corpseStatusTxt;
            sso.FindProperty("reclaimCorpseBagBtn").objectReferenceValue = reclaimCorpseBtn;
            sso.FindProperty("encounterSelectContainer").objectReferenceValue = encSelectContainer;

            sso.FindProperty("saveJsonBtn").objectReferenceValue = saveBtn;
            sso.FindProperty("loadJsonBtn").objectReferenceValue = loadBtn;
            sso.FindProperty("testWarningLoadBtn").objectReferenceValue = warnBtn;
            sso.FindProperty("testErrorLoadBtn").objectReferenceValue = errBtn;
            sso.FindProperty("saveBannerRoot").objectReferenceValue = saveBanner.gameObject;
            sso.FindProperty("saveBannerBg").objectReferenceValue = saveBanner;
            sso.FindProperty("saveBannerText").objectReferenceValue = saveBannerText;
            sso.ApplyModifiedPropertiesWithoutUndo();
        }

        static void BuildSettlementPanel(Transform canvasRoot, BattleSettlementPanelController ctrl, OneThumbInput input, EncounterRunner runner, SafehousePanelController safehouse)
        {
            var overlay = GothicUiTheme.CreatePanel("BattleSettlementOverlay", canvasRoot,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero,
                new Color(0.03f, 0.02f, 0.03f, 0.92f));

            var win = GothicUiTheme.CreatePanel("SettlementWindow", overlay.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(920f, 1140f), GothicUiTheme.PanelBg, GothicUiTheme.GoldTrim);

            var headerBg = GothicUiTheme.CreatePanel("HeaderBanner", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 168f), GothicUiTheme.ObsidianBg, GothicUiTheme.GoldTrim);
            var outcomeTitle = GothicUiTheme.CreateText("OutcomeTitle", headerBg.transform, "VICTORY · 遭遇清空", 42, TextAnchor.UpperCenter, GothicUiTheme.ReadyGreen, true);
            outcomeTitle.rectTransform.offsetMin = new Vector2(20f, 66f);
            outcomeTitle.rectTransform.offsetMax = new Vector2(-20f, -24f);
            var encTitle = GothicUiTheme.CreateText("EncounterName", headerBg.transform, "一区·锈蚀高架", 24, TextAnchor.LowerCenter, GothicUiTheme.BoneText, false);
            encTitle.rectTransform.offsetMin = new Vector2(20f, 20f);
            encTitle.rectTransform.offsetMax = new Vector2(-20f, -104f);

            var rewardsCard = GothicUiTheme.CreatePanel("RewardsCard", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -196f), new Vector2(-56f, 440f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder);
            var rewardsTxt = GothicUiTheme.CreateText("RewardsText", rewardsCard.transform, "实际获得魂质：+0", 24, TextAnchor.UpperLeft, GothicUiTheme.BoneText, false);
            rewardsTxt.supportRichText = true;
            rewardsTxt.rectTransform.offsetMin = new Vector2(24f, 20f);
            rewardsTxt.rectTransform.offsetMax = new Vector2(-24f, -20f);

            var vitalsCard = GothicUiTheme.CreatePanel("VitalsDeltaCard", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -660f), new Vector2(-56f, 148f), GothicUiTheme.ObsidianBg, GothicUiTheme.CorrosionPurple);
            var vitalsTxt = GothicUiTheme.CreateText("VitalsDeltaText", vitalsCard.transform, "理智变化：+0", 22, TextAnchor.MiddleLeft, GothicUiTheme.BoneText, true);
            vitalsTxt.rectTransform.offsetMin = new Vector2(24f, 14f);
            vitalsTxt.rectTransform.offsetMax = new Vector2(-24f, -14f);

            var unlockBanner = GothicUiTheme.CreatePanel("SafehouseUnlockBanner", win.transform,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -830f), new Vector2(-56f, 88f), GothicUiTheme.ParchmentCard, GothicUiTheme.GoldTrim);
            var unlockTxt = GothicUiTheme.CreateText("SafehouseUnlockText", unlockBanner.transform, "★ 安全屋前哨解锁：已扩建驻守岗！", 23, TextAnchor.MiddleCenter, GothicUiTheme.GoldTrim, true);

            var nextBtn = GothicUiTheme.CreateButton("Btn_NextEncounter", win.transform, "下一场遭遇\nNEXT", 23,
                new Vector2(0f, 0f), new Vector2(0.333f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 36f), new Vector2(-28f, 108f), GothicUiTheme.ParchmentCard, GothicUiTheme.ReadyGreen, out _);
            var retryBtn = GothicUiTheme.CreateButton("Btn_RetryEncounter", win.transform, "重试本场\nRETRY", 23,
                new Vector2(0.333f, 0f), new Vector2(0.666f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 36f), new Vector2(-28f, 108f), GothicUiTheme.CardBg, GothicUiTheme.GoldTrim, out _);
            var homeBtn = GothicUiTheme.CreateButton("Btn_ReturnSafehouse", win.transform, "返回安全屋\nSAFEHOUSE", 23,
                new Vector2(0.666f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 36f), new Vector2(-28f, 108f), GothicUiTheme.CardBg, GothicUiTheme.IronBorder, out _);

            var bso = new SerializedObject(ctrl);
            bso.FindProperty("inputSystem").objectReferenceValue = input;
            bso.FindProperty("encounterRunner").objectReferenceValue = runner;
            bso.FindProperty("safehousePanel").objectReferenceValue = safehouse;
            bso.FindProperty("panelRoot").objectReferenceValue = overlay.gameObject;
            bso.FindProperty("headerBannerBg").objectReferenceValue = headerBg;
            bso.FindProperty("outcomeTitleText").objectReferenceValue = outcomeTitle;
            bso.FindProperty("encounterNameText").objectReferenceValue = encTitle;
            bso.FindProperty("rewardsSummaryText").objectReferenceValue = rewardsTxt;
            bso.FindProperty("vitalsDeltaText").objectReferenceValue = vitalsTxt;
            bso.FindProperty("safehouseUnlockBanner").objectReferenceValue = unlockBanner.gameObject;
            bso.FindProperty("safehouseUnlockText").objectReferenceValue = unlockTxt;
            bso.FindProperty("nextEncounterBtn").objectReferenceValue = nextBtn;
            bso.FindProperty("retryBtn").objectReferenceValue = retryBtn;
            bso.FindProperty("returnSafehouseBtn").objectReferenceValue = homeBtn;
            bso.ApplyModifiedPropertiesWithoutUndo();
        }

        static Text AddSectionHeader(Transform parent, string text)
        {
            var rt = GothicUiTheme.CreateRect("SectionHeader", parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 34f));
            rt.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            return GothicUiTheme.CreateText("HeaderLabel", rt, text, 20, TextAnchor.MiddleLeft, GothicUiTheme.GoldTrim, true);
        }

        static RectTransform CreateVerticalListContainer(string name, Transform parent, float preferredHeight)
        {
            var rt = GothicUiTheme.CreateRect(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, preferredHeight));
            rt.gameObject.AddComponent<LayoutElement>().preferredHeight = preferredHeight;
            var vlg = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            return rt;
        }

        // ======================= 工具与 Game 视图 1080x1920 配置 =======================

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop != null) prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 废墟柏油/金属碎屑地面材质：程序化生成带细微龟裂、暗灰褐↔冷灰层次与稀疏金属反光点的反照贴图，
        /// 低光泽受光，接收阴影；让角色脚底阴影与站位空间清晰可读，告别“纯黑虚空”。
        /// 与 ApplyLitColor 一致，在编辑器构建时生成材质（场景未入库，每次 Build Combat Sandbox 重建）。
        /// </summary>
        static void ApplyRuinGroundMaterial(GameObject go)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var tex = BuildRuinGroundTexture(512);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = "Mat_RustOverpassGround" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.14f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.14f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.08f);
            var tiling = new Vector2(6f, 9f);
            mat.mainTextureScale = tiling;
            if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
        }

        /// <summary>程序化废墟地面反照贴图：多层 Perlin 噪声叠加碎屑/污渍 + 暗色龟裂纹 + 稀疏亮点，可平铺。</summary>
        static Texture2D BuildRuinGroundTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Tex_RustOverpassGround",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            var baseWarm = new Color(0.205f, 0.180f, 0.160f); // 暗灰褐柏油
            var baseCool = new Color(0.185f, 0.195f, 0.215f); // 冷灰金属
            var crack = new Color(0.055f, 0.050f, 0.050f);    // 龟裂暗缝
            var fleck = new Color(0.46f, 0.44f, 0.40f);       // 金属碎屑高光
            var px = new Color[size * size];
            float inv = 1f / size;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x * inv, v = y * inv;
                // 冷暖分布（大尺度）+ 中频污渍 + 高频颗粒
                float patch = Mathf.PerlinNoise(u * 3f + 11.3f, v * 3f + 4.7f);
                float grime = Mathf.PerlinNoise(u * 9f + 2.1f, v * 9f + 8.9f);
                float grain = Mathf.PerlinNoise(u * 48f, v * 48f);
                Color c = Color.Lerp(baseWarm, baseCool, Mathf.SmoothStep(0.35f, 0.75f, patch));
                c = Color.Lerp(c, c * 0.72f, grime * 0.6f);            // 污渍压暗
                c += new Color(1f, 1f, 1f, 0f) * ((grain - 0.5f) * 0.05f); // 颗粒明暗

                // 龟裂纹：两组脊线噪声取窄缝
                float crackN = Mathf.PerlinNoise(u * 6f + 30f, v * 6f + 60f);
                float ridge = 1f - Mathf.Abs(crackN - 0.5f) * 2f;      // 0..1，脊线处接近 1
                float crackMask = Mathf.SmoothStep(0.86f, 0.98f, ridge);
                c = Color.Lerp(c, crack, crackMask * 0.85f);

                // 稀疏金属碎屑高光点
                float fleckN = Mathf.PerlinNoise(u * 90f + 5f, v * 90f + 15f);
                if (fleckN > 0.82f) c = Color.Lerp(c, fleck, (fleckN - 0.82f) / 0.18f * 0.5f);

                c.a = 1f;
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        static void ApplyLitColor(GameObject go, Color c, bool castShadows, bool receiveShadows, bool unlit = false)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            Shader shader = unlit
                ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard"))
                : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            r.sharedMaterial = mat;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = receiveShadows;
        }

        /// <summary>
        /// 尝试自动在 Unity Editor Game 视图中新增并选中 1080x1920（9:16 竖屏）分辨率。
        /// 仅使用反射调用内部 GameViewSizes，失败时静默提示而不中断场景生成。
        /// </summary>
        static void TrySetGameViewPortrait1080x1920()
        {
            try
            {
                var asm = typeof(Editor).Assembly;
                var gvSizesType = asm.GetType("UnityEditor.GameViewSizes");
                var singleType = typeof(ScriptableSingleton<>).MakeGenericType(gvSizesType);
                var instance = singleType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var currentGroup = gvSizesType.GetProperty("currentGroup")?.GetValue(instance);
                var groupType = currentGroup.GetType();
                var getTotal = groupType.GetMethod("GetTotalCount");
                var getSize = groupType.GetMethod("GetGameViewSize");

                int total = (int)getTotal.Invoke(currentGroup, null);
                int targetIndex = -1;
                for (int i = 0; i < total; i++)
                {
                    var s = getSize.Invoke(currentGroup, new object[] { i });
                    int w = (int)s.GetType().GetProperty("width").GetValue(s);
                    int h = (int)s.GetType().GetProperty("height").GetValue(s);
                    if (w == 1080 && h == 1920) { targetIndex = i; break; }
                }

                if (targetIndex < 0)
                {
                    var gvSizeType = asm.GetType("UnityEditor.GameViewSize");
                    var gvSizeTypeEnum = asm.GetType("UnityEditor.GameViewSizeType");
                    var fixedRes = Enum.Parse(gvSizeTypeEnum, "FixedResolution");
                    var ctor = gvSizeType.GetConstructor(new[] { gvSizeTypeEnum, typeof(int), typeof(int), typeof(string) });
                    var newSize = ctor.Invoke(new[] { fixedRes, 1080, 1920, "SOA Portrait 1080x1920" });
                    groupType.GetMethod("AddCustomSize")?.Invoke(currentGroup, new[] { newSize });
                    targetIndex = (int)getTotal.Invoke(currentGroup, null) - 1;
                }

                var gvType = asm.GetType("UnityEditor.GameView");
                var gvWindow = EditorWindow.GetWindow(gvType);
                var selectedIdxProp = gvType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                selectedIdxProp?.SetValue(gvWindow, targetIndex);
                gvWindow.Repaint();
            }
            catch
            {
                // 不同 Unity 版本内部 API 差异时跳过，由用户手动选 1080x1920
            }
        }
    }
}
