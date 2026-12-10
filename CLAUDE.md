# CLAUDE.md — 蚀日血契：蚀日 Symbiosis of Ash: Eclipse

9:16 竖屏 **越肩掩体射击 ARPG**，战斗对标《胜利女神：妮姬》（NIKKE）。当前工程版本 **Unity 6000.6.12f1**（见 `ProjectSettings/ProjectVersion.txt`），C# 语言版本锁定 **9.0**。
与 Google Antigravity 协同开发：Claude 负责核心系统架构、战斗状态机（Aiming/Cover）、Burst 连携、掩体耐久、准星偏转、后坐力/弹簧阻尼参数、数值/规则代码、事件结构；Antigravity 负责场景、资产管线、表现层与联调。

> 旧的「2.5D 哥特横向立绘 / 共生融合战斗核心 / 朝右横向射击」设定已整体退役，一律以 `docs/GDD.md` 与 `docs/ARCHITECTURE.md` 的新规范为准。养成 meta 系统（编制 2+3 / 结缘 / 投喂 / 放归 / 器官吞噬 / 异变阶位 / 存档 / 波次结算）当前阶段沿用现有底盘不动。

- 设计总纲：`docs/GDD.md`
- 完整架构说明：`docs/ARCHITECTURE.md`（改动架构前先读）
- 用户用中文沟通，回复用中文。

## 架构红线（必须遵守）

1. **`Assets/_Project/Scripts/Core` 是纯 C#**：`SOA.Core.asmdef` 设置了 `noEngineReferences: true`，禁止 `using UnityEngine` / `UnityEditor`。所有玩法规则、数值、状态机、AI 打分只写在 Core。
2. **Runtime 只做三件事**：读输入、做空间查询（距离、射线、敌人计数）并填进 Core、把 Core 的结果表现出来。不在 MonoBehaviour 里写规则判断或硬编码数值。
   - 运行时动态创建材质一律用 `ShaderLibrary.Lit / Unlit / Sprite`（来自 `Data/RenderingShaders.asset`），**不要用 `Shader.Find`**：没被引用的 Shader 打包时会被剔除，真机上显示成粉色。
3. **角色外观只走 `IActorView`**：默认实现 `BillboardSpriteView`（**越肩背身纯透明底立绘** + 程序化动效；掩体与地面阴影由引擎运行时生成，不写进立绘），以后接 Spine 就另写一个实现，Actor 和 Core 都不用改。朝向由准星安全扇形偏转驱动（`Core/Combat/Aim`），**不做横向翻转**。
4. **统一入口**：Runtime 脚本之间不互相持有规则状态，一律通过 `GameBootstrap.Session`（`GameSession`）访问。战斗状态切换走 `GameSession.Stance`（Aiming/Cover，一键全队蹲伏）、掩体承伤走 `GameSession.Cover`、爆裂连携走 `GameSession.Burst`（Burst I/II/III → Full Burst）。养成相关入口（`ExecuteCompanionSkill` / `DevourOrgan` 等）沿用。旧 `GameSession.Fusion` 共生融合在阶段 B 退役，由 Burst 替代。
5. **数据驱动**：伙伴、招式、食物、食谱、器官、编制规则都在 `Assets/StreamingAssets/Config/*.json`。新增内容只改 JSON；新增一种 AI 输入信号，就在 `ContextKey` 加枚举，并在 `CompanionAgent.Fill()` 填值。JSON 字段用 camelCase，枚举写字符串。
   - **图片资产 ↔ 配置 id** 只在 `art.json` 维护（key、概念图路径、裁切）；**显示名**只在各配置的 `nameZh` / `nameEn`；**`id` 一旦进了存档就不能改**，改名只改显示名。改 art.json 后在 Unity 里点 SOA → Rebuild Concept Art Registry。
