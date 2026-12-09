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

        [Header("主角")]
        [SerializeField] float playerMaxHp = 200f;

        [Header("调试 / 序章")]
        [Tooltip("开局直接给予的伙伴（序章跑通前用于测试）。留空则不给。")]
        [SerializeField] string[] grantOnStart = { "ironjaw" };
        [SerializeField] bool autoSelectFirstAsFusionPartner = true;
        [SerializeField] int targetFrameRate = 60;

        void Awake()
        {
            Application.targetFrameRate = targetFrameRate;
            Screen.orientation = ScreenOrientation.Portrait;
            StartCoroutine(ConfigLoader.LoadAll(OnLoaded, err => Debug.LogError("[SOA] " + err)));
        }

        void OnLoaded(ConfigDatabase db)
        {
            Session = new GameSession(db, playerMaxHp);
            foreach (var id in grantOnStart)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var c = Session.GrantCompanion(id);
                if (c != null) c.affinity = 60f; // 序章已完成救援结缘
            }
            if (autoSelectFirstAsFusionPartner && Session.Roster.Active.Count > 0)
                Session.SelectFusionPartner(Session.Roster.Active[0]);

            Debug.Log($"[SOA] 配置加载完成：{db.Raw.companions.Count} 伙伴 / {db.Raw.skills.Count} 招式");
            SessionReady?.Invoke(Session);
        }

        void Update()
        {
            Session?.Tick(Time.deltaTime);
        }

        void OnDestroy()
        {
            if (Session != null) Session = null;
        }
    }
}
