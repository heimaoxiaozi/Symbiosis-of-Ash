using SOA.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 菜单 SOA/Build Combat Sandbox：一键生成灰盒战斗沙盒场景，验证
    /// 竖屏镜头 + 单指操作 + 双伙伴自动招式 + 弱点暴击 + 共生融合 的完整闭环。
    /// 全部用 Unity 基础几何体占位，美术资源到位后替换。
    /// </summary>
    public static class SandboxSceneBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/CombatSandbox.unity";

        [MenuItem("SOA/Build Combat Sandbox")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // 地面 + 体积雾占位
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_RustOverpass";
            ground.transform.localScale = new Vector3(6f, 1f, 10f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.08f, 0.05f, 0.07f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.035f;
            var sun = Object.FindObjectOfType<Light>();
            if (sun != null) { sun.color = new Color(0.45f, 0.3f, 0.5f); sun.intensity = 0.6f; sun.name = "Abyss Eclipse Light"; }

            // 系统根
            var root = new GameObject("_Game");
            var boot = root.AddComponent<GameBootstrap>();
            var bso = new SerializedObject(boot);
            var grant = bso.FindProperty("grantOnStart");
            grant.arraySize = 2;
            grant.GetArrayElementAtIndex(0).stringValue = "ironjaw";
            grant.GetArrayElementAtIndex(1).stringValue = "weeping_halo";
            bso.ApplyModifiedPropertiesWithoutUndo();
            var input = root.AddComponent<OneThumbInput>();

            // 主角
            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.name = "Player";
            player.transform.position = new Vector3(0f, 1.05f, 0f);
            Object.DestroyImmediate(player.GetComponent<CapsuleCollider>());
            player.AddComponent<CharacterController>();
            var pa = player.AddComponent<PlayerActor>();
            Tint(player, new Color(0.2f, 0.25f, 0.3f));
            var camGo = Camera.main.gameObject;
            camGo.transform.position = new Vector3(0f, 9f, -7.5f);
            SetRef(pa, "input", input);
            SetRef(pa, "cam", camGo.GetComponent<Camera>());

            // 镜头
            var rig = camGo.AddComponent<PortraitCameraRig>();
            SetRef(rig, "target", player.transform);

            // 两只随行伙伴（三角站位）
            var c0 = MakeCompanion("Companion_Slot0", 0, CompanionAgent.FormationSide.Left, new Color(0.5f, 0.1f, 0.1f));
            var c1 = MakeCompanion("Companion_Slot1", 1, CompanionAgent.FormationSide.Right, new Color(0.3f, 0.1f, 0.4f));

            // 敌人：一只精英领主 + 一群食腐魔
            MakeEnemy("Boss_RustTyrant", new Vector3(0f, 0f, 14f), 600f, true, 2.2f);
            for (int i = 0; i < 8; i++)
                MakeEnemy("Ghoul_" + i, new Vector3(Random.Range(-8f, 8f), 0f, Random.Range(6f, 22f)), 80f, false, 1f);

            // 调试 HUD
            var hud = root.AddComponent<DebugHud>();
            SetRef(hud, "player", pa);
            var so = new SerializedObject(hud);
            var arr = so.FindProperty("companions");
            arr.arraySize = 2;
            arr.GetArrayElementAtIndex(0).objectReferenceValue = c0;
            arr.GetArrayElementAtIndex(1).objectReferenceValue = c1;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[SOA] 沙盒场景已生成：" + ScenePath + "。Game 视图请设为 1080x1920 竖屏。开局随行：铁颚 + 泣环，可在 _Game/GameBootstrap 的 Grant On Start 改成 abyssal_executioner。");
        }

        static CompanionAgent MakeCompanion(string name, int slot, CompanionAgent.FormationSide side, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<BoxCollider>());
            go.transform.position = new Vector3((int)side * 1.8f, 0.5f, -1.2f);
            Tint(go, color);
            var agent = go.AddComponent<CompanionAgent>();
            var so = new SerializedObject(agent);
            so.FindProperty("activeSlotIndex").intValue = slot;
            so.FindProperty("side").enumValueIndex = side == CompanionAgent.FormationSide.Left ? 0 : 1;
            so.ApplyModifiedPropertiesWithoutUndo();
            return agent;
        }

        static void MakeEnemy(string name, Vector3 pos, float hp, bool elite, float scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.position = pos + Vector3.up * scale;
            go.transform.localScale = Vector3.one * scale;
            Tint(go, elite ? new Color(0.35f, 0.2f, 0.12f) : new Color(0.25f, 0.3f, 0.2f));
            var e = go.AddComponent<EnemyActor>();
            var so = new SerializedObject(e);
            so.FindProperty("maxHp").floatValue = hp;
            so.FindProperty("isElite").boolValue = elite;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 弱点准星：红色小球 + trigger
            var wp = new GameObject("WeakPoint");
            wp.transform.SetParent(go.transform, false);
            wp.transform.localPosition = new Vector3(0f, 0.4f, 0.55f);
            var col = wp.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.6f;
            var vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(vis.GetComponent<SphereCollider>());
            vis.transform.SetParent(wp.transform, false);
            vis.transform.localScale = Vector3.one * 0.35f;
            Tint(vis, Color.red);
            var marker = wp.AddComponent<WeakPointMarker>();
            SetRef(marker, "owner", e);
            SetRef(marker, "visual", vis);
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var mat = new Material(r.sharedMaterial) { color = c };
            r.sharedMaterial = mat;
        }
    }
}
