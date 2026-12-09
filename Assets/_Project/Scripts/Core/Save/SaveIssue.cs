using System.Collections.Generic;

namespace SOA.Core.Save
{
    /// <summary>存档问题的严重度。</summary>
    public enum SaveIssueSeverity
    {
        /// <summary>局部脏数据：可单条跳过并继续恢复（如单个伙伴未知谱系、越界/重复驻守槽位、冷门引用失效）。</summary>
        Warning,
        /// <summary>致命损坏：拒绝覆盖会话或整档失败（如版本不支持、JSON 结构损坏、instanceId 冲突、随行列表越界）。</summary>
        Error
    }

    /// <summary>一条结构化的存档问题。</summary>
    public class SaveIssue
    {
        public SaveIssueSeverity Severity;
        public string Code;      // 稳定的机器可读码，如 "version.unsupported"、"companion.lineage"
        public string Message;   // 人类可读说明

        public SaveIssue(SaveIssueSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code;
            Message = message;
        }

        public override string ToString() => $"[{Severity}] {Code}: {Message}";
    }

    /// <summary>校验结果：Error 为空即可安全恢复；Warning 代表可隔离的局部问题。</summary>
    public class SaveValidationResult
    {
        public readonly List<SaveIssue> Issues = new List<SaveIssue>();

        public void Add(SaveIssueSeverity severity, string code, string message)
            => Issues.Add(new SaveIssue(severity, code, message));

        public bool HasErrors
        {
            get
            {
                foreach (var i in Issues) if (i.Severity == SaveIssueSeverity.Error) return true;
                return false;
            }
        }

        /// <summary>无 Error 即视为可恢复（允许存在 Warning）。</summary>
        public bool IsValid => !HasErrors;

        public List<SaveIssue> Errors => Filter(SaveIssueSeverity.Error);
        public List<SaveIssue> Warnings => Filter(SaveIssueSeverity.Warning);

        List<SaveIssue> Filter(SaveIssueSeverity sev)
        {
            var list = new List<SaveIssue>();
            foreach (var i in Issues) if (i.Severity == sev) list.Add(i);
            return list;
        }

        /// <summary>全部问题的文字消息（向后兼容旧 List&lt;string&gt; 接口）。</summary>
        public List<string> Messages()
        {
            var list = new List<string>(Issues.Count);
            foreach (var i in Issues) list.Add(i.Message);
            return list;
        }
    }

    /// <summary>加载结果：<see cref="Loaded"/> 指示会话是否被实际恢复；带问题分级。</summary>
    public class SaveLoadResult
    {
        public bool Loaded;
        public readonly List<SaveIssue> Issues = new List<SaveIssue>();

        public void Add(SaveIssueSeverity severity, string code, string message)
            => Issues.Add(new SaveIssue(severity, code, message));

        public bool HasErrors
        {
            get
            {
                foreach (var i in Issues) if (i.Severity == SaveIssueSeverity.Error) return true;
                return false;
            }
        }

        public List<SaveIssue> Errors
        {
            get { var l = new List<SaveIssue>(); foreach (var i in Issues) if (i.Severity == SaveIssueSeverity.Error) l.Add(i); return l; }
        }

        public List<SaveIssue> Warnings
        {
            get { var l = new List<SaveIssue>(); foreach (var i in Issues) if (i.Severity == SaveIssueSeverity.Warning) l.Add(i); return l; }
        }
    }
}
