# 放进仓库的 NUnit 3.14.0

`tools/CoreTests` 直接引用这里的 DLL，不走 NuGet，所以 restore 不需要联网。

| 文件 | 来源 | 包内路径 | SHA-256 |
|---|---|---|---|
| `nunit.framework.dll` | https://github.com/nunit/nunit/releases/download/v3.14.0/NUnit.3.14.0.nupkg | `lib/netstandard2.0/` | `d0332e30ba73e560288eadbefdf0f494ece6731e07cd85367585291a6837d834` |
| `nunitlite.dll` | https://github.com/nunit/nunit/releases/download/v3.14.0/NUnitLite.3.14.0.nupkg | `lib/net6.0/` | `cbb06e2fe1fdaf6a5e0db4116acc22db1f6ae0b4906a6eb023a8e25b00edcd56` |

两个 nupkg 文件本身的 SHA-256：

- `NUnit.3.14.0.nupkg`：`c15f27b0a5d79a3cbb8f65d8ef5095901a72e7de401796503c2ff35a07c10db2`
- `NUnitLite.3.14.0.nupkg`：`099563830e37ba1a0a774ae964a416969993e2dd2ce838f20eb3c95af03b800b`

许可证：MIT，原文见 `NUnit-LICENSE.txt`、`NUnit-NOTICES.txt`。

## 版本对齐

Unity Test Framework 内置的也是 NUnit 3.x，`Assets/_Project/Tests/EditMode` 里的测试在两边用同一套 API。升级时，用同一个 Release 的两个包替换这两个 DLL，并更新上表的哈希。

## 校验

```bash
sha256sum tools/CoreTests/lib/*.dll
```
