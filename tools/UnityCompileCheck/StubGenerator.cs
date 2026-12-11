using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;

namespace SOA.UnityCompileCheck
{
    /// <summary>
    /// 从 Unity 编出的程序集（Library/ScriptAssemblies/SOA.*.dll）读取它们引用到的 Unity / Newtonsoft API
    /// （TypeRef / MemberRef / 自定义特性 / 用户类继承与重写），写成文本模型 Stubs/unity-api.txt。
    /// 这些 DLL 是 Unity 真编译过的，所以模型里每个成员的签名都是 Unity 6 里真实存在的。
    ///
    /// 模型格式（每行一条，'|' 分隔）：
    ///   T|程序集|kind|全名|基类,接口      kind = class / sealed / static / struct / interface / enum / delegate / attribute
    ///   M|全名|C# 成员声明                （完整 C#，方法体写 =&gt; throw null;）
    ///   E|全名|枚举成员名
    ///   D|全名|返回类型|参数表             （委托）
    /// 全名里嵌套类型用 '+'，泛型用反引号元数（UnityEvent`1）。
    /// 手补的 API 写在 Stubs/unity-api.manual.txt，同样格式，不会被重新生成覆盖。
    /// </summary>
    public static class StubGenerator
    {
        static readonly string[] BclPrefixes = { "mscorlib", "netstandard", "System", "Microsoft.CSharp", "nunit", "nunitlite" };

        sealed class TypeModel
        {
            public string Asm, Full, Kind = "class", Base;
            public bool? IsValueType;
            public readonly SortedSet<string> Ifaces = new SortedSet<string>(StringComparer.Ordinal);
            public readonly SortedSet<string> Members = new SortedSet<string>(StringComparer.Ordinal);
            public bool IsDelegate;
            public string DelegateRet = "void", DelegateParams = "";
            public bool IsAttribute;
            public bool HasInstanceMembers;
        }

        static readonly Dictionary<string, TypeModel> s_types = new Dictionary<string, TypeModel>(StringComparer.Ordinal);

