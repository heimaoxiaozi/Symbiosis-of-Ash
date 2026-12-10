using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>非 Cartoon FX 素材的回池兜底：子粒子全部停止后 SetActive(false)。</summary>
    public class VfxAutoDisable : MonoBehaviour
    {
        ParticleSystem[] _ps;
        float _t;
        void OnEnable() { _t = 0f; if (_ps == null) _ps = GetComponentsInChildren<ParticleSystem>(true); }
        void Update()
        {
            _t += Time.deltaTime;
            if (_t < 0.25f) return;
            for (int i = 0; i < _ps.Length; i++) if (_ps[i] != null && _ps[i].IsAlive(false)) return;
            if (_t > 0.25f) gameObject.SetActive(false);
        }
    }
}