6. **事件解耦**：剧情、演出、音效订阅 `EventBus` 事件（`Core/Common/GameEvents.cs`），不改战斗代码。
7. **GDD 硬约束**：战斗为 9:16 越肩纵深 **Aiming / Cover** 双态 + **Burst I/II/III → Full Burst** 连携；弹道 / 重击 / 冲击波斜向远景（非横向侧射）；全队一键蹲伏切 Cover、掩体血条承伤、碎裂失保护；角色聚焦单武器（烬=战损突击步枪、泣环=紫电荆棘环刃、铁证=熔渣动力战锤）；角色自动开火 + 玩家手动 Burst/蹲伏（Utility AI 降级）。养成底盘（随行 2 + 驻守 3、异变阶位 I~V、不用捕捉概率 / 等级经验条）本阶段沿用。`ConfigDatabase.Validate()` 会检查其中一部分（含 `combat` 段范围）。
8. **C# 9 兼容**：不用 file-scoped namespace、record、global using 等 C# 10+ 特性（保持与 Unity 2022.3 / Unity 6 都兼容）。
9. **文件删除**：不要直接删除用户的文件，要删的移进 `_to_delete/`（已被 .gitignore 忽略），让用户自己确认后删除。

## 项目 Skill

- `.claude/skills/soa-25d-combat-art/`（文件夹名为历史遗留）：立绘出图与去底入库、art.json 部位绑定与切层、**越肩背身纵深朝向与准星偏转**、后坐力挫动 + 多部位弹簧阻尼动效、竖屏 9:16 战斗 HUD（蹲伏键 / 掩体血条 / Burst 连携槽 / 弱点 / 飘字）规范。新增角色/怪物立绘或改 HUD 前先读它的 `SKILL.md`。

## 验证命令

改动 Core 或任何 JSON 配置后必须运行，全部通过才算完成：

```bash
dotnet run --project tools/CoreTests -c Release
```

- 返回码 0 = 全部通过；非 0 = 有失败。运行器是 NUnitLite，NUnit 3.14.0 的 DLL 放在 `tools/CoreTests/lib/`（来源与哈希见该目录 README），**restore 不需要联网**，只需要 .NET 8 SDK。
- 只跑某个测试类：`dotnet run --project tools/CoreTests -c Release -- --where "class == SOA.Tests.UtilityAITests"`。
- CoreTests 已经不是 `dotnet test` 项目，不要再用 `dotnet test`。
- 测试源码在 `Assets/_Project/Tests/EditMode/`，与 Unity Test Runner 共用；测试直接读取真实的 `StreamingAssets/Config`，所以配置表也会被校验。
- 新增规则必须补测试。
- Unity 内：Window → General → Test Runner → EditMode → Run All。

### 仿 Unity 编译检查（改了任何 `Assets/_Project/Scripts` 下的 C# 都要跑）

```bash
dotnet run --project tools/UnityCompileCheck -c Release
```

- 按 asmdef 分组用 Roslyn 编译：SOA.Core（不准引用 Unity）→ SOA.Runtime（编辑器宏、真机宏各编一次）→ SOA.Editor。返回码 0 = 无错误；CI 在自动合并前也跑它。
- Unity API 来自 `tools/UnityCompileCheck/Stubs/unity-api.txt`（从 Unity 编出的 `Library/ScriptAssemblies/SOA.*.dll` 元数据生成，签名都是 Unity 6 真实存在的）+ `unity-api.manual.txt`（手补）。
- 输出“缺存根”提示 = 新代码用到了存根里还没有的 Unity API：确认 API 真实存在后，把签名补一行进 `unity-api.manual.txt`（格式见文件头）。**Unity 成员名拼错也只会显示成“缺存根”**，所以看到提示要逐条核对，不能当没看见。
- 有新的编译产物时可重新生成：`dotnet run --project tools/UnityCompileCheck -c Release -- --gen <SOA.Runtime.dll> <SOA.Editor.dll> <SOA.Core.dll>`。

## 目录速览