        // Unity 类继承链（TypeRef 不带基类信息，这里按 Unity 6 真实继承关系补齐）
        static readonly Dictionary<string, string> KnownBase = new Dictionary<string, string>
        {
            {"UnityEngine.Component","UnityEngine.Object"}, {"UnityEngine.Behaviour","UnityEngine.Component"},
            {"UnityEngine.MonoBehaviour","UnityEngine.Behaviour"}, {"UnityEngine.Transform","UnityEngine.Component"},
            {"UnityEngine.RectTransform","UnityEngine.Transform"}, {"UnityEngine.GameObject","UnityEngine.Object"},
            {"UnityEngine.ScriptableObject","UnityEngine.Object"}, {"UnityEngine.Renderer","UnityEngine.Component"},
            {"UnityEngine.SpriteRenderer","UnityEngine.Renderer"}, {"UnityEngine.MeshRenderer","UnityEngine.Renderer"},
            {"UnityEngine.SkinnedMeshRenderer","UnityEngine.Renderer"}, {"UnityEngine.LineRenderer","UnityEngine.Renderer"},
            {"UnityEngine.TrailRenderer","UnityEngine.Renderer"}, {"UnityEngine.ParticleSystemRenderer","UnityEngine.Renderer"},
            {"UnityEngine.MeshFilter","UnityEngine.Component"}, {"UnityEngine.Collider","UnityEngine.Component"},
            {"UnityEngine.BoxCollider","UnityEngine.Collider"}, {"UnityEngine.SphereCollider","UnityEngine.Collider"},
            {"UnityEngine.CapsuleCollider","UnityEngine.Collider"}, {"UnityEngine.MeshCollider","UnityEngine.Collider"},
            {"UnityEngine.CharacterController","UnityEngine.Collider"}, {"UnityEngine.Rigidbody","UnityEngine.Component"},
            {"UnityEngine.Camera","UnityEngine.Behaviour"}, {"UnityEngine.Light","UnityEngine.Behaviour"},
            {"UnityEngine.AudioBehaviour","UnityEngine.Behaviour"}, {"UnityEngine.AudioSource","UnityEngine.AudioBehaviour"},
            {"UnityEngine.AudioListener","UnityEngine.AudioBehaviour"}, {"UnityEngine.Animator","UnityEngine.Behaviour"},
            {"UnityEngine.Animation","UnityEngine.Behaviour"}, {"UnityEngine.Canvas","UnityEngine.Behaviour"},
            {"UnityEngine.CanvasGroup","UnityEngine.Behaviour"}, {"UnityEngine.CanvasRenderer","UnityEngine.Component"},
            {"UnityEngine.ParticleSystem","UnityEngine.Component"}, {"UnityEngine.Material","UnityEngine.Object"},
            {"UnityEngine.Shader","UnityEngine.Object"}, {"UnityEngine.Texture","UnityEngine.Object"},
            {"UnityEngine.Texture2D","UnityEngine.Texture"}, {"UnityEngine.RenderTexture","UnityEngine.Texture"},
            {"UnityEngine.Cubemap","UnityEngine.Texture"}, {"UnityEngine.Sprite","UnityEngine.Object"},
            {"UnityEngine.Mesh","UnityEngine.Object"}, {"UnityEngine.AudioClip","UnityEngine.Object"},
            {"UnityEngine.Font","UnityEngine.Object"}, {"UnityEngine.TextAsset","UnityEngine.Object"},
            {"UnityEngine.AnimationClip","UnityEngine.Motion"}, {"UnityEngine.Motion","UnityEngine.Object"},
            {"UnityEngine.RuntimeAnimatorController","UnityEngine.Object"}, {"UnityEngine.PhysicsMaterial","UnityEngine.Object"},
            {"UnityEngine.LightProbeGroup","UnityEngine.Behaviour"}, {"UnityEngine.ReflectionProbe","UnityEngine.Behaviour"},
            {"UnityEngine.Rendering.Volume","UnityEngine.MonoBehaviour"},
            {"UnityEngine.EventSystems.UIBehaviour","UnityEngine.MonoBehaviour"},
            {"UnityEngine.EventSystems.EventSystem","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.EventSystems.BaseInputModule","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.EventSystems.PointerInputModule","UnityEngine.EventSystems.BaseInputModule"},
            {"UnityEngine.EventSystems.StandaloneInputModule","UnityEngine.EventSystems.PointerInputModule"},
            {"UnityEngine.EventSystems.BaseRaycaster","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.EventSystems.BaseEventData","UnityEngine.EventSystems.AbstractEventData"},
            {"UnityEngine.EventSystems.PointerEventData","UnityEngine.EventSystems.BaseEventData"},
            {"UnityEngine.UI.GraphicRaycaster","UnityEngine.EventSystems.BaseRaycaster"},
            {"UnityEngine.UI.Graphic","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.MaskableGraphic","UnityEngine.UI.Graphic"},
            {"UnityEngine.UI.Image","UnityEngine.UI.MaskableGraphic"}, {"UnityEngine.UI.RawImage","UnityEngine.UI.MaskableGraphic"},
            {"UnityEngine.UI.Text","UnityEngine.UI.MaskableGraphic"},
            {"UnityEngine.UI.Selectable","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.Button","UnityEngine.UI.Selectable"}, {"UnityEngine.UI.Toggle","UnityEngine.UI.Selectable"},
            {"UnityEngine.UI.Slider","UnityEngine.UI.Selectable"}, {"UnityEngine.UI.Scrollbar","UnityEngine.UI.Selectable"},
            {"UnityEngine.UI.Dropdown","UnityEngine.UI.Selectable"}, {"UnityEngine.UI.InputField","UnityEngine.UI.Selectable"},
            {"UnityEngine.UI.ScrollRect","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.Mask","UnityEngine.EventSystems.UIBehaviour"}, {"UnityEngine.UI.RectMask2D","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.CanvasScaler","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.LayoutGroup","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.HorizontalOrVerticalLayoutGroup","UnityEngine.UI.LayoutGroup"},
            {"UnityEngine.UI.HorizontalLayoutGroup","UnityEngine.UI.HorizontalOrVerticalLayoutGroup"},
            {"UnityEngine.UI.VerticalLayoutGroup","UnityEngine.UI.HorizontalOrVerticalLayoutGroup"},
            {"UnityEngine.UI.GridLayoutGroup","UnityEngine.UI.LayoutGroup"},
            {"UnityEngine.UI.LayoutElement","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.ContentSizeFitter","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.AspectRatioFitter","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.BaseMeshEffect","UnityEngine.EventSystems.UIBehaviour"},
            {"UnityEngine.UI.Shadow","UnityEngine.UI.BaseMeshEffect"}, {"UnityEngine.UI.Outline","UnityEngine.UI.Shadow"},
            {"UnityEngine.UI.Button+ButtonClickedEvent","UnityEngine.Events.UnityEvent"},
            {"UnityEngine.UI.Slider+SliderEvent","UnityEngine.Events.UnityEvent`1<float>"},
            {"UnityEngine.UI.Toggle+ToggleEvent","UnityEngine.Events.UnityEvent`1<bool>"},
            {"UnityEngine.Events.UnityEvent","UnityEngine.Events.UnityEventBase"},
            {"UnityEngine.Events.UnityEvent`1","UnityEngine.Events.UnityEventBase"},
            {"UnityEditor.Editor","UnityEngine.ScriptableObject"}, {"UnityEditor.EditorWindow","UnityEngine.ScriptableObject"},
            {"UnityEditor.AssetImporter","UnityEngine.Object"}, {"UnityEditor.TextureImporter","UnityEditor.AssetImporter"},
            {"UnityEditor.AudioImporter","UnityEditor.AssetImporter"}, {"UnityEditor.ModelImporter","UnityEditor.AssetImporter"},
            {"UnityEditor.AssetPostprocessor","System.Object"}, {"UnityEditor.PropertyDrawer","UnityEngine.GUIDrawer"},
            {"UnityEngine.PropertyAttribute","System.Attribute"},
            {"UnityEngine.HeaderAttribute","UnityEngine.PropertyAttribute"}, {"UnityEngine.RangeAttribute","UnityEngine.PropertyAttribute"},
            {"UnityEngine.TooltipAttribute","UnityEngine.PropertyAttribute"}, {"UnityEngine.SpaceAttribute","UnityEngine.PropertyAttribute"},
            {"UnityEngine.TextAreaAttribute","UnityEngine.PropertyAttribute"}, {"UnityEngine.MinAttribute","UnityEngine.PropertyAttribute"},
            {"UnityEngine.MultilineAttribute","UnityEngine.PropertyAttribute"},
            {"UnityEngine.YieldInstruction","System.Object"}, {"UnityEngine.WaitForSeconds","UnityEngine.YieldInstruction"},
            {"UnityEngine.WaitForEndOfFrame","UnityEngine.YieldInstruction"}, {"UnityEngine.WaitForFixedUpdate","UnityEngine.YieldInstruction"},
            {"UnityEngine.Coroutine","UnityEngine.YieldInstruction"}, {"UnityEngine.AsyncOperation","UnityEngine.YieldInstruction"},
            {"UnityEngine.ResourceRequest","UnityEngine.AsyncOperation"},
            {"UnityEngine.CustomYieldInstruction","System.Object"}, {"UnityEngine.WaitForSecondsRealtime","UnityEngine.CustomYieldInstruction"},
            {"UnityEngine.WaitUntil","UnityEngine.CustomYieldInstruction"}, {"UnityEngine.WaitWhile","UnityEngine.CustomYieldInstruction"},
            {"UnityEngine.Networking.UnityWebRequestAsyncOperation","UnityEngine.AsyncOperation"},
            {"UnityEngine.Networking.DownloadHandlerBuffer","UnityEngine.Networking.DownloadHandler"},
            {"UnityEngine.Rendering.RenderPipelineAsset","UnityEngine.ScriptableObject"},
            {"UnityEditor.Build.BuildFailedException","System.Exception"},
            {"Newtonsoft.Json.Converters.StringEnumConverter","Newtonsoft.Json.JsonConverter"},
        };

