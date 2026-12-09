# CLAUDE.md — 蚀日血契 Symbiosis of Ash

9:16 竖屏开放世界 × 异变伙伴协同与血肉融合 ARPG。当前工程版本 **Unity 6000.6.12f1**（见 `ProjectSettings/ProjectVersion.txt`），C# 语言版本锁定 **9.0**。
与 Google Antigravity 协同开发：Claude 负责核心系统架构、Utility AI、状态机、数值/规则代码、事件与剧情脚本结构；Antigravity 负责场景、资产管线、表现层与联调。

- 设计总纲：`docs/GDD.md`
- 完整架构说明：`docs/ARCHITECTURE.md`（改动架构前先读）
- 用户用中文沟通，回复用中文。

## 架构红线（必须遵守）

1. **`Assets/_Project/Scripts/Core` 是纯 C#**：`SOA.Core.asmdef` 设置了 `noEngineReferences: true`，禁止 `using UnityEngine` / `UnityEditor`。所有玩法规则、数值、状态机、AI 打分只写在 Core。
2. **Runtime 只做三件事**：读输入、做空间查询（距离、射线、敌人计数）并填进 Core、把 Core 的结果表现出来。不在 MonoBehaviour 里写规则判断或硬编码数值。
   - 运行时动态创建材质一律用 `ShaderLibrary.Lit / Unlit / Sprite`（来自 `Data/RenderingShaders.asset`），**不要用 `Shader.Find`**：没被引用的 Shader 打包时会被剔除，真机上显示成粉色。
3. **角色外观只走 `IActorView`**（`Initialize / SetMoveVelocity / TriggerAttack / TriggerHit / SetFacing`）：默认实现 `BillboardSpriteView`（2.5D 立绘蒙皮 + 头手脚程序化动效），以后接 Spine 就另写一个实现，Actor 和 Core 都不用改。
4. **统一入口**：Runtime 脚本之间不互相持有规则状态，一律通过 `GameBootstrap.Session`（`GameSession`）访问。伙伴出招走 `GameSession.ExecuteCompanionSkill`，主角受伤走 `GameSession.DamagePlayer`，吞噬器官走 `GameSession.DevourOrgan`。
5. **数据驱动**：伙伴、招式、食物、食谱、器官、编制规则都在 `Assets/StreamingAssets/Config/*.json`。新增内容只改 JSON；新增一种 AI 输入信号，就在 `ContextKey` 加枚举，并在 `CompanionAgent.Fill()` 填值。JSON 字段用 camelCase，枚举写字符串。
   - **图片资产 ↔ 配置 id** 只在 `art.json` 维护（key、概念图路径、裁切）；**显示名**只在各配置的 `nameZh` / `nameEn`；**`id` 一旦进了存档就不能改**，改名只改显示名。改 art.json 后在 Unity 里点 SOA → Rebuild Concept Art Registry。
6. **事件解耦**：剧情、演出、音效订阅 `EventBus` 事件（`Core/Common/GameEvents.cs`），不改战斗代码。
7. **GDD 硬约束**：随行 1 主角 + 最多 2 伙伴；总持有上限 5（随行 2 + 驻守 3）；每只伙伴 2~4 个自动招式；招式分初生、成熟、灾厄三段；不用捕捉概率；不用等级经验条（改用异变阶位 I~V + 基因稳定度）。`ConfigDatabase.Validate()` 会检查其中一部分。
8. **C# 9 兼容**：不用 file-scoped namespace、record、global using 等 C# 10+ 特性（保持与 Unity 2022.3 / Unity 6 都兼容）。
9. **文件删除**：不要直接删除用户的文件，要删的移进 `_to_delete/`（已被 .gitignore 忽略），让用户自己确认后删除。

## 项目 Skill

- `.claude/skills/soa-25d-combat-art/`：立绘出图与去底入库、art.json 部位绑定、2.5D 朝向与头/手/脚程序化动效、竖屏 9:16 战斗 HUD 规范。新增角色/怪物立绘或改 HUD 前先读它的 `SKILL.md`。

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

## 目录速览

```
Assets/_Project/Scripts/Core/      纯 C# 规则层（Data / Roster / Bonding / Combat/UtilityAI / Combat/Fusion / Combat/Damage）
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

- 通往 `main` 只有一条路径：**PR → `.github/workflows/auto-merge.yml`**。目标分支为 `main` 的 PR 触发；先跑 `dotnet run --project tools/CoreTests --configuration Release`，全绿后用内置 `GITHUB_TOKEN` 执行 `gh pr review --approve` 和 `gh pr merge --auto --squash`（仓库未开启 Allow auto-merge 时回退为直接 squash 合并）。只对本仓库分支的 PR 生效，fork PR 不自动合并。
- **约定**：每次完成任务、本地 CoreTests 通过后，把提交推到工作分支（`claude/**` 等），然后开 PR 触发流水线。本地或有完整权限时用 `gh pr create --fill`；受限的云端会话改用 `gh api repos/{owner}/{repo}/pulls`，两者等价。
- 已删除 `direct-sync-main.yml`（推 `claude/**` 分支直接合并进 main 的旧路径）：它绕过 PR 和分支保护，还会和 PR 路径抢着写 main。**现在只推分支不会进 main，必须开 PR。** `WorkflowTests` 会检查它没有被加回来。
- ⚠️ 自动合并在测试通过时**不经人工审查**。若需要强制人工 review，请在仓库 Branch protection 另行配置。

## 本地沙盒（Cowork）注意事项

- 沙盒不允许 `git push`；提交后由用户在 Windows 终端 push，或交给云端会话推分支并开 PR。
- 沙盒里 git 需要用户授权删除权限才能清理 `.lock` 文件。用户本地仓库（D:\\蚀日血契Symbiosis of Ash）的 `.git/config` 已设 `maintenance.auto=false`、`gc.auto=0`、`core.trustctime=false`、`core.checkStat=minimal`，减少锁文件残留和状态误报。
- git 命令带 `-c safe.directory="$PWD"`，不要用 `safe.directory='*'`。
- 换行符由 `.gitattributes` 统一为 LF；只改了换行符的文件不应出现在提交里。
