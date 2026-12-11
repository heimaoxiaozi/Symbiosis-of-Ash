using System;
using System.Collections.Generic;
using SOA.Core;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 武器特效（纯表现）：枪口焰、抛壳、贴地熔岩冲击波、命中爆闪、贴图爆裂、怪物攻击特效。
    /// 全部用 SpriteRenderer + RuntimeSpriteFactory 程序化 Sprite（默认 Sprite 材质），不新建 Shader / 不用 Shader.Find。
    ///
    /// 驱动方式：不再“每个特效一个协程”（原来每次命中分配 1~3 个协程迭代器，连射时是主要的剩余 GC 来源）。
    /// 每个特效是一条 FxItem（类，回收复用），放进 Core 的 FrameStepList，由隐藏的 WeaponFxRunner 每帧统一推进；
    /// 精灵 / 电弧线条 / FxItem 自身都走 RecyclePool，稳态零分配。
    /// 时序与原协程一致：生成当帧立刻执行第一段，下一帧起每帧推进一次，寿命到了的那一帧收尾（归还对象、触发回调）。
    /// </summary>
    public static class WeaponFx
    {
        static WeaponFxRunner s_runner;

        static void EnsureRunner()
        {
            if (s_runner != null) return;
            var go = new GameObject("_WeaponFxRunner");
            s_runner = go.AddComponent<WeaponFxRunner>();
        }

        static Camera Cam => Camera.main;

        // ---- 对象池：连射时每秒几十个火花 / 碎屑 / 冲击环 ----
        const int PoolCap = 160;

        static readonly RecyclePool<SpriteRenderer> s_sprites = new RecyclePool<SpriteRenderer>(
            () => new GameObject("Fx").AddComponent<SpriteRenderer>(),
            sr => sr != null,                                            // 换场景时被一起销毁的跳过（Unity 判空）
            sr => UnityEngine.Object.Destroy(sr.gameObject),
            PoolCap);

        static readonly RecyclePool<LineRenderer> s_lines = new RecyclePool<LineRenderer>(
            CreateArcLine, lr => lr != null, lr => UnityEngine.Object.Destroy(lr.gameObject), 48);

        static readonly RecyclePool<FxItem> s_items = new RecyclePool<FxItem>(() => new FxItem(), null, null, 512);
        static readonly FrameStepList<FxItem> s_active = new FrameStepList<FxItem>();
        static readonly Func<FxItem, bool> s_step = Step;
        static readonly Action<FxItem> s_finish = Finish;

        /// <summary>当前在播的特效条数（调试 / 测试用）。</summary>
        public static int ActiveCount => s_active.Count;

        static SpriteRenderer NewSprite(string name, Sprite sprite, Color c, int order)
        {
            var sr = s_sprites.Rent(out bool reused);
            var t = sr.transform;
            if (reused)
            {
                t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
                sr.gameObject.SetActive(true);
            }
            else
            {
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.receiveShadows = false;
            }
#if UNITY_EDITOR
            sr.gameObject.name = name;   // 只在编辑器里改名，方便层级面板里看（真机上改名会分配字符串）
#endif
            sr.sprite = sprite;
            sr.color = c;
            sr.sortingOrder = order;
            return sr;
        }

        /// <summary>用完归还对象池（代替 Destroy）；池满才真正销毁。</summary>
        static void Release(SpriteRenderer sr)
        {
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            s_sprites.Return(sr);
        }

        static void FaceCamera(Transform t)
        {
            var cam = Cam;
            if (cam != null) t.rotation = cam.transform.rotation;
        }

        // ================= 统一驱动 =================

        enum Kind : byte { Muzzle, Shell, Shockwave, ImpactRing, Ghost, Arc, Burst, Claw, Projectile, CoreCharge, SpriteBurst, Smoke, Danger, DebrisBit, Acid, Ember }

        /// <summary>一条在播特效的全部状态（原协程里的局部变量）。回收复用，字段在 Spawn 时全部重设。</summary>
        sealed class FxItem
        {
            public Kind kind;
            public float t, life, size, roll, spin, timer, k0;
            public Vector3 pos, from, to, vel, scale;
            public Color c;
            public bool flag;
            public Action onArrive;
            public Transform anchor;
            public SpriteRenderer a, b, d;
            public LineRenderer lr;
            public Quaternion rot;

            public void Reset()
            {
                t = life = size = roll = spin = timer = k0 = 0f;
                pos = from = to = vel = scale = Vector3.zero;
                c = default; flag = false; onArrive = null; anchor = null;
                a = b = d = null; lr = null; rot = Quaternion.identity;
            }
        }

        static FxItem NewItem(Kind kind)
        {
            EnsureRunner();
            var f = s_items.Rent();
            f.Reset();
            f.kind = kind;
            return f;
        }

        /// <summary>登记并立刻执行第一段（与 StartCoroutine 同步跑到第一个 yield 一致）。</summary>
        static void Start(FxItem f)
        {
            if (Step(f)) s_active.Add(f, Time.frameCount);
            else Finish(f);
        }

        /// <summary>WeaponFxRunner.Update 调用：推进所有早于本帧生成的特效。</summary>
        internal static void Tick() => s_active.StepAll(Time.frameCount, s_step, s_finish);

        /// <summary>驱动器被销毁（换场景）：与协程随宿主停止一致，丢弃在播特效、不回调；场景里的精灵已被引擎销毁。</summary>
        internal static void OnRunnerDestroyed(WeaponFxRunner r)
        {
            if (r != s_runner) return;
            for (int i = 0; i < s_active.Count; i++) { s_active[i].Reset(); s_items.Return(s_active[i]); }
            s_active.Clear();
            s_runner = null;
        }

        /// <summary>每帧一段：返回 false 表示寿命已到（下一步 Finish）。对应原协程 while 循环的“条件 + 循环体”。</summary>
        static bool Step(FxItem f)
        {
            float dt = Time.deltaTime;
            switch (f.kind)
            {
                case Kind.Muzzle:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    FaceCamera(f.a.transform); FaceCamera(f.b.transform);
                    f.a.transform.localScale = Vector3.one * f.size * Mathf.Lerp(0.6f, 1f, k);
                    f.b.transform.localScale = Vector3.one * f.size * Mathf.Lerp(1f, 1.8f, k);
                    var al = 1f - k;
                    var ca = f.a.color; ca.a = al; f.a.color = ca;
                    var cb = f.b.color; cb.a = al * 0.75f; f.b.color = cb;
                    return true;
                }
                case Kind.Shell:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    f.vel += Physics.gravity * dt;
                    var tr = f.a.transform;
                    tr.position += f.vel * dt;
                    f.roll += f.spin * dt;
                    FaceCamera(tr);
                    tr.Rotate(0f, 0f, f.roll, Space.Self);
                    var col = f.a.color; col.a = 1f - Mathf.Clamp01((f.t - f.life * 0.6f) / (f.life * 0.4f)); f.a.color = col;
                    return true;
                }
                case Kind.Shockwave:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    var p = Vector3.Lerp(f.from, f.to, k);
                    f.timer -= dt;
                    if (f.timer <= 0f && k >= f.k0)                                   // ② 裂痕：原地火星，逐段点亮
                    {
                        f.timer = 0.03f;
                        var side = new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f) * f.size, 0.06f, 0f);
                        HitBurst(p + side, f.c, f.size * 0.32f, 0.3f);
                    }
                    return true;
                }
                case Kind.ImpactRing:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    float s = f.size * 2f * (1f - (1f - k) * (1f - k));                // 快速展开、末段收速
                    f.a.transform.localScale = new Vector3(s, s, 1f);
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * (1f - k));
                    return true;
                }
                case Kind.Ghost:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * (1f - k));
                    f.a.transform.localScale = f.scale * Mathf.Lerp(1f, 0.85f, k);
                    return true;
                }
                case Kind.Arc:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    f.timer -= dt;
                    if (f.timer <= 0f)                                                // 每 30ms 重新折一次，像电弧在跳
                    {
                        f.timer = 0.03f;
                        var side = Vector3.Cross(f.vel, Vector3.forward).normalized;
                        for (int i = 0; i < ArcSegs; i++)
                        {
                            float k = i / (float)(ArcSegs - 1);
                            float jag = (i == 0 || i == ArcSegs - 1) ? 0f : UnityEngine.Random.Range(-0.18f, 0.18f) * f.k0;
                            f.lr.SetPosition(i, f.pos + f.vel * (f.k0 * k) + side * jag);
                        }
                    }
                    float al = 1f - Mathf.Clamp01(f.t / f.life);
                    f.lr.startWidth = f.size * 0.07f * al; f.lr.endWidth = f.size * 0.015f * al;
                    f.lr.startColor = new Color(0.95f, 0.85f, 1f, al);
                    f.lr.endColor = new Color(f.c.r, f.c.g, f.c.b, al * 0.6f);
                    return true;
                }
                case Kind.Burst:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    var tr = f.a.transform;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, f.roll + f.t * 40f);
                    tr.position += f.vel * dt;
                    tr.localScale = Vector3.one * f.size * f.k0 * Mathf.Lerp(0.5f, 1.3f, k);
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * (1f - k * k));
                    return true;
                }
                case Kind.Claw:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    float grow = Mathf.Min(1f, k * 4f);                                // 前 1/4 划开
                    ClawMark(f.a, f, k, grow); ClawMark(f.b, f, k, grow); ClawMark(f.d, f, k, grow);
                    return true;
                }
                case Kind.Projectile:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    var p = Vector3.Lerp(f.from, f.to, k) + Vector3.up * (4f * f.k0 * k * (1f - k));
                    f.a.transform.position = f.b.transform.position = p;
                    FaceCamera(f.a.transform); FaceCamera(f.b.transform);
                    f.a.transform.localScale = Vector3.one * f.size * 0.55f;
                    f.b.transform.localScale = Vector3.one * f.size * (1.1f + 0.15f * Mathf.Sin(f.t * 40f));
                    f.timer -= dt;
                    if (f.timer <= 0f) { f.timer = 0.03f; HitBurst(p, new Color(f.c.r, f.c.g, f.c.b, 0.6f), f.size * 0.6f, 0.2f); }
                    return true;
                }
                case Kind.CoreCharge:
                {
                    if (f.t >= f.life || f.anchor == null) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / Mathf.Max(0.01f, f.life));
                    var tr = f.a.transform;
                    tr.position = f.anchor.position + f.pos;
                    FaceCamera(tr);
                    float pulse = 0.85f + 0.25f * Mathf.Sin(f.t * 22f);
                    tr.localScale = Vector3.one * f.size * Mathf.Lerp(0.4f, 1.2f, k) * pulse;
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * Mathf.Lerp(0.5f, 1f, k));
                    return true;
                }
                case Kind.SpriteBurst:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    float e = 1f - Mathf.Min(1f, k * 3f);
                    float pop = 1f - e * e;                                            // 前 1/3 迅速炸开
                    var tr = f.a.transform;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, f.roll + f.spin * f.t);
                    tr.localScale = Vector3.one * f.size * Mathf.Lerp(0.35f, 1.1f, pop);
                    f.a.color = new Color(1f, 1f, 1f, k < 0.45f ? 1f : 1f - (k - 0.45f) / 0.55f);
                    return true;
                }
                case Kind.Smoke:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    var tr = f.a.transform;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, f.roll + f.t * 25f);
                    tr.position += Vector3.up * (0.8f * dt);
                    tr.localScale = Vector3.one * f.size * f.k0 * Mathf.Lerp(0.6f, 1.5f, k);
                    f.a.color = new Color(1f, 1f, 1f, 0.85f * (1f - k));
                    return true;
                }
                case Kind.Danger:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    float rs = f.size * 2f * Mathf.Lerp(1.3f, 1f, k * k);
                    f.a.transform.localScale = new Vector3(rs, rs, 1f);
                    float blink = 0.65f + 0.35f * Mathf.Sin(f.t * Mathf.Lerp(10f, 34f, k));   // 越接近出手闪得越快
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * blink);
                    float fs = f.size * 2f * k;
                    f.b.transform.localScale = new Vector3(fs, fs, 1f);
                    f.b.color = new Color(f.c.r, f.c.g, f.c.b, 0.22f * f.c.a);
                    return true;
                }
                case Kind.Ember:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    var tr = f.a.transform;
                    // 往上飘、左右摆、越飘越慢；颜色 亮橙 → 暗红 → 灰烬，最后淡出
                    f.vel *= Mathf.Exp(-1.6f * dt);
                    var p = tr.position + (f.vel + new Vector3(Mathf.Sin(f.t * f.spin + f.roll) * f.k0, 0f, 0f)) * dt;
                    tr.position = p;
                    FaceCamera(tr);
                    float flick = 0.75f + 0.25f * Mathf.Sin(f.t * 40f + f.roll);
                    Color col = k < 0.5f ? Color.Lerp(f.c, new Color(0.75f, 0.12f, 0.04f, 1f), k * 2f)
                                         : Color.Lerp(new Color(0.75f, 0.12f, 0.04f, 1f), new Color(0.22f, 0.2f, 0.2f, 1f), (k - 0.5f) * 2f);
                    col.a = (1f - k * k) * flick;
                    f.a.color = col;
                    tr.localScale = Vector3.one * f.size * Mathf.Lerp(1f, 0.55f, k);
                    return true;
                }
                case Kind.DebrisBit:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    f.vel += Vector3.down * 14f * dt;
                    var tr = f.a.transform;
                    var p = tr.position + f.vel * dt;
                    if (p.y < 0.03f) { p.y = 0.03f; f.vel = new Vector3(f.vel.x * 0.5f, -f.vel.y * 0.25f, f.vel.z * 0.5f); }
                    tr.position = p;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, f.spin * f.t);
                    var col = f.a.color; col.a = 1f - k * k; f.a.color = col;
                    return true;
                }
                case Kind.Acid:
                {
                    if (f.t >= f.life) return false;
                    f.t += dt;
                    float k = Mathf.Clamp01(f.t / f.life);
                    float s = f.size * 2f * Mathf.Lerp(0.6f, 1.1f, Mathf.Min(1f, k * 5f));
                    f.a.transform.localScale = new Vector3(s * 1.4f, s, 1f);
                    f.a.color = new Color(f.c.r, f.c.g, f.c.b, 0.8f * (1f - k));
                    f.timer -= dt;
                    if (f.timer <= 0f && k < 0.8f)
                    {
                        f.timer = 0.09f;
                        var bp = f.pos + new Vector3(UnityEngine.Random.Range(-f.size, f.size), 0.1f, UnityEngine.Random.Range(-f.size * 0.5f, f.size * 0.5f));
                        HitBurst(bp, new Color(f.c.r, f.c.g, f.c.b, 0.7f), f.size * 0.35f, 0.3f);
                    }
                    return true;
                }
            }
            return false;
        }

        static void ClawMark(SpriteRenderer sr, FxItem f, float k, float grow)
        {
            var tr = sr.transform;
            FaceCamera(tr);
            tr.rotation *= Quaternion.Euler(0f, 0f, -35f);
            tr.localScale = new Vector3(f.size * 0.12f, f.size * Mathf.Lerp(0.2f, 1f, grow), 1f);
            sr.color = new Color(f.c.r, f.c.g, f.c.b, f.c.a * (1f - k * k));
        }

        /// <summary>收尾：归还对象、补发落点特效、触发回调（对应原协程循环之后的代码），最后回收 FxItem 本身。</summary>
        static void Finish(FxItem f)
        {
            Release(f.a); Release(f.b); Release(f.d);
            if (f.lr != null) { f.lr.gameObject.SetActive(false); s_lines.Return(f.lr); }
            var arrive = f.onArrive;
            var kind = f.kind;
            Vector3 to = f.to; Color c = f.c; float size = f.size;
            f.Reset();
            s_items.Return(f);                                   // 先回收再回调：回调里可能又生成新特效

            switch (kind)
            {
                case Kind.Shockwave:
                    ImpactRing(to, c, Mathf.Min(size * 1.4f, 1.8f), 0.32f);     // ③ 落点冲击环（落点在掩体线、离镜头近：限制半径）
                    HitBurst(to + Vector3.up * 0.4f, c, size * 1.2f, 0.22f);
                    arrive?.Invoke();
                    break;
                case Kind.Projectile:
                    HitBurst(to, c, size * 2.2f, 0.25f);
                    arrive?.Invoke();
                    break;
            }
        }

        // ================= 对外接口（签名与原来一致） =================

        /// <summary>枪口焰：两层柔光叠加，0.06s 内放大后熄灭。</summary>
        public static void MuzzleFlash(Vector3 pos, float size, bool fullBurst)
        {
            var f = NewItem(Kind.Muzzle);
            f.size = size * (fullBurst ? 1.4f : 1f);
            f.life = 0.06f;
            f.a = NewSprite("MuzzleFlash", RuntimeSpriteFactory.GetSoftGlowSprite(96), new Color(1f, 0.92f, 0.62f, 1f), 30);
            f.b = NewSprite("MuzzleHalo", RuntimeSpriteFactory.GetSoftGlowSprite(96),
                fullBurst ? new Color(0.85f, 0.45f, 1f, 0.8f) : new Color(1f, 0.55f, 0.18f, 0.75f), 29);
            f.a.transform.position = f.b.transform.position = pos;
            Start(f);
        }

        /// <summary>抛壳：小铜色弹壳向枪身侧上方抛出，受重力下落并淡出。</summary>
        public static void ShellEject(Vector3 pos, Vector3 side)
        {
            var f = NewItem(Kind.Shell);
            f.a = NewSprite("Shell", RuntimeSpriteFactory.GetSolidSprite(), new Color(0.92f, 0.70f, 0.32f, 1f), 28);
            f.a.transform.position = pos;
            f.a.transform.localScale = new Vector3(0.035f, 0.075f, 1f) * 4f; // 4x4 实心精灵 → 约 3.5cm × 7.5cm
            f.vel = side.normalized * UnityEngine.Random.Range(1.6f, 2.4f) + Vector3.up * UnityEngine.Random.Range(1.8f, 2.6f)
                    - Vector3.forward * 0.4f;
            f.spin = UnityEngine.Random.Range(-900f, 900f);
            f.life = 0.55f;
            Start(f);
        }

        /// <summary>
        /// 贴地熔岩裂地冲击波：从 from（投影到地面）沿地面推进到 to，环圈扩张 + 沿途火星，到达时回调 onArrive。
        /// </summary>
        public static void GroundShockwave(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive)
            => Shockwave(from, to, speed, width, fullBurst, onArrive, true, 0f);

        /// <summary>
        /// 小队近战（铁证重锤）专用：砸点在掩体后的小队脚下，不再在那里展开圆环（会在左侧掩体 / 地面留下一圈橙色色块）；
        /// 裂痕从掩体外侧 trailStartK 处才开始点亮，冲击环只在落点（敌人脚下）原地扩散。
        /// </summary>
        public static void ImpactShockwave(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive, float trailStartK = 0.4f)
            => Shockwave(from, to, speed, width, fullBurst, onArrive, false, trailStartK);

        /// <summary>
        /// 贴地冲击波（铁证砸击 / 怪物重砸 / 首领震波）：不再让圆环当投射物飞出去——
        ///   ① 砸点处地面圆环原地展开扩散（弹坑）；② 一道熔岩裂痕沿地面向落点“烧”过去（只在路径上留下原地淡出的火星，没有移动的圆环）；
        ///   ③ 落点处再展开一圈冲击环 + 爆闪，然后回调结算。
        /// </summary>
        static void Shockwave(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive, bool originRing, float trailStartK)
        {
            from.y = 0.03f; to.y = 0.03f;
            var f = NewItem(Kind.Shockwave);
            f.from = from; f.to = to; f.size = width; f.onArrive = onArrive; f.k0 = trailStartK;
            f.life = Mathf.Clamp(Vector3.Distance(from, to) / Mathf.Max(1f, speed), 0.12f, 1.2f);
            f.c = fullBurst ? new Color(0.95f, 0.45f, 1f, 0.95f) : new Color(1f, 0.42f, 0.10f, 0.95f);
            if (originRing) ImpactRing(from, f.c, width * 1.1f, 0.3f);         // ① 砸点弹坑（怪物重砸用；小队近战关闭）
            Start(f);
        }

        /// <summary>地面冲击环：贴地平铺的圆环在原地由小到大展开并淡出（不移动）。</summary>
        public static void ImpactRing(Vector3 pos, Color c, float radius, float life = 0.3f)
        {
            // 镜头贴地超低机位：离镜头近的地面圆环会被透视拉成横跨画面的大椭圆 / 红弧（穿过小队和 HUD）。
            // 圆环最靠近镜头的那一边若进入近景区（小队 ~ 掩体前一段），不画圆环，改成一小团贴地爆闪。
            var cam = Camera.main;
            if (cam != null)
            {
                float depth = Vector3.Dot(pos - cam.transform.position, cam.transform.forward);
                if (depth - radius < NearGroundFxDepth)
                {
                    HitBurst(new Vector3(pos.x, 0.35f, pos.z), c, Mathf.Min(radius * 0.5f, 0.7f), Mathf.Min(life, 0.22f));
                    return;
                }
            }
            pos.y = 0.04f;
            var f = NewItem(Kind.ImpactRing);
            f.c = c; f.size = radius; f.life = life;
            f.a = NewSprite("ImpactRing", RuntimeSpriteFactory.GetCircleSprite(256, 0.12f), c, 26);
            f.a.transform.position = pos;
            f.a.transform.rotation = Quaternion.Euler(90f, 0f, 0f);             // 平铺地面
            Start(f);
        }

        /// <summary>近景区深度（米，沿镜头前向）：镜头在小队后约 6 米，掩体约 6.6 米，再往前留 2 米缓冲。</summary>
        public const float NearGroundFxDepth = 8.6f;

        /// <summary>残影：在给定位置留下一张同贴图的淡紫残像，寿命内淡出（环刃飞行拖影）。</summary>
        public static void Ghost(Sprite sprite, Vector3 pos, Quaternion rot, Vector3 scale, Color c, float life = 0.14f)
        {
            if (sprite == null) return;
            var f = NewItem(Kind.Ghost);
            f.c = c; f.life = life; f.scale = scale;
            f.a = NewSprite("Afterimage", sprite, c, 24);
            f.a.transform.SetPositionAndRotation(pos, rot);
            f.a.transform.localScale = scale;
            Start(f);
        }

        static Material s_arcMat;
        const int ArcSegs = 7;

        static LineRenderer CreateArcLine()
        {
            var lr = new GameObject("ElectricArc").AddComponent<LineRenderer>();
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sortingOrder = 33;
            lr.positionCount = ArcSegs;
            return lr;
        }

        /// <summary>紫电电弧：从命中点向四周甩出几道折线电弧，0.18s 内闪烁淡出（泣环命中）。线条对象池复用。</summary>
        public static void ElectricArcs(Vector3 pos, Color c, float radius, int count = 5)
        {
            if (s_arcMat == null) s_arcMat = new Material(ShaderLibrary.Sprite) { name = "ElectricArc" };   // 共享，不走 Shader.Find
            for (int i = 0; i < count; i++)
            {
                var f = NewItem(Kind.Arc);
                f.lr = s_lines.Rent(out bool reused);
                if (reused) f.lr.gameObject.SetActive(true);
                f.lr.sharedMaterial = s_arcMat;
                f.pos = pos; f.c = c; f.size = radius; f.life = 0.18f;
                var dir = UnityEngine.Random.onUnitSphere; dir.z *= 0.3f; dir.Normalize();
                f.vel = dir;
                f.k0 = radius * UnityEngine.Random.Range(0.6f, 1.15f);              // 电弧长度
                Start(f);
            }
        }

        /// <summary>命中爆闪 / 火星：一团面向镜头的烟团 / 闪光，放大后淡出。</summary>
        public static void HitBurst(Vector3 pos, Color c, float size, float life = 0.18f)
        {
            // Kenney 烟团（手绘质感，可染色）代替程序化软光圈；亮暖色（火花 / 火力）偶尔用闪光图。缺图回退软光圈
            bool warm = c.r > 0.8f && c.g > 0.45f && c.b < 0.6f;
            var tex = warm && UnityEngine.Random.value < 0.5f ? KenneySprites.RandomFlash() : KenneySprites.RandomPuff();
            var sprite = tex != null ? tex : RuntimeSpriteFactory.GetSoftGlowSprite(96);
            var f = NewItem(Kind.Burst);
            f.c = c; f.size = size; f.life = life;
            f.k0 = 0.96f / Mathf.Max(0.01f, sprite.bounds.size.x);               // 统一成原软光圈的视觉尺寸，size 参数含义不变
            f.a = NewSprite("HitBurst", sprite, c, 31);
            f.a.transform.position = pos;
            f.roll = UnityEngine.Random.Range(0f, 360f);
            f.vel = Vector3.up * UnityEngine.Random.Range(0.3f, 0.9f);
            Start(f);
        }

        // ---------------- 怪物攻击特效（MonsterAttackFx 调用） ----------------

        /// <summary>爪击：三道斜向撕裂光痕在命中点快速划过后淡出（爬行者扑击 / 精英近战）。</summary>
        public static void ClawSlash(Vector3 pos, Color c, float size)
        {
            var f = NewItem(Kind.Claw);
            f.c = c; f.size = size; f.life = 0.22f;
            var glow = RuntimeSpriteFactory.GetSoftGlowSprite(96);
            f.a = NewSprite("ClawSlash", glow, c, 32); f.a.transform.position = pos + new Vector3(-size * 0.22f, 0f, 0f);
            f.b = NewSprite("ClawSlash", glow, c, 32); f.b.transform.position = pos;
            f.d = NewSprite("ClawSlash", glow, c, 32); f.d.transform.position = pos + new Vector3(size * 0.22f, 0f, 0f);
            Start(f);
        }

        /// <summary>弹幕 / 吐射：发光火团沿微弧线飞向目标，沿途留残焰，抵达后爆开并回调（骨翼飞行怪 / 首领弹幕）。</summary>
        public static void Projectile(Vector3 from, Vector3 to, float speed, Color c, float size, float arc, Action onArrive)
        {
            var f = NewItem(Kind.Projectile);
            f.from = from; f.to = to; f.c = c; f.size = size; f.k0 = arc; f.onArrive = onArrive;
            f.life = Mathf.Clamp(Vector3.Distance(from, to) / Mathf.Max(1f, speed), 0.15f, 1.2f);
            var glow = RuntimeSpriteFactory.GetSoftGlowSprite(96);
            f.a = NewSprite("MonsterShot", glow, Color.Lerp(new Color(c.r, c.g, c.b, 1f), Color.white, 0.55f), 30);   // 弹芯 = 弹色提亮（酸液保持黄绿）
            f.b = NewSprite("MonsterShotHalo", glow, c, 29);
            Start(f);
        }

        /// <summary>首领核心蓄能：胸口一团脉动高光，持续 seconds 后熄灭（暴吞者起手）。跟随 anchor 移动。</summary>
        public static void CoreCharge(Transform anchor, Vector3 localOffset, Color c, float size, float seconds)
        {
            var f = NewItem(Kind.CoreCharge);
            f.anchor = anchor; f.pos = localOffset; f.c = c; f.size = size; f.life = seconds;
            f.a = NewSprite("CoreCharge", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 33);
            Start(f);
        }

        static readonly Dictionary<Texture2D, Sprite> s_texSprites = new Dictionary<Texture2D, Sprite>();

        /// <summary>贴图 → 1 单位边长的居中 Sprite（按贴图缓存，不重复创建）。</summary>
        static Sprite UnitSprite(Texture2D tex)
        {
            if (s_texSprites.TryGetValue(tex, out var sp) && sp != null) return sp;
            sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                Mathf.Max(tex.width, tex.height), 0, SpriteMeshType.FullRect);
            sp.name = "Fx_" + tex.name;
            RuntimeSpriteFactory.Protect(sp);
            s_texSprites[tex] = sp;
            return sp;
        }

        /// <summary>
        /// 贴图爆裂特效（如泣环命中的 vfx_purple_lightning_burst）：面向镜头，快速炸开 → 随机旋转 → 淡出。
        /// tex 为空时回退到程序化柔光爆闪 HitBurst。
        /// </summary>
        public static void SpriteBurst(Vector3 pos, Texture2D tex, Color fallback, float size, float life = 0.32f)
        {
            if (tex == null) { HitBurst(pos, fallback, size, life * 0.7f); return; }
            var f = NewItem(Kind.SpriteBurst);
            f.size = size; f.life = life;
            f.a = NewSprite("SpriteBurst", UnitSprite(tex), Color.white, 32);
            f.a.transform.position = pos;
            f.roll = UnityEngine.Random.Range(0f, 360f); f.spin = UnityEngine.Random.Range(-90f, 90f);
            Start(f);
        }

        /// <summary>黑烟（怪物死亡 / 焦灼）：Kenney 黑烟团，缓慢上升、扩散、淡出。缺图则什么都不画。</summary>
        public static void SmokePuff(Vector3 pos, float size, float life = 0.9f)
        {
            var sp = KenneySprites.RandomSmoke();
            if (sp == null) return;
            var f = NewItem(Kind.Smoke);
            f.size = size; f.life = life;
            f.k0 = 0.96f / Mathf.Max(0.01f, sp.bounds.size.x);
            f.a = NewSprite("Smoke", sp, new Color(1f, 1f, 1f, 0.85f), 30);
            f.a.transform.position = pos;
            f.roll = UnityEngine.Random.Range(0f, 360f);
            Start(f);
        }

        // ---------------- 怪物攻击：预警 / 命中碎屑 / 酸液 ----------------

        /// <summary>
        /// 落点预警：地面上一圈外环从大往里收缩，内圈同步填满，收到中心那一刻正好出手（seconds = 前摇时长）。
        /// 红 = 普通、橙 = 精英、深红大圈 = 首领。玩家看到它就知道“该蹲了”。
        /// </summary>
        public static void DangerMarker(Vector3 pos, Color c, float radius, float seconds)
        {
            // 预警圈同理：起始放大 1.3 倍时最靠近镜头的一边也不得进入近景区，否则拉成横穿小队的红弧
            var cam = Camera.main;
            if (cam != null)
            {
                float depth = Vector3.Dot(pos - cam.transform.position, cam.transform.forward);
                radius = Mathf.Max(0.35f, Mathf.Min(radius, (depth - NearGroundFxDepth) / 1.3f));
            }
            pos.y = 0.05f;
            var f = NewItem(Kind.Danger);
            f.c = c; f.size = radius; f.life = Mathf.Max(0.15f, seconds);
            f.a = NewSprite("DangerRing", RuntimeSpriteFactory.GetCircleSprite(256, 0.08f), c, 27);
            f.b = NewSprite("DangerFill", RuntimeSpriteFactory.GetCircleSprite(256), new Color(c.r, c.g, c.b, 0f), 26);
            var flat = Quaternion.Euler(90f, 0f, 0f);
            f.a.transform.SetPositionAndRotation(pos, flat);
            f.b.transform.SetPositionAndRotation(pos, flat);
            Start(f);
        }

        /// <summary>命中碎屑：水泥块 / 火星从命中点抛射，受重力落下、旋转、淡出（掩体被打的实感）。每块一条特效，互不依赖。</summary>
        public static void Debris(Vector3 pos, Color c, int count, float size, float power = 1f)
        {
            for (int i = 0; i < count; i++)
            {
                var f = NewItem(Kind.DebrisBit);
                f.life = 0.75f;
                f.a = NewSprite("Debris", RuntimeSpriteFactory.GetSolidSprite(), Color.Lerp(c, Color.black, UnityEngine.Random.Range(0f, 0.35f)), 31);
                f.a.transform.position = pos + UnityEngine.Random.insideUnitSphere * size * 0.3f;
                float s = size * UnityEngine.Random.Range(0.08f, 0.2f);
                f.a.transform.localScale = new Vector3(s, s * UnityEngine.Random.Range(0.5f, 1f), 1f);
                f.vel = new Vector3(UnityEngine.Random.Range(-2.5f, 2.5f), UnityEngine.Random.Range(2f, 5f), UnityEngine.Random.Range(-2.5f, -0.5f)) * power;
                f.spin = UnityEngine.Random.Range(-720f, 720f);
                Start(f);
            }
        }

        /// <summary>
        /// 余烬 / 灰烬：在一个竖直范围内撒出发光火星往上飘，由亮橙变暗红再变灰后淡出（怪物死亡焚化）。
        /// </summary>
        public static void Embers(Vector3 basePos, float width, float height, Color c, int count, float size, float life = 1.1f)
        {
            var sp = RuntimeSpriteFactory.GetSoftGlowSprite(32);
            for (int i = 0; i < count; i++)
            {
                var f = NewItem(Kind.Ember);
                f.c = c;
                f.life = life * UnityEngine.Random.Range(0.6f, 1.2f);
                f.size = size * UnityEngine.Random.Range(0.5f, 1.3f);
                f.a = NewSprite("Ember", sp, c, 32);
                f.a.transform.position = basePos + new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f) * width, UnityEngine.Random.Range(0f, 1f) * height, UnityEngine.Random.Range(-0.2f, 0.1f));
                f.a.transform.localScale = Vector3.one * f.size;
                f.vel = new Vector3(UnityEngine.Random.Range(-0.6f, 0.6f), UnityEngine.Random.Range(1.2f, 3.2f), UnityEngine.Random.Range(-0.4f, 0.1f)) * Mathf.Max(0.5f, height * 0.35f);
                f.spin = UnityEngine.Random.Range(4f, 9f);
                f.roll = UnityEngine.Random.Range(0f, 6.28f);
                f.k0 = UnityEngine.Random.Range(0.3f, 0.9f);
                Start(f);
            }
        }

        /// <summary>酸液残留：命中后在地面留下一滩发光酸液，冒泡、慢慢变淡（骨翼吐酸）。</summary>
        public static void AcidPuddle(Vector3 pos, Color c, float radius, float seconds)
        {
            var ground = pos; ground.y = 0.045f;
            var f = NewItem(Kind.Acid);
            f.pos = pos; f.c = c; f.size = radius; f.life = seconds;
            f.a = NewSprite("AcidPool", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 26);
            f.a.transform.SetPositionAndRotation(ground, Quaternion.Euler(90f, 0f, 0f));
            Start(f);
        }
    }
}