        static readonly Dictionary<string, string[]> KnownIfaces = new Dictionary<string, string[]>
        {
            {"UnityEngine.Transform", new[]{"System.Collections.IEnumerable"}},
            {"UnityEngine.CustomYieldInstruction", new[]{"System.Collections.IEnumerator"}},
            {"UnityEngine.Networking.UnityWebRequest", new[]{"System.IDisposable"}},
            {"UnityEngine.Networking.DownloadHandler", new[]{"System.IDisposable"}},
        };

        /// <summary>Unity 6 里已经“过时且报错”的 API：生成时打上 [Obsolete(error: true)]，误用会编译失败（与 Unity 一致）。</summary>
        static readonly (string type, string memberPrefix, string message)[] ObsoleteErrors =
        {
            ("UnityEngine.Object", "public int GetInstanceID(", "GetInstanceID is obsolete in Unity 6.x; use GetEntityId or your own key."),
        };

        public static int Run(string[] dlls, string repoRoot, string outPath)
        {
            foreach (var dll in dlls) Read(dll);

            // 1) 继承链补齐 + 父类型补全
            foreach (var t in s_types.Values.ToList())
            {
                if (t.Base == null && KnownBase.TryGetValue(t.Full, out var b)) t.Base = b;
                if (KnownIfaces.TryGetValue(t.Full, out var ifs)) foreach (var i in ifs) t.Ifaces.Add(i);
            }
            foreach (var kv in KnownBase) EnsureChain(kv.Key);

            // 接口必需成员 / 成对运算符（C# 要求 == 与 != 成对）
            foreach (var t in s_types.Values)
            {
                if (t.Ifaces.Contains("System.IDisposable")) t.Members.Add("public void Dispose() => throw null;");
                if (t.Ifaces.Contains("System.Collections.IEnumerable")) t.Members.Add("public global::System.Collections.IEnumerator GetEnumerator() => throw null;");
                if (t.Ifaces.Contains("System.Collections.IEnumerator"))
                { t.Members.Add("public object Current { get => throw null; set { } }"); t.Members.Add("public bool MoveNext() => throw null;"); t.Members.Add("public void Reset() => throw null;"); }
                foreach (var m in t.Members.ToList())
                {
                    if (m.Contains(" operator ==(")) t.Members.Add(m.Replace(" operator ==(", " operator !=("));
                    if (m.Contains(" operator !=(")) t.Members.Add(m.Replace(" operator !=(", " operator ==("));
                }
            }

            // 2) 种类判定
            var sources = Directory.GetFiles(Path.Combine(repoRoot, "Assets/_Project/Scripts"), "*.cs", SearchOption.AllDirectories)
                .Select(File.ReadAllText).ToArray();
            string all = string.Join("\n", sources);
            foreach (var t in s_types.Values)
            {
                if (t.IsDelegate) { t.Kind = "delegate"; continue; }
                if (t.IsAttribute || t.Full.EndsWith("Attribute", StringComparison.Ordinal)) { t.Kind = "attribute"; if (t.Base == null) t.Base = "System.Attribute"; continue; }
                if (t.Kind == "interface") continue;
                if (t.IsValueType == true)
                {
                    t.Kind = !t.HasInstanceMembers && t.Members.Count == 0 ? "enum" : "struct";
                    continue;
                }
                if (t.Kind == "class" && !t.HasInstanceMembers && !UsedAsType(t) && t.Members.Count > 0 && t.Base == null && !IsInheritedByAnyone(t.Full)
                    && !Regex.IsMatch(all, @"new\s+" + Regex.Escape(Simple(t.Full)) + @"\s*\("))
                    t.Kind = "static";
            }

            // 3) 输出
            var sb = new StringBuilder();
            sb.AppendLine("# 自动生成：tools/UnityCompileCheck  --gen <Library/ScriptAssemblies/SOA.*.dll>");
            sb.AppendLine("# 来源是 Unity 6 真编译出的程序集里引用到的 API；不要手改，手补写进 unity-api.manual.txt");
            foreach (var t in s_types.Values.OrderBy(x => x.Asm).ThenBy(x => x.Full, StringComparer.Ordinal))
            {
                var bases = new List<string>();
                if (t.Base != null && t.Base != "System.Object" && t.Kind != "enum" && t.Kind != "struct" && t.Kind != "delegate") bases.Add(t.Base);
                bases.AddRange(t.Ifaces);
                sb.Append("T|").Append(t.Asm).Append('|').Append(t.Kind).Append('|').Append(t.Full).Append('|').AppendLine(string.Join(",", bases));
                if (t.Kind == "delegate") sb.Append("D|").Append(t.Full).Append('|').Append(t.DelegateRet).Append('|').AppendLine(t.DelegateParams);
                if (t.Kind == "enum" || t.Kind == "delegate") continue;
                foreach (var m in t.Members)
                {
                    var line = m;
                    foreach (var o in ObsoleteErrors)
                        if (o.type == t.Full && m.StartsWith(o.memberPrefix, StringComparison.Ordinal))
                            line = "[global::System.Obsolete(\"" + o.message + "\", true)] " + m;
                    sb.Append("M|").Append(t.Full).Append('|').AppendLine(line);
                }
            }
            File.WriteAllText(outPath, sb.ToString());
            Console.WriteLine($"wrote {s_types.Count} types, {s_types.Values.Sum(t => t.Members.Count)} members -> {outPath}");
            return 0;
        }

