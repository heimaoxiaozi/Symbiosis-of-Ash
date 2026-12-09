using System.Collections.Generic;
using SOA.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SOA.Runtime
{
    /// <summary>
    /// 2.5D 纸片人立绘与分层节点（参照 Tech_Spine_Ironjaw_Rigging 规范）：
    /// - 始终面向主摄像机（Y 轴柱面朝向 + 轻微仰角贴合 9:16 越肩镜头）；
    /// - 使用支持法线贴图与 Alpha Clipping 的 URP Lit / Standard 材质，实时响应冷月光方向光与安全屋暖篝火点光源，并向地面投射双面阴影；
    /// - 内置可替换变异模块子节点（对应 CompanionInstance.visualParts / OrganDevoured 事件）。
    /// </summary>
    public class Billboard25D : MonoBehaviour, IActorView
    {
        public enum Archetype { HumanoidAsh, QuadrupedIronjaw, WingedSeraph, EnemyGhoul, BossTyrant }

        [Header("2.5D 外观配置")]
        [SerializeField] string spriteId = "ash";
        [SerializeField] Archetype archetype = Archetype.HumanoidAsh;
        [SerializeField] Color bodyColor = new Color(0.28f, 0.32f, 0.38f, 1f);
        [SerializeField] Color accentColor = new Color(0.68f, 0.22f, 0.22f, 1f);
        [SerializeField] Color eyeColor = new Color(0.95f, 0.28f, 0.18f, 1f);
        [SerializeField] Vector2 cardSize = new Vector2(1.8f, 2.2f);
        [SerializeField] float cameraPitchBlend = 0.22f;

        [Header("节点引用（可选，空则自动构建）")]
        [SerializeField] MeshRenderer cardRenderer;
        [SerializeField] Transform mutationLayerRoot;

        Material _mat;
        Color _baseColor = Color.white;
        float _flashTimer;
        Camera _cam;
        string _boundInstanceId;
        readonly Dictionary<string, GameObject> _mutationOverlays = new Dictionary<string, GameObject>();

        void Awake()
        {
            _cam = Camera.main;
            EnsureCardVisual();
        }

        void OnEnable()
        {
            GameBootstrap.SessionReady += OnSessionReady;
            if (GameBootstrap.Session != null) OnSessionReady(GameBootstrap.Session);
        }

        void OnDisable()
        {
            GameBootstrap.SessionReady -= OnSessionReady;
            if (GameBootstrap.Session != null)
                GameBootstrap.Session.Bus.Unsubscribe<OrganDevoured>(OnOrganDevoured);
        }

        void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }

        void OnSessionReady(GameSession s)
        {
            s.Bus.Unsubscribe<OrganDevoured>(OnOrganDevoured);
            s.Bus.Subscribe<OrganDevoured>(OnOrganDevoured);
        }

        public void Configure(string id, Archetype kind, Color body, Color accent, Color eye, Vector2 size)
        {
            spriteId = id;
            archetype = kind;
            bodyColor = body;
            accentColor = accent;
            eyeColor = eye;
            cardSize = size;
            if (Application.isPlaying) RebuildMaterialTexture();
        }

        public void SetSpriteId(string newSpriteId)
        {
            if (string.IsNullOrEmpty(newSpriteId) || spriteId == newSpriteId) return;
            spriteId = newSpriteId;
            if (Application.isPlaying) RebuildMaterialTexture();
        }

        public void BindCompanionInstance(string instanceId, IList<string> visualParts)
        {
            _boundInstanceId = instanceId;
            ApplyVisualParts(visualParts);
        }

        public void ApplyVisualParts(IList<string> visualParts)
        {
            if (mutationLayerRoot == null) return;
            foreach (var kv in _mutationOverlays)
                if (kv.Value != null) kv.Value.SetActive(false);

            if (visualParts == null) return;
            foreach (var partId in visualParts)
            {
                if (string.IsNullOrEmpty(partId)) continue;
                var overlay = GetOrCreateMutationOverlay(partId);
                overlay.SetActive(true);
            }
        }

        // ---- IActorView（旧版概念卡片：只支持换外观和受击闪烁，其余为空实现）----
        public void Initialize(string artKey) => SetSpriteId(artKey);
        public void SetMoveVelocity(Vector3 velocity) { }
        public void TriggerAttack(Vector3 targetPos) { }
        public void TriggerHit() => Flash(Color.white, 0.08f);
        public void SetFacing(float dirX) { }

        public void Flash(Color flashColor, float duration)
        {
            if (_mat == null) return;
            _flashTimer = duration;
            SetMatColor(flashColor);
        }

        void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                // Y 轴面向摄像机 + 适度混合镜头俯仰角，保持 2.5D 纸片人立体感
                Vector3 toCam = _cam.transform.position - transform.position;
                Vector3 flat = new Vector3(toCam.x, 0f, toCam.z);
                if (flat.sqrMagnitude > 0.0001f)
                {
                    Quaternion yawRot = Quaternion.LookRotation(-flat.normalized, Vector3.up);
                    Quaternion fullRot = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(yawRot, fullRot, cameraPitchBlend);
                }
            }

            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.deltaTime;
                if (_flashTimer <= 0f) SetMatColor(_baseColor);
            }
        }

        void OnOrganDevoured(OrganDevoured evt)
        {
            if (string.IsNullOrEmpty(_boundInstanceId) || evt.instanceId != _boundInstanceId) return;
            if (string.IsNullOrEmpty(evt.visualPartId)) return;
            var overlay = GetOrCreateMutationOverlay(evt.visualPartId);
            overlay.SetActive(true);
        }

        void EnsureCardVisual()
        {
            if (cardRenderer == null)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "SpriteCard_25D";
                var col = quad.GetComponent<Collider>();
                if (col != null) Destroy(col);
                quad.transform.SetParent(transform, false);
                quad.transform.localPosition = new Vector3(0f, cardSize.y * 0.5f, 0f);
                quad.transform.localScale = new Vector3(cardSize.x, cardSize.y, 1f);
                cardRenderer = quad.GetComponent<MeshRenderer>();
            }
            if (mutationLayerRoot == null)
            {
                var root = new GameObject("MutationModules");
                root.transform.SetParent(cardRenderer.transform, false);
                root.transform.localPosition = new Vector3(0f, 0f, -0.02f);
                mutationLayerRoot = root.transform;
            }
            RebuildMaterialTexture();
        }

        void RebuildMaterialTexture()
        {
            if (cardRenderer == null) return;

            Texture2D albedo = null;
            Texture2D normalMap = null;
            Rect uvCrop = new Rect(0f, 0f, 1f, 1f);
            bool usingConceptArt = ConceptArtRegistry.Current != null
                && ConceptArtRegistry.Current.TryGetBillboard(spriteId, out albedo, out uvCrop);

            if (!usingConceptArt)
            {
                bool quad = archetype == Archetype.QuadrupedIronjaw;
                bool winged = archetype == Archetype.WingedSeraph;
                albedo = RuntimeSpriteFactory.CreateCharacterCutoutTexture(
                    spriteId, bodyColor, accentColor, eyeColor, quad, winged, out normalMap);
            }

            Shader shader = ShaderLibrary.Lit;
            if (_mat != null) Destroy(_mat);
            _mat = new Material(shader) { name = "Mat25D_" + spriteId };

            // 配置纹理、裁切 UV、Alpha Clipping（程序化剪影）与法线贴图响应双光源
            if (_mat.HasProperty("_BaseMap"))
            {
                _mat.SetTexture("_BaseMap", albedo);
                _mat.SetTextureScale("_BaseMap", new Vector2(uvCrop.width, uvCrop.height));
                _mat.SetTextureOffset("_BaseMap", new Vector2(uvCrop.x, uvCrop.y));
            }
            if (_mat.HasProperty("_MainTex"))
            {
                _mat.SetTexture("_MainTex", albedo);
                _mat.mainTextureScale = new Vector2(uvCrop.width, uvCrop.height);
                _mat.mainTextureOffset = new Vector2(uvCrop.x, uvCrop.y);
            }
            if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", _baseColor);
            if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", _baseColor);

            if (!usingConceptArt)
            {
                if (_mat.HasProperty("_AlphaClip"))
                {
                    _mat.SetFloat("_AlphaClip", 1f);
                    _mat.EnableKeyword("_ALPHATEST_ON");
                }
                if (_mat.HasProperty("_Cutoff")) _mat.SetFloat("_Cutoff", 0.35f);
                if (shader != null && shader.name == "Standard")
                {
                    _mat.SetFloat("_Mode", 1f);
                    _mat.EnableKeyword("_ALPHATEST_ON");
                    _mat.renderQueue = 2450;
                }
            }

            if (_mat.HasProperty("_Cull")) _mat.SetFloat("_Cull", 0f); // 双面可见
            if (_mat.HasProperty("_Smoothness")) _mat.SetFloat("_Smoothness", 0.25f);
            if (_mat.HasProperty("_BumpMap") && normalMap != null)
            {
                _mat.SetTexture("_BumpMap", normalMap);
                _mat.EnableKeyword("_NORMALMAP");
                if (_mat.HasProperty("_BumpScale")) _mat.SetFloat("_BumpScale", 1.35f);
            }

            cardRenderer.sharedMaterial = _mat;
            cardRenderer.shadowCastingMode = ShadowCastingMode.TwoSided;
            cardRenderer.receiveShadows = true;
        }

        void SetMatColor(Color c)
        {
            if (_mat == null) return;
            if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", c);
            if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", c);
        }

        GameObject GetOrCreateMutationOverlay(string partId)
        {
            if (_mutationOverlays.TryGetValue(partId, out var existing) && existing != null)
                return existing;

            // 对应 Tech_Spine_Ironjaw_Rigging 中的可替换变异模块（熔炉胸腔 / 孢子脊刺 / 虚空光环）
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Part_" + partId;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(mutationLayerRoot, false);

            Color partColor = new Color(0.85f, 0.32f, 0.12f, 1f);
            Vector3 localPos = new Vector3(0f, 0.12f, -0.05f);
            Vector3 localScale = new Vector3(0.28f, 0.22f, 0.12f);

            if (partId.Contains("spore"))
            {
                partColor = new Color(0.68f, 0.25f, 0.92f, 1f);
                localPos = new Vector3(0.05f, 0.26f, -0.05f);
                localScale = new Vector3(0.42f, 0.18f, 0.12f);
            }
            else if (partId.Contains("void") || partId.Contains("halo"))
            {
                partColor = new Color(0.42f, 0.12f, 0.85f, 1f);
                localPos = new Vector3(0f, 0.36f, -0.05f);
                localScale = new Vector3(0.36f, 0.14f, 0.12f);
            }
            else if (partId.Contains("furnace") || partId.Contains("magma"))
            {
                partColor = new Color(1f, 0.45f, 0.1f, 1f);
                localPos = new Vector3(-0.08f, 0.08f, -0.05f);
                localScale = new Vector3(0.30f, 0.24f, 0.12f);
            }

            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var m = new Material(ShaderLibrary.Unlit);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", partColor);
                if (m.HasProperty("_Color")) m.SetColor("_Color", partColor);
                r.sharedMaterial = m;
            }
            _mutationOverlays[partId] = go;
            return go;
        }
    }
}
