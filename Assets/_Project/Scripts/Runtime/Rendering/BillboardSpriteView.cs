using System;
using System.Collections.Generic;
using SOA.Core;
using SOA.Core.Combat;
using SOA.Core.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace SOA.Runtime
{
    /// <summary>程序化动效参数（Inspector 可调）。长度类参数是“占角色高度的比例”，大小角色通用。</summary>
    [Serializable]
    public class ProceduralAnimProfile
    {
        [Header("移动 / 脚步")]
        [Tooltip("满速时每秒的步伐周期数")] public float stepFrequency = 1.7f;
        [Tooltip("达到满速步频的参考速度（米/秒）")] public float runSpeedReference = 5f;
        [Tooltip("腿部前后摆角（度）")] public float stepAngle = 20f;
        [Tooltip("抬脚高度（占身高比例）")] public float stepLift = 0.035f;
        [Tooltip("行走颠簸（占身高比例）")] public float bobHeight = 0.03f;
        [Tooltip("满速时向移动方向的前倾（度）")] [Range(0f, 20f)] public float leanAngle = 9f;
        [Tooltip("行走摆臂（度）")] public float armSwing = 10f;
        [Tooltip("移动时随步伐的整体侧倾摇摆（度）")] [Range(0f, 12f)] public float moveSideSway = 3.5f;

        [Header("待机 / 头部")]
        [Tooltip("呼吸频率（次/秒）")] public float breathFrequency = 0.35f;
        [Tooltip("呼吸起伏（占身高比例）")] public float breathAmount = 0.01f;
        [Tooltip("呼吸时头部点动（度）")] public float idleHeadAngle = 2.5f;
        [Tooltip("警觉微转幅度（度）")] public float alertTurnAngle = 4f;
        [Tooltip("警觉微转速度")] public float alertTurnSpeed = 0.45f;
        [Tooltip("移动 / 索敌时头部朝前注视的倾角（度）")] public float lookTiltAngle = 6f;

        [Header("攻击（蓄力 → 挥击 → 回位）")]
        public float attackWindup = 0.16f;
        public float attackStrike = 0.09f;
        public float attackRecover = 0.22f;
        [Tooltip("手 / 前爪扬起蓄力角（度）")] public float attackWindupAngle = 35f;
        [Tooltip("手 / 前爪挥击角（度）")] public float attackStrikeAngle = 55f;
        [Tooltip("挥击前伸距离（占身高比例）")] public float attackReach = 0.06f;
        [Tooltip("挥击 / 扑咬瞬间躯干前冲冲量（占身高比例）")] public float strikeLunge = 0.05f;
        [Tooltip("蓄力时头部后仰 / 挥击时压低（度）")] public float headWindupAngle = 10f;
        [Tooltip("蓄力时躯干后仰 / 挥击时前压（度）")] public float bodyWindupAngle = 6f;

        [Header("受击")]
        [Tooltip("各部位错位角（度）")] public float hitJitterAngle = 7f;
        [Tooltip("各部位错位距离（占身高比例）")] public float hitJitterOffset = 0.02f;
        [Tooltip("回弹速度（越大越快）")] public float hitRecover = 12f;

        [Header("悬浮（Hover）")]
        public float hoverBobFrequency = 0.6f;
        [Tooltip("悬浮起伏（占身高比例）")] public float hoverBobHeight = 0.03f;
        public float wingFlapFrequency = 1.2f;
        [Tooltip("翅膀拍动角（度）")] public float wingFlapAngle = 12f;
    }

    /// <summary>
    /// 2.5D 立绘角色表现（IActorView 的默认实现）：
    ///
    /// 外观来源优先级：CharacterSpriteRegistry 立绘（去底 PNG + 部位绑定）
    ///               → ConceptArtRegistry 概念图裁切（通用部位布局，仅开发包）
    ///               → RuntimeSpriteFactory 程序化剪影。
    ///
    /// 层级（运行时生成）：
    ///   View（本物体，每帧 Y 轴朝向镜头 + 后仰 backTiltDegrees）
    ///   ├─ Ground（始终水平）：BlobShadow 脚底投影 + FactionRing 阵营底圈
    ///   └─ RigRoot（localScale.x 负责左右翻转）
    ///      ├─ BodyRoot（躯干：颠簸 / 前倾 / 呼吸）
    ///      │   ├─ HeadPivot（头部）
    ///      │   ├─ WeaponPivot（武器 / 发射轴心：随准星偏转、独立后坐）
    ///      │   │   └─ HandPivot（手 / 武器 / 前爪）→ MuzzlePoint（枪口 / 挥击 / 抛掷起点）、WeaponSprite（可选独立武器拆件）
    ///      │   └─ MutationModules（器官变异部件）
    ///      ├─ FootPivot
    ///      │   ├─ FootL
    ///      │   └─ FootR
    ///      └─ BodySprite（SkinnedMeshRenderer：一张立绘铺在网格上，
    ///                     按部位框给顶点分配骨骼权重，部位之间平滑过渡，没有接缝）
    ///
    /// 以后换成拆件 Sprite 或 Spine 时，可以沿用这些挂点名，或者另写一个 IActorView 实现。
    /// </summary>
    [DisallowMultipleComponent]
    public class BillboardSpriteView : MonoBehaviour, IActorView, IActorAnimationIntents, ICombatPoseView, IWeaponMountView, ICoverOcclusionView
    {
        [Header("身份")]
        [SerializeField] string artKey = "ash";
        [SerializeField] ActorFaction faction = ActorFaction.Hero;
        [Tooltip("整体缩放（精英 / 首领放大）。有立绘时以 art.json 的 rig.worldHeight 为准，本值只影响缺图回退外观")]
        [SerializeField] float sizeScale = 1f;

        [Header("缺图回退（找不到立绘与概念图时的程序化剪影）")]
        [SerializeField] Billboard25D.Archetype fallbackArchetype = Billboard25D.Archetype.HumanoidAsh;
        [SerializeField] Color fallbackBody = new Color(0.28f, 0.32f, 0.38f);
        [SerializeField] Color fallbackAccent = new Color(0.68f, 0.22f, 0.22f);
        [SerializeField] Color fallbackEye = new Color(0.95f, 0.28f, 0.18f);
        [Tooltip("没有部位绑定数据时的默认高度（米）")]
        [SerializeField] float defaultHeight = 2.1f;

        [Header("2.5D 朝向")]
        [Tooltip("根节点后仰角度，适配俯视镜头，避免立绘被压扁")]
        [Range(0f, 30f)] [SerializeField] float backTiltDegrees = 4f; // 超低机位越肩：镜头近乎平视，只留轻微后仰
        [Tooltip("左右翻转所用时间（秒）")]
        [SerializeField] float flipTime = 0.12f;

        [Header("越肩战斗姿态（Cover 下沉 / 准星跟随）")]
        [Tooltip("Cover 时整张立绘下沉的高度（相对立绘高度），缩到前排掩体线后方")]
        [Range(0f, 0.95f)] [SerializeField] float coverSinkRatio = 0.56f; // 运行时由 CoverLineFitter 按透视算出（CoverOcclusion.CoverSinkRatio），保证蹲伏后整个人藏到墙后
        [Tooltip("Cover 时的整体缩放")]
        [Range(0.7f, 1.6f)] [SerializeField] float coverScale = 1f;   // 原 0.92：蹲下后人物明显缩水；现保持与瞄准时同大，个别角色再乘 art.json 的 rig.coverScale
        [Tooltip("Cover 时的亮度（1 = 不压暗）")]
        [Range(0.3f, 1f)] [SerializeField] float coverBrightness = 0.94f; // 原 0.72 把蹲伏立绘整体压暗发灰，现只极轻微压暗
        [Tooltip("Aiming ↔ Cover 过渡时间（秒），指数平滑")]
        [SerializeField] float coverBlendTime = 0.16f;
        [Tooltip("准星满偏时立绘水平位移（相对立绘高度）")]
        [Range(0f, 0.3f)] [SerializeField] float aimShiftRatio = 0.08f;
        [Tooltip("准星满偏时立绘微倾角（度）")]
        [Range(0f, 15f)] [SerializeField] float aimTiltDegrees = 5f;
        [Tooltip("准星上抬时立绘上提（相对立绘高度），探身瞄高处")]
        [Range(0f, 0.15f)] [SerializeField] float aimLiftRatio = 0.03f;
        [Header("武器挂点（WeaponPivot）")]
        [Tooltip("准星垂直满偏时武器抬 / 压角（度）")]
        [Range(0f, 30f)] [SerializeField] float weaponPitchDegrees = 12f;
        [Tooltip("准星水平满偏时武器摆角（度）")]
        [Range(0f, 30f)] [SerializeField] float weaponYawDegrees = 7f;
        [Tooltip("后坐时武器上挑（度 / 米后坐量）")]
        [SerializeField] float recoilMuzzleClimb = 90f;

        [Header("地面")]
        [SerializeField] bool blobShadow = true;
        [Tooltip("脚底阵营光圈。NIKKE 式战斗画面默认关闭，只保留软投影")]
        [SerializeField] bool factionRing = false;
        [Tooltip("投影 / 底圈相对角色宽度的比例")]
        [SerializeField] float groundScale = 0.6f;

        [Header("程序化动效")]
        [SerializeField] ProceduralAnimProfile anim = new ProceduralAnimProfile();
        [SerializeField] Color hitFlashColor = new Color(1f, 0.93f, 0.86f); // 暖白，避免冷白死白
        [SerializeField] float hitFlashDuration = 0.07f;
        [Tooltip("受击提亮强度（自发光 = 立绘 × 颜色 × 强度）。超过 1 细节开始洗白")]
        [Range(0f, 1f)] [SerializeField] float hitFlashIntensity = 0.45f;
        [Tooltip("原画还原度：立绘颜色有多少直接按原画输出（走自发光通道，不受冷月光 / 环境光染色），其余才受场景光照明暗。\n" +
                 "0 = 纯受光（会被冷色月光与环境光洗灰），1 = 完全不受光。默认 0.85：色彩浓郁通透，又保留一点受光层次。")]
        [Range(0f, 1f)] [SerializeField] float artFidelity = 1f;   // 1 = 完全按原画输出：场景冷光不再把立绘刷灰（对齐参考图通透度）
        [Tooltip("显示器官 / 变异部位的程序化占位球（调试用，默认关）")]
        [SerializeField] bool showMutationPlaceholders = false;

        [Header("方案 A：攻击时下半身 / 臀部跟随微弹动（仅小队；弹簧阻尼，幅度克制）")]
        [SerializeField] bool hipBounce = true;
        [Tooltip("臀部带中心高度（立绘 UV，0 = 脚底，1 = 头顶）")]
        [Range(0.15f, 0.7f)] [SerializeField] float hipBandCenter = 0.40f;
        [Tooltip("臀部带半高（UV）：带内权重满额")]
        [Range(0.02f, 0.3f)] [SerializeField] float hipBandHalfHeight = 0.09f;
        [Tooltip("臀部带上下羽化（UV）：向躯干 / 大腿平滑过渡，不出折痕")]
        [Range(0.02f, 0.3f)] [SerializeField] float hipBandFeather = 0.12f;
        [Tooltip("臀部骨骼从躯干分走的最大权重（脚 / 手 / 头部位框内始终归各自骨骼，脚底不受影响）")]
        [Range(0f, 1f)] [SerializeField] float hipMaxWeight = 0.85f;
        [Tooltip("每次出手给臀部的冲量（占身高比例 / 秒）")]
        [Range(0f, 0.5f)] [SerializeField] float hipImpulse = 0.16f;
        [Tooltip("弹簧刚度（越大回弹越干脆、频率越高）")]
        [Range(20f, 800f)] [SerializeField] float hipStiffness = 260f;
        [Tooltip("阻尼（越大越快停住；约 2√刚度 为临界阻尼）")]
        [Range(1f, 60f)] [SerializeField] float hipDamping = 17f;
        [Tooltip("最大位移（占身高比例），防止连射叠加过大")]
        [Range(0f, 0.06f)] [SerializeField] float hipMaxOffset = 0.022f;
        [Tooltip("位移中向后（逆出手方向）的分量比例；其余为下压")]
        [Range(0f, 1f)] [SerializeField] float hipBackRatio = 0.35f;
        [Tooltip("下压时的横向挤压回弹（压扁比例 / 单位位移）")]
        [Range(0f, 3f)] [SerializeField] float hipSquash = 1.2f;
        [Tooltip("蹲伏（掩体姿态图）时的幅度倍率")]
        [Range(0f, 1f)] [SerializeField] float hipCoverScale = 0.6f;

        [Header("受击震动（只动受击者自身，掩体 / 镜头不跟着震）")]
        [Tooltip("受击时整体（RigRoot）微后坐 + 抖动幅度（占身高比例）")]
        [Range(0f, 0.05f)] [SerializeField] float hitBodyShake = 0.012f;
        [Tooltip("敌方各部位错位倍率：大体型怪物逐部位错位会把整图撕出锯齿错边，默认只做整体抖动")]
        [Range(0f, 1f)] [SerializeField] float enemyPartJitter = 0.2f;

        [Header("动作重量感（去机械化）")]
        [Tooltip("受击击退弹簧：冲量（占身高比例 / 秒）。取代旧的高频正弦抖动，被打得往后一顿再弹回")]
        [Range(0f, 1f)] [SerializeField] float hitKnockImpulse = 0.22f;
        [Range(20f, 600f)] [SerializeField] float hitKnockStiffness = 170f;
        [Range(1f, 60f)] [SerializeField] float hitKnockDamping = 13f;
        [Tooltip("落地 / 出招的挤压回弹（压扁比例上限）")]
        [Range(0f, 0.3f)] [SerializeField] float squashMax = 0.12f;
        [Tooltip("收招回位的过冲量（EaseOutBack，0 = 无过冲）")]
        [Range(0f, 3f)] [SerializeField] float recoverOvershoot = 1.4f;

        [Header("FULL BURST 姿态（小队）")]
        [Tooltip("Full Burst 期间整体放大")]
        [Range(0f, 0.2f)] [SerializeField] float burstScale = 0.06f;
        [Tooltip("进入 Full Burst 时大招姿态整图的亮相时长（秒），之后回到正常攻击动作")]
        [Range(0f, 3f)] [SerializeField] float fullBurstPoseSeconds = 0.9f;
        [Tooltip("Full Burst 期间向准星方向前压的倾角（度）")]
        [Range(0f, 10f)] [SerializeField] float burstLeanDegrees = 3.5f;
        [Tooltip("爆发光环颜色（缺省按角色：烬金橙 / 铁证熔岩橙 / 泣环紫电）")]
        [SerializeField] Color burstAuraColor = new Color(0f, 0f, 0f, 0f);

        [Header("待机生命感（小队）")]
        [Tooltip("呼吸时胸腔起伏：躯干纵向缩放幅度（0 = 关闭）")]
        [Range(0f, 0.04f)] [SerializeField] float chestBreathScale = 0.014f;
        [Tooltip("重心慢换：臀部左右摆角（度），像站久了在两条腿之间换重心")]
        [Range(0f, 5f)] [SerializeField] float weightShiftDegrees = 1.6f;
        [Tooltip("重心慢换的周期（秒）")]
        [Range(1f, 12f)] [SerializeField] float weightShiftPeriod = 4.6f;
        [Tooltip("躯干对重心摆动的反向补偿比例（腰扭、肩稳）")]
        [Range(0f, 1f)] [SerializeField] float weightShiftCounter = 0.45f;

        [Header("胸部弹跳（正面姿态图：蹲伏 / 待命；需 art.json rig.chest）")]
        [Tooltip("总开关")]
        [SerializeField] bool chestBounce = true;
        [Tooltip("弹簧刚度：越大抖得越快")]
        [Range(20f, 600f)] [SerializeField] float chestStiffness = 150f;
        [Tooltip("弹簧阻尼：越小晃得越久（欠阻尼 = 会回弹几下）")]
        [Range(1f, 40f)] [SerializeField] float chestDamping = 5f;
        [Tooltip("位移上限（占身高比例）")]
        [Range(0f, 0.05f)] [SerializeField] float chestMaxOffset = 0.03f;
        [Tooltip("跟随呼吸的起伏（占身高比例）：弹簧追着呼吸走，自然带一点滞后和回弹")]
        [Range(0f, 0.02f)] [SerializeField] float chestBreathFollow = 0.009f;
        [Tooltip("蹲下 / 转入待命 / 受击时的冲量")]
        [Range(0f, 3f)] [SerializeField] float chestImpulse = 2.2f;
        [Tooltip("位移时的压扁 / 拉伸比例")]
        [Range(0f, 6f)] [SerializeField] float chestSquash = 3.2f;
        [Tooltip("胸部椭圆内满权重的上限")]
        [Range(0f, 1f)] [SerializeField] float chestMaxWeight = 0.85f;

        [Header("披风飘动（需 art.json rig.cape / rig.capeFront）")]
        [SerializeField] bool capeFlutter = true;
        [Tooltip("飘动摆角（度）")]
        [Range(0f, 20f)] [SerializeField] float capeSwayDegrees = 9f;
        [Tooltip("飘动频率（次 / 秒）")]
        [Range(0.1f, 4f)] [SerializeField] float capeSwayFrequency = 0.9f;
        [Tooltip("尖端随飘动的伸缩（模拟布料被风撑开 / 收回）")]
        [Range(0f, 0.15f)] [SerializeField] float capeStretch = 0.05f;
        [Tooltip("蹲起 / 转身 / 受击 / 开火时甩动的冲量（度）")]
        [Range(0f, 30f)] [SerializeField] float capeKickDegrees = 9f;
        [Tooltip("披风权重上限")]
        [Range(0f, 1f)] [SerializeField] float capeMaxWeight = 0.9f;

        [Header("网格")]
        [Range(4, 32)] [SerializeField] int gridColumns = 12;
        [Range(4, 40)] [SerializeField] int gridRows = 16;
        [Tooltip("部位边界的权重羽化宽度（UV）")]
        [SerializeField] float partFeather = 0.05f;

        // ---- 运行时 ----
        Transform _ground, _rigRoot, _body, _head, _hand, _footPivot, _footL, _footR, _mutationRoot, _hip;
        Vector3 _hipRest;
        Transform _chest, _chestH;      // _chest 分躯干的权重；_chestH 分手部骨骼的权重（挂在手下，背面瞄准时跟着手走，不撕扯肩臂）
        Vector3 _chestRest, _chestHRest;
        SpringState _chestSpring;
        bool _standby, _frontPoseShown;
        float _frontScaleBlend;
        // 死亡焚化：白热一闪 → 橙红灼烧 → 焦黑，同时身体往下塌缩（怪物死亡，EnemyActor.Die 驱动）
        float _deathT = -1f, _deathDur = 0.7f;

        [Header("四足怪物的生物感动作（畸变爬行者等：抽搐、扭爬、蓄力压低、扑击、硬直后仰）")]
        [SerializeField] bool creatureMotion = true;
        [Tooltip("头部突然抽搐的最大角度（度）")]
        [SerializeField] float creatureTwitchDegrees = 16f;
        [Tooltip("爬行时身体左右扭动角度（度）")]
        [SerializeField] float creatureCrawlRoll = 6f;
        [Tooltip("扑击时整只往镜头冲的放大比例")]
        [SerializeField] float creatureLungeScale = 0.24f;
        float _twA, _twV, _twTarget, _twNext, _teleK, _lungeT = -1f, _stagKick, _stagSign = 1f;
        Transform _cape, _capeFront;
        SpringState _capeSpring;
        SpringState _hipSpring;
        SpringState _knockX, _knockY, _squash;   // 受击击退 / 挤压回弹（Core SpringDamper）
        float _burstBlend, _burstPop;
        bool _wasFullBurst;
        SpriteRenderer _aura;             // 臀部弹簧（占身高比例），积分走 Core 的 SpringDamper
        float _lastKick;
        SkinnedMeshRenderer _smr;
        Mesh _mesh;
        Material _mat;
        Texture2D _texIdle, _shownTex;   // 姿态整图：待机（sprite）/ 当前显示
        bool _handEmpty;
        bool _attackPoseHeld; // 怪物交火：由 MonsterCombatPlanner 显式驱动的攻击姿态保持（起手→出手），不靠脉冲计时
        float _attackPoseUntil = -1f, _burstPoseUntil = -1f;
        // 当前显示的姿态图是否与本体同构图（rig 部位框对得上）：待机 / 出手图 = 1；掩体 / 爆发图（构图不同）= 0。
        // 为 0 时不再按部位框扭动武器 / 手 / 头（只保留整体下沉、呼吸与 RecoilShaker 的整体微幅传导），避免错位撕扯与双重乱晃。
        float _poseRig = 1f;
        Camera _cam;
        CharacterSpriteRegistry.Entry _rig;
        float _height, _width, _hover;
        Vector3 _bodyRest, _headRest, _handRest, _footLRest, _footRRest;
        bool _built;

        Vector3 _targetVel, _vel;
        float _velStamp = -1f;
        float _moveBlend, _phase, _facing = 1f, _flip = 1f;
        bool _facingExplicit; // 只有显式 SetFacing 过才按 baseFacing 翻转；否则保持原图朝向
        bool _inCover;
        Transform _weaponPivot, _muzzle, _holdPoint;
        Vector3 _weaponRest, _barrelDir = Vector3.right;
        float _weaponKick;
        GameObject _weaponSprite;
        Material _weaponMat;
        float _coverBlend;            // 0 = Aiming，1 = Cover（平滑后）
        SpringState _coverSpring;
        bool _coverShownPrev;
        float _aimX, _aimY;           // 准星偏移 -1..1（Actor 推送，已由 Core 平滑）
        float _appliedBrightness = 1f;
        float _attackT = -1f, _flashT, _flashDur, _jitter;
        Color _flashColor = Color.white;
        Vector4 _jitterSigns;
        float _noiseSeed;

        string _boundInstanceId;
        readonly Dictionary<string, GameObject> _mutationOverlays = new Dictionary<string, GameObject>();

        public string ArtKey => artKey;
        public Transform BodyRoot => _body;
        public Transform HeadPivot => _head;
        public Transform HandPivot => _hand;
        public Transform FootPivot => _footPivot;

        /// <summary>编辑器 / 生成器配置入口（不会立即构建，Start 或 Initialize 时构建）。</summary>
        public void Configure(string key, ActorFaction side, float scale, Billboard25D.Archetype fallback,
            Color body, Color accent, Color eye)
        {
            artKey = key;
            faction = side;
            sizeScale = scale;
            fallbackArchetype = fallback;
            fallbackBody = body;
            fallbackAccent = accent;
            fallbackEye = eye;
            if (Application.isPlaying && _built) Initialize(artKey);
        }

        void Awake()
        {
            _noiseSeed = UnityEngine.Random.value * 100f;
            // 个体差异：同屏同类怪 / 小队成员的步态、呼吸不再同相同速（取消“复制粘贴”感）
            _phase = UnityEngine.Random.value * Mathf.PI * 2f;
            _tempo = UnityEngine.Random.Range(0.88f, 1.12f);
            _breathOffset = UnityEngine.Random.value * Mathf.PI * 2f;
        }

        float _tempo = 1f, _breathOffset, _extraShade = 1f, _sideLean, _quadRock;

        [Header("场景融合")]
        [Tooltip("小队 / 伙伴立绘的环境色调（废墟暖尘光），乘在原画上，减轻“贴图感”")]
        [SerializeField] Color squadEnvTint = new Color(1f, 0.95f, 0.88f, 1f);
        [Tooltip("敌人纵深雾化：远于该距离（米，距镜头）开始压暗")]
        [SerializeField] float hazeNear = 14f;
        [Tooltip("敌人纵深雾化：该距离及更远时的明暗")]
        [SerializeField] float hazeFar = 38f;
        [Range(0.4f, 1f)] [SerializeField] float hazeFarBrightness = 0.72f;
        [Tooltip("横向移动时朝移动方向的侧倾（度 / 满速）")]
        [Range(0f, 15f)] [SerializeField] float strafeLeanDegrees = 3f;
        [Tooltip("正面怪物平面内倾角（摇摆 / 侧倾 / 前倾）的总倍率；体型越高还会再按 3m / 身高收敛")]
        [Range(0f, 1f)] [SerializeField] float enemyRollScale = 0.5f;

        /// <summary>额外明暗倍率（进场从烟尘中显形等），1 = 原画。</summary>
        public void SetShadeMultiplier(float k) => _extraShade = Mathf.Clamp(k, 0f, 1.5f);

        void Start()
        {
            if (!_built) Initialize(artKey);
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
            {
                var bus = GameBootstrap.Session.Bus;
                bus.Unsubscribe<OrganDevoured>(OnOrganDevoured);
                bus.Unsubscribe<EncounterStarted>(OnEncounterStarted);
                bus.Unsubscribe<WaveStarted>(OnWaveStarted);
                bus.Unsubscribe<WaveCleared>(OnWaveCleared);
                bus.Unsubscribe<EncounterCompleted>(OnEncounterCompleted);
                bus.Unsubscribe<EncounterFailed>(OnEncounterFailed);
            }
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_mat != null) Destroy(_mat);
        }

        void OnSessionReady(GameSession s)
        {
            s.Bus.Unsubscribe<OrganDevoured>(OnOrganDevoured);
            s.Bus.Subscribe<OrganDevoured>(OnOrganDevoured);
            s.Bus.Unsubscribe<EncounterStarted>(OnEncounterStarted); s.Bus.Subscribe<EncounterStarted>(OnEncounterStarted);
            s.Bus.Unsubscribe<WaveStarted>(OnWaveStarted); s.Bus.Subscribe<WaveStarted>(OnWaveStarted);
            s.Bus.Unsubscribe<WaveCleared>(OnWaveCleared); s.Bus.Subscribe<WaveCleared>(OnWaveCleared);
            s.Bus.Unsubscribe<EncounterCompleted>(OnEncounterCompleted); s.Bus.Subscribe<EncounterCompleted>(OnEncounterCompleted);
            s.Bus.Unsubscribe<EncounterFailed>(OnEncounterFailed); s.Bus.Subscribe<EncounterFailed>(OnEncounterFailed);
        }

        // 待命：场上没有活着的敌人（开场前 / 波次之间 / 遭遇结束）。只有小队显示待命图。
        void OnEncounterStarted(EncounterStarted e) => SetStandby(true);
        void OnWaveStarted(WaveStarted e) => SetStandby(false);
        void OnWaveCleared(WaveCleared e) => SetStandby(true);
        void OnEncounterCompleted(EncounterCompleted e) => SetStandby(true);
        void OnEncounterFailed(EncounterFailed e) => SetStandby(true);

        void SetStandby(bool on)
        {
            if (faction == ActorFaction.Enemy || _standby == on) return;
            _standby = on;
            if (!_built) return;
            Squash(on ? 0.3f : -0.25f);   // 转身那一拍挤压回弹，把换图藏进动作里
            KickHip(0.5f);
            KickChest(on ? 1f : 0.6f);
            KickCape(on ? 0.8f : -0.8f);
            UpdatePoseTexture();
        }

        // ======================= IActorView =======================

        public void Initialize(string key)
        {
            if (!string.IsNullOrEmpty(key)) artKey = key;
            Build();
        }

        /// <summary>整体明暗（Cover 压暗）：改材质主色，只在变化时写，避免每帧 SetColor。</summary>
        float _shadeBrightness = 1f, _appliedFlashK = -1f, _hazeShade = 1f;

        /// <summary>记录当前明暗（Cover 压暗等），实际写材质在 ApplyShading。</summary>
        void ApplyBrightness(float b) => _shadeBrightness = b;

        /// <summary>
        /// 立绘着色 = 原画底色（自发光通道 × artFidelity × 明暗）+ 少量受光（主色 × (1 − artFidelity) × 明暗）+ 受击泛白脉冲。
        /// 非受击帧泛白分量严格为 0；只有数值变化时才写材质。
        /// </summary>
        void ApplyShading(float flashK)
        {
            if (_mat == null) return;
            float b = _shadeBrightness * _extraShade * _hazeShade;
            if (Mathf.Abs(b - _appliedBrightness) < 0.004f && Mathf.Abs(flashK - _appliedFlashK) < 0.004f) return;
            _appliedBrightness = b;
            _appliedFlashK = flashK;
            float lit = (1f - artFidelity) * b;
            var baseCol = new Color(lit, lit, lit, 1f);
            if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", baseCol);
            if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", baseCol);
            var tint = faction == ActorFaction.Enemy ? Color.white : squadEnvTint;
            var emis = tint * (artFidelity * b);
            if (flashK > 0f) emis += _flashColor * (Mathf.Min(hitFlashIntensity, 1f) * flashK);
            emis.a = 1f;
            if (_mat.HasProperty(ActorMaterialFactory.EmissionColor)) _mat.SetColor(ActorMaterialFactory.EmissionColor, emis);
            // 独立武器层（铁证重锤 / 泣环环刃等）同样走原画还原，否则武器发灰、与身体色差
            if (_weaponMat != null)
            {
                if (_weaponMat.HasProperty("_BaseColor")) _weaponMat.SetColor("_BaseColor", baseCol);
                if (_weaponMat.HasProperty("_Color")) _weaponMat.SetColor("_Color", baseCol);
                if (_weaponMat.HasProperty(ActorMaterialFactory.EmissionColor)) _weaponMat.SetColor(ActorMaterialFactory.EmissionColor, emis);
            }
        }

        public void SetMoveVelocity(Vector3 velocity)
        {
            velocity.y = 0f;
            _targetVel = velocity;
            _velStamp = Time.time;
        }

        public void TriggerAttack(Vector3 targetPos)
        {
            _attackT = 0f;
            _lungeT = 0f;
            KickHip(1f);
            KickCape(0.12f);
            // 越肩纵深交火：出招不再按目标左右翻转立绘（CLAUDE.md 红线 3 “不做横向翻转”），
            // 朝向只由准星安全扇形偏转（PlayerActor.UpdateAim）驱动。需要显式朝向时仍可调用 SetFacing。
        }

        public void TriggerHit() => Flash(hitFlashColor, hitFlashDuration);

        public void SetFacing(float dirX)
        {
            if (Mathf.Abs(dirX) > 0.0001f) { _facing = Mathf.Sign(dirX); _facingExplicit = true; }
        }

        public void SetCombatPose(bool inCover, float aimX, float aimY)
        {
            _inCover = inCover;
            _aimX = Mathf.Clamp(aimX, -1f, 1f);
            _aimY = Mathf.Clamp(aimY, -1f, 1f);
        }

        // ======================= IActorAnimationIntents（接 Spine 2D 的只读预留） =======================
        // 这些意图量描述“此刻该播什么”，不含任何 2.5D 立绘细节；换成 Spine 实现时读同样的量驱动状态机即可。

        public ActorAnimState CurrentAnimState
        {
            get
            {
                if (_flashT > 0f) return ActorAnimState.Hit;
                if (_attackT >= 0f) return ActorAnimState.Attack;
                if (_built && _rig.locomotion == Locomotion.Hover) return ActorAnimState.Hover;
                return _moveBlend > 0.1f ? ActorAnimState.Move : ActorAnimState.Idle;
            }
        }

        public float LocomotionBlend => _moveBlend;

        public bool IsHover => _built && _rig.locomotion == Locomotion.Hover;

        // ======================= 兼容 Billboard25D 的扩展 =======================

        /// <summary>受击泛白（可指定颜色，例如暴击泛红）。同时触发各部位错位回弹。</summary>
        public void Flash(Color color, float duration)
        {
            _flashT = Mathf.Max(0.01f, duration);
            _flashDur = _flashT;
            _flashColor = color;
            _jitter = 1f;
            _jitterSigns = new Vector4(RandSign(), RandSign(), RandSign(), RandSign());
            // 击退：往下 / 侧后方向一顿（有重量的受击），由弹簧带回原位
            _knockX = SpringDamper.Kick(_knockX, hitKnockImpulse * 0.45f * _jitterSigns.x);
            _knockY = SpringDamper.Kick(_knockY, -hitKnockImpulse);
            Squash(0.5f);
            KickChest(0.7f);
            KickCape(0.6f);
        }

        /// <summary>
        /// 四足怪物的生物感：只叠加在 RigRoot（整图姿态也生效）和头骨上，不改交火逻辑。
        ///   · 头部不定时抽搐（快弹簧，突然一甩再慢慢回正）+ 细碎颤动，像不受控制的畸变体
        ///   · 爬行：随步频左右扭身 + 一窜一窜地起伏
        ///   · 起手：身体压低、越蓄越抖
        ///   · 出手：整只猛地往镜头扑（放大）再收回
        ///   · 硬直：往一侧仰甩再回弹
        /// </summary>
        void UpdateCreatureMotion(float dt, float t, float H)
        {
            if (!creatureMotion || faction != ActorFaction.Enemy || _rig == null || _rig.locomotion != Locomotion.Quadruped || _deathT >= 0f) return;

            // 头部抽搐：随机时刻给一个新目标角，快弹簧追过去；目标本身慢慢回零
            if (t >= _twNext)
            {
                _twTarget = UnityEngine.Random.Range(-1f, 1f) * creatureTwitchDegrees;
                if (UnityEngine.Random.value < 0.3f) _twTarget *= 0.25f;                 // 有时只是小抽一下
                _twNext = t + UnityEngine.Random.Range(0.45f, 1.5f) * (_telegraphHeld ? 0.5f : 1f);
            }
            _twTarget = Mathf.MoveTowards(_twTarget, 0f, dt * creatureTwitchDegrees * 0.5f);
            _twV += ((_twTarget - _twA) * 320f - _twV * 20f) * dt;
            _twA += _twV * dt;

            float crawl = _moveBlend;
            float tremor = (Mathf.PerlinNoise(t * 17f, _noiseSeed) - 0.5f) * 2f;
            float roll = Mathf.Sin(_phase) * creatureCrawlRoll * crawl;
            float skitter = Mathf.Abs(Mathf.Sin(_phase * 2f)) * 0.03f * H * crawl;

            // 起手蓄力：压低 + 越来越抖
            _teleK = Mathf.MoveTowards(_teleK, _telegraphHeld ? 1f : 0f, dt * (_telegraphHeld ? 2.5f : 8f));
            float crouch = _teleK * 0.12f;
            float shakeX = Mathf.Sin(t * 47f + _noiseSeed) * (0.004f + 0.01f * _teleK * _teleK) * H * _teleK;

            // 扑击：0.09s 猛冲到最大，再 0.25s 收回
            float pop = 0f;
            if (_lungeT >= 0f)
            {
                _lungeT += dt;
                pop = _lungeT < 0.09f ? 1f - (1f - _lungeT / 0.09f) * (1f - _lungeT / 0.09f) : 1f - Smooth((_lungeT - 0.09f) / 0.25f);
                if (_lungeT >= 0.34f) _lungeT = -1f;
            }

            // 硬直：往一侧仰甩，欠阻尼回弹
            _stagKick = Mathf.MoveTowards(_stagKick, 0f, dt * 2.2f);
            float stagAngle = _stagKick * _stagKick * 12f * _stagSign * Mathf.Cos((1f - _stagKick) * 14f);

            _rigRoot.localRotation *= Quaternion.Euler(0f, 0f, roll + _twA * 0.3f + tremor * (0.6f + 1.4f * crawl) + stagAngle);
            _rigRoot.localPosition += new Vector3(shakeX, skitter + pop * 0.06f * H, 0f);
            float big = 1f + creatureLungeScale * pop;
            float shrink = 1f - 0.06f * _stagKick;
            var ls = _rigRoot.localScale;
            _rigRoot.localScale = new Vector3(ls.x * (1f + crouch * 0.45f) * big * shrink, ls.y * (1f - crouch) * big * shrink, ls.z);

            // 头骨额外抽搐（只在待机图时，整图姿态的部位框对不上）
            if (_head != null && _poseRig > 0.5f)
                _head.localRotation *= Quaternion.Euler(0f, 0f, _twA + tremor * 2f);
        }

        /// <summary>死亡焚化：seconds 内白热 → 灼烧 → 焦黑并塌缩。播完由调用方停用物体。</summary>
        public void PlayDeath(float seconds)
        {
            _deathDur = Mathf.Max(0.1f, seconds);
            _deathT = 0f;
            _jitter = 1f;
            _jitterSigns = new Vector4(RandSign(), RandSign(), RandSign(), RandSign());
        }

        /// <summary>对象池复用：清掉上一次的死亡状态，强制下一帧重写材质。</summary>
        public void ResetDeath()
        {
            _deathT = -1f;
            _appliedBrightness = -1f;
            _appliedFlashK = -1f;
        }

        public bool IsDying => _deathT >= 0f;

        void UpdateDeath(float dt, float H)
        {
            if (_deathT < 0f || _mat == null) return;
            _deathT += dt;
            float k = Mathf.Clamp01(_deathT / _deathDur);
            // 颜色：0~0.12 白热 → 0.12~0.55 橙红灼烧（亮度 >1，URP Bloom 会泛光）→ 0.55~1 焦黑
            Color hot = new Color(2.2f, 2.0f, 1.7f), burn = new Color(1.9f, 0.5f, 0.12f), ash = new Color(0.06f, 0.03f, 0.03f);
            Color emis = k < 0.12f ? Color.Lerp(hot, burn, k / 0.12f)
                       : k < 0.55f ? Color.Lerp(burn, burn * 0.55f, (k - 0.12f) / 0.43f)
                       : Color.Lerp(burn * 0.55f, ash, (k - 0.55f) / 0.45f);
            // 灼烧期轻微明灭，像在烧
            if (k > 0.12f && k < 0.7f) emis *= 0.85f + 0.15f * Mathf.Sin(_deathT * 55f);
            emis.a = 1f;
            var black = new Color(0f, 0f, 0f, 1f);
            if (_mat.HasProperty("_BaseColor")) _mat.SetColor("_BaseColor", black);
            if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", black);
            if (_mat.HasProperty(ActorMaterialFactory.EmissionColor)) _mat.SetColor(ActorMaterialFactory.EmissionColor, emis);
            if (_weaponMat != null && _weaponMat.HasProperty(ActorMaterialFactory.EmissionColor)) _weaponMat.SetColor(ActorMaterialFactory.EmissionColor, emis);
            _appliedBrightness = -1f;   // 复用时 ApplyShading 必须重写

            // 形体：立绘是一张平面，压扁 / 塌缩会像纸片倒下，所以只做等比例收缩：
            // 灼烧期微微缩小，最后 15% 快速缩没，同时 EnemyActor 在原地炸出灰烬盖住消失瞬间
            float shrink = k < 0.85f ? 1f - 0.1f * (k / 0.85f) : Mathf.Lerp(0.9f, 0.35f, Mathf.SmoothStep(0f, 1f, (k - 0.85f) / 0.15f));
            _rigRoot.localScale *= shrink;
            float shake = (1f - k) * 0.012f * H;
            _rigRoot.localPosition += new Vector3(Mathf.Sin(_deathT * 71f) * shake, 0f, 0f);
        }

        /// <summary>挤压回弹冲量（落地 / 重击 / 受击）：正值 = 压扁，负值 = 拉长。</summary>
        public void Squash(float strength)
        {
            _squash = SpringDamper.Kick(_squash, squashMax * 9f * strength);
        }

        public void BindCompanionInstance(string instanceId, IList<string> visualParts)
        {
            _boundInstanceId = instanceId;
            ApplyVisualParts(visualParts);
        }

        public void ApplyVisualParts(IList<string> visualParts)
        {
            if (_mutationRoot == null) return;
            foreach (var kv in _mutationOverlays) if (kv.Value != null) kv.Value.SetActive(false);
            // 器官 / 变异部位的程序化占位球（默认橙色、挂在 BodyRoot 下贴近脚底）是早期调试占位：
            // 会随呼吸 / 蹲伏 / 受击抖动一起“跳”，看起来像角色脚下一圈跳动的橙色圆环。正式部位贴图到位前默认关闭。
            if (!showMutationPlaceholders) return;
            if (visualParts == null) return;
            foreach (var partId in visualParts)
                if (!string.IsNullOrEmpty(partId)) GetOrCreateMutationOverlay(partId).SetActive(true);
        }

        void OnOrganDevoured(OrganDevoured evt)
        {
            if (string.IsNullOrEmpty(_boundInstanceId) || evt.instanceId != _boundInstanceId) return;
            if (!string.IsNullOrEmpty(evt.visualPartId)) GetOrCreateMutationOverlay(evt.visualPartId).SetActive(true);
        }

        // ======================= 构建 =======================

        void Build()
        {
            Teardown();

            // 1. 外观来源
            Texture2D tex = null;
            Rect crop = new Rect(0f, 0f, 1f, 1f);
            float scaleMul = sizeScale;
            if (CharacterSpriteRegistry.Current != null && CharacterSpriteRegistry.Current.TryGet(artKey, out var entry))
            {
                tex = entry.texture;
                _rig = entry;
                scaleMul = 1f;
            }
            else
            {
                var loco = fallbackArchetype == Billboard25D.Archetype.QuadrupedIronjaw ? Locomotion.Quadruped
                         : fallbackArchetype == Billboard25D.Archetype.WingedSeraph ? Locomotion.Hover
                         : Locomotion.Biped;
                _rig = CharacterSpriteRegistry.DefaultRig(loco, defaultHeight);
                if (ConceptArtRegistry.Current == null || !ConceptArtRegistry.Current.TryGetBillboard(artKey, out tex, out crop))
                {
                    tex = RuntimeSpriteFactory.CreateCharacterCutoutTexture(artKey, fallbackBody, fallbackAccent, fallbackEye,
                        loco == Locomotion.Quadruped, loco == Locomotion.Hover, out _);
                    crop = new Rect(0f, 0f, 1f, 1f);
                }
            }
            if (tex == null) return;

            float aspect = (crop.width * tex.width) / Mathf.Max(1f, crop.height * tex.height);
            // 体型以运行时读取的 art.json 为准（数据驱动单一来源）；注册表里烘焙的高度只作缺省 —— 改 art.json 后
            // 忘了 Rebuild Registry 也不会出现“配置改了、画面没变”
            float worldH = _rig.worldHeight, hoverH = _rig.hoverHeight;
            var db = GameBootstrap.Session != null ? GameBootstrap.Session.Db : null;
            if (db != null && db.HasArt(artKey))
            {
                var artRig = db.Art(artKey).rig;
                if (artRig != null && artRig.worldHeight > 0f) { worldH = artRig.worldHeight; hoverH = artRig.hoverHeight; }
            }
            _height = Mathf.Max(0.1f, worldH) * scaleMul;
            _width = _height * aspect;
            _hover = hoverH * scaleMul;

            // 2. 地面：投影 + 阵营底圈
            _ground = new GameObject("Ground").transform;
            _ground.SetParent(transform, false);
            float footprint = Mathf.Max(0.6f, _width * groundScale);
            bool hover = _rig.locomotion == Locomotion.Hover;
            // 悬浮类（如泣环）：底圈明显收紧半径 + 抬高到贴近袍摆底部，避免离地脱节；投影保留在地面但收小变淡
            float ringMul = hover ? 0.64f : 1.15f;
            float ringLift = hover ? _hover * 0.72f : 0f;
            float shadowMul = hover ? 0.78f : 1.05f;
            if (blobShadow)
            {
                MakeGroundSprite("BlobShadow", ActorMaterialFactory.BlobShadow, new Color(1f, 1f, 1f, hover ? 0.7f : 1f), footprint * shadowMul, footprint * shadowMul * 0.5f, -2, 0f);
                // 接触阴影：脚底再压一层更小更实的暗部，让立绘“踩”在画里的路面上，而不是贴在背景图上（悬浮类不需要）
                if (!hover) MakeGroundSprite("ContactShadow", ActorMaterialFactory.BlobShadow, new Color(1f, 1f, 1f, 0.85f), footprint * 0.62f, footprint * 0.62f * 0.32f, -1, 0.001f);
            }
            if (factionRing) MakeGroundSprite("FactionRing", ActorMaterialFactory.FactionRing, FactionColor(faction), footprint * ringMul, footprint * ringMul * 0.52f, -1, ringLift);

            // 3. 挂点层级
            _rigRoot = new GameObject("RigRoot").transform;
            _rigRoot.SetParent(transform, false);
            _body = NewPivot("BodyRoot", _rigRoot, ToLocal(_rig.bodyPivot));
            _head = NewPivot("HeadPivot", _body, ToLocal(_rig.head.pivot) - _body.localPosition);
            // 武器 / 发射轴心：HandPivot（蒙皮骨骼，挂点名不变）挂在 WeaponPivot 下，准星偏转与后坐只动 WeaponPivot
            _weaponPivot = NewPivot("WeaponPivot", _body, ToLocal(_rig.hand.pivot) - _body.localPosition);
            _hand = NewPivot("HandPivot", _weaponPivot, Vector3.zero);
            Vector2 muzzleUv = MuzzleUv();
            _muzzle = NewPivot("MuzzlePoint", _hand, ToLocal(muzzleUv) - ToLocal(_rig.hand.pivot) + new Vector3(0f, 0f, -0.05f));
            _holdPoint = _rig.holdPoint.x >= 0f
                ? NewPivot("HoldPoint", _hand, ToLocal(_rig.holdPoint) - ToLocal(_rig.hand.pivot) + new Vector3(0f, 0f, -0.05f))
                : _muzzle;
            var barrel = ToLocal(muzzleUv) - ToLocal(_rig.hand.pivot);
            _barrelDir = barrel.sqrMagnitude > 1e-6f ? barrel.normalized : Vector3.right;
            _weaponRest = _weaponPivot.localPosition;
            _footPivot = NewPivot("FootPivot", _rigRoot, Vector3.zero);
            _footL = NewPivot("FootL", _footPivot, ToLocal(_rig.footL.pivot));
            _footR = NewPivot("FootR", _footPivot, ToLocal(_rig.footR.pivot));
            _mutationRoot = NewPivot("MutationModules", _body, new Vector3(0f, 0f, -0.03f));
            // 方案 A：臀部骨骼挂在躯干下，只随出手做弹簧位移；蒙皮权重是一条水平羽化带，脚部位框内权重仍归脚 → 脚底不动
            var hipCenter = _rig.hasHip ? _rig.hip.pivot : new Vector2(0.5f, hipBandCenter);
            _hip = NewPivot("HipPivot", _body, ToLocal(hipCenter) - _body.localPosition);
            _hipRest = _hip.localPosition;
            // 胸部骨骼：只在显示正面姿态图（蹲伏 / 待命）时驱动；UV 以正面图为准
            var chestCenter = _rig.hasChest ? _rig.chest.pivot : _rig.bodyPivot;
            _chest = NewPivot("ChestPivot", _body, ToLocal(chestCenter) - _body.localPosition);
            _chestRest = _chest.localPosition;
            _chestH = NewPivot("ChestPivotH", _hand, ToLocal(chestCenter) - ToLocal(_rig.hand.pivot));
            _chestHRest = _chestH.localPosition;
            _cape = NewPivot("CapePivot", _body, ToLocal(_rig.hasCape ? _rig.cape.pivot : _rig.bodyPivot) - _body.localPosition);
            _capeFront = NewPivot("CapeFrontPivot", _body, ToLocal(_rig.hasCapeFront ? _rig.capeFront.pivot : _rig.bodyPivot) - _body.localPosition);
            _bodyRest = _body.localPosition; _headRest = _head.localPosition; _handRest = _hand.localPosition;
            _footLRest = _footL.localPosition; _footRRest = _footR.localPosition;

            // 4. 蒙皮网格
            var meshGo = new GameObject("BodySprite");
            meshGo.transform.SetParent(_rigRoot, false);
            _smr = meshGo.AddComponent<SkinnedMeshRenderer>();
            var bones = new[] { _body, _head, _hand, _footL, _footR, _hip, _chest, _chestH, _cape, _capeFront };
            _mesh = BuildSkinnedMesh(crop, bones, meshGo.transform);
            _smr.sharedMesh = _mesh;
            _smr.bones = bones;
            _smr.rootBone = _rigRoot;
            _smr.updateWhenOffscreen = false;
            _smr.localBounds = new Bounds(new Vector3(0f, _height * 0.5f + _hover, 0f), new Vector3(_width * 1.6f, _height * 1.6f, _width));
            _smr.shadowCastingMode = ShadowCastingMode.On;
            _smr.receiveShadows = false; // 竖贴片自投自收会出阴影条纹 / 灰斑（掩体投影也会把下半身刷灰）；落地阴影由投影贴片负责
            _smr.sortingOrder = 0; // 角色层：Alpha Clip（AlphaTest 队列，写深度），前景掩体为不透明几何、离镜头更近 → 深度测试保证掩体盖住下半身
            _mat = ActorMaterialFactory.CreateCutout(tex, "MatSprite_" + artKey);
            _texIdle = _shownTex = tex;
            _appliedBrightness = -1f; _appliedFlashK = -1f; // 新材质：强制重新写入着色
            _smr.sharedMaterial = _mat;

            BuildWeaponSprite();

            _built = true;
            ApplyVisualParts(null);
            LateUpdate(); // 立即摆好朝向，避免第一帧闪一下
        }

        void Teardown()
        {
            if (_ground != null) Destroy(_ground.gameObject);
            if (_rigRoot != null) Destroy(_rigRoot.gameObject);
            if (_mesh != null) Destroy(_mesh);
            if (_mat != null) Destroy(_mat);
            if (_weaponMat != null) Destroy(_weaponMat);
            _weaponSprite = null; _weaponPivot = null; _muzzle = null; _holdPoint = null;
            _mutationOverlays.Clear();
            _built = false;
        }

        Vector3 ToLocal(Vector2 uv) => new Vector3((uv.x - 0.5f) * _width, uv.y * _height + _hover, 0f);

        /// <summary>MuzzlePoint：art.json rig.muzzle；未配置时取 hand 部位框远端（按原图朝向）。</summary>
        Vector2 MuzzleUv()
        {
            if (_rig.muzzle.x >= 0f) return _rig.muzzle;
            var r = _rig.hand != null ? _rig.hand.rect : new Rect(0.5f, 0.5f, 0.2f, 0.2f);
            return new Vector2(_rig.baseFacing >= 0 ? r.xMax : r.xMin, r.yMax);
        }

        /// <summary>
        /// 可选独立武器拆件：挂在 HandPivot 下（随挥击摆动、随 WeaponPivot 偏转 / 后坐）。
        /// 握把在贴图左中（朝右的武器），长度 = 握点到 MuzzlePoint 的距离。缺图时什么都不建（武器在本体立绘里）。
        /// </summary>
        void BuildWeaponSprite()
        {
            if (_rig.weaponTexture == null || _hand == null) return;
            var tex = _rig.weaponTexture;
            float len = Mathf.Max(0.2f, (_muzzle.localPosition).magnitude);
            float h = len * tex.height / Mathf.Max(1f, tex.width);
            _weaponSprite = new GameObject("WeaponSprite");
            _weaponSprite.transform.SetParent(_hand, false);
            _weaponSprite.transform.localPosition = new Vector3(0f, 0f, -0.04f); // 略靠镜头，压在本体前
            _weaponSprite.transform.localRotation = Quaternion.FromToRotation(Vector3.right, new Vector3(_barrelDir.x, _barrelDir.y, 0f));
            var mf = _weaponSprite.AddComponent<MeshFilter>();
            var mr = _weaponSprite.AddComponent<MeshRenderer>();
            var m = new Mesh { name = "WeaponQuad_" + artKey };
            m.vertices = new[] { new Vector3(0f, -h * 0.5f, 0f), new Vector3(len, -h * 0.5f, 0f), new Vector3(0f, h * 0.5f, 0f), new Vector3(len, h * 0.5f, 0f) };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            m.RecalculateBounds();
            mf.sharedMesh = m;
            _weaponMat = ActorMaterialFactory.CreateCutout(tex, "MatWeapon_" + artKey);
            _appliedBrightness = -1f; _appliedFlashK = -1f; // 让武器层在下一帧拿到同样的原画还原着色
            mr.sharedMaterial = _weaponMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
        }

        // ======================= IWeaponMountView =======================

        public Transform WeaponPivot => _weaponPivot;
        public Transform MuzzlePoint => _muzzle;
        public Texture2D ProjectileTexture => _rig != null ? _rig.projectileTexture : null;
        public float WorldHeight => _height;
        public float AttackImpactDelay => anim.attackWindup + anim.attackStrike;
        public void SetWeaponRecoil(float kick)
        {
            // 臀部晃动改由 AttackBeat 每次出手精确触发（与攻速同频），这里不再按后坐量上升沿逐帧加冲量
            _lastKick = kick;
            _weaponKick = kick;
        }

        /// <summary>有整图攻击姿态（怪物差分图）：起手预警直接换图即可，不再叠加整体泛色。</summary>
        public bool HasAttackPose => _rig != null && _rig.attackTexture != null;

        /// <summary>只泛色不错位（预警 / 状态提示用）。</summary>
        public void Tint(Color color, float duration)
        {
            _flashT = Mathf.Max(0.01f, duration);
            _flashDur = _flashT;
            _flashColor = color;
        }
        public Texture2D HitVfxTexture => _rig != null ? _rig.hitVfxTexture : null;
        /// <summary>同一帧立即换图：出手帧切空手图、接刃帧切回持刃图，绝不与飞行环刃同时出现两把。</summary>
        float _airHeight, _airScale = 1f, _airTilt;

        /// <summary>
        /// 怪物表现位移（由 EnemyActor 逐帧驱动）：height = 立绘离地高度（米，跳跃 / 跃扑抛物线，脚底投影留在地面），
        /// scale = 体型冲压倍率（首领前倾逼近时短暂放大），tilt = 平面内侧倾（度）。都只影响 RigRoot，不改 Actor 的真实位置。
        /// </summary>
        /// <summary>立绘悬空高度（米，Hover 类怪物，已含体型倍率）。</summary>
        public float HoverHeight => _hover;

        public void SetAirborne(float height, float scale = 1f, float tilt = 0f)
        {
            _airHeight = height;
            _airScale = scale <= 0f ? 1f : scale;
            _airTilt = tilt;
        }

        public void SetHandEmpty(bool empty)
        {
            if (_handEmpty == empty) return;
            _handEmpty = empty;
            UpdatePoseTexture();
        }

        public Transform HoldPoint => _holdPoint != null ? _holdPoint : _muzzle;

        /// <summary>蹲伏时的整体缩放 = 组件统一值 × 该角色蹲伏图的显示倍率（art.json rig.coverScale）。</summary>
        float EffectiveCoverScale => coverScale * (_rig != null && _rig.coverTexture != null && _rig.coverPoseScale > 0.01f ? _rig.coverPoseScale : 1f);

        public void SetCoverSink(float sinkRatio) => coverSinkRatio = Mathf.Clamp(sinkRatio, 0f, 0.95f);

        public void SetCoverOcclusion(float occlusionRatio, float peekRatio)
        {
            coverSinkRatio = SOA.Core.Combat.CoverOcclusion.CoverSinkRatio(occlusionRatio, EffectiveCoverScale, peekRatio);
        }

        public void PulsePose(ActorPose pose, float seconds)
        {
            float until = Time.time + Mathf.Max(0.02f, seconds);
            if (pose == ActorPose.Burst) _burstPoseUntil = Mathf.Max(_burstPoseUntil, until);
            else _attackPoseUntil = Mathf.Max(_attackPoseUntil, until);
        }

        float _staggerUntil = -1f;
        bool _telegraphHeld;
        int _sideState;   // -1 = 向画面左横移，+1 = 向右，0 = 正面

        /// <summary>怪物出招前摇（预警）姿态：起手阶段保持，出手 / 打断时释放。</summary>
        public void SetTelegraphHeld(bool held)
        {
            if (_telegraphHeld == held) return;
            _telegraphHeld = held;
            UpdatePoseTexture();
        }

        /// <summary>怪物受击硬直姿态：显示 seconds 秒（起手被打断时）。</summary>
        public void PulseStagger(float seconds)
        {
            _staggerUntil = Time.time + Mathf.Max(0.05f, seconds);
            _telegraphHeld = false;
            _stagKick = 1f;
            _stagSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            UpdatePoseTexture();
        }

        /// <summary>怪物双姿态：保持/释放攻击姿态整图（起手+出手保持，收招/硬直释放），由交火状态机逐帧驱动。</summary>
        public void SetAttackPoseHeld(bool held)
        {
            if (_attackPoseHeld == held) return;
            _attackPoseHeld = held;
            UpdatePoseTexture();
        }

        static readonly int s_baseMap = Shader.PropertyToID("_BaseMap");
        static readonly int s_mainTex = Shader.PropertyToID("_MainTex");

        /// <summary>
        /// 姿态整图切换（同尺寸同对齐，共用蒙皮网格与 rig，只换材质贴图）：
        ///   Cover（蹲伏过半）→ coverTexture；爆发脉冲 → burstTexture；武器离手 / 开火脉冲 → attackTexture；否则 → 待机 sprite。
        ///   缺图逐级降级，最终保持待机图。
        /// </summary>
        void UpdatePoseTexture()
        {
            if (_mat == null || _rig == null || _texIdle == null) return;
            Texture2D want = _texIdle;
            float now = Time.time;
            // 大招整图不再贯穿整个 Full Burst（10 秒定格一张图 → 武器不动、角度和其他姿态不一致，很假）：
            // 只在进入 Full Burst 的一拍和 Burst 段技能出手时短暂显示，其余时间回到正常的开火 / 挥击 / 投掷动作
            bool burst = now < _burstPoseUntil, attack = _handEmpty || _attackPoseHeld || now < _attackPoseUntil;
            _poseRig = 1f;
            // 投掷物在空中时不用掩体图（掩体图里手持环刃 → 会与飞行环刃同时出现两把），保持空手图随整体下沉
            bool weaponAway = _handEmpty && _rig.attackTexture != null;
            if (_coverBlend > 0.45f && _rig.coverTexture != null && !weaponAway) { want = _rig.coverTexture; _poseRig = 0f; }
            else if (_standby && !attack && !burst && _rig.standbyTexture != null) { want = _rig.standbyTexture; _poseRig = 0f; }   // 待命（场上无敌人）
            else if (burst && _rig.burstTexture != null) { want = _rig.burstTexture; _poseRig = 0f; }
            else if (now < _staggerUntil && _rig.staggerTexture != null) { want = _rig.staggerTexture; _poseRig = 0f; }        // 受击硬直
            else if (_telegraphHeld && _rig.telegraphTexture != null) { want = _rig.telegraphTexture; _poseRig = 0f; }     // 出招前摇预警
            else if ((attack || burst) && _rig.attackTexture != null)
            {
                want = _rig.attackTexture;                                   // 无爆发图时降级为出手图
                if (_rig.attackPoseFreeform) _poseRig = 0f;                  // 怪物整图攻击姿态：构图不同，骨骼动作归零
            }
            else if (_sideState != 0)
            {
                // 横向移动占主导：3/4 侧身图（朝左原图 / 朝右预镜像图）；缺哪一侧就在那一侧保持正面图
                var side = _sideState < 0 ? _rig.moveSideTexture : _rig.moveSideMirrorTexture;
                if (side != null) { want = side; _poseRig = 0f; }
            }
            _frontPoseShown = want != null && (want == _rig.coverTexture || want == _rig.standbyTexture);
            if (want == _shownTex) return;
            _shownTex = want;
            if (_mat.HasProperty(s_baseMap)) _mat.SetTexture(s_baseMap, want);
            if (_mat.HasProperty(s_mainTex)) _mat.SetTexture(s_mainTex, want);
            // 自发光贴图必须同步换：否则攻击 / 掩体姿态的轮廓里会透出待机图的自发光
            // （双图叠影、待机图透明区的黑 / 白底色成锯齿错边——暴吞者出招残影、烬蹲伏背后白块的根因）
            if (_mat.HasProperty(ActorMaterialFactory.EmissionMap)) _mat.SetTexture(ActorMaterialFactory.EmissionMap, want);
        }

        /// <summary>有整图出手姿态时，手部骨骼挥击角收小（动作主要由换图表达，避免撕扯）。</summary>
        float HandSwingScale => _rig != null && _rig.attackTexture != null ? 0.35f : 1f;

        static Transform NewPivot(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        void MakeGroundSprite(string name, Sprite sprite, Color color, float sizeX, float sizeZ, int order, float lift)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_ground, false);
            go.transform.localPosition = new Vector3(0f, 0.015f + order * -0.002f + lift, 0f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(sizeX, sizeZ, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            sr.shadowCastingMode = ShadowCastingMode.Off;
            sr.receiveShadows = false;
        }

        static Color FactionColor(ActorFaction f)
        {
            switch (f)
            {
                case ActorFaction.Hero: return new Color(1f, 0.82f, 0.38f, 0.6f);      // 淡金
                case ActorFaction.Companion: return new Color(0.35f, 0.68f, 1f, 0.55f); // 幽蓝
                default: return new Color(0.85f, 0.12f, 0.10f, 0.6f);                  // 暗红
            }
        }

        Mesh BuildSkinnedMesh(Rect crop, Transform[] bones, Transform meshTransform)
        {
            int cols = Mathf.Max(1, gridColumns), rows = Mathf.Max(1, gridRows);
            int vcount = (cols + 1) * (rows + 1);
            var verts = new Vector3[vcount];
            var uvs = new Vector2[vcount];
            var normals = new Vector3[vcount];
            var weights = new BoneWeight[vcount];
            var parts = new[] { _rig.head.rect, _rig.hand.rect, _rig.footL.rect, _rig.footR.rect };

            for (int y = 0; y <= rows; y++)
            for (int x = 0; x <= cols; x++)
            {
                int i = y * (cols + 1) + x;
                var uv = new Vector2((float)x / cols, (float)y / rows);
                verts[i] = ToLocal(uv);
                uvs[i] = new Vector2(crop.x + uv.x * crop.width, crop.y + uv.y * crop.height);
                normals[i] = Vector3.back;
                weights[i] = Weigh(uv, parts);
            }

            var tris = new int[cols * rows * 6];
            int t = 0;
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
            {
                int a = y * (cols + 1) + x, b = a + 1, c = a + cols + 1, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }

            var mesh = new Mesh { name = "SpriteMesh_" + artKey };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.boneWeights = weights;
            var bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * meshTransform.localToWorldMatrix;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>骨骼索引：0 Body，1 Head，2 Hand，3 FootL，4 FootR。部位框内权重 1，向外 partFeather 线性衰减，其余归躯干。</summary>
        BoneWeight Weigh(Vector2 uv, Rect[] parts)
        {
            var w = new Span4();
            float strongest = 0f;
            var pw = new float[4];
            for (int p = 0; p < 4; p++)
            {
                pw[p] = PartWeight(parts[p], uv, partFeather);
                strongest = Mathf.Max(strongest, pw[p]);
            }
            float bodyShare = 1f - strongest;
            float hipShare = HipWeight(uv) * bodyShare;
            // 胸部：正面图里胸部可能落在背面图的手部位框里（烬的右胸）→ 手的份额也分一部分给挂在手下的 _chestH
            float cw = ChestWeight(uv);
            float chestShare = cw * (bodyShare - hipShare);
            float bodyLeft = bodyShare - hipShare - chestShare;
            float capeShare = CapeWeight(uv, false) * bodyLeft;
            float capeFrontShare = CapeWeight(uv, true) * (bodyLeft - capeShare);
            float chestHandShare = cw * pw[1];
            pw[1] -= chestHandShare;
            w.Add(0, bodyLeft - capeShare - capeFrontShare);
            for (int p = 0; p < 4; p++) if (pw[p] > 0f) w.Add(p + 1, pw[p]);
            if (hipShare > 0f) w.Add(5, hipShare);
            if (chestShare > 0f) w.Add(6, chestShare);
            if (chestHandShare > 0f) w.Add(7, chestHandShare);
            if (capeShare > 0f) w.Add(8, capeShare);
            if (capeFrontShare > 0f) w.Add(9, capeFrontShare);
            return w.ToBoneWeight();
        }

        /// <summary>
        /// 臀部权重：rig 配了 hip 区域 → 只在该椭圆内（内 55% 满权重，向外羽化到椭圆边为 0），
        /// 大腿 / 披风 / 武器不跟着动，看起来是“臀部在颠”而不是整个下半身在晃；没配则沿用整条横带。
        /// </summary>
        float HipWeight(Vector2 uv)
        {
            if (!HipBounceActive) return 0f;
            if (_rig == null || !_rig.hasHip) return HipBandWeight(uv.y);
            var r = _rig.hip.rect;
            if (r.width <= 0f || r.height <= 0f) return 0f;
            float dx = (uv.x - r.center.x) / (r.width * 0.5f);
            float dy = (uv.y - r.center.y) / (r.height * 0.5f);
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float k = Mathf.Clamp01((1f - d) / 0.45f);
            return hipMaxWeight * k * k * (3f - 2f * k);
        }

        /// <summary>胸部权重：rig.chest 椭圆内（内 55% 满权重，向外羽化）；没配则 0。</summary>
        float ChestWeight(Vector2 uv)
        {
            if (!ChestBounceActive) return 0f;
            var r = _rig.chest.rect;
            if (r.width <= 0f || r.height <= 0f) return 0f;
            float dx = (uv.x - r.center.x) / (r.width * 0.5f);
            float dy = (uv.y - r.center.y) / (r.height * 0.5f);
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float k = Mathf.Clamp01((1f - d) / 0.45f);
            return chestMaxWeight * k * k * (3f - 2f * k);
        }

        /// <summary>披风权重：区域框（羽化）× 离挂点的距离（尖端 1，系结处 0）。</summary>
        float CapeWeight(Vector2 uv, bool front)
        {
            if (!capeFlutter || _rig == null || faction == ActorFaction.Enemy) return 0f;
            if (front ? !_rig.hasCapeFront : !_rig.hasCape) return 0f;
            var part = front ? _rig.capeFront : _rig.cape;
            var r = part.rect;
            if (r.width <= 0f || r.height <= 0f) return 0f;
            float inside = PartWeight(r, uv, partFeather);
            if (inside <= 0f) return 0f;
            float far = 0f;
            far = Mathf.Max(far, Vector2.Distance(part.pivot, new Vector2(r.xMin, r.yMin)));
            far = Mathf.Max(far, Vector2.Distance(part.pivot, new Vector2(r.xMax, r.yMin)));
            far = Mathf.Max(far, Vector2.Distance(part.pivot, new Vector2(r.xMin, r.yMax)));
            far = Mathf.Max(far, Vector2.Distance(part.pivot, new Vector2(r.xMax, r.yMax)));
            float t = Mathf.Clamp01(Vector2.Distance(uv, part.pivot) / Mathf.Max(0.001f, far));
            t = Mathf.Clamp01((t - 0.12f) / 0.88f);
            return capeMaxWeight * inside * t * t * (3f - 2f * t);
        }

        /// <summary>披风甩动冲量（蹲起 / 转身 / 受击 / 开火）。</summary>
        public void KickCape(float strength = 1f)
        {
            if (!capeFlutter) return;
            _capeSpring = SpringDamper.Kick(_capeSpring, capeKickDegrees * 12f * strength);
        }

        bool ChestBounceActive => chestBounce && faction != ActorFaction.Enemy && _rig != null && _rig.hasChest;

        /// <summary>胸部冲量（蹲下 / 转入待命 / 受击）。只在正面姿态图显示时可见。</summary>
        public void KickChest(float strength = 1f)
        {
            if (!ChestBounceActive) return;
            _chestSpring = SpringDamper.Kick(_chestSpring, -chestImpulse * Mathf.Max(0f, strength));
        }

        /// <summary>臀部带权重：中心 ± 半高内为 hipMaxWeight，向上下羽化到 0（只看高度，整条横带）。</summary>
        float HipBandWeight(float v)
        {
            if (!HipBounceActive) return 0f;
            float d = Mathf.Max(0f, Mathf.Abs(v - hipBandCenter) - hipBandHalfHeight);
            float k = hipBandFeather <= 0f ? (d <= 0f ? 1f : 0f) : Mathf.Clamp01(1f - d / hipBandFeather);
            return hipMaxWeight * k * k * (3f - 2f * k);
        }

        /// <summary>臀部晃动按姿态收敛：蹲伏过渡按 coverBlend；正面姿态图（蹲伏 / 待命）里臀部区域对着的是胯 / 大腿，收到 hipCoverScale。</summary>
        float HipPoseScale => _frontPoseShown ? hipCoverScale : Mathf.Lerp(1f, hipCoverScale, _coverBlend);

        bool HipBounceActive => hipBounce && faction != ActorFaction.Enemy;

        [Tooltip("每次出手臀部“颠一下”的幅度（占身高比例）：独立于弹簧，一次出手一个完整的下压-回弹，连射时就是与射速同频的晃动")]
        [Range(0f, 0.08f)] [SerializeField] float hipBeatAmount = 0.03f;
        [Tooltip("出手颠动时臀部的压扁 / 拉伸比例（每单位颠动幅度）：颠动主要靠形变表现，位移很小")]
        [Range(0f, 6f)] [SerializeField] float hipBeatSquash = 2.6f;
        float _hipBeatT = 99f, _hipBeatDur = 0.12f, _hipBeatAmp;

        /// <summary>一次出手 = 一次臀部颠动（下压再回弹）。时长取不超过攻击间隔，连射时每发都能看清。</summary>
        public void AttackBeat(float strength)
        {
            if (!HipBounceActive) return;
            _hipBeatT = 0f;
            _hipBeatAmp = hipBeatAmount * Mathf.Clamp(strength, 0f, 1.6f);
            _hipBeatDur = strength >= 1f ? 0.34f : 0.12f;
        }

        /// <summary>出手冲量：开火 / 挥击 / 重击时调用，强度 0~1+。</summary>
        public void KickHip(float strength = 1f)
        {
            if (!HipBounceActive) return;
            _hipSpring = SpringDamper.Kick(_hipSpring, hipImpulse * Mathf.Max(0f, strength));
        }

        static float PartWeight(Rect r, Vector2 uv, float feather)
        {
            float dx = Mathf.Max(r.xMin - uv.x, 0f, uv.x - r.xMax);
            float dy = Mathf.Max(r.yMin - uv.y, 0f, uv.y - r.yMax);
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            return feather <= 0f ? (d <= 0f ? 1f : 0f) : Mathf.Clamp01(1f - d / feather);
        }

        /// <summary>保留权重最大的 4 个骨骼并归一化。</summary>
        struct Span4
        {
            int _n;
            int i0, i1, i2, i3, i4;
            float w0, w1, w2, w3, w4;

            public void Add(int index, float weight)
            {
                if (weight <= 0f) return;
                switch (_n)
                {
                    case 0: i0 = index; w0 = weight; break;
                    case 1: i1 = index; w1 = weight; break;
                    case 2: i2 = index; w2 = weight; break;
                    case 3: i3 = index; w3 = weight; break;
                    default: i4 = index; w4 = weight; break;
                }
                _n++;
            }

            public BoneWeight ToBoneWeight()
            {
                var idx = new[] { i0, i1, i2, i3, i4 };
                var wt = new[] { w0, w1, w2, w3, w4 };
                int n = Mathf.Min(_n, 5);
                Array.Sort(wt, idx, 0, n);  // 升序
                Array.Reverse(wt, 0, n);
                Array.Reverse(idx, 0, n);
                n = Mathf.Min(n, 4);
                float sum = 0f;
                for (int k = 0; k < n; k++) sum += wt[k];
                if (sum <= 0f) return new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                var bw = new BoneWeight();
                if (n > 0) { bw.boneIndex0 = idx[0]; bw.weight0 = wt[0] / sum; }
                if (n > 1) { bw.boneIndex1 = idx[1]; bw.weight1 = wt[1] / sum; }
                if (n > 2) { bw.boneIndex2 = idx[2]; bw.weight2 = wt[2] / sum; }
                if (n > 3) { bw.boneIndex3 = idx[3]; bw.weight3 = wt[3] / sum; }
                return bw;
            }
        }

        // ======================= 每帧动效 =======================

        void LateUpdate()
        {
            if (!_built) return;
            float dt = Time.deltaTime;
            float t = Time.time;

            // 朝向镜头：所有立绘都与“镜头水平前向”平行（屏幕对齐 Billboard），再整体后仰。
            // 原来每张立绘各自转向镜头位置 → 左右不同位置的立绘朝向角度不同，两张叠在一起时平面会互相穿插，
            // 深度测试把其中一张切成竖条（怪物“只看到一半、另一半不见”）。平行的平面永不相交，前后关系只由纵深决定。
            if (_cam == null) _cam = Camera.main;
            if (_cam != null)
            {
                Vector3 camFwd = _cam.transform.forward;
                camFwd.y = 0f;
                if (camFwd.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(camFwd.normalized, Vector3.up) * Quaternion.Euler(backTiltDegrees, 0f, 0f);
            }
            if (faction == ActorFaction.Enemy && _cam != null)
            {
                float camDist = Vector3.Distance(_cam.transform.position, transform.position);
                float hz = Mathf.InverseLerp(hazeNear, hazeFar, camDist);
                _hazeShade = Mathf.Lerp(1f, hazeFarBrightness, hz * hz * (3f - 2f * hz));
            }
            _ground.rotation = Quaternion.identity;
            // 底圈/投影紧贴地面基准面（y=0），不随角色根节点的离地高度漂移
            _ground.position = new Vector3(transform.position.x, 0f, transform.position.z);

            // 速度：Actor 停止上报后自然归零
            if (Time.time - _velStamp > 0.15f) _targetVel = Vector3.zero;
            _vel = Vector3.Lerp(_vel, _targetVel, 1f - Mathf.Exp(-12f * dt));
            float speed01 = Mathf.Clamp01(_vel.magnitude / Mathf.Max(0.01f, anim.runSpeedReference));
            _moveBlend = Mathf.MoveTowards(_moveBlend, speed01 > 0.05f ? speed01 : 0f, dt * 4f);
            // 越肩纵深：不再按移动速度左右翻转（红线 3）。默认按原图朝向绘制；
            // 只有外部显式 SetFacing 时才翻转（保留给将来需要侧身的单位），平滑过渡看起来像转身。
            float targetFlip = _facingExplicit ? _facing * _rig.baseFacing : 1f;
            _flip = Mathf.MoveTowards(_flip, targetFlip, dt * 2f / Mathf.Max(0.01f, flipTime));
            float fx = Mathf.Abs(_flip) < 0.06f ? 0.06f * Mathf.Sign(targetFlip) : _flip;
            // ---- 越肩战斗姿态：Cover 平滑下沉 + 缩放 + 压暗；Aiming 探身复位，并随准星水平位移 / 微倾 ----
            // 蹲伏 / 起身：微欠阻尼弹簧（Core SpringDamper），起步柔、到位带一点点沉落回弹，不再指数式“一下子缩进去”
            float wn = 4.6f / Mathf.Max(0.05f, coverBlendTime * 1.6f);       // 约 coverBlendTime×1.6 内基本到位
            _coverSpring = SpringDamper.Step(_coverSpring, _inCover ? 1f : 0f, wn * wn, 2f * 0.82f * wn, dt);
            _coverBlend = Mathf.Clamp(_coverSpring.value, -0.04f, 1.06f);
            bool coverShown = _coverBlend > 0.45f;
            if (coverShown != _coverShownPrev && faction != ActorFaction.Enemy)
            {
                // 换图那一拍给身体一个挤压 / 拉伸，把整图切换“藏”进动作里（蹲下压扁、起身拉长）+ 臀部冲量
                Squash(coverShown ? 0.45f : -0.35f);
                KickHip(0.6f);
                KickChest(coverShown ? 1f : 0.5f);
                KickCape(coverShown ? 1f : -0.8f);
            }
            _coverShownPrev = coverShown;
            // 待命也显示正面图（与蹲伏同一张）：同样按 coverPoseScale 缩放，否则转身那一下人物忽大忽小
            _frontScaleBlend = Mathf.MoveTowards(_frontScaleBlend, _frontPoseShown ? 1f : 0f, dt * 8f);
            float poseScale = Mathf.Lerp(1f, EffectiveCoverScale, Mathf.Max(_coverBlend, _frontScaleBlend));
            float aimFree = Mathf.Clamp01(1f - _coverBlend); // 蹲伏时准星跟随减弱（人缩在掩体后）
            float airS = poseScale * _airScale;
            _rigRoot.localScale = new Vector3(fx * airS, airS, airS);
            _rigRoot.localPosition = new Vector3(
                _aimX * aimShiftRatio * _height * aimFree,
                -coverSinkRatio * _height * _coverBlend + _aimY * aimLiftRatio * _height * aimFree + _airHeight,
                0f);
            ApplyBrightness(Mathf.Lerp(1f, coverBrightness, _coverBlend));
            UpdatePoseTexture();

            float fwd = _rig.baseFacing;          // 立绘空间里的“向前”
            float blend = _moveBlend;
            float idle = 1f - blend;
            float H = _height;
            _phase += dt * anim.stepFrequency * _tempo * Mathf.PI * 2f * Mathf.Max(blend, 0f);
            float s = Mathf.Sin(_phase);

            // 移动步伐整体侧倾摇摆（随 flip 自然镜像）+ 准星偏转微倾（向准星方向倾身）
            // 正面朝镜头的怪物：画面内的“滚转”会被读成东倒西歪——所有平面内倾角按体型收敛（越高大越稳），
            // 并取消原本给侧身立绘用的“向前倾”（正面立绘的“前”是朝镜头，平面内倾斜只会变成歪向一边）
            bool frontFacingEnemy = faction == ActorFaction.Enemy;
            float rollK = frontFacingEnemy ? Mathf.Clamp(3f / Mathf.Max(0.5f, _height), 0.3f, 1f) * enemyRollScale : 1f;
            float sway = s * anim.moveSideSway * blend * rollK;
            // 横移侧倾：按镜头右方向的横向速度向移动方向倾身（重心偏移），平滑过渡
            float latSpeed = Vector3.Dot(_vel, CameraRight());
            float lateral = Mathf.Clamp(latSpeed / Mathf.Max(0.5f, anim.runSpeedReference * 0.6f), -1f, 1f);
            if (_rig.moveSideTexture != null || _rig.moveSideMirrorTexture != null)   // 只有单侧图时，另一侧保持正面图
            {
                // 侧身图切换带滞回：横向速度占总速度 55% 以上进入、35% 以下退出，避免左右来回闪
                float spd = _vel.magnitude, latK = spd > 0.01f ? Mathf.Abs(latSpeed) / spd : 0f;
                int want = _sideState;
                if (spd < 0.6f || latK < 0.35f) want = 0;
                else if (latK > 0.55f) want = latSpeed < 0f ? -1 : 1;
                if (want != _sideState) { _sideState = want; UpdatePoseTexture(); }
            }
            _sideLean = Mathf.Lerp(_sideLean, -lateral * strafeLeanDegrees * rollK, 1f - Mathf.Exp(-3f * dt));   // 慢跟随：不随每一步左右抖
            // 敌人待机的局部朝向微调：极慢的 Perlin 摆动（±1.5°），同类怪各自不同
            float idleDrift = faction == ActorFaction.Enemy ? (Mathf.PerlinNoise(t * 0.23f, _noiseSeed + 7f) * 2f - 1f) * 0.6f * rollK * idle : 0f;
            _rigRoot.localRotation = Quaternion.Euler(0f, 0f, -sway - _aimX * aimTiltDegrees * aimFree + _airTilt + _sideLean + idleDrift);

            // ---- 攻击曲线 ----
            float atkHand = 0f, atkHead = 0f, atkBody = 0f, atkReach = 0f;
            if (_attackT >= 0f)
            {
                _attackT += dt;
                float w = anim.attackWindup, k = anim.attackStrike, r = anim.attackRecover;
                if (_attackT < w)
                {
                    float e = Smooth(_attackT / w);
                    atkHand = anim.attackWindupAngle * e; atkHead = anim.headWindupAngle * e; atkBody = anim.bodyWindupAngle * e;
                }
                else if (_attackT < w + k)
                {
                    float e = Smooth((_attackT - w) / k);
                    atkHand = Mathf.Lerp(anim.attackWindupAngle, -anim.attackStrikeAngle, e);
                    atkHead = Mathf.Lerp(anim.headWindupAngle, -anim.headWindupAngle * 0.6f, e);
                    atkBody = Mathf.Lerp(anim.bodyWindupAngle, -anim.bodyWindupAngle, e);
                    atkReach = anim.attackReach * e;
                }
                else if (_attackT < w + k + r)
                {
                    float e = EaseOutBack((_attackT - w - k) / r, recoverOvershoot);   // 收招带一点过冲再落定，有惯性
                    atkHand = Mathf.LerpUnclamped(-anim.attackStrikeAngle, 0f, e);
                    atkHead = Mathf.LerpUnclamped(-anim.headWindupAngle * 0.6f, 0f, e);
                    atkBody = Mathf.LerpUnclamped(-anim.bodyWindupAngle, 0f, e);
                    atkReach = Mathf.Lerp(anim.attackReach, 0f, Mathf.Clamp01(e));
                }
                else _attackT = -1f;
                atkHand *= HandSwingScale;
            }

            // ---- 受击：泛白 + 错位回弹 ----
            // 受击泛白：只作瞬时脉冲，随计时平滑衰减，计时归零即严格回到原画（flashK = 0）
            float flashK = 0f;
            if (_flashT > 0f)
            {
                _flashT -= dt;
                flashK = _flashT > 0f && _flashDur > 0.001f ? Mathf.Clamp01(_flashT / _flashDur) : 0f;
            }
            ApplyShading(flashK);
            _jitter = Mathf.MoveTowards(_jitter * Mathf.Exp(-anim.hitRecover * dt), 0f, dt * 0.5f);
            // 逐部位错位只在“姿态图与部位框对得上”时做（_poseRig），敌方再大幅收敛；其余改成整体（RigRoot）微抖 + 微后坐，
            // 不撕扯整图、不出锯齿错边。掩体与镜头都不参与。
            float partJ = _poseRig * (faction == ActorFaction.Enemy ? enemyPartJitter : 1f);
            float jA = anim.hitJitterAngle * _jitter * partJ;
            float jO = anim.hitJitterOffset * H * _jitter * partJ;
            // 受击击退 + 挤压回弹：弹簧衰减（自然惯性），不再用高频正弦抖动（机械感的来源）
            _knockX = SpringDamper.Step(_knockX, 0f, hitKnockStiffness, hitKnockDamping, dt);
            _knockY = SpringDamper.Step(_knockY, 0f, hitKnockStiffness, hitKnockDamping, dt);
            _squash = SpringDamper.Step(_squash, 0f, 260f, 15f, dt);
            float knockScale = hitBodyShake / 0.012f;   // 保留旧参数作总倍率
            _rigRoot.localPosition += new Vector3(_knockX.value * H * 0.25f * knockScale, _knockY.value * H * 0.25f * knockScale, 0f);
            float bodySq = Mathf.Clamp(_squash.value, -squashMax, squashMax);
            var ls = _rigRoot.localScale;
            _rigRoot.localScale = new Vector3(ls.x * (1f + bodySq * 0.6f), ls.y * (1f - bodySq), ls.z);

            UpdateFullBurstPose(dt, t, H);
            UpdateCreatureMotion(dt, t, H);
            UpdateDeath(dt, H);

            // ---- 方案 A：臀部弹簧（Core SpringDamper 半隐式欧拉）----
            if (_hip != null)
            {
                _hipSpring = SpringDamper.Step(_hipSpring, 0f, hipStiffness, hipDamping, dt);
                _hipSpring.value = Mathf.Clamp(_hipSpring.value, -hipMaxOffset, hipMaxOffset);
                _hipBeatT += dt;
                // 一次出手 = 下压 → 回弹过头 → 收住（衰减正弦一个周期），像肉在颠，而不是整块平移
                float ph = _hipBeatT / Mathf.Max(0.01f, _hipBeatDur);
                float beat = ph < 1f ? _hipBeatAmp * Mathf.Sin(ph * Mathf.PI * 2f) * (1f - ph) : 0f;
                float hipOff = _hipSpring.value + beat * (_rig != null && _rig.hasHip ? 0.6f : 1f);
                float amp = hipOff * H * HipPoseScale;
                _hip.localPosition = _hipRest + new Vector3(-amp * hipBackRatio * _rig.baseFacing, -amp * (1f - hipBackRatio), 0f);
                float sq = Mathf.Clamp(hipOff * hipSquash + beat * hipBeatSquash, -0.09f, 0.09f) * HipPoseScale;
                _hip.localScale = new Vector3(1f + sq, 1f - sq, 1f);
            }

            // ---- 待机生命感：重心慢换（只给小队；移动时淡出；整图姿态部位框对不上时收敛）----
            float shiftK = faction == ActorFaction.Enemy ? 0f : idle * Mathf.Lerp(0.35f, 1f, _poseRig) * (1f - _burstBlend);
            float weightShift = shiftK > 0f
                ? Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(0.5f, weightShiftPeriod) + _breathOffset * 0.7f) * weightShiftDegrees * shiftK
                : 0f;
            if (_hip != null) _hip.localRotation = Quaternion.Euler(0f, 0f, weightShift);

            // ---- 躯干 ----
            float breath = Mathf.Sin(t * anim.breathFrequency * _tempo * Mathf.PI * 2f + _breathOffset);
            float bob, bodyAngle;
            if (_rig.locomotion == Locomotion.Hover)
            {
                bob = Mathf.Sin(t * anim.hoverBobFrequency * Mathf.PI * 2f) * anim.hoverBobHeight * H;
                bodyAngle = frontFacingEnemy ? 0f : -anim.leanAngle * 0.6f * blend * fwd;
            }
            else if (_rig.locomotion == Locomotion.Quadruped)
            {
                // 四足：前后肢交替带来的躯干俯仰摇摆（2 倍步频）+ 落地下沉，待机时肩背随呼吸起伏
                float rock = Mathf.Sin(_phase * 2f) * anim.stepAngle * 0.16f * blend * rollK;
                bob = (Mathf.Abs(s) - 0.5f) * anim.bobHeight * 1.3f * H * blend + breath * anim.breathAmount * 1.4f * H * idle;
                bodyAngle = (frontFacingEnemy ? 0f : -anim.leanAngle * 0.7f * blend * fwd) + rock * fwd;
                _quadRock = rock;
            }
            else
            {
                bob = Mathf.Abs(s) * anim.bobHeight * H * blend + breath * anim.breathAmount * H * idle;
                bodyAngle = frontFacingEnemy ? 0f : -anim.leanAngle * blend * fwd;
            }
            // 挥击 / 扑咬瞬间躯干顺着出招方向前冲（随挥击进度，回位时衰减）
            float lungeT = anim.attackReach > 0.0001f ? atkReach / anim.attackReach : 0f;
            float bodyLunge = lungeT * anim.strikeLunge * H * fwd;
            _body.localPosition = _bodyRest + new Vector3(bodyLunge + jO * _jitterSigns.x, bob + jO * _jitterSigns.y, 0f);
            _body.localRotation = Quaternion.Euler(0f, 0f, bodyAngle + atkBody * fwd + jA * _jitterSigns.z - weightShift * weightShiftCounter);
            // 胸腔呼吸：吸气时躯干略微拉长、收窄（只给小队；移动时淡出）
            float chest = faction == ActorFaction.Enemy ? 0f : breath * chestBreathScale * idle;
            _body.localScale = new Vector3(1f - chest * 0.35f, 1f + chest, 1f);

            // ---- 胸部弹簧：正面姿态图显示时追着呼吸起伏（欠阻尼 → 自然滞后回弹）+ 事件冲量；背面图时归位 ----
            if (_chest != null)
            {
                if (ChestBounceActive && _frontPoseShown)
                {
                    float target = breath * chestBreathFollow;
                    _chestSpring = SpringDamper.Step(_chestSpring, target, chestStiffness, chestDamping, dt);
                    _chestSpring.value = Mathf.Clamp(_chestSpring.value, -chestMaxOffset, chestMaxOffset);
                }
                else _chestSpring = default;
                float cv = _chestSpring.value;
                _chest.localPosition = _chestRest + new Vector3(0f, cv * H, 0f);
                float csq = Mathf.Clamp(cv * chestSquash, -0.08f, 0.08f);
                var cs = new Vector3(1f - csq * 0.6f, 1f + csq, 1f);
                _chest.localScale = cs;
                // 正面姿态时手部骨骼在静止位（_poseRig = 0），_chestH 与 _chest 同步弹；背面时 cv = 0，_chestH 只跟着手走
                _chestH.localPosition = _chestHRest + new Vector3(0f, cv * H, 0f);
                _chestH.localScale = cs;
            }

            // ---- 披风：两个频率叠加的风中摆动 + 事件甩动弹簧；只飘当前显示姿态对应的那块 ----
            if (_cape != null)
            {
                _capeSpring = SpringDamper.Step(_capeSpring, 0f, 70f, 5f, dt);
                float wph = t * capeSwayFrequency * Mathf.PI * 2f + _breathOffset;
                float wave = Mathf.Sin(wph) + 0.45f * Mathf.Sin(wph * 2.3f + 1.3f) + 0.2f * Mathf.Sin(wph * 4.1f + 0.4f);
                float ang = wave * capeSwayDegrees * 0.6f + _capeSpring.value;
                float stretch = 1f + Mathf.Sin(wph * 1.7f + 0.8f) * capeStretch;
                bool front = _frontPoseShown;
                _cape.localRotation = Quaternion.Euler(0f, 0f, front ? 0f : ang);
                _cape.localScale = front ? Vector3.one : new Vector3(stretch, 1f, 1f);
                _capeFront.localRotation = Quaternion.Euler(0f, 0f, front ? ang : 0f);
                _capeFront.localScale = front ? new Vector3(stretch, 1f, 1f) : Vector3.one;
            }

            // ---- 头部：呼吸点头 + 警觉微转 + 移动时朝前注视 + 攻击后仰 / 压低 ----
            float alert = (Mathf.PerlinNoise(t * anim.alertTurnSpeed, _noiseSeed) * 2f - 1f) * anim.alertTurnAngle;
            float headAngle = (breath * anim.idleHeadAngle + alert) * idle
                              - (frontFacingEnemy ? 0f : anim.lookTiltAngle * blend * fwd)
                              + atkHead * fwd
                              + jA * _jitterSigns.w;
            if (_rig.locomotion == Locomotion.Quadruped) headAngle -= _quadRock * 0.7f * fwd;   // 头部稳定：抵消躯干摇摆，视线锁定目标（像真实四足兽）
            headAngle *= Mathf.Lerp(0.25f, 1f, _poseRig);
            _head.localRotation = Quaternion.Euler(0f, 0f, headAngle);
            _head.localPosition = _headRest + new Vector3(
                _rig.locomotion == Locomotion.Quadruped ? atkReach * H * fwd : 0f,  // 四足扑咬：头部前探
                jO * _jitterSigns.x, 0f);

            // ---- 手 / 武器 / 前爪 ----
            float handAngle, handLift = 0f;
            if (_rig.locomotion == Locomotion.Quadruped)
            {
                handAngle = anim.stepAngle * s * blend;                                  // 前爪也是一条腿
                handLift = Mathf.Max(0f, s) * anim.stepLift * H * blend;
            }
            else
            {
                handAngle = anim.armSwing * Mathf.Sin(_phase + Mathf.PI) * blend
                            + Mathf.Sin(t * 0.9f + _noiseSeed) * 1.5f * idle;              // 持械微晃
            }
            _hand.localRotation = Quaternion.Euler(0f, 0f, (handAngle + atkHand * fwd - jA * _jitterSigns.y) * _poseRig);
            _hand.localPosition = _handRest + new Vector3(atkReach * H * fwd, handLift, 0f) * _poseRig;

            // ---- WeaponPivot：随准星在安全扇形内偏转（抬 / 压、左右摆），后坐沿枪管反向挫动并上挑；蹲伏时收枪 ----
            if (_weaponPivot != null)
            {
                // 职责划分：WeaponPivot 只负责“准星偏转 + 枪管挫动”；整体蹲起 / 微倾在 RigRoot；RecoilShaker 只给 Actor 根节点极小的整体传导。
                // 姿态图与本体不同构图（掩体 / 爆发）时 _poseRig = 0，武器层不再单独扭动，防止整图与武器层双重乱晃。
                float aimRot = (_aimY * weaponPitchDegrees * fwd - _aimX * weaponYawDegrees) * aimFree * _poseRig;
                float climb = _weaponKick * recoilMuzzleClimb * fwd * _poseRig;
                _weaponPivot.localRotation = Quaternion.Euler(0f, 0f, aimRot + climb);
                _weaponPivot.localPosition = _weaponRest - _barrelDir * (_weaponKick * _poseRig);
            }

            // ---- 脚 / 四肢 / 翅膀 ----
            switch (_rig.locomotion)
            {
                case Locomotion.Hover:
                {
                    float flap = Mathf.Sin(t * anim.wingFlapFrequency * (1f + blend) * Mathf.PI * 2f) * anim.wingFlapAngle;
                    flap *= _poseRig;   // 自由构图姿态图：部位框对不上，翅膀不再按待机图部位扇动
                    _footL.localRotation = Quaternion.Euler(0f, 0f, flap + jA * _jitterSigns.x);
                    _footR.localRotation = Quaternion.Euler(0f, 0f, -flap - jA * _jitterSigns.y);
                    _footL.localPosition = _footLRest + new Vector3(0f, bob, 0f);
                    _footR.localPosition = _footRRest + new Vector3(0f, bob, 0f);
                    break;
                }
                case Locomotion.Quadruped:
                {
                    float sL = Mathf.Sin(_phase + Mathf.PI) * _poseRig;          // 另一条前腿与前爪反相（自由构图姿态图时归零）
                    float sR = Mathf.Sin(_phase + Mathf.PI * 0.5f) * _poseRig;   // 后腿错开 1/4 周期
                    _footL.localRotation = Quaternion.Euler(0f, 0f, anim.stepAngle * sL * blend);
                    _footR.localRotation = Quaternion.Euler(0f, 0f, anim.stepAngle * sR * blend);
                    _footL.localPosition = _footLRest + new Vector3(0f, Mathf.Max(0f, sL) * anim.stepLift * H * blend, 0f);
                    _footR.localPosition = _footRRest + new Vector3(0f, Mathf.Max(0f, sR) * anim.stepLift * H * blend, 0f);
                    break;
                }
                default:
                {
                    float sp = s * _poseRig;
                    _footL.localRotation = Quaternion.Euler(0f, 0f, anim.stepAngle * sp * blend);
                    _footR.localRotation = Quaternion.Euler(0f, 0f, -anim.stepAngle * sp * blend);
                    _footL.localPosition = _footLRest + new Vector3(0f, Mathf.Max(0f, sp) * anim.stepLift * H * blend, 0f);
                    _footR.localPosition = _footRRest + new Vector3(0f, Mathf.Max(0f, -sp) * anim.stepLift * H * blend, 0f);
                    break;
                }
            }
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>EaseOutBack：快速到位后略微越过再回落（c = 过冲强度）。</summary>
        static float EaseOutBack(float x, float c)
        {
            x = Mathf.Clamp01(x);
            float c3 = c + 1f, u = x - 1f;
            return 1f + c3 * u * u * u + c * u * u;
        }

        // ======================= FULL BURST 姿态 =======================

        Color AuraColorFor()
        {
            if (burstAuraColor.a > 0f) return burstAuraColor;
            switch (artKey)
            {
                case "weeping_halo": return new Color(0.72f, 0.4f, 1f, 1f);
                case "ironjaw": return new Color(1f, 0.42f, 0.1f, 1f);
                default: return new Color(1f, 0.72f, 0.28f, 1f);
            }
        }

        /// <summary>
        /// 小队在 Full Burst 期间：持续显示爆发 / 出手姿态整图（不再 0.14s 脉冲来回闪），整体上提、放大、前压，
        /// 身后亮起角色色光环；进入 Full Burst 的瞬间整体“定格放大”一拍 + 挤压回弹 + 臀部冲量。
        /// </summary>
        void UpdateFullBurstPose(float dt, float t, float H)
        {
            if (faction == ActorFaction.Enemy) return;
            var s = GameBootstrap.Session;
            bool full = s != null && s.Burst.IsFullBurst && !_inCover;
            if (full && !_wasFullBurst)
            {
                _burstPop = 1f;
                _burstPoseUntil = Mathf.Max(_burstPoseUntil, Time.time + fullBurstPoseSeconds);   // 开场亮相：大招整图一拍
                Squash(-0.9f);          // 先拉长（蓄势）再弹回
                KickHip(2f);
                Tint(AuraColorFor(), 0.22f);   // 只泛角色色光，不触发受击击退
            }
            _wasFullBurst = full;
            _burstBlend = Mathf.MoveTowards(_burstBlend, full ? 1f : 0f, dt * (full ? 6f : 2.5f));
            _burstPop = Mathf.MoveTowards(_burstPop, 0f, dt * 2.2f);
            float bb = Smooth(_burstBlend);

            float pop = Mathf.Sin(Mathf.Clamp01(1f - _burstPop) * Mathf.PI) * (_burstPop > 0f ? 1f : 0f);
            float scl = 1f + burstScale * bb + 0.05f * pop;
            var ls = _rigRoot.localScale;
            _rigRoot.localScale = new Vector3(ls.x * scl, ls.y * scl, ls.z * scl);
            // 不再整体上提（用户反馈：Burst 时三个人像飘起来）；只留随射击节拍往下沉肩的起伏，脚始终贴地
            float rhythm = -Mathf.Abs(Mathf.Sin(t * 9f)) * 0.006f * bb;
            _rigRoot.localPosition += new Vector3(0f, rhythm * H, 0f);
            _rigRoot.localRotation *= Quaternion.Euler(0f, 0f, -burstLeanDegrees * bb * _rig.baseFacing);

            // 身后光环
            if (_aura == null && bb > 0.01f)
            {
                var go = new GameObject("BurstAura");
                go.transform.SetParent(_rigRoot, false);
                go.transform.localPosition = new Vector3(0f, H * 0.55f, 0.12f);   // 立绘身后
                _aura = go.AddComponent<SpriteRenderer>();
                _aura.sprite = RuntimeSpriteFactory.GetSoftGlowSprite(128);
                _aura.shadowCastingMode = ShadowCastingMode.Off;
                _aura.receiveShadows = false;
                _aura.sortingOrder = -1;
            }
            if (_aura != null)
            {
                float breathe = 0.85f + 0.15f * Mathf.Sin(t * 6f);
                var c = AuraColorFor();
                c.a = 0.18f * bb * breathe + 0.25f * pop;   // 只留淡淡的角色色背光，不再是一圈贴纸似的粉色外框
                _aura.color = c;
                float size = H * (1.25f + 0.25f * pop) * breathe;
                _aura.transform.localScale = new Vector3(size * 0.85f, size, 1f);
                _aura.enabled = c.a > 0.01f;
            }
        }
        static float RandSign() => UnityEngine.Random.value < 0.5f ? -1f : 1f;

        Vector3 CameraRight()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return Vector3.right;
            var r = _cam.transform.right; r.y = 0f;
            return r.sqrMagnitude > 0.0001f ? r.normalized : Vector3.right;
        }

        GameObject GetOrCreateMutationOverlay(string partId)
        {
            if (_mutationOverlays.TryGetValue(partId, out var existing) && existing != null) return existing;
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Part_" + partId;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(_mutationRoot, false);

            Color c = new Color(0.85f, 0.32f, 0.12f);
            Vector3 pos = new Vector3(0f, _height * 0.08f, 0f);
            Vector3 scale = new Vector3(0.22f, 0.18f, 0.08f) * sizeScale;
            if (partId.Contains("spore")) { c = new Color(0.68f, 0.25f, 0.92f); pos = new Vector3(0.05f, _height * 0.2f, 0f); }
            else if (partId.Contains("void") || partId.Contains("halo")) { c = new Color(0.42f, 0.12f, 0.85f); pos = new Vector3(0f, _height * 0.3f, 0f); }
            else if (partId.Contains("furnace") || partId.Contains("magma")) { c = new Color(1f, 0.45f, 0.1f); }
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var m = new Material(ShaderLibrary.Unlit);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                r.sharedMaterial = m;
            }
            _mutationOverlays[partId] = go;
            return go;
        }
    }
}