        static bool UsedAsType(TypeModel t)
        {
            var cs = "global::" + System.Text.RegularExpressions.Regex.Replace(t.Full, @"`\d+", "").Replace('+', '.');
            var rx = new Regex(Regex.Escape(cs) + @"(?![\w.])");
            return s_types.Values.Any(o => o.Members.Any(m => rx.IsMatch(m)));
        }

        static bool IsInheritedByAnyone(string full) => s_types.Values.Any(x => x.Base != null && StripArgs(x.Base) == full) || s_userBases.Contains(full);
        static readonly HashSet<string> s_userBases = new HashSet<string>(StringComparer.Ordinal);

        static void EnsureChain(string full)
        {
            if (!s_types.ContainsKey(StripArgs(full)))
            {
                // 只补和已用到的类型有继承关系的链；完全没用到的就跳过
                if (!s_types.Values.Any(x => x.Base != null && StripArgs(x.Base) == full) && !s_userBases.Contains(full)) return;
                var asm = full.StartsWith("UnityEditor", StringComparison.Ordinal) ? "UnityEditor" : "UnityEngine";
                var t = Get(full, asm); t.IsValueType = false;
                if (KnownBase.TryGetValue(full, out var b)) t.Base = b;
            }
            var me = s_types[StripArgs(full)];
            if (me.Base != null && me.Base.StartsWith("Unity", StringComparison.Ordinal)) EnsureChain(StripArgs(me.Base));
            // 嵌套类型的外层
            int plus = full.LastIndexOf('+');
            if (plus > 0 && !s_types.ContainsKey(full.Substring(0, plus))) Get(full.Substring(0, plus), me.Asm).IsValueType = false;
        }

