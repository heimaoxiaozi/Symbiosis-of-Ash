using UnityEngine;
using UnityEngine.UI;

namespace SOA.Runtime
{
    public enum ProceduralSpriteKind
    {
        Circle,
        Ring,
        GothicReticle,
        EtchedFrame,
        ButtonFrame,
        BarFill,
        JoystickDial,
        SoftGlow,
    }

    /// <summary>
    /// 运行时补回程序化 Sprite。
    ///
    /// 为什么需要它：RuntimeSpriteFactory 生成的 Sprite / Texture2D 只存在于内存，不是资源文件。
    /// 编辑器里 SOA → Build Combat Sandbox 构建场景 / 预制体时直接把它们赋给 Image，
    /// 场景一保存引用就丢了；进入 Play 后这些 Image 的 sprite 为空，退化成纯色直角矩形
    /// （摇杆灰底方框、按钮浅灰底白字、准星红方块）。
    ///
    /// 用法：构建期调用 <see cref="Bind"/>，它会立即赋值（编辑器预览可见），
    /// 同时记下“该用哪种程序化 Sprite”，运行时 Awake 再按参数重新生成并赋值。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public class ProceduralSpriteBinding : MonoBehaviour
    {
        [SerializeField] ProceduralSpriteKind kind = ProceduralSpriteKind.Circle;
        [SerializeField] int size = 512;
        [Tooltip("EtchedFrame / ButtonFrame 的九宫格边宽")]
        [SerializeField] int border = 7;
        [Tooltip("ButtonFrame 的切角")]
        [SerializeField] int chamfer = 10;
        [Tooltip("Ring 的环宽（0~1，相对半径）")]
        [SerializeField] float thickness = 0.14f;

        public ProceduralSpriteKind Kind => kind;

        void Awake() => Apply();

        public void Apply()
        {
            var img = GetComponent<Image>();
            if (img == null) return;
            img.sprite = Create(kind, size, border, chamfer, thickness);
            if (kind == ProceduralSpriteKind.EtchedFrame || kind == ProceduralSpriteKind.ButtonFrame)
                img.type = Image.Type.Sliced;
        }

        public static Sprite Create(ProceduralSpriteKind kind, int size, int border, int chamfer, float thickness)
        {
            switch (kind)
            {
                case ProceduralSpriteKind.Ring: return RuntimeSpriteFactory.GetCircleSprite(size, thickness);
                case ProceduralSpriteKind.GothicReticle: return RuntimeSpriteFactory.GetGothicReticleSprite(size);
                case ProceduralSpriteKind.EtchedFrame: return RuntimeSpriteFactory.GetEtchedFrameSprite(size, border);
                case ProceduralSpriteKind.ButtonFrame: return RuntimeSpriteFactory.GetButtonFrameSprite(size, border, chamfer);
                case ProceduralSpriteKind.BarFill: return RuntimeSpriteFactory.GetBarFillSprite();
                case ProceduralSpriteKind.JoystickDial: return RuntimeSpriteFactory.GetJoystickDialSprite(size);
                case ProceduralSpriteKind.SoftGlow: return RuntimeSpriteFactory.GetSoftGlowSprite(size);
                default: return RuntimeSpriteFactory.GetCircleSprite(size, 0f);
            }
        }

        /// <summary>立即赋值并挂上绑定，保证保存后的场景 / 预制体在运行时也能拿回 Sprite。</summary>
        public static ProceduralSpriteBinding Bind(Image img, ProceduralSpriteKind kind, int size = 512,
            int border = 7, int chamfer = 10, float thickness = 0.14f)
        {
            if (img == null) return null;
            var b = img.GetComponent<ProceduralSpriteBinding>();
            if (b == null) b = img.gameObject.AddComponent<ProceduralSpriteBinding>();
            b.kind = kind;
            b.size = size;
            b.border = border;
            b.chamfer = chamfer;
            b.thickness = thickness;
            b.Apply();
            return b;
        }
    }
}
