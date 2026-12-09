using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 安全屋暖篝火点光源微弱闪烁，与冷月光方向光形成冷暖双光源对比。
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class CampfireFlicker : MonoBehaviour
    {
        [SerializeField] float baseIntensity = 4.2f;
        [SerializeField] float flickerAmplitude = 0.65f;
        [SerializeField] float flickerSpeed = 6.5f;

        Light _light;
        float _seed;

        void Awake()
        {
            _light = GetComponent<Light>();
            _seed = Random.Range(0f, 100f);
        }

        void Update()
        {
            if (_light == null) return;
            float n = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed) * 2f - 1f;
            _light.intensity = Mathf.Max(0.5f, baseIntensity + n * flickerAmplitude);
        }
    }
}