        static string StripArgs(string full) { int i = full.IndexOf('<'); return i < 0 ? full : full.Substring(0, i); }
        static string Simple(string full)
        {
            var s = StripArgs(full); int i = Math.Max(s.LastIndexOf('.'), s.LastIndexOf('+'));
            s = i < 0 ? s : s.Substring(i + 1); int b = s.IndexOf('`'); return b < 0 ? s : s.Substring(0, b);
        }

        static TypeModel Get(string full, string asm)
        {
            if (!s_types.TryGetValue(full, out var t))
            {
                t = new TypeModel { Asm = asm, Full = full };
                s_types[full] = t;
                int plus = full.LastIndexOf('+');
                if (plus > 0) Get(full.Substring(0, plus), asm);
            }
            return t;
        }

        static string AsmGroup(string asmName)
        {
            if (asmName.StartsWith("UnityEditor", StringComparison.Ordinal) || asmName.StartsWith("Unity.EditorCoroutines", StringComparison.Ordinal)) return "UnityEditor";
            if (asmName.StartsWith("Newtonsoft", StringComparison.Ordinal)) return "Newtonsoft.Json";
            if (asmName.StartsWith("UnityEngine", StringComparison.Ordinal) || asmName.StartsWith("Unity.", StringComparison.Ordinal)) return "UnityEngine";
            return null;
        }

        static bool IsBcl(string asmName) => BclPrefixes.Any(p => asmName == p || asmName.StartsWith(p + ".", StringComparison.Ordinal));

        // ---------------- 元数据读取 ----------------

        sealed class Ctx
        {
            public MetadataReader R;
            public readonly Dictionary<EntityHandle, (string full, string asm)> TypeRefs = new Dictionary<EntityHandle, (string, string)>();
        }

        static void Read(string dll)
        {
            using var fs = File.OpenRead(dll);
            using var pe = new PEReader(fs);
            var r = pe.GetMetadataReader();
            var ctx = new Ctx { R = r };

            foreach (var h in r.TypeReferences) ResolveTypeRef(ctx, h);
            var prov = new SigProvider(ctx);

            // MemberRef：方法 / 字段
            foreach (var mh in r.MemberReferences)
            {
                var m = r.GetMemberReference(mh);
                string parent; string asm;
                var genericArgs = ImmutableArray<string>.Empty;
                if (m.Parent.Kind == HandleKind.TypeReference)
                {
                    if (!ctx.TypeRefs.TryGetValue(m.Parent, out var p) || p.asm == null) continue;
                    parent = p.full; asm = p.asm;
                }
                else if (m.Parent.Kind == HandleKind.TypeSpecification)
                {
                    var spec = r.GetTypeSpecification((TypeSpecificationHandle)m.Parent);
                    var gp = new GenericParentProvider(ctx);
                    spec.DecodeSignature(gp, null);
                    if (gp.Found == null) continue;
                    parent = gp.Found.Value.full; asm = gp.Found.Value.asm;
                }
                else continue;

                var t = Get(parent, asm);
                string name = r.GetString(m.Name);
                if (m.GetKind() == MemberReferenceKind.Field)
                {
                    var ft = m.DecodeFieldSignature(prov, null);
                    // 字段是否 static 元数据里看不出：先当实例字段，--gen 时按编译错误 CS0120 自动改；值类型里类型为自身的字段只能是 static
                    bool self = ft == CsName(parent, asm);
                    t.Members.Add("public " + (self ? "static " : "") + ft + " " + name + ";");
                    if (!self) t.HasInstanceMembers = true;
                    continue;
                }
                var sig = m.DecodeMethodSignature(prov, null);
                AddMethod(t, name, sig, isOverride: false, access: "public");
            }

            // 用户类型：继承、接口、重写、特性
            foreach (var th in r.TypeDefinitions)
            {
                var td = r.GetTypeDefinition(th);
                string baseFull = null;
                if (!td.BaseType.IsNil && td.BaseType.Kind == HandleKind.TypeReference && ctx.TypeRefs.TryGetValue(td.BaseType, out var bt) && bt.asm != null)
                {
                    baseFull = bt.full; s_userBases.Add(bt.full);
                    var b = Get(bt.full, bt.asm); b.IsValueType = false;
                }
                else if (!td.BaseType.IsNil && td.BaseType.Kind == HandleKind.TypeSpecification)
                {
                    var gp = new GenericParentProvider(ctx);
                    r.GetTypeSpecification((TypeSpecificationHandle)td.BaseType).DecodeSignature(gp, null);
                    if (gp.Found != null) { baseFull = gp.Found.Value.full; s_userBases.Add(baseFull); Get(baseFull, gp.Found.Value.asm).IsValueType = false; }
                }
                foreach (var ih in td.GetInterfaceImplementations())
                {
                    var ii = r.GetInterfaceImplementation(ih);
                    if (ii.Interface.Kind == HandleKind.TypeReference && ctx.TypeRefs.TryGetValue(ii.Interface, out var it) && it.asm != null)
                    { var iface = Get(it.full, it.asm); iface.Kind = "interface"; iface.IsValueType = false; }
                }
                if (baseFull != null)
                {
                    var bm = s_types[baseFull];
                    foreach (var mdh in td.GetMethods())
                    {
                        var md = r.GetMethodDefinition(mdh);
                        var a = md.Attributes;
                        if ((a & MethodAttributes.Virtual) == 0 || (a & MethodAttributes.NewSlot) != 0) continue;
                        string acc = (a & MethodAttributes.MemberAccessMask) == MethodAttributes.Public ? "public"
                                   : (a & MethodAttributes.MemberAccessMask) == MethodAttributes.FamORAssem ? "protected internal" : "protected";
                        string mname = r.GetString(md.Name);
                        if (mname == "Finalize" || mname == "ToString" || mname == "Equals" || mname == "GetHashCode") continue;
                        var sig = md.DecodeSignature(prov, null);
                        AddMethod(bm, mname, sig, isOverride: true, access: acc);
                    }
                }
                foreach (var ch in td.GetCustomAttributes()) ReadAttribute(ctx, prov, ch);
                foreach (var fh in td.GetFields()) foreach (var ch in r.GetFieldDefinition(fh).GetCustomAttributes()) ReadAttribute(ctx, prov, ch);
                foreach (var mh2 in td.GetMethods()) foreach (var ch in r.GetMethodDefinition(mh2).GetCustomAttributes()) ReadAttribute(ctx, prov, ch);
            }
            foreach (var ch in r.GetAssemblyDefinition().GetCustomAttributes()) ReadAttribute(ctx, prov, ch);
        }

