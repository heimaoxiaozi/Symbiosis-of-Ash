using System.Collections.Generic;

namespace SOA.Core.Data
{
    /// <summary>美术条目指向的配置对象类型。决定 key 如何与其它配置交叉校验。</summary>
    public enum ArtKind
    {
        Protagonist, // key 自由（如 "ash"）
        Companion,   // key = companions.json 中的伙伴 id
        Fusion,      // key = "fusion_" + 伙伴 id
        Monster,     // key = encounters.json 中的怪物 / 首领 id
        Zone,        // key = rules.json zones 中的 zoneId
        Safehouse,   // key 自由（如 "camp_gas_station"）
    }

    /// <summary>
    /// 图片资产 ↔ 配置 id 的唯一映射（StreamingAssets/Config/art.json）。
    /// - 显示名只在各自的配置里（nameZh / nameEn），这里不重复。
    /// - concept 是相对 Assets/_Project/Art/Concept/ 的路径（含扩展名）。
    /// - 裁切为归一化 UV [x, y, w, h]，原点在左下角（Unity 纹理坐标）。
    /// Editor 的 SOA → Rebuild Concept Art Registry 只读取本表生成 ConceptArtRegistry.asset。
    /// </summary>
    public class ArtEntryDef
    {
        public string key;
        public ArtKind kind;
        public string concept;
        public float[] billboardCrop = { 0f, 0f, 1f, 1f };
        public float[] portraitCrop = { 0.15f, 0.45f, 0.7f, 0.5f };

        /// <summary>
        /// 游戏内立绘（相对 Assets/_Project/Art/Sprites/，如 "Characters/hero_ash.png"）。
        /// 有值时 BillboardSpriteView 优先使用立绘；为空则回退到概念图裁切，再回退到程序化剪影。
        /// </summary>
        public string sprite;

        /// <summary>
        /// 可选：独立武器拆件图（同 sprite 的相对路径规则），挂在 WeaponPivot 下随准星偏转 / 后坐 / 挥砸。
        /// 为空表示武器画在本体立绘里（由 rig.hand 部位框跟随 WeaponPivot 运动）。
        /// </summary>
        public string weaponSprite;

        /// <summary>可选：飞行物拆件图（如泣环的荆棘环刃），由 ChakramProjectile 等飞行物使用；为空则用程序化回退。</summary>
        public string projectileSprite;

        /// <summary>
        /// 可选姿态整图（与 sprite 同尺寸、同裁切对齐，rig 共用）：coverSprite = Cover 掩体防御姿态；
        /// attackSprite = 出手 / 空手姿态（投掷类出手后、飞行物在空中时显示，本体不再画武器）。为空则一直用 sprite。
        /// </summary>
        public string coverSprite;
        public string attackSprite;
        /// <summary>
        /// attackSprite 与本体构图不同（如怪物正面攻击整图：抬手 / 扑击，部位框对不上）。true 时显示攻击图期间
        /// 部位骨骼动作归零，避免撕扯；默认 false = 与本体同构图（如 ash_fire / qihuan_throw_release）。
        /// </summary>
        public bool attackPoseFreeform;
        /// <summary>可选：爆发过载姿态整图（本角色 Burst 分段技能 / Full Burst 开火时显示）。</summary>
        public string burstSprite;

        // ---- 怪物扩展姿态（均与 sprite 同尺寸同对齐，自由构图：显示时部位骨骼动作归零） ----
        /// <summary>可选：3/4 侧身移动图（朝画面左）。横向移动速度占主导时显示。</summary>
        public string moveSideSprite;
        /// <summary>可选：侧身移动图的镜像（朝画面右，预先镜像好的图片文件，不做运行时翻转）。</summary>
        public string moveSideMirrorSprite;
        /// <summary>可选：出招前摇（预警）图。交火状态机处于起手阶段时显示，出手瞬间换 attackSprite。</summary>
        public string telegraphSprite;
        /// <summary>可选：受击硬直图。起手被打断（韧性削破）时短暂显示。</summary>
        public string staggerSprite;
        /// <summary>可选：待命整图（场上没有活着的敌人时显示，如波次之间 / 开场前；可与 coverSprite 同一张图）。</summary>
        public string standbySprite;

