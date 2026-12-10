using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SOA.Runtime
{
    /// <summary>
    /// 武器特效（纯表现）：枪口焰、抛壳、贴地熔岩冲击波、命中爆闪、贴图爆裂。
    /// 全部用 SpriteRenderer + RuntimeSpriteFactory 程序化 Sprite（默认 Sprite 材质），不新建 Shader / 不用 Shader.Find。
    /// 通过一个场景内的隐藏 Runner 跑协程；特效对象用完即销毁（沙盒量级足够，正式包可换对象池）。
    /// </summary>
    public static class WeaponFx
    {
        static WeaponFxRunner s_runner;

        static WeaponFxRunner Runner
        {
            get
            {
                if (s_runner == null)
                {
                    var go = new GameObject("_WeaponFxRunner");
                    s_runner = go.AddComponent<WeaponFxRunner>();
                }
                return s_runner;
            }
        }

        static Camera Cam => Camera.main;

        // ---- 对象池：连射时每秒几十个火花 / 碎屑 / 冲击环，原来每个都 new GameObject + Destroy（GC + 场景树抖动） ----
        static readonly Stack<SpriteRenderer> s_pool = new Stack<SpriteRenderer>(64);
        const int PoolCap = 160;

        static SpriteRenderer NewSprite(string name, Sprite sprite, Color c, int order)
        {
            SpriteRenderer sr = null;
            while (s_pool.Count > 0 && sr == null) sr = s_pool.Pop();   // 跳过换场景时被一起销毁的
            if (sr == null)
            {
                var go = new GameObject(name);
                sr = go.AddComponent<SpriteRenderer>();
            }
            else
            {
                var t = sr.transform;
                t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
                sr.gameObject.SetActive(true);
            }
            sr.sprite = sprite;
            sr.color = c;
            sr.sortingOrder = order;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            return sr;
        }

        /// <summary>用完归还对象池（代替 Destroy）；池满才真正销毁。</summary>
        static void Release(SpriteRenderer sr)
        {
            if (sr == null) return;
            if (s_pool.Count >= PoolCap) { UnityEngine.Object.Destroy(sr.gameObject); return; }
            sr.gameObject.SetActive(false);
            s_pool.Push(sr);
        }

        static void FaceCamera(Transform t)
        {
            var cam = Cam;
            if (cam != null) t.rotation = cam.transform.rotation;
        }

        /// <summary>枪口焰：两层柔光叠加，0.06s 内放大后熄灭。</summary>
        public static void MuzzleFlash(Vector3 pos, float size, bool fullBurst)
        {
            Runner.StartCoroutine(MuzzleRoutine(pos, size * (fullBurst ? 1.4f : 1f), fullBurst));
        }

        static IEnumerator MuzzleRoutine(Vector3 pos, float size, bool fullBurst)
        {
            var core = NewSprite("MuzzleFlash", RuntimeSpriteFactory.GetSoftGlowSprite(96), new Color(1f, 0.92f, 0.62f, 1f), 30);
            var halo = NewSprite("MuzzleHalo", RuntimeSpriteFactory.GetSoftGlowSprite(96),
                fullBurst ? new Color(0.85f, 0.45f, 1f, 0.8f) : new Color(1f, 0.55f, 0.18f, 0.75f), 29);
            core.transform.position = halo.transform.position = pos;
            float dur = 0.06f, t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                FaceCamera(core.transform); FaceCamera(halo.transform);
                core.transform.localScale = Vector3.one * size * Mathf.Lerp(0.6f, 1f, k);
                halo.transform.localScale = Vector3.one * size * Mathf.Lerp(1f, 1.8f, k);
                var a = 1f - k;
                core.color = new Color(core.color.r, core.color.g, core.color.b, a);
                halo.color = new Color(halo.color.r, halo.color.g, halo.color.b, a * 0.75f);
                yield return null;
            }
            Release(core);
            Release(halo);
        }

        /// <summary>抛壳：小铜色弹壳向枪身侧上方抛出，受重力下落并淡出。</summary>
        public static void ShellEject(Vector3 pos, Vector3 side)
        {
            Runner.StartCoroutine(ShellRoutine(pos, side));
        }

        static IEnumerator ShellRoutine(Vector3 pos, Vector3 side)
        {
            var sr = NewSprite("Shell", RuntimeSpriteFactory.GetSolidSprite(), new Color(0.92f, 0.70f, 0.32f, 1f), 28);
            sr.transform.position = pos;
            sr.transform.localScale = new Vector3(0.035f, 0.075f, 1f) * 4f; // 4x4 实心精灵 → 约 3.5cm × 7.5cm
            var v = side.normalized * UnityEngine.Random.Range(1.6f, 2.4f) + Vector3.up * UnityEngine.Random.Range(1.8f, 2.6f)
                    - Vector3.forward * 0.4f;
            float spin = UnityEngine.Random.Range(-900f, 900f), ang = 0f, t = 0f, life = 0.55f;
            while (t < life)
            {
                t += Time.deltaTime;
                v += Physics.gravity * Time.deltaTime;
                sr.transform.position += v * Time.deltaTime;
                ang += spin * Time.deltaTime;
                FaceCamera(sr.transform);
                sr.transform.Rotate(0f, 0f, ang, Space.Self);
                sr.color = new Color(sr.color.r, sr.color.g, sr.color.b, 1f - Mathf.Clamp01((t - life * 0.6f) / (life * 0.4f)));
                yield return null;
            }
            Release(sr);
        }

        /// <summary>
        /// 贴地熔岩裂地冲击波：从 from（投影到地面）沿地面推进到 to，环圈扩张 + 沿途火星，到达时回调 onArrive。
        /// </summary>
        public static void GroundShockwave(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive)
        {
            Runner.StartCoroutine(ShockwaveRoutine(from, to, speed, width, fullBurst, onArrive, true, 0f));
        }

        /// <summary>
        /// 小队近战（铁证重锤）专用：砸点在掩体后的小队脚下，不再在那里展开圆环（会在左侧掩体 / 地面留下一圈橙色色块）；
        /// 裂痕从掩体外侧 trailStartK 处才开始点亮，冲击环只在落点（敌人脚下）原地扩散。
        /// </summary>
        public static void ImpactShockwave(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive, float trailStartK = 0.4f)
        {
            Runner.StartCoroutine(ShockwaveRoutine(from, to, speed, width, fullBurst, onArrive, false, trailStartK));
        }

        /// <summary>
        /// 贴地冲击波（铁证砸击 / 怪物重砸 / 首领震波）：不再让圆环当投射物飞出去——
        ///   ① 砸点处地面圆环原地展开扩散（弹坑）；② 一道熔岩裂痕沿地面向落点“烧”过去（只在路径上留下原地淡出的火星，没有移动的圆环）；
        ///   ③ 落点处再展开一圈冲击环 + 爆闪，然后回调结算。所有临时物体在各自寿命结束时销毁。
        /// </summary>
        static IEnumerator ShockwaveRoutine(Vector3 from, Vector3 to, float speed, float width, bool fullBurst, Action onArrive, bool originRing, float trailStartK)
        {
            from.y = 0.03f; to.y = 0.03f;
            float dist = Vector3.Distance(from, to);
            float dur = Mathf.Clamp(dist / Mathf.Max(1f, speed), 0.12f, 1.2f);
            var lava = fullBurst ? new Color(0.95f, 0.45f, 1f, 0.95f) : new Color(1f, 0.42f, 0.10f, 0.95f);
            if (originRing) ImpactRing(from, lava, width * 1.1f, 0.3f);       // ① 砸点弹坑（怪物重砸用；小队近战关闭）
            float t = 0f, sparkTimer = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                var p = Vector3.Lerp(from, to, k);
                sparkTimer -= Time.deltaTime;
                if (sparkTimer <= 0f && k >= trailStartK)                      // ② 裂痕：原地火星，逐段点亮
                {
                    sparkTimer = 0.03f;
                    var side = new Vector3(UnityEngine.Random.Range(-0.18f, 0.18f) * width, 0.06f, 0f);
                    HitBurst(p + side, lava, width * 0.32f, 0.3f);
                }
                yield return null;
            }
            ImpactRing(to, lava, Mathf.Min(width * 1.4f, 1.8f), 0.32f);        // ③ 落点冲击环（落点在掩体线、离镜头近：限制半径，免得一圈红弧横穿 HUD）
            HitBurst(to + Vector3.up * 0.4f, lava, width * 1.2f, 0.22f);
            onArrive?.Invoke();
        }

        /// <summary>地面冲击环：贴地平铺的圆环在原地由小到大展开并淡出，寿命结束即销毁（不移动）。</summary>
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
            Runner.StartCoroutine(ImpactRingRoutine(pos, c, radius, life));
        }

        /// <summary>近景区深度（米，沿镜头前向）：镜头在小队后约 6 米，掩体约 6.6 米，再往前留 2 米缓冲。</summary>
        public const float NearGroundFxDepth = 8.6f;

        static IEnumerator ImpactRingRoutine(Vector3 pos, Color c, float radius, float life)
        {
            pos.y = 0.04f;
            var ring = NewSprite("ImpactRing", RuntimeSpriteFactory.GetCircleSprite(256, 0.12f), c, 26);
            ring.transform.position = pos;
            ring.transform.rotation = Quaternion.Euler(90f, 0f, 0f);          // 平铺地面
            float t = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                float s = radius * 2f * (1f - (1f - k) * (1f - k));              // 快速展开、末段收速
                ring.transform.localScale = new Vector3(s, s, 1f);
                ring.color = new Color(c.r, c.g, c.b, c.a * (1f - k));
                yield return null;
            }
            Release(ring);
        }

        /// <summary>残影：在给定位置留下一张同贴图的淡紫残像，寿命内淡出后销毁（环刃飞行拖影）。</summary>
        public static void Ghost(Sprite sprite, Vector3 pos, Quaternion rot, Vector3 scale, Color c, float life = 0.14f)
        {
            if (sprite == null) return;
            Runner.StartCoroutine(GhostRoutine(sprite, pos, rot, scale, c, life));
        }

        static IEnumerator GhostRoutine(Sprite sprite, Vector3 pos, Quaternion rot, Vector3 scale, Color c, float life)
        {
            var sr = NewSprite("Afterimage", sprite, c, 24);
            sr.transform.SetPositionAndRotation(pos, rot);
            sr.transform.localScale = scale;
            float t = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                sr.color = new Color(c.r, c.g, c.b, c.a * (1f - k));
                sr.transform.localScale = scale * Mathf.Lerp(1f, 0.85f, k);
                yield return null;
            }
            Release(sr);
        }

        static Material s_arcMat;

        /// <summary>紫电电弧：从命中点向四周甩出几道折线电弧，0.18s 内闪烁淡出后销毁（泣环命中）。</summary>
        public static void ElectricArcs(Vector3 pos, Color c, float radius, int count = 5)
        {
            if (s_arcMat == null) s_arcMat = new Material(ShaderLibrary.Sprite) { name = "ElectricArc" };   // 共享，不走 Shader.Find
            for (int i = 0; i < count; i++) Runner.StartCoroutine(ArcRoutine(pos, c, radius));
        }

        static IEnumerator ArcRoutine(Vector3 pos, Color c, float radius)
        {
            var go = new GameObject("ElectricArc");
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = s_arcMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sortingOrder = 33;
            const int segs = 7;
            lr.positionCount = segs;
            var dir = UnityEngine.Random.onUnitSphere; dir.z *= 0.3f; dir.Normalize();
            float len = radius * UnityEngine.Random.Range(0.6f, 1.15f);
            float life = 0.18f, t = 0f, rejag = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                rejag -= Time.deltaTime;
                if (rejag <= 0f)                                             // 每 30ms 重新折一次，像电弧在跳
                {
                    rejag = 0.03f;
                    var side = Vector3.Cross(dir, Vector3.forward).normalized;
                    for (int i = 0; i < segs; i++)
                    {
                        float k = i / (float)(segs - 1);
                        float jag = (i == 0 || i == segs - 1) ? 0f : UnityEngine.Random.Range(-0.18f, 0.18f) * len;
                        lr.SetPosition(i, pos + dir * (len * k) + side * jag);
                    }
                }
                float a = 1f - Mathf.Clamp01(t / life);
                lr.startWidth = radius * 0.07f * a; lr.endWidth = radius * 0.015f * a;
                lr.startColor = new Color(0.95f, 0.85f, 1f, a);
                lr.endColor = new Color(c.r, c.g, c.b, a * 0.6f);
                yield return null;
            }
            UnityEngine.Object.Destroy(go);
        }

        /// <summary>命中爆闪 / 火星：一团面向镜头的柔光，放大后淡出。</summary>
        public static void HitBurst(Vector3 pos, Color c, float size, float life = 0.18f)
        {
            Runner.StartCoroutine(BurstRoutine(pos, c, size, life));
        }

        static IEnumerator BurstRoutine(Vector3 pos, Color c, float size, float life)
        {
            // Kenney 烟团（手绘质感，可染色）代替程序化软光圈；亮暖色（火花 / 火力）偶尔用闪光图。缺图回退软光圈
            bool warm = c.r > 0.8f && c.g > 0.45f && c.b < 0.6f;
            var tex = warm && UnityEngine.Random.value < 0.5f ? KenneySprites.RandomFlash() : KenneySprites.RandomPuff();
            var sprite = tex != null ? tex : RuntimeSpriteFactory.GetSoftGlowSprite(96);
            float norm = 0.96f / Mathf.Max(0.01f, sprite.bounds.size.x);     // 统一成原软光圈的视觉尺寸，size 参数含义不变
            var sr = NewSprite("HitBurst", sprite, c, 31);
            sr.transform.position = pos;
            float roll = UnityEngine.Random.Range(0f, 360f);
            float t = 0f;
            var rise = Vector3.up * UnityEngine.Random.Range(0.3f, 0.9f);
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                FaceCamera(sr.transform);
                sr.transform.rotation *= Quaternion.Euler(0f, 0f, roll + t * 40f);
                sr.transform.position += rise * Time.deltaTime;
                sr.transform.localScale = Vector3.one * size * norm * Mathf.Lerp(0.5f, 1.3f, k);
                sr.color = new Color(c.r, c.g, c.b, c.a * (1f - k * k));
                yield return null;
            }
            Release(sr);
        }

        // ---------------- 怪物攻击特效（MonsterAttackFx 调用） ----------------

        /// <summary>爪击：三道斜向撕裂光痕在命中点快速划过后淡出（爬行者扑击 / 精英近战）。</summary>
        public static void ClawSlash(Vector3 pos, Color c, float size)
        {
            Runner.StartCoroutine(ClawRoutine(pos, c, size));
        }

        static IEnumerator ClawRoutine(Vector3 pos, Color c, float size)
        {
            const int n = 3;
            var marks = new SpriteRenderer[n];
            for (int i = 0; i < n; i++)
            {
                marks[i] = NewSprite("ClawSlash", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 32);
                marks[i].transform.position = pos + new Vector3((i - 1) * size * 0.22f, 0f, 0f);
            }
            float life = 0.22f, t = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                float grow = Mathf.Min(1f, k * 4f);                 // 前 1/4 划开
                for (int i = 0; i < n; i++)
                {
                    var tr = marks[i].transform;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, -35f);
                    tr.localScale = new Vector3(size * 0.12f, size * Mathf.Lerp(0.2f, 1f, grow), 1f);
                    marks[i].color = new Color(c.r, c.g, c.b, c.a * (1f - k * k));
                }
                yield return null;
            }
            for (int i = 0; i < n; i++) Release(marks[i]);
        }

        /// <summary>弹幕 / 吐射：发光火团沿微弧线飞向目标，沿途留残焰，抵达后爆开并回调（骨翼飞行怪 / 首领弹幕）。</summary>
        public static void Projectile(Vector3 from, Vector3 to, float speed, Color c, float size, float arc, Action onArrive)
        {
            Runner.StartCoroutine(ProjectileRoutine(from, to, speed, c, size, arc, onArrive));
        }

        static IEnumerator ProjectileRoutine(Vector3 from, Vector3 to, float speed, Color c, float size, float arc, Action onArrive)
        {
            var core = NewSprite("MonsterShot", RuntimeSpriteFactory.GetSoftGlowSprite(96), Color.Lerp(new Color(c.r, c.g, c.b, 1f), Color.white, 0.55f), 30);   // 弹芯 = 弹色提亮（酸液保持黄绿）
            var halo = NewSprite("MonsterShotHalo", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 29);
            float dur = Mathf.Clamp(Vector3.Distance(from, to) / Mathf.Max(1f, speed), 0.15f, 1.2f), t = 0f, trail = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                var p = Vector3.Lerp(from, to, k) + Vector3.up * (4f * arc * k * (1f - k));
                core.transform.position = halo.transform.position = p;
                FaceCamera(core.transform); FaceCamera(halo.transform);
                core.transform.localScale = Vector3.one * size * 0.55f;
                halo.transform.localScale = Vector3.one * size * (1.1f + 0.15f * Mathf.Sin(t * 40f));
                trail -= Time.deltaTime;
                if (trail <= 0f) { trail = 0.03f; HitBurst(p, new Color(c.r, c.g, c.b, 0.6f), size * 0.6f, 0.2f); }
                yield return null;
            }
            Release(core);
            Release(halo);
            HitBurst(to, c, size * 2.2f, 0.25f);
            onArrive?.Invoke();
        }

        /// <summary>首领核心蓄能：胸口一团脉动高光，持续 seconds 后熄灭（暴吞者起手）。跟随 anchor 移动。</summary>
        public static void CoreCharge(Transform anchor, Vector3 localOffset, Color c, float size, float seconds)
        {
            Runner.StartCoroutine(CoreChargeRoutine(anchor, localOffset, c, size, seconds));
        }

        static IEnumerator CoreChargeRoutine(Transform anchor, Vector3 localOffset, Color c, float size, float seconds)
        {
            var glow = NewSprite("CoreCharge", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 33);
            float t = 0f;
            while (t < seconds && anchor != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / Mathf.Max(0.01f, seconds));
                glow.transform.position = anchor.position + localOffset;
                FaceCamera(glow.transform);
                float pulse = 0.85f + 0.25f * Mathf.Sin(t * 22f);
                glow.transform.localScale = Vector3.one * size * Mathf.Lerp(0.4f, 1.2f, k) * pulse;
                glow.color = new Color(c.r, c.g, c.b, c.a * Mathf.Lerp(0.5f, 1f, k));
                yield return null;
            }
            Release(glow);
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
            Runner.StartCoroutine(SpriteBurstRoutine(pos, UnitSprite(tex), size, life));
        }

        static IEnumerator SpriteBurstRoutine(Vector3 pos, Sprite sprite, float size, float life)
        {
            var sr = NewSprite("SpriteBurst", sprite, Color.white, 32);
            sr.transform.position = pos;
            float roll = UnityEngine.Random.Range(0f, 360f), spin = UnityEngine.Random.Range(-90f, 90f);
            float t = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                float pop = 1f - (1f - Mathf.Min(1f, k * 3f)) * (1f - Mathf.Min(1f, k * 3f)); // 前 1/3 迅速炸开
                FaceCamera(sr.transform);
                sr.transform.rotation *= Quaternion.Euler(0f, 0f, roll + spin * t);
                sr.transform.localScale = Vector3.one * size * Mathf.Lerp(0.35f, 1.1f, pop);
                sr.color = new Color(1f, 1f, 1f, k < 0.45f ? 1f : 1f - (k - 0.45f) / 0.55f);
                yield return null;
            }
            Release(sr);
        }

        /// <summary>黑烟（怪物死亡 / 焦灼）：Kenney 黑烟团，缓慢上升、扩散、淡出。缺图则什么都不画。</summary>
        public static void SmokePuff(Vector3 pos, float size, float life = 0.9f)
        {
            var sp = KenneySprites.RandomSmoke();
            if (sp != null) Runner.StartCoroutine(SmokeRoutine(pos, sp, size, life));
        }

        static IEnumerator SmokeRoutine(Vector3 pos, Sprite sprite, float size, float life)
        {
            float norm = 0.96f / Mathf.Max(0.01f, sprite.bounds.size.x);
            var sr = NewSprite("Smoke", sprite, new Color(1f, 1f, 1f, 0.85f), 30);
            sr.transform.position = pos;
            float roll = UnityEngine.Random.Range(0f, 360f), t = 0f;
            while (t < life)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                FaceCamera(sr.transform);
                sr.transform.rotation *= Quaternion.Euler(0f, 0f, roll + t * 25f);
                sr.transform.position += Vector3.up * (0.8f * Time.deltaTime);
                sr.transform.localScale = Vector3.one * size * norm * Mathf.Lerp(0.6f, 1.5f, k);
                sr.color = new Color(1f, 1f, 1f, 0.85f * (1f - k));
                yield return null;
            }
            Release(sr);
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
            Runner.StartCoroutine(DangerRoutine(pos, c, radius, Mathf.Max(0.15f, seconds)));
        }

        static IEnumerator DangerRoutine(Vector3 pos, Color c, float radius, float seconds)
        {
            pos.y = 0.05f;
            var ring = NewSprite("DangerRing", RuntimeSpriteFactory.GetCircleSprite(256, 0.08f), c, 27);
            var fill = NewSprite("DangerFill", RuntimeSpriteFactory.GetCircleSprite(256), new Color(c.r, c.g, c.b, 0f), 26);
            foreach (var sr in new[] { ring, fill })
            {
                sr.transform.position = pos;
                sr.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            float t = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / seconds);
                float rs = radius * 2f * Mathf.Lerp(1.3f, 1f, k * k);
                ring.transform.localScale = new Vector3(rs, rs, 1f);
                float blink = 0.65f + 0.35f * Mathf.Sin(t * Mathf.Lerp(10f, 34f, k));     // 越接近出手闪得越快
                ring.color = new Color(c.r, c.g, c.b, c.a * blink);
                float fs = radius * 2f * k;
                fill.transform.localScale = new Vector3(fs, fs, 1f);
                fill.color = new Color(c.r, c.g, c.b, 0.22f * c.a);
                yield return null;
            }
            Release(ring);
            Release(fill);
        }

        /// <summary>命中碎屑：水泥块 / 火星从命中点抛射，受重力落下、旋转、淡出（掩体被打的实感）。</summary>
        public static void Debris(Vector3 pos, Color c, int count, float size, float power = 1f)
        {
            Runner.StartCoroutine(DebrisRoutine(pos, c, count, size, power));
        }

        static IEnumerator DebrisRoutine(Vector3 pos, Color c, int count, float size, float power)
        {
            var bits = new SpriteRenderer[count];
            var vel = new Vector3[count];
            var spin = new float[count];
            for (int i = 0; i < count; i++)
            {
                bits[i] = NewSprite("Debris", RuntimeSpriteFactory.GetSolidSprite(), Color.Lerp(c, Color.black, UnityEngine.Random.Range(0f, 0.35f)), 31);
                bits[i].transform.position = pos + UnityEngine.Random.insideUnitSphere * size * 0.3f;
                float s = size * UnityEngine.Random.Range(0.08f, 0.2f);
                bits[i].transform.localScale = new Vector3(s, s * UnityEngine.Random.Range(0.5f, 1f), 1f);
                vel[i] = new Vector3(UnityEngine.Random.Range(-2.5f, 2.5f), UnityEngine.Random.Range(2f, 5f), UnityEngine.Random.Range(-2.5f, -0.5f)) * power;
                spin[i] = UnityEngine.Random.Range(-720f, 720f);
            }
            float life = 0.75f, t = 0f;
            while (t < life)
            {
                float dt = Time.deltaTime;
                t += dt;
                float k = Mathf.Clamp01(t / life);
                for (int i = 0; i < count; i++)
                {
                    vel[i] += Vector3.down * 14f * dt;
                    var tr = bits[i].transform;
                    var p = tr.position + vel[i] * dt;
                    if (p.y < 0.03f) { p.y = 0.03f; vel[i] = new Vector3(vel[i].x * 0.5f, -vel[i].y * 0.25f, vel[i].z * 0.5f); }
                    tr.position = p;
                    FaceCamera(tr);
                    tr.rotation *= Quaternion.Euler(0f, 0f, spin[i] * t);
                    var col = bits[i].color; col.a = 1f - k * k; bits[i].color = col;
                }
                yield return null;
            }
            for (int i = 0; i < count; i++) Release(bits[i]);
        }

        /// <summary>酸液残留：命中后在地面留下一滩发光酸液，冒泡、慢慢变淡（骨翼吐酸）。</summary>
        public static void AcidPuddle(Vector3 pos, Color c, float radius, float seconds)
        {
            Runner.StartCoroutine(AcidRoutine(pos, c, radius, seconds));
        }

        static IEnumerator AcidRoutine(Vector3 pos, Color c, float radius, float seconds)
        {
            var ground = pos; ground.y = 0.045f;
            var pool = NewSprite("AcidPool", RuntimeSpriteFactory.GetSoftGlowSprite(96), c, 26);
            pool.transform.position = ground;
            pool.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            float t = 0f, bubble = 0f;
            while (t < seconds)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / seconds);
                float s = radius * 2f * Mathf.Lerp(0.6f, 1.1f, Mathf.Min(1f, k * 5f));
                pool.transform.localScale = new Vector3(s * 1.4f, s, 1f);
                pool.color = new Color(c.r, c.g, c.b, 0.8f * (1f - k));
                bubble -= Time.deltaTime;
                if (bubble <= 0f && k < 0.8f)
                {
                    bubble = 0.09f;
                    var b = pos + new Vector3(UnityEngine.Random.Range(-radius, radius), 0.1f, UnityEngine.Random.Range(-radius * 0.5f, radius * 0.5f));
                    HitBurst(b, new Color(c.r, c.g, c.b, 0.7f), radius * 0.35f, 0.3f);
                }
                yield return null;
            }
            Release(pool);
        }
    }
}