```
Assets/_Project/Scripts/Core/      纯 C# 规则层（Data / Roster / Bonding / Combat/Stance / Combat/Cover / Combat/Aim / Combat/Burst / Combat/Feel / Combat/Damage / Combat/Encounter / Combat/UtilityAI[降级]；Combat/Fusion 已于阶段B 删除）
Assets/_Project/Scripts/Runtime/   MonoBehaviour 表现层（Bootstrap / Input / Camera / Actors / Combat / UI）
Assets/_Project/Scripts/Editor/    菜单 SOA → Build Combat Sandbox
Assets/_Project/Tests/EditMode/    NUnit 测试
Assets/StreamingAssets/Config/     rules / companions / skills / diets / organs / encounters / art .json
Assets/_Project/Art/Concept/       概念设定图（参考 + 开发包占位；正式包由 StripConceptArtOnRelease 剔除）
Assets/_Project/Art/Sprites/Characters/  游戏内去底立绘（正式资源）：art.json 的 sprite + rig 字段引用
tools/CoreTests/                   Unity 外跑测试的 NUnitLite 控制台程序
docs/                              GDD.md、ARCHITECTURE.md
```

## Git

- **新建 Assets 下的文件或文件夹必须同时提交 `.meta`**。云端会话跑不了 Unity，要自己写：脚本 / 普通文件用 `fileFormatVersion: 2` + `guid: <32 位十六进制，python -c "import uuid;print(uuid.uuid4().hex)">`；文件夹再加 `folderAsset: yes`；StreamingAssets 里的 JSON 加 `DefaultImporter` 段（参照同目录已有的 .meta）。`MetaFilesTests` 会检查缺失、孤儿和重复 GUID。

- 主分支 `main`。Unity 首次打开后生成的 `.meta` 文件必须提交（`Assets/` 下每个文件和文件夹都要有）；`Library/`、`Temp/`、`Logs/`、`UserSettings/` 已被忽略。
- 代码中标注 `TODO(Antigravity)` 的是交给 Antigravity 的表现层任务。

## CI 与自动合并

- 通往 `main` 只有一条路径：**PR → `.github/workflows/auto-merge.yml`**。目标分支为 `main` 的 PR 触发；先跑 `dotnet run --project tools/CoreTests --configuration Release` 和 `dotnet run --project tools/UnityCompileCheck --configuration Release`（仿 Unity 编译），都通过后用内置 `GITHUB_TOKEN` 执行 `gh pr review --approve` 和 `gh pr merge --auto --squash`（仓库未开启 Allow auto-merge 时回退为直接 squash 合并）。只对本仓库分支的 PR 生效，fork PR 不自动合并。
- **约定**：每次完成任务、本地 CoreTests 通过后，把提交推到工作分支（`claude/**` 等），然后开 PR 触发流水线。本地或有完整权限时用 `gh pr create --fill`；受限的云端会话改用 `gh api repos/{owner}/{repo}/pulls`，两者等价。
- 已删除 `direct-sync-main.yml`（推 `claude/**` 分支直接合并进 main 的旧路径）：它绕过 PR 和分支保护，还会和 PR 路径抢着写 main。**现在只推分支不会进 main，必须开 PR。** `WorkflowTests` 会检查它没有被加回来。
- ⚠️ 自动合并在测试通过时**不经人工审查**。若需要强制人工 review，请在仓库 Branch protection 另行配置。

## 本地沙盒（Cowork）注意事项

- 沙盒不允许 `git push`；提交后由用户在 Windows 终端 push，或交给云端会话推分支并开 PR。
- 沙盒里 git 需要用户授权删除权限才能清理 `.lock` 文件。用户本地仓库（D:\\蚀日血契Symbiosis of Ash）的 `.git/config` 已设 `maintenance.auto=false`、`gc.auto=0`、`core.trustctime=false`、`core.checkStat=minimal`，减少锁文件残留和状态误报。
- git 命令带 `-c safe.directory="$PWD"`，不要用 `safe.directory='*'`。
- 换行符由 `.gitattributes` 统一为 LF；只改了换行符的文件不应出现在提交里。
