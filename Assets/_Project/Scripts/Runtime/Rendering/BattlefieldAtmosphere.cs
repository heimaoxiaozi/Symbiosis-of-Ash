using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 废墟战场氛围（纯表现）：漂浮火星、低浓度尘埃、远景火光呼吸。
    /// 全部运行时生成（粒子材质走 ShaderLibrary.Sprite，不用 Shader.Find），挂在场景的 _Environment_25D 下即可。
    /// 粒子与火光都在世界坐标里静止 / 缓慢漂移，不绑定任何角色节点，不随角色蹲伏 / 受击抖动。
    /// </summary>
    [DisallowMultipleComponent]
    public class BattlefieldAtmosphere : MonoBehaviour
    {
        [Header("火星")]
        [SerializeField] float emberRate = 26f;
        [SerializeField] Color emberColor = new Color(1f, 0.55f, 0.18f, 0.9f);
        [Header("尘埃 / 烟雾")]
        [SerializeField] float dustRate = 5f;
        [SerializeField] Color dustColor = new Color(0.55f, 0.48f, 0.42f, 0.045f); // 原 0.1 在近景叠成一层灰雾、整体发白发闷
        [Header("远景火光（世界坐标，镜头前纵深 25～45m 的街道两侧）")]
        [SerializeField] Vector3[] fireGlows =
        {
            new Vector3(-6.5f, 1.6f, 32f), new Vector3(7.2f, 2.2f, 38f), new Vector3(-3.2f, 0.9f, 44f), new Vector3(4.6f, 1.2f, 27f),
            new Vector3(-5.2f, 0.8f, 16f), new Vector3(5.6f, 1.0f, 19f),   // 近景两侧残火（参考图左右废墟的明火）
        };
        [SerializeField] float fireGlowSize = 6f;
        [SerializeField] Color fireGlowColor = new Color(1f, 0.45f, 0.15f, 0.22f);

        Material _mat;
        SpriteRenderer[] _glows;
        float[] _phase;

        void Start()
        {
            var glowSprite = RuntimeSpriteFactory.GetSoftGlowSprite(64);
            _mat = new Material(ShaderLibrary.Sprite) { name = "AtmosphereParticles", mainTexture = glowSprite.texture };
            BuildParticles("Embers", emberRate, emberColor, new Vector2(0.04f, 0.12f), new Vector2(4f, 7f),
                new Vector3(16f, 4f, 30f), new Vector3(0f, 1.5f, 18f), new Vector2(0.25f, 0.7f), 0.6f, 10);
            // 尘烟只放在中远景（z 10～30），不再贴着镜头和小队铺一层灰
            BuildParticles("Dust", dustRate, dustColor, new Vector2(0.8f, 1.8f), new Vector2(6f, 10f),
                new Vector3(16f, 1.2f, 20f), new Vector3(0f, 0.5f, 20f), new Vector2(0.02f, 0.06f), 0.25f, 6);

            _glows = new SpriteRenderer[fireGlows.Length];
            _phase = new float[fireGlows.Length];
            for (int i = 0; i < fireGlows.Length; i++)
            {
                var go = new GameObject("FireGlow_" + i);
                go.transform.SetParent(transform, false);
                go.transform.position = fireGlows[i];
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = glowSprite;
                sr.color = fireGlowColor;
                sr.sortingOrder = -50;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.receiveShadows = false;
                go.transform.localScale = Vector3.one * fireGlowSize;
                _glows[i] = sr;
                _phase[i] = Random.Range(0f, 10f);
            }
        }

        void BuildParticles(string name, float rate, Color color, Vector2 size, Vector2 life, Vector3 box, Vector3 center,
            Vector2 riseSpeed, float noise, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = center;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = color;
            main.maxParticles = 220;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            vel.y = new ParticleSystem.MinMaxCurve(riseSpeed.x, riseSpeed.y);
            vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            var nz = ps.noise; nz.enabled = true; nz.strength = noise; nz.frequency = 0.4f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingOrder = sortingOrder;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }

        void Update()
        {
            if (_glows == null) return;
            var cam = Camera.main;
            float t = Time.time;
            for (int i = 0; i < _glows.Length; i++)
            {
                var g = _glows[i];
                if (g == null) continue;
                if (cam != null) g.transform.rotation = cam.transform.rotation;
                // 火光呼吸：两路正弦叠加的不规则明暗
                float f = 0.75f + 0.18f * Mathf.Sin(t * 2.3f + _phase[i]) + 0.07f * Mathf.Sin(t * 7.1f + _phase[i] * 2f);
                g.color = new Color(fireGlowColor.r, fireGlowColor.g, fireGlowColor.b, fireGlowColor.a * f);
            }
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
