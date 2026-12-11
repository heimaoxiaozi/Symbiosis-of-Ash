using System;
using SOA.Core;
using SOA.Core.Data;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 场景入口：加载配置 → 创建 GameSession → 驱动 Tick。
    /// 场景中只放一个。其他脚本通过 GameBootstrap.Session 访问规则层。
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class GameBootstrap : MonoBehaviour
    {
        public static GameSession Session { get; private set; }
        public static event Action<GameSession> SessionReady;

        [Header("视觉资产注册表（可选，无图时自动回退程序化占位）")]
        [SerializeField] ConceptArtRegistry conceptArtRegistry;
        [Tooltip("游戏内去底立绘 + 分部位绑定（正式资源，正式包保留）")]
        [SerializeField] CharacterSpriteRegistry characterSpriteRegistry;

        [Header("渲染（运行时创建材质用的 Shader，被引用才会进包）")]
        [SerializeField] RenderingShaders renderingShaders;
        [Tooltip("成品粒子特效库（菜单 SOA → Rebuild VFX Library 生成）；被引用的预制体才会进包")]
        [SerializeField] VfxLibrary vfxLibrary;

        [Header("主角")]
        [SerializeField] float playerMaxHp = 1200f;

        [Header("调试 / 序章")]
        [Tooltip("开局直接给予的伙伴（序章跑通前用于测试）。留空则不给。")]
        [SerializeField] string[] grantOnStart = { "ironjaw", "weeping_halo" };
        [SerializeField] bool startPrologueOnBoot = true;
        [SerializeField] int initialSoulEssences = 1420;
        [SerializeField] int targetFrameRate = 60;

#if UNITY_EDITOR
        public const string RenderingShadersPath = "Assets/_Project/Data/RenderingShaders.asset";
        public const string CharacterSpriteRegistryPath = "Assets/_Project/Data/CharacterSpriteRegistry.asset";
        public const string VfxLibraryPath = "Assets/_Project/Data/VfxLibrary.asset";

        // 编辑器里自动把 RenderingShaders.asset 挂上，避免场景漏配导致打包后 Shader 被剔除。
        void OnValidate()
        {
            if (renderingShaders == null)
                renderingShaders = UnityEditor.AssetDatabase.LoadAssetAtPath<RenderingShaders>(RenderingShadersPath);
            if (characterSpriteRegistry == null)
                characterSpriteRegistry = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterSpriteRegistry>(CharacterSpriteRegistryPath);
            if (vfxLibrary == null)
                vfxLibrary = UnityEditor.AssetDatabase.LoadAssetAtPath<VfxLibrary>(VfxLibraryPath);
        }
#endif

        void Awake()
        {
            if (conceptArtRegistry != null) ConceptArtRegistry.Current = conceptArtRegistry;
            if (renderingShaders != null) RenderingShaders.Current = renderingShaders;
            VfxLibrary.Current = vfxLibrary;
            if (characterSpriteRegistry != null) CharacterSpriteRegistry.Current = characterSpriteRegistry;
            Application.targetFrameRate = targetFrameRate;
            Screen.orientation = ScreenOrientation.Portrait;
            if (GetComponent<DamageEdgeFlash>() == null) gameObject.AddComponent<DamageEdgeFlash>();   // 小队挨打的屏幕红边
            StartCoroutine(ConfigLoader.LoadAll(OnLoaded, err => Debug.LogError("[SOA] " + err)));
        }

        void OnLoaded(ConfigDatabase db)
        {
            Session = new GameSession(db, playerMaxHp);
            // 写入真实库存（PlayerInventory），并给予少量初始补给以便开局验证投喂/吞噬与 NoStock 校验
            Session.Inventory.AddSoul(initialSoulEssences);
            Session.Inventory.AddMaterial("raw_meat", 3);
            Session.Inventory.AddMaterial("soul_crystal", 2);
            Session.Inventory.AddMaterial("funeral_incense", 2);
            Session.Inventory.AddOrgan("rust_tyrant_furnace_heart", 1);

            foreach (var id in grantOnStart)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var c = Session.GrantCompanion(id);
                if (c != null) c.affinity = 60f; // 序章已完成救援结缘
            }
            Debug.Log($"[SOA] 配置加载完成：{db.Raw.companions.Count} 伙伴 / {db.Raw.skills.Count} 招式");
            SessionReady?.Invoke(Session);

            // 在 SessionReady 之后开启序章，保证已订阅 EventBus 的 UI 能收到 Phase1_Escape
            if (startPrologueOnBoot)
                Session.Prologue.Begin();
        }

        void Update()
        {
            if (Session == null) return;
            Session.Tick(Time.deltaTime);
            Session.World.playSeconds += Time.deltaTime;
        }

        void OnDestroy()
        {
            if (Session != null) Session = null;
        }
    }
}