        static void ReadAttribute(Ctx ctx, SigProvider prov, CustomAttributeHandle ch)
        {
            var r = ctx.R;
            var ca = r.GetCustomAttribute(ch);
            if (ca.Constructor.Kind != HandleKind.MemberReference) return;
            var mr = r.GetMemberReference((MemberReferenceHandle)ca.Constructor);
            if (mr.Parent.Kind != HandleKind.TypeReference || !ctx.TypeRefs.TryGetValue(mr.Parent, out var p) || p.asm == null) return;
            var t = Get(p.full, p.asm); t.IsAttribute = true; t.IsValueType = false;
            CustomAttributeValue<string> val;
            try { val = ca.DecodeValue(new AttrProvider(ctx)); } catch { return; }
            foreach (var na in val.NamedArguments)
            {
                if (na.Kind == CustomAttributeNamedArgumentKind.Property) t.Members.Add("public " + na.Type + " " + na.Name + " { get => throw null; set { } }");
                else t.Members.Add("public " + na.Type + " " + na.Name + ";");
            }
        }

        static void AddMethod(TypeModel t, string name, MethodSignature<string> sig, bool isOverride, string access)
        {
            bool isStatic = !sig.Header.IsInstance;
            if (!isStatic) t.HasInstanceMembers = true;
            string st = isStatic ? "static " : "";
            string virt = isOverride ? "virtual " : "";
            var ps = sig.ParameterTypes;
            string P(int skip = 0, int take = -1)
            {
                var list = new List<string>();
                int end = take < 0 ? ps.Length : skip + take;
                for (int i = skip; i < end; i++)
                {
                    var pt = ps[i];
                    if (pt.EndsWith("&", StringComparison.Ordinal)) list.Add("out " + pt.TrimEnd('&') + " p" + i); // ref/out 先当 out；Program 按编译错误自动修正
                    else list.Add(pt + " p" + i);
                }
                return string.Join(", ", list);
            }
            string gen = sig.GenericParameterCount > 0 ? "<" + string.Join(", ", Enumerable.Range(0, sig.GenericParameterCount).Select(i => "M" + i)) + ">" : "";

            if (name == ".ctor")
            {
                // 委托的 .ctor(object, native int)
                if (ps.Length == 2 && ps[0] == "object" && ps[1] == "nint") { t.IsDelegate = true; return; }
                t.Members.Add("public .ctor(" + P() + ") { throw null; }");
                return;
            }
            if (name == "Invoke" && !isStatic && t.IsDelegate) { t.DelegateRet = sig.ReturnType; t.DelegateParams = P(); return; }
            if (name == "BeginInvoke" || name == "EndInvoke") return;
            if (name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal))
            {
                string prop = name.Substring(4);
                bool getter = name[0] == 'g';
                string type = getter ? sig.ReturnType : ps[ps.Length - 1];
                int idx = getter ? ps.Length : ps.Length - 1;
                if (prop == "Item" && idx > 0)
                {
                    t.Members.Add(access + " " + virt + type + " this[" + P(0, idx) + "] { get => throw null; set { } }");
                    return;
                }
                if (idx == 0)
                {
                    t.Members.Add(access + " " + st + virt + type + " " + prop + " { get => throw null; set { } }");
                    return;
                }
            }
            if ((name.StartsWith("add_", StringComparison.Ordinal) || name.StartsWith("remove_", StringComparison.Ordinal)) && ps.Length == 1)
            {
                t.Members.Add("public " + st + "event " + ps[0] + " " + name.Substring(name.IndexOf('_') + 1) + ";");
                return;
            }
            if (name.StartsWith("op_", StringComparison.Ordinal))
            {
                string op = OperatorToken(name);
                if (name == "op_Implicit" || name == "op_Explicit")
                    t.Members.Add("public static " + (name == "op_Implicit" ? "implicit" : "explicit") + " operator " + sig.ReturnType + "(" + P() + ") => throw null;");
                else if (op != null)
                    t.Members.Add("public static " + sig.ReturnType + " operator " + op + "(" + P() + ") => throw null;");
                return;
            }
            t.Members.Add(access + " " + st + virt + sig.ReturnType + " " + name + gen + "(" + P() + ") => throw null;");
        }