        /// <summary>可选：命中爆裂特效贴图（如泣环的 VFX/vfx_purple_lightning_burst.png）；为空用程序化爆闪。</summary>
        public string hitVfxSprite;

        /// <summary>立绘的分部位绑定（头 / 手 / 左右脚）。为空时使用通用人形默认值。</summary>
        public SpriteRigDef rig;
    }

    /// <summary>移动方式，决定 FootPivot 的动作模式。</summary>
    public enum Locomotion
    {
        Biped,      // 双足：左右脚交替
        Quadruped,  // 四足：手（前爪）与脚（另一前腿 / 后腿）按相位交替
        Hover,      // 悬浮：左右“脚”当作左右翼对称拍动，整体上下浮动
    }

    /// <summary>
    /// 一张立绘的分部位绑定。所有坐标为立绘内的归一化 UV（0~1，原点左下）。
    /// rect = [x, y, w, h]：该部位覆盖的区域（顶点权重 1，向外羽化）；pivot = [u, v]：该部位的转动关节点。
    /// </summary>
    public class SpriteRigDef
    {
        public Locomotion locomotion = Locomotion.Biped;
        /// <summary>立绘原图朝向：1 = 面朝右，-1 = 面朝左。用于翻转与“向前”动作的方向。</summary>
        public int baseFacing = 1;
        /// <summary>游戏内高度（米）。宽度按图片宽高比自动计算。</summary>
        public float worldHeight = 2f;
        /// <summary>悬浮离地高度（米），仅 Hover 使用。</summary>
        public float hoverHeight = 0f;
        /// <summary>躯干转动点（髋部），用于整体前倾与颠簸。</summary>
        public float[] bodyPivot = { 0.5f, 0.42f };
        public RigPartDef head;
        public RigPartDef hand;
        public RigPartDef footL;
        public RigPartDef footR;
        /// <summary>可选：臀部区域（椭圆范围 = rect，颠动中心 = pivot）。配了就只晃臀部这一块；不配则沿用整条横带（会连大腿 / 披风一起动）。</summary>
        public RigPartDef hip;
        /// <summary>可选：枪口 / 挥击 / 抛掷起点 [u, v]（MuzzlePoint）。缺省取 rig.hand 部位框远端。</summary>
        public float[] muzzle;
        /// <summary>可选：待机图里持握武器的中心（UV），投掷类飞行物回旋时落回这里（如泣环环刃在 idle_ready 图里的位置）。缺省 = muzzle。</summary>
        public float[] holdPoint;
        /// <summary>
        /// 蹲伏整图（coverSprite）的显示倍率，缺省 1。蹲伏图里人物占画面的比例比待机图小时（全身蹲姿 vs 越肩特写）调大，
        /// 让蹲下前后人物大小接近。合理范围 0.8 ~ 1.5（ArtConfigTests 校验）。
        /// </summary>
        public float coverScale = 1f;
        /// <summary>
        /// 可选：正面姿态图（coverSprite / standbySprite）里胸部的椭圆区域与弹跳中心（UV 以正面图为准）。
        /// 配了就在显示正面图时让这一块随呼吸、蹲起、受击做弹簧抖动；背面图显示时不动。
        /// </summary>
        public RigPartDef chest;
        /// <summary>
        /// 可选：披风飘动区域（rect）与挂点（pivot，披风系在肩 / 颈处）。cape 以本体（背面）图为准，capeFront 以正面姿态图为准，
        /// 只在对应姿态显示时飘；离挂点越远权重越大（披风尖端飘得最多，系结处不动）。
        /// </summary>
        public RigPartDef cape;
        public RigPartDef capeFront;
    }

    public class RigPartDef
    {
        public float[] rect;
        public float[] pivot;
    }
}
