using System.Collections.Generic;
using SOA.Core;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>音效 id（对应 Resources/Audio/{id}.wav）。目前为程序合成的占位音，以后替换同名文件即可。</summary>
    public enum SfxId
    {
        RifleShot, HammerImpact, ChakramThrow, Zap, HitFlesh, Crit,
        MonsterGrowl, BossRoar, CoverHit, CoverBreak, Slam, AcidSpit, AcidSplash,
        Warning, MonsterDeath, BurstCutIn, Leap, UiClick, UiReady
    }

    /// <summary>
    /// 战斗音效：纯表现层。对象池 AudioSource（2D，竖屏手游不做 3D 衰减，只按距离轻微压低音量），
    /// 每个音效有最短重复间隔与同时发声上限，避免自动开火时声音糊成一片；音高随机 ±6% 去掉“复读机”感。
    /// 同时订阅 EventBus（掩体碎裂 / Full Burst / 首领波），不改任何战斗规则。
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        static Sfx s_inst;
        [Range(0f, 1f)] public float masterVolume = 0.85f;
        const int PoolSize = 16;

        readonly List<AudioSource> _pool = new List<AudioSource>();
        readonly Dictionary<SfxId, AudioClip> _clips = new Dictionary<SfxId, AudioClip>();
        readonly Dictionary<SfxId, float> _lastPlay = new Dictionary<SfxId, float>();
        GameSession _session;

        static readonly Dictionary<SfxId, string> Files = new Dictionary<SfxId, string>
        {
            { SfxId.RifleShot, "sfx_rifle_shot" }, { SfxId.HammerImpact, "sfx_hammer_impact" }, { SfxId.ChakramThrow, "sfx_chakram_throw" },
            { SfxId.Zap, "sfx_zap" }, { SfxId.HitFlesh, "sfx_hit_flesh" }, { SfxId.Crit, "sfx_crit" },
            { SfxId.MonsterGrowl, "sfx_monster_growl" }, { SfxId.BossRoar, "sfx_boss_roar" }, { SfxId.CoverHit, "sfx_cover_hit" },
            { SfxId.CoverBreak, "sfx_cover_break" }, { SfxId.Slam, "sfx_slam" }, { SfxId.AcidSpit, "sfx_acid_spit" },
            { SfxId.AcidSplash, "sfx_acid_splash" }, { SfxId.Warning, "sfx_warning" }, { SfxId.MonsterDeath, "sfx_monster_death" },
            { SfxId.BurstCutIn, "sfx_burst_cutin" }, { SfxId.Leap, "sfx_leap" },
            { SfxId.UiClick, "sfx_ui_click" }, { SfxId.UiReady, "sfx_ui_ready" },
        };

        // 同一音效的最短重复间隔（秒）：自动开火 / 多只怪同时受击时不刷屏
        static float MinGap(SfxId id)
        {
            switch (id)
            {
                case SfxId.RifleShot: return 0.06f;
                case SfxId.HitFlesh: return 0.07f;
                case SfxId.Crit: return 0.1f;
                case SfxId.MonsterGrowl: return 0.8f;
                case SfxId.Warning: return 0.25f;
                case SfxId.CoverHit: return 0.12f;
                default: return 0.04f;
            }
        }

        static Sfx Inst
        {
            get
            {
                if (s_inst == null)
                {
                    var go = new GameObject("_Sfx");
                    s_inst = go.AddComponent<Sfx>();
                }
                return s_inst;
            }
        }

        /// <summary>播放音效。pos 给出时按与镜头距离轻微压低音量（远景怪物的声音小一点）。</summary>
        public static void Play(SfxId id, float volume = 1f, Vector3? pos = null, float pitch = 1f)
            => Inst.PlayInternal(id, volume, pos, pitch);

        void Awake()
        {
            if (s_inst != null && s_inst != this) { Destroy(gameObject); return; }
            s_inst = this;
            for (int i = 0; i < PoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                _pool.Add(src);
            }
            EnsureListener();
        }

        void OnEnable()
        {
            GameBootstrap.SessionReady += Bind;
            if (GameBootstrap.Session != null) Bind(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= Bind;
            Unbind();
        }

        void Bind(GameSession s)
        {
            Unbind();
            _session = s;
            if (_session == null) return;
            _session.Bus.Subscribe<CoverShattered>(OnCoverShattered);
            _session.Bus.Subscribe<FullBurstTriggered>(OnFullBurst);
            _session.Bus.Subscribe<WaveStarted>(OnWaveStarted);
        }

        void Unbind()
        {
            if (_session == null) return;
            _session.Bus.Unsubscribe<CoverShattered>(OnCoverShattered);
            _session.Bus.Unsubscribe<FullBurstTriggered>(OnFullBurst);
            _session.Bus.Unsubscribe<WaveStarted>(OnWaveStarted);
            _session = null;
        }

        void OnCoverShattered(CoverShattered e) => PlayInternal(SfxId.CoverBreak, 1f, null, 1f);
        void OnFullBurst(FullBurstTriggered e) => PlayInternal(SfxId.BurstCutIn, 1f, null, 1f);
        void OnWaveStarted(WaveStarted e) { if (e.isBoss) PlayInternal(SfxId.BossRoar, 1f, null, 1f); }

        static void EnsureListener()
        {
            if (FindAnyObjectByType<AudioListener>() != null) return;
            var cam = Camera.main;
            if (cam != null) cam.gameObject.AddComponent<AudioListener>();
        }

        AudioClip Clip(SfxId id)
        {
            if (_clips.TryGetValue(id, out var c)) return c;
            c = Files.TryGetValue(id, out var file) ? Resources.Load<AudioClip>("Audio/" + file) : null;
            _clips[id] = c;
            return c;
        }

        void PlayInternal(SfxId id, float volume, Vector3? pos, float pitch)
        {
            var clip = Clip(id);
            if (clip == null) return;
            float now = Time.unscaledTime;
            if (_lastPlay.TryGetValue(id, out var last) && now - last < MinGap(id)) return;
            _lastPlay[id] = now;

            float vol = volume * masterVolume;
            if (pos.HasValue)
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    float d = Vector3.Distance(cam.transform.position, pos.Value);
                    vol *= Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(12f, 45f, d));
                }
            }
            var src = FreeSource();
            src.clip = clip;
            src.volume = Mathf.Clamp01(vol);
            src.pitch = pitch * (id == SfxId.RifleShot ? Random.Range(0.95f, 1.02f) : Random.Range(0.94f, 1.06f));   // 枪声只往低处轻微浮动：音调一抬高就像玩具枪
            src.Play();
        }

        AudioSource FreeSource()
        {
            AudioSource oldest = _pool[0];
            float best = -1f;
            foreach (var s in _pool)
            {
                if (!s.isPlaying) return s;
                float played = s.clip != null && s.clip.length > 0f ? s.time / s.clip.length : 1f;
                if (played > best) { best = played; oldest = s; }
            }
            return oldest;   // 全部在响：抢占播放进度最靠后的那一个
        }
    }
}
