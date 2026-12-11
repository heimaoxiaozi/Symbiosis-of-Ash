using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SOA.UnityCompileCheck
{
    /// <summary>
    /// 仿 Unity 编译检查（CI 在合进 main 之前跑）：
    ///   1. 读 Stubs/unity-api.txt + unity-api.manual.txt，生成 UnityEngine / UnityEditor / Newtonsoft.Json 存根程序集；
    ///   2. 按 asmdef 分组编译 Assets/_Project/Scripts：
    ///        SOA.Core（不引用任何 Unity）→ SOA.Runtime（编辑器宏 + 真机宏各编一次）→ SOA.Editor；
    ///   3. 真正的 C# 错误（变量重名 CS0136、未赋值、类型不符、Unity 6 已报错的过时 API……）→ 返回 1，CI 拦下；
    ///      “存根里还没有的 Unity API”只报提示，不拦（新 API 请把签名补进 unity-api.manual.txt）。
    /// 用法：
    ///   dotnet run --project tools/UnityCompileCheck -c Release
    ///   dotnet run --project tools/UnityCompileCheck -c Release -- --gen path/to/SOA.Runtime.dll SOA.Editor.dll ...
    /// </summary>
    public static class Program
    {
        static string s_repo;
        static string StubDir => Path.Combine(s_repo, "tools/UnityCompileCheck/Stubs");
        static string ModelPath => Path.Combine(StubDir, "unity-api.txt");
        static string ManualPath => Path.Combine(StubDir, "unity-api.manual.txt");

        // 存根相关（缺 API）的错误码：只提示不拦
        static readonly HashSet<string> GapCodes = new HashSet<string>
        { "CS0117", "CS1061", "CS0246", "CS0234", "CS0305", "CS0308" };

        // 调用存根方法时的参数类错误：只有当候选方法全部来自存根时才算缺口（可选参数 / params / ref 没推断全）
        static readonly HashSet<string> CallGapCodes = new HashSet<string> { "CS7036", "CS1501", "CS1503", "CS1620", "CS1615", "CS0120", "CS0176", "CS1929" };

        public static int Main(string[] args)
        {
            s_repo = FindRepo();
            if (args.Length > 0 && args[0] == "--gen")
            {
                StubGenerator.Run(args.Skip(1).ToArray(), s_repo, ModelPath);
                return AutoFix();
            }
            bool verbose = args.Contains("--verbose");
            var res = CompileAll(out var stubMap, out var comps);
            int hard = 0, gap = 0;
            foreach (var (group, d) in res)
            {
                // SOA.Core 是 noEngineReferences：这里出现的 Unity 名字一律是真错误
                bool isGap = group != "SOA.Core" && (IsGap(d, stubMap) || TouchesStub(comps[group], d));
                if (isGap) gap++; else hard++;
                if (!isGap || verbose)
                    Console.WriteLine($"{(isGap ? "缺存根" : "错误")} [{group}] {Rel(d.Location)} {d.Id}: {d.GetMessage()}");
            }
            hard += s_stubErrors;
            if (gap > 0)
                Console.WriteLine($"提示：{gap} 处用到了存根里还没有的 Unity API（不影响结果；加 --verbose 查看，并把签名补进 Stubs/unity-api.manual.txt）。");
            Console.WriteLine(hard == 0 ? "Unity 编译检查通过：0 个错误。" : $"Unity 编译检查失败：{hard} 个错误。");
            return hard == 0 ? 0 : 1;
        }

        static string FindRepo()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts"))) d = d.Parent;
            if (d == null) { d = new DirectoryInfo(Directory.GetCurrentDirectory()); while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets/_Project/Scripts"))) d = d.Parent; }
            if (d == null) throw new Exception("找不到仓库根目录（需要 Assets/_Project/Scripts）");
            return d.FullName;
        }

        static string Rel(Location l)
        {
            if (!l.IsInSource) return "";
            var p = l.SourceTree.FilePath;
            if (p.StartsWith(s_repo, StringComparison.Ordinal)) p = p.Substring(s_repo.Length + 1);
            return p + ":" + (l.GetLineSpan().StartLinePosition.Line + 1);
        }

        // ---------------- 存根程序集 ----------------

        sealed class Model
        {
            public readonly Dictionary<string, (string asm, string kind, string bases)> Types = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<string>> Members = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            public readonly Dictionary<string, List<string>> Enums = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            public readonly Dictionary<string, (string ret, string ps)> Delegates = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        }

        static Model LoadModel()
        {
            var m = new Model();
            foreach (var path in new[] { ModelPath, ManualPath })
            {
                if (!File.Exists(path)) continue;
                foreach (var raw in File.ReadAllLines(path))
                {
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    var p = raw.Split('|');
                    switch (p[0])
                    {
                        case "T": m.Types[p[3]] = (p[1], p[2], p.Length > 4 ? p[4] : ""); break;
                        case "M": Add(m.Members, p[1], string.Join("|", p.Skip(2))); break;
                        case "E": Add(m.Enums, p[1], p[2]); break;
                        case "D": m.Delegates[p[1]] = (p[2], p.Length > 3 ? p[3] : ""); break;
                    }
                }
            }
            return m;
        }

        static void Add(Dictionary<string, List<string>> d, string k, string v)
        {
            if (!d.TryGetValue(k, out var l)) d[k] = l = new List<string>();
            if (!l.Contains(v)) l.Add(v);
        }

        static string SimpleName(string full)
        {
            int i = Math.Max(full.LastIndexOf('.'), full.LastIndexOf('+'));
            var s = i < 0 ? full : full.Substring(i + 1);
            int b = s.IndexOf('`'); return b < 0 ? s : s.Substring(0, b);
        }
        static int Arity(string full) { var s = full.Substring(Math.Max(full.LastIndexOf('.'), full.LastIndexOf('+')) + 1); int b = s.IndexOf('`'); return b < 0 ? 0 : int.Parse(s.Substring(b + 1)); }
        static string Generic(int n) => n == 0 ? "" : "<" + string.Join(", ", Enumerable.Range(0, n).Select(i => "T" + i)) + ">";
        static string BaseCs(string b)
        {
            // UnityEngine.Events.UnityEvent`1<float> -> global::UnityEngine.Events.UnityEvent<float>
            int lt = b.IndexOf('<');
            string head = lt < 0 ? b : b.Substring(0, lt), tail = lt < 0 ? "" : b.Substring(lt);
            head = Regex.Replace(head, @"`\d+", "").Replace('+', '.');
            return "global::" + head + tail;
        }

        /// <summary>key = 存根文件名:行号 → 模型里那一行（M|全名|声明），给 --gen 自动修正定位用。</summary>
        sealed class StubMap : Dictionary<string, (string type, string decl)> { }

        static SyntaxTree EmitStub(Model m, string asm, StubMap map)
        {
            var sb = new StringBuilder();
            int line = 1;
            void W(string s) { sb.AppendLine(s); line++; }
            W("#pragma warning disable");
            var tops = m.Types.Where(t => t.Value.asm == asm && !t.Key.Contains('+')).Select(t => t.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            foreach (var g in tops.GroupBy(t => t.Contains('.') ? t.Substring(0, t.LastIndexOf('.')) : ""))
            {
                if (g.Key.Length > 0) W("namespace " + g.Key + " {");
                foreach (var t in g) EmitType(m, t, W, () => line, map, asm);
                if (g.Key.Length > 0) W("}");
            }
            var path = "stub://" + asm + ".cs";
            return CSharpSyntaxTree.ParseText(sb.ToString(), new CSharpParseOptions(LanguageVersion.CSharp9), path);
        }

        static void EmitType(Model m, string full, Action<string> W, Func<int> line, StubMap map, string asm)
        {
            var (_, kind, bases) = m.Types[full];
            string name = SimpleName(full), gen = Generic(Arity(full));
            string baseList = string.IsNullOrEmpty(bases) ? "" : " : " + string.Join(", ", bases.Split(',').Select(BaseCs));
            switch (kind)
            {
                case "enum":
                    W("public enum " + name + " {");
                    if (m.Enums.TryGetValue(full, out var es)) W(string.Join(", ", es));
                    W("}");
                    return;
                case "delegate":
                    var dl = m.Delegates.TryGetValue(full, out var d) ? d : ("void", "");
                    W("public delegate " + dl.Item1 + " " + name + gen + "(" + dl.Item2 + ");");
                    return;
            }
            string head = kind switch
            {
                "struct" => "public partial struct ",
                "interface" => "public partial interface ",
                "static" => "public static partial class ",
                "sealed" => "public sealed partial class ",
                _ => "public partial class ",
            };
            W(head + name + gen + baseList + " {");
            var members = m.Members.TryGetValue(full, out var ms) ? ms : new List<string>();
            bool hasCtor = false, hasDefaultCtor = false;
            foreach (var decl in members)
            {
                var text = decl;
                if (text.Contains(" .ctor(", StringComparison.Ordinal))
                {
                    if (kind == "static" || kind == "interface") continue;
                    if (kind == "struct" && text.Contains(".ctor()", StringComparison.Ordinal)) continue;
                    hasCtor = true; if (text.Contains(".ctor()", StringComparison.Ordinal)) hasDefaultCtor = true;
                    text = text.Replace(".ctor(", name + "(");
                }
                if (kind == "static") { if (text.Contains(" operator ")) continue; if (!text.Contains(" static ") && !text.StartsWith("public const")) text = Regex.Replace(text, @"^(\[[^\]]*\] )?(public|protected) ", "$1$2 static "); text = text.Replace(" virtual ", " "); }
                if (kind == "struct") text = text.Replace(" virtual ", " ");
                if (kind == "interface") text = Regex.Replace(text, @"^public (static )?", "public ");
                map[asm + ".cs:" + line()] = (full, decl);
                W(text);
            }
            if ((kind == "class" || kind == "attribute") && hasCtor && !hasDefaultCtor) W("protected " + name + "() { }");
            foreach (var nested in m.Types.Keys.Where(k => k.StartsWith(full + "+", StringComparison.Ordinal) && !k.Substring(full.Length + 1).Contains('+')).OrderBy(x => x, StringComparer.Ordinal))
                EmitType(m, nested, W, line, map, asm);
            W("}");
        }

        static MetadataReference Build(string name, IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference> refs, List<(string, Diagnostic)> diags, string group, out CSharpCompilation comp)
        {
            comp = CSharpCompilation.Create(name, trees, refs,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: false, nullableContextOptions: NullableContextOptions.Disable));
            if (diags != null)
                foreach (var d in comp.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS0618"))
                    if (d.Location.IsInSource && !d.Location.SourceTree.FilePath.StartsWith("stub://", StringComparison.Ordinal)) diags.Add((group, d));
            // 用 compilation 本身当引用（不落地 DLL）：下游组照样能编译，存根成员也保留源码位置，--gen 自动修正才能定位到存根行
            return comp.ToMetadataReference();
        }

        static readonly string[] CommonDefines =
        {
            "UNITY_6000_0_OR_NEWER", "UNITY_2023_1_OR_NEWER", "UNITY_2022_3_OR_NEWER", "UNITY_2021_3_OR_NEWER", "UNITY_2020_3_OR_NEWER",
            "UNITY_5_3_OR_NEWER", "UNITY_ANDROID", "ENABLE_MONO", "CSHARP_7_3_OR_NEWER", "NET_STANDARD", "NET_STANDARD_2_1", "UNITY_INCLUDE_TESTS"
        };

        static IEnumerable<SyntaxTree> Parse(string dir, bool editor) =>
            Directory.GetFiles(Path.Combine(s_repo, dir), "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal)
                .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f),
                    new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: editor ? CommonDefines.Append("UNITY_EDITOR") : CommonDefines), f));

        static List<(string, Diagnostic)> CompileAll(out StubMap map) => CompileAll(out map, out _);

        static List<(string, Diagnostic)> CompileAll(out StubMap map, out Dictionary<string, CSharpCompilation> comps)
        {
            var model = LoadModel();
            map = new StubMap();
            comps = new Dictionary<string, CSharpCompilation>();
            var bcl = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
                .Where(p => !Path.GetFileName(p).StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal))
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
            var stubDiags = new List<(string, Diagnostic)>();
            var engine = Build("UnityEngine", new[] { EmitStub(model, "UnityEngine", map) }, bcl, null, "stub", out var ce);
            var json = Build("Newtonsoft.Json", new[] { EmitStub(model, "Newtonsoft.Json", map) }, bcl, null, "stub", out var cj);
            var editorStub = Build("UnityEditor", new[] { EmitStub(model, "UnityEditor", map) }, bcl.Append(engine), null, "stub", out var ced);
            foreach (var (c, n) in new[] { (ce, "UnityEngine"), (cj, "Newtonsoft.Json"), (ced, "UnityEditor") })
            {
                var bad = c.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10).ToList();
                if (bad.Count > 0) s_stubErrors += bad.Count;
                foreach (var d in bad) Console.WriteLine($"存根自身有错（{n}）：{d.Location.GetLineSpan().StartLinePosition.Line + 1} {d.Id} {d.GetMessage()}");
                comps["stub:" + n] = c;
            }

            var diags = new List<(string, Diagnostic)>();
            var core = Build("SOA.Core", Parse("Assets/_Project/Scripts/Core", false), bcl, diags, "SOA.Core", out var cc); comps["SOA.Core"] = cc;
            var rtRefs = bcl.Append(core).Append(engine).Append(json).ToList();
            var runtimeEditor = Build("SOA.Runtime", Parse("Assets/_Project/Scripts/Runtime", true), rtRefs.Append(editorStub), diags, "SOA.Runtime(编辑器)", out var cre); comps["SOA.Runtime(编辑器)"] = cre;
            var playerDiags = new List<(string, Diagnostic)>();
            Build("SOA.Runtime", Parse("Assets/_Project/Scripts/Runtime", false), rtRefs, playerDiags, "SOA.Runtime(真机)", out var crp); comps["SOA.Runtime(真机)"] = crp;
            // 真机组只报编辑器组没有的（即只在关掉 UNITY_EDITOR 后才出现的错误），避免同一个错报两遍
            var seen = new HashSet<string>(diags.Select(x => Rel(x.Item2.Location) + x.Item2.Id));
            diags.AddRange(playerDiags.Where(x => !seen.Contains(Rel(x.Item2.Location) + x.Item2.Id)));
            Build("SOA.Editor", Parse("Assets/_Project/Scripts/Editor", true), bcl.Append(core).Append(runtimeEditor).Append(engine).Append(editorStub).Append(json), diags, "SOA.Editor", out var ced2); comps["SOA.Editor"] = ced2;
            return diags;
        }

        static bool IsGap(Diagnostic d, StubMap map)
        {
            if (!GapCodes.Contains(d.Id)) return false;
            var msg = d.GetMessage();
            // 提到了 Unity / Newtonsoft 命名空间或存根里的类型名 → 存根缺口
            if (Regex.IsMatch(msg, @"UnityEngine|UnityEditor|Newtonsoft")) return true;
            var names = s_stubTypeNames ??= new HashSet<string>(LoadModel().Types.Keys.Select(SimpleName));
            foreach (Match mm in Regex.Matches(msg, @"'([A-Za-z_][\w.]*)(<[^']*>)?'"))
            {
                var n = mm.Groups[1].Value; var last = n.Contains('.') ? n.Substring(n.LastIndexOf('.') + 1) : n;
                if (names.Contains(last) || names.Contains(n.Split('.')[0])) return true;
            }
            return false;
        }
        static HashSet<string> s_stubTypeNames;
        static int s_stubErrors;   // 存根本身编不过（如 manual 里写了重复签名）：检查结果不可信，按错误处理

        static readonly HashSet<string> StubAssemblies = new HashSet<string> { "UnityEngine", "UnityEditor", "Newtonsoft.Json" };

        /// <summary>重载/参数类错误：候选方法全来自存根程序集 → 多半是存根签名不全（可选参数、params、ref），算缺口不算错。</summary>
        static bool TouchesStub(CSharpCompilation comp, Diagnostic d)
        {
            if (!CallGapCodes.Contains(d.Id) || !d.Location.IsInSource) return false;
            var tree = d.Location.SourceTree;
            var node = tree.GetRoot().FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true);
            var cands = Candidates(comp.GetSemanticModel(tree), node).ToList();
            return cands.Count > 0 && cands.All(c => c.ContainingAssembly != null && StubAssemblies.Contains(c.ContainingAssembly.Name));
        }

        // ---------------- --gen：按编译错误自动修正存根 ----------------

        static int AutoFix()
        {
            for (int iter = 0; iter < 12; iter++)
            {
                s_stubTypeNames = null;
                var diags = CompileAll(out var map, out var comps);
                var lines = File.ReadAllLines(ModelPath).ToList();
                int changed = 0;
                var model = LoadModel();
                var unresolved = new List<string>();
                foreach (var (group, d) in diags)
                {
                    var comp = comps[group];
                    var tree = d.Location.SourceTree;
                    var sm = comp.GetSemanticModel(tree);
                    var node = tree.GetRoot().FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true);
                    string msg = d.GetMessage();
                    bool fixedOne = false;
                    switch (d.Id)
                    {
                        case "CS0117": // 'X' does not contain a definition for 'Y'
                        {
                            var ma = node.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
                            if (ma == null) break;
                            var ts = sm.GetSymbolInfo(ma.Expression).Symbol as INamedTypeSymbol;
                            if (ts == null) break;
                            var full = FullOf(ts);
                            if (full == null || !model.Types.TryGetValue(full, out var ti)) break;
                            if (ti.kind == "enum") { lines.Add("E|" + full + "|" + ma.Name.Identifier.Text); fixedOne = true; }
                            break;
                        }
                        case "CS1620": case "CS1615": case "CS7036": case "CS1501": case "CS1503": case "CS0120": case "CS0176":
                        {
                            var cands = Candidates(sm, node);
                            foreach (var c in cands)
                            {
                                var loc = c.Locations.FirstOrDefault(l => l.IsInSource && l.SourceTree.FilePath.StartsWith("stub://"));
                                if (loc == null) continue;
                                var key = loc.SourceTree.FilePath.Substring(7) + ":" + (loc.GetLineSpan().StartLinePosition.Line + 1);
                                if (!map.TryGetValue(key, out var entry)) continue;
                                int idx = lines.IndexOf("M|" + entry.type + "|" + entry.decl);
                                if (idx < 0) continue;
                                var nd = FixDecl(d, entry.decl, node, sm);
                                if (nd != null && nd != entry.decl) { lines[idx] = "M|" + entry.type + "|" + nd; fixedOne = true; break; }
                            }
                            break;
                        }
                    }
                    if (fixedOne) changed++;
                    else if (IsGap(d, map)) unresolved.Add($"{Rel(d.Location)} {d.Id}: {msg}");
                }
                File.WriteAllLines(ModelPath, lines.Distinct().ToList());
                Console.WriteLine($"自动修正第 {iter + 1} 轮：修了 {changed} 处，剩 {diags.Count - changed} 个诊断");
                if (changed == 0)
                {
                    foreach (var u in unresolved.Distinct()) Console.WriteLine("  需手补：" + u);
                    var hard = diags.Where(x => !IsGap(x.Item2, map)).ToList();
                    foreach (var (g, d) in hard) Console.WriteLine($"  错误 [{g}] {Rel(d.Location)} {d.Id}: {d.GetMessage()}");
                    return 0;
                }
            }
            return 0;
        }

        static string FullOf(INamedTypeSymbol t)
        {
            var parts = new List<string>();
            var cur = t;
            string nameOf(INamedTypeSymbol x) => x.Arity > 0 ? x.Name + "`" + x.Arity : x.Name;
            while (cur.ContainingType != null) { parts.Insert(0, "+" + nameOf(cur)); cur = cur.ContainingType; }
            var ns = cur.ContainingNamespace?.ToDisplayString();
            return (string.IsNullOrEmpty(ns) || ns == "<global namespace>" ? "" : ns + ".") + nameOf(cur) + string.Concat(parts);
        }

        static IEnumerable<ISymbol> Candidates(SemanticModel sm, SyntaxNode node)
        {
            foreach (var a in node.AncestorsAndSelf())
            {
                if (a is InvocationExpressionSyntax || a is ObjectCreationExpressionSyntax || a is MemberAccessExpressionSyntax || a is IdentifierNameSyntax)
                {
                    var si = sm.GetSymbolInfo(a);
                    if (si.Symbol != null) return new[] { si.Symbol };
                    if (si.CandidateSymbols.Length > 0) return si.CandidateSymbols;
                    if (a is InvocationExpressionSyntax) { var mg = sm.GetMemberGroup(((InvocationExpressionSyntax)a).Expression); if (mg.Length > 0) return mg; }
                }
                if (a is StatementSyntax) break;
            }
            return Array.Empty<ISymbol>();
        }

        static string FixDecl(Diagnostic d, string decl, SyntaxNode node, SemanticModel sm)
        {
            var msg = d.GetMessage();
            switch (d.Id)
            {
                case "CS1620": // Argument N must be passed with the 'ref' keyword
                {
                    var m = Regex.Match(msg, @"Argument (\d+)"); if (!m.Success) return null;
                    int i = int.Parse(m.Groups[1].Value) - 1;
                    return Regex.Replace(decl, @"\bout (\S+) p" + i + @"\b", "ref $1 p" + i);
                }
                case "CS1615": // may not be passed with the 'out' keyword
                {
                    var m = Regex.Match(msg, @"Argument (\d+)"); if (!m.Success) return null;
                    int i = int.Parse(m.Groups[1].Value) - 1;
                    return Regex.Replace(decl, @"\bout (\S+) p" + i + @"\b", "ref $1 p" + i);
                }
                case "CS7036": case "CS1501":
                {
                    // 调用少给了参数：从实际给出的个数开始，后面的参数都加默认值（Unity 的可选参数）
                    var inv = node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault();
                    var oc = node.AncestorsAndSelf().OfType<ObjectCreationExpressionSyntax>().FirstOrDefault();
                    int given = inv?.ArgumentList.Arguments.Count ?? oc?.ArgumentList?.Arguments.Count ?? -1;
                    if (given < 0) return null;
                    int total = Regex.Matches(decl, @"\bp\d+\b").Count; // 粗略：声明里的参数个数
                    if (given >= total)
                        return Regex.Replace(decl, @"\(((?:global::)?[\w.:<>]+\[\]) (p0)\)", "(params $1 $2)") is var pr && pr != decl ? pr : null;
                    var nd = decl;
                    for (int i = given; i < total; i++)
                        nd = Regex.Replace(nd, @"(?<![\w&])((?:global::)?[\w.:<>\[\], ?]+?) p" + i + @"(?=[,)])", m2 => m2.Value.StartsWith("out ") || m2.Value.StartsWith("ref ") ? m2.Value : m2.Value + " = default");
                    return nd;
                }
                case "CS1503": // 参数类型不符：最后一个数组参数改成 params
                    return Regex.Replace(decl, @"\(([^()]*?)(, )?((?:global::)?[\w.:<>]+\[\]) (p\d+)\)", m => "(" + m.Groups[1].Value + m.Groups[2].Value + "params " + m.Groups[3].Value + " " + m.Groups[4].Value + ")");
                case "CS0120": // 需要对象引用：其实是 static
                    return decl.Contains(" static ") ? null : Regex.Replace(decl, @"^(\[[^\]]*\] )?public ", "$1public static ");
                case "CS0176": // 不能用实例访问：其实是实例成员
                    return decl.Replace("public static ", "public ");
            }
            return null;
        }
    }
}