        static string OperatorToken(string n) => n switch
        {
            "op_Addition" => "+", "op_Subtraction" => "-", "op_Multiply" => "*", "op_Division" => "/", "op_Modulus" => "%",
            "op_Equality" => "==", "op_Inequality" => "!=", "op_LessThan" => "<", "op_GreaterThan" => ">",
            "op_LessThanOrEqual" => "<=", "op_GreaterThanOrEqual" => ">=", "op_UnaryNegation" => "-", "op_UnaryPlus" => "+",
            "op_BitwiseAnd" => "&", "op_BitwiseOr" => "|", "op_LogicalNot" => "!", "op_True" => "true", "op_False" => "false",
            _ => null
        };

        static void ResolveTypeRef(Ctx ctx, TypeReferenceHandle h)
        {
            if (ctx.TypeRefs.ContainsKey(h)) return;
            var r = ctx.R;
            var tr = r.GetTypeReference(h);
            string name = r.GetString(tr.Name);
            string ns = r.GetString(tr.Namespace);
            string full; string asm;
            if (tr.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                ResolveTypeRef(ctx, (TypeReferenceHandle)tr.ResolutionScope);
                var outer = ctx.TypeRefs[tr.ResolutionScope];
                full = outer.full + "+" + name; asm = outer.asm;
                if (asm == null) { ctx.TypeRefs[h] = (outer.full + "+" + name, null); return; }
            }
            else if (tr.ResolutionScope.Kind == HandleKind.AssemblyReference)
            {
                string an = r.GetString(r.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
                full = (ns.Length > 0 ? ns + "." : "") + name;
                asm = IsBcl(an) ? null : AsmGroup(an);
                if (asm == null) { ctx.TypeRefs[h] = (full, null); return; }
            }
            else { ctx.TypeRefs[h] = ((ns.Length > 0 ? ns + "." : "") + name, null); return; }
            ctx.TypeRefs[h] = (full, asm);
            Get(full, asm);
        }

        static string CsName(string full, string asm)
        {
            // UnityEngine.UI.Image+Type -> global::UnityEngine.UI.Image.Type ；UnityEvent`1 -> UnityEvent（元数在调用处补）
            var s = Regex.Replace(full, @"`\d+", "").Replace('+', '.');
            return "global::" + s;
        }

        static string Bcl(string full) => full switch
        {
            "System.Void" => "void", "System.Boolean" => "bool", "System.Int32" => "int", "System.Single" => "float",
            "System.Double" => "double", "System.String" => "string", "System.Object" => "object", "System.Byte" => "byte",
            "System.Int64" => "long", "System.UInt32" => "uint", "System.Int16" => "short", "System.UInt16" => "ushort",
            "System.Char" => "char", "System.UInt64" => "ulong", "System.SByte" => "sbyte", "System.IntPtr" => "nint",
            _ => "global::" + Regex.Replace(full, @"`\d+", "").Replace('+', '.')
        };

        sealed class SigProvider : ISignatureTypeProvider<string, object>
        {
            readonly Ctx _c; public SigProvider(Ctx c) { _c = c; }
            public string GetPrimitiveType(PrimitiveTypeCode t) => t switch
            {
                PrimitiveTypeCode.Void => "void", PrimitiveTypeCode.Boolean => "bool", PrimitiveTypeCode.Char => "char",
                PrimitiveTypeCode.SByte => "sbyte", PrimitiveTypeCode.Byte => "byte", PrimitiveTypeCode.Int16 => "short",
                PrimitiveTypeCode.UInt16 => "ushort", PrimitiveTypeCode.Int32 => "int", PrimitiveTypeCode.UInt32 => "uint",
                PrimitiveTypeCode.Int64 => "long", PrimitiveTypeCode.UInt64 => "ulong", PrimitiveTypeCode.Single => "float",
                PrimitiveTypeCode.Double => "double", PrimitiveTypeCode.String => "string", PrimitiveTypeCode.Object => "object",
                PrimitiveTypeCode.IntPtr => "nint", PrimitiveTypeCode.UIntPtr => "nuint", PrimitiveTypeCode.TypedReference => "object",
                _ => "object"
            };
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k)
            {
                var td = r.GetTypeDefinition(h);
                var name = Regex.Replace(r.GetString(td.Name), @"`\d+", "");
                if (td.IsNested) return GetTypeFromDefinition(r, td.GetDeclaringType(), 0) + "." + name;
                var ns = r.GetString(td.Namespace);
                return "global::" + (ns.Length > 0 ? ns + "." : "") + name;
            }
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k)
            {
                ResolveTypeRef(_c, h);
                var (full, asm) = _c.TypeRefs[h];
                if (asm == null) return Bcl(full);
                var t = s_types[full];
                if (k == 0x11) t.IsValueType = true; else if (k == 0x12 && t.IsValueType == null) t.IsValueType = false;
                return CsName(full, asm);
            }
            public string GetTypeFromSpecification(MetadataReader r, object g, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, g);
            public string GetSZArrayType(string e) => e + "[]";
            public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
            public string GetByReferenceType(string e) => e + "&";
            public string GetPointerType(string e) => e + "*";
            public string GetGenericInstantiation(string g, ImmutableArray<string> a)
            {
                if (g == "global::System.Nullable" && a.Length == 1) return a[0] + "?";
                return g + "<" + string.Join(", ", a) + ">";
            }
            public string GetGenericTypeParameter(object g, int i) => "T" + i;
            public string GetGenericMethodParameter(object g, int i) => "M" + i;
            public string GetFunctionPointerType(MethodSignature<string> s) => "nint";
            public string GetModifiedType(string m, string u, bool req) => u;
            public string GetPinnedType(string e) => e;
        }

        /// <summary>解码 TypeSpec，只认“最外层泛型定义本身是 Unity 类型”的情况（List&lt;AudioSource&gt; 的父类型是 List，不是 AudioSource）。</summary>
        sealed class GenericParentProvider : ISignatureTypeProvider<string, object>
        {
            readonly Ctx _c; public (string full, string asm)? Found;
            readonly Dictionary<string, (string full, string asm)> _cs = new Dictionary<string, (string, string)>();
            public GenericParentProvider(Ctx c) { _c = c; }
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k)
            {
                ResolveTypeRef(_c, h); var v = _c.TypeRefs[h];
                var cs = v.asm == null ? Bcl(v.full) : CsName(v.full, v.asm);
                if (v.asm != null) _cs[cs] = v;
                Found = v.asm != null ? v : ((string, string)?)null;
                return cs;
            }
            public string GetGenericInstantiation(string g, ImmutableArray<string> a)
            {
                Found = _cs.TryGetValue(g, out var v) ? v : ((string, string)?)null;
                return g + "<" + string.Join(", ", a) + ">";
            }
            public string GetPrimitiveType(PrimitiveTypeCode t) { Found = null; return new SigProvider(_c).GetPrimitiveType(t); }
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) { Found = null; return new SigProvider(_c).GetTypeFromDefinition(r, h, k); }
            public string GetTypeFromSpecification(MetadataReader r, object g, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, g);
            public string GetSZArrayType(string e) { Found = null; return e + "[]"; }
            public string GetArrayType(string e, ArrayShape s) { Found = null; return e + "[]"; }
            public string GetByReferenceType(string e) => e;
            public string GetPointerType(string e) { Found = null; return e; }
            public string GetGenericTypeParameter(object g, int i) { Found = null; return "T" + i; }
            public string GetGenericMethodParameter(object g, int i) { Found = null; return "M" + i; }
            public string GetFunctionPointerType(MethodSignature<string> s) => "nint";
            public string GetModifiedType(string m, string u, bool req) => u;
            public string GetPinnedType(string e) => e;
        }

        sealed class AttrProvider : ICustomAttributeTypeProvider<string>
        {
            readonly Ctx _c; public AttrProvider(Ctx c) { _c = c; }
            public string GetPrimitiveType(PrimitiveTypeCode t) => new SigProvider(_c).GetPrimitiveType(t);
            public string GetSystemType() => "global::System.Type";
            public string GetSZArrayType(string e) => e + "[]";
            public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => new SigProvider(_c).GetTypeFromDefinition(r, h, k);
            public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => new SigProvider(_c).GetTypeFromReference(r, h, k);
            public string GetTypeFromSerializedName(string name) => "global::" + name.Split(',')[0].Replace('+', '.');
            public PrimitiveTypeCode GetUnderlyingEnumType(string t) => PrimitiveTypeCode.Int32;
            public bool IsSystemType(string t) => t == "global::System.Type";
        }
    }
}
