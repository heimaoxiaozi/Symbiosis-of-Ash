using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SOA.EditorTools
{
    /// <summary>
    /// 立绘去底与导入规范（Assets/_Project/Art/Sprites/Characters/）。
    ///
    /// 菜单 SOA → Art → Process Character Sprites：
    ///   对四角仍不透明的图片自动去底 → 裁掉透明边（脚底贴住图片底边）→ 保存为 RGBA PNG
    ///   → 按立绘规范重新导入 → 重建 CharacterSpriteRegistry。
    /// 往该目录拖入新图时（AssetPostprocessor）也会自动执行。
    ///
    /// 去底规则（与仓库提交的 4 张立绘所用脚本一致）：
    ///   1. 源图已有透明通道（≥20% 像素全透明）：保留原 alpha，只把 alpha &lt; 64 的噪点清零；
    ///   2. 否则：采样四角背景色，从四边做边缘连通泛洪；被包围、与背景色几乎相同（色差 &lt; 12）、
    ///      面积 ≥ 0.08% 的封闭区域也算背景（手臂与躯干之间等）；与背景相邻 3px 内按色差羽化，并去背景色溢色。
    ///      角色内部的高光、眼睛、能量光效不与外部背景连通，不会被误扣；
    ///   3. 去掉不与主体相连、面积 &lt; 0.15% 的小碎块。
    /// JPG 源图处理后另存为同名 PNG，原 JPG 移到工程根目录的 _to_delete/（不直接删除）。
    /// </summary>
    public class CharacterSpriteProcessor : AssetPostprocessor
    {
        public const string Folder = "Assets/_Project/Art/Sprites/Characters";

        const float Tol = 34f, Soft = 26f, HoleTol = 12f, HoleMin = 0.0008f, IslandMin = 0.0015f;
        const int Feather = 3, AlphaFloor = 64;

        // 本次编辑器会话已自动处理过的文件：避免“处理 → 重新导入 → 再次触发”的循环
        static readonly HashSet<string> s_autoProcessed = new HashSet<string>();

        // ---------------- 导入规范 ----------------

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder + "/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Sprite;
            // 必须显式指定 2D：旧版极简 .meta 被 Unity 6 升级后可能默认成 Cube，导致读不到 Texture2D
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.filterMode = FilterMode.Bilinear;
            // 大图（1400~2300px）缩到屏幕约 300px 显示：无 mip 会严重欠采样，轮廓出现锯齿 / 闪烁的黑白残边。
            // 开 mip + 保持 Alpha 覆盖率（与 Cutout 阈值一致），远小时轮廓不被 mip 侵蚀变瘦。
            ti.mipmapEnabled = true;
            ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            ti.mipMapsPreserveCoverage = true;
            ti.alphaTestReferenceValue = 0.45f;
            ti.isReadable = false;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
            var settings = new TextureImporterSettings();
            ti.ReadTextureSettings(settings);
            settings.textureShape = TextureImporterShape.Texture2D;
            settings.spriteMeshType = SpriteMeshType.Tight;
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            ti.SetTextureSettings(settings);
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            var pending = new List<string>();
            foreach (var p in imported)
                if (IsSourceImage(p) && !s_autoProcessed.Contains(p) && NeedsProcessing(p))
                {
                    s_autoProcessed.Add(p);
                    s_autoProcessed.Add(Path.ChangeExtension(p, ".png"));
                    pending.Add(p);
                }
            if (pending.Count == 0) return;
            // 不能在导入回调里再导入，延后一帧执行
            EditorApplication.delayCall += () => ProcessPaths(pending, rebuildRegistry: true);
        }

        // ---------------- 菜单 ----------------

        [MenuItem("SOA/Art/Process Character Sprites")]
        public static void ProcessAll()
        {
            Directory.CreateDirectory(Folder);
            var all = new List<string>();
            foreach (var f in Directory.GetFiles(Folder))
            {
                var p = f.Replace('\\', '/');
                if (IsSourceImage(p)) all.Add(p);
            }
            int processed = ProcessPaths(all, rebuildRegistry: false);
            // 已经去好底的图也重新套一遍导入规范
            foreach (var p in all) if (File.Exists(p)) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            CharacterSpriteRegistryBuilder.BuildOrUpdate();
            Debug.Log($"[SOA] 立绘处理完成：共 {all.Count} 张，本次去底 {processed} 张。");
        }

        static int ProcessPaths(List<string> paths, bool rebuildRegistry)
        {
            int n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var p in paths)
                {
                    if (!File.Exists(p) || !NeedsProcessing(p)) continue;
                    try
                    {
                        if (ProcessFile(p, out var outPath)) { n++; Debug.Log($"[SOA] 已去底：{p} → {outPath}"); }
                    }
                    catch (System.Exception ex) { Debug.LogError($"[SOA] 去底失败 {p}: {ex.Message}"); }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            if (rebuildRegistry && n > 0) CharacterSpriteRegistryBuilder.BuildOrUpdate();
            return n;
        }

        static bool IsSourceImage(string p)
        {
            if (!p.StartsWith(Folder + "/")) return false;
            var ext = Path.GetExtension(p).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg";
        }

        /// <summary>四角都已全透明的图视为已处理。</summary>
        static bool NeedsProcessing(string p)
        {
            var tex = Load(p);
            if (tex == null) return false;
            try
            {
                var px = tex.GetPixels32();
                int w = tex.width, h = tex.height;
                return px[0].a != 0 || px[w - 1].a != 0 || px[(h - 1) * w].a != 0 || px[h * w - 1].a != 0;
            }
            finally { Object.DestroyImmediate(tex); }
        }

        static Texture2D Load(string p)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(p))) { Object.DestroyImmediate(tex); return null; }
            return tex;
        }

        // ---------------- 去底算法 ----------------

        static bool ProcessFile(string path, out string outPath)
        {
            outPath = Path.ChangeExtension(path, ".png");
            var tex = Load(path);
            if (tex == null) return false;
            int w = tex.width, h = tex.height, n = w * h;
            var px = tex.GetPixels32();
            Object.DestroyImmediate(tex);

            var alpha = new float[n];
            int zero = 0;
            for (int i = 0; i < n; i++) if (px[i].a == 0) zero++;

            if (zero >= 0.20f * n)
            {
                for (int i = 0; i < n; i++) alpha[i] = px[i].a < AlphaFloor ? 0f : px[i].a;
            }
            else
            {
                var bg = CornerColor(px, w, h);
                var dist = new float[n];
                var near = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    float dr = px[i].r - bg.x, dg = px[i].g - bg.y, db = px[i].b - bg.z;
                    dist[i] = Mathf.Sqrt(dr * dr + dg * dg + db * db);
                    near[i] = dist[i] < Tol;
                }

                // 外部背景：从四边泛洪
                var bgMask = new bool[n];
                var q = new Queue<int>();
                for (int x = 0; x < w; x++) { Seed(x, near, bgMask, q); Seed((h - 1) * w + x, near, bgMask, q); }
                for (int y = 0; y < h; y++) { Seed(y * w, near, bgMask, q); Seed(y * w + w - 1, near, bgMask, q); }
                Flood(q, w, h, near, bgMask);

                // 封闭的大块纯背景色区域（腋下等）：先用严格阈值找“核”，再沿宽松阈值扩展
                var strict = new bool[n];
                for (int i = 0; i < n; i++) strict[i] = dist[i] < HoleTol && !bgMask[i];
                foreach (var comp in Components(strict, w, h))
                {
                    if (comp.Count < HoleMin * n) continue;
                    var hq = new Queue<int>();
                    foreach (var i in comp) if (!bgMask[i]) { bgMask[i] = true; hq.Enqueue(i); }
                    Flood(hq, w, h, near, bgMask);
                }

                for (int i = 0; i < n; i++) alpha[i] = bgMask[i] ? 0f : 255f;

                // 羽化 + 去溢色
                var edgeDist = DistanceToMask(bgMask, w, h, Feather);
                for (int i = 0; i < n; i++)
                {
                    if (bgMask[i] || edgeDist[i] > Feather) continue;
                    float t = Mathf.Clamp01((dist[i] - Tol) / Soft);
                    float a = Mathf.Min(alpha[i], t * 255f);
                    alpha[i] = a;
                    float af = Mathf.Max(a / 255f, 0.001f);
                    px[i].r = (byte)Mathf.Clamp((px[i].r - bg.x * (1f - af)) / af, 0f, 255f);
                    px[i].g = (byte)Mathf.Clamp((px[i].g - bg.y * (1f - af)) / af, 0f, 255f);
                    px[i].b = (byte)Mathf.Clamp((px[i].b - bg.z * (1f - af)) / af, 0f, 255f);
                }
            }

            // 去小碎块（保留最大连通块）
            var solid = new bool[n];
            for (int i = 0; i < n; i++) solid[i] = alpha[i] > 0f;
            var comps = Components(solid, w, h);
            int largest = 0;
            for (int c = 1; c < comps.Count; c++) if (comps[c].Count > comps[largest].Count) largest = c;
            for (int c = 0; c < comps.Count; c++)
                if (c != largest && comps[c].Count < IslandMin * n)
                    foreach (var i in comps[c]) alpha[i] = 0f;

            for (int i = 0; i < n; i++) px[i].a = (byte)Mathf.Clamp(alpha[i], 0f, 255f);

            // 裁掉透明边：四周留 2% 边距，底部只留 1px（脚踩地）
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * w + x].a > 0) { if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; }
            if (maxX < 0) { Debug.LogWarning("[SOA] 去底后图片为空，跳过：" + path); return false; }
            int pad = Mathf.RoundToInt(0.02f * Mathf.Max(maxX - minX, maxY - minY));
            int cx0 = Mathf.Max(0, minX - pad), cx1 = Mathf.Min(w - 1, maxX + pad);
            int cy0 = Mathf.Max(0, minY - 1), cy1 = Mathf.Min(h - 1, maxY + pad);   // Unity 像素行从下往上
            int cw = cx1 - cx0 + 1, ch = cy1 - cy0 + 1;
            var outPx = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
                outPx[y * cw + x] = px[(y + cy0) * w + (x + cx0)];

            var outTex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            outTex.SetPixels32(outPx);
            outTex.Apply(false);
            File.WriteAllBytes(outPath, outTex.EncodeToPNG());
            Object.DestroyImmediate(outTex);

            if (!string.Equals(outPath, path, System.StringComparison.OrdinalIgnoreCase)) MoveToTrashFolder(path);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            return true;
        }

        static Vector3 CornerColor(Color32[] px, int w, int h)
        {
            int k = Mathf.Max(2, Mathf.Min(w, h) / 100);
            var rs = new List<float>(); var gs = new List<float>(); var bs = new List<float>();
            void Take(int x0, int y0)
            {
                for (int y = y0; y < y0 + k; y++)
                for (int x = x0; x < x0 + k; x++) { var c = px[y * w + x]; rs.Add(c.r); gs.Add(c.g); bs.Add(c.b); }
            }
            Take(0, 0); Take(w - k, 0); Take(0, h - k); Take(w - k, h - k);
            return new Vector3(Median(rs), Median(gs), Median(bs));
        }

        static float Median(List<float> v) { v.Sort(); return v[v.Count / 2]; }

        static void Seed(int i, bool[] near, bool[] mask, Queue<int> q)
        {
            if (near[i] && !mask[i]) { mask[i] = true; q.Enqueue(i); }
        }

        static void Flood(Queue<int> q, int w, int h, bool[] near, bool[] mask)
        {
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w;
                if (x > 0) Seed(i - 1, near, mask, q);
                if (x < w - 1) Seed(i + 1, near, mask, q);
                if (y > 0) Seed(i - w, near, mask, q);
                if (y < h - 1) Seed(i + w, near, mask, q);
            }
        }

        /// <summary>4 连通的连通块列表。</summary>
        static List<List<int>> Components(bool[] on, int w, int h)
        {
            var seen = new bool[on.Length];
            var result = new List<List<int>>();
            var q = new Queue<int>();
            for (int s = 0; s < on.Length; s++)
            {
                if (!on[s] || seen[s]) continue;
                var comp = new List<int>();
                seen[s] = true; q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue(); comp.Add(i);
                    int x = i % w, y = i / w;
                    if (x > 0 && on[i - 1] && !seen[i - 1]) { seen[i - 1] = true; q.Enqueue(i - 1); }
                    if (x < w - 1 && on[i + 1] && !seen[i + 1]) { seen[i + 1] = true; q.Enqueue(i + 1); }
                    if (y > 0 && on[i - w] && !seen[i - w]) { seen[i - w] = true; q.Enqueue(i - w); }
                    if (y < h - 1 && on[i + w] && !seen[i + w]) { seen[i + w] = true; q.Enqueue(i + w); }
                }
                result.Add(comp);
            }
            return result;
        }

        /// <summary>到 mask 的 4 连通步数（只算到 maxSteps，更远记为 maxSteps+1）。</summary>
        static int[] DistanceToMask(bool[] mask, int w, int h, int maxSteps)
        {
            var d = new int[mask.Length];
            var q = new Queue<int>();
            for (int i = 0; i < mask.Length; i++) { if (mask[i]) { d[i] = 0; q.Enqueue(i); } else d[i] = maxSteps + 1; }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                if (d[i] >= maxSteps) continue;
                int x = i % w, y = i / w, nd = d[i] + 1;
                if (x > 0 && d[i - 1] > nd) { d[i - 1] = nd; q.Enqueue(i - 1); }
                if (x < w - 1 && d[i + 1] > nd) { d[i + 1] = nd; q.Enqueue(i + 1); }
                if (y > 0 && d[i - w] > nd) { d[i - w] = nd; q.Enqueue(i - w); }
                if (y < h - 1 && d[i + w] > nd) { d[i + w] = nd; q.Enqueue(i + w); }
            }
            return d;
        }

        /// <summary>原 JPG（及 .meta）移到工程根目录 _to_delete/（已被 .gitignore 忽略），由用户确认后删除。</summary>
        static void MoveToTrashFolder(string assetPath)
        {
            var trash = Path.Combine(Directory.GetCurrentDirectory(), "_to_delete", "sprites_source");
            Directory.CreateDirectory(trash);
            var name = Path.GetFileName(assetPath);
            var dst = Path.Combine(trash, name);
            if (File.Exists(dst)) dst = Path.Combine(trash, System.DateTime.Now.ToString("yyyyMMdd_HHmmss_") + name);
            File.Move(assetPath, dst);
            if (File.Exists(assetPath + ".meta")) File.Move(assetPath + ".meta", dst + ".meta");
        }
    }
}
