# 软件更新后怎么把我的改动装回去

作者发了新版本之后，你只需要做一件事：**下他的新源码 → 跑一个脚本**。

不涉及任何 GitHub 仓库、提交、推送。

---

## 一句话流程

```bash
# 1. 把作者的新源码下载/解压到某个目录，例如：
#    D:\CSH-1.4.0-Source

# 2. 跑合并脚本（在补丁仓库旁边）
bash tools/apply-my-changes.sh "D:/CSH-1.4.0-Source"

# 3. 编译成功就完事了。想直接出安装包就加 --package
bash tools/apply-my-changes.sh "D:/CSH-1.4.0-Source" --package
```

Windows 上用 Git Bash 跑（装了 Git 就有）。

---

## 它是怎么工作的

用 git 做**三方合并**，三个 commit 串成一条线：

```
base   = 改动前的原始源码        （补丁仓库的第一个 commit）
 ├─ theirs = 作者的新版本源码    ← 父是 base
 └─ mine   = 我的全部改动        ← 父是 base
        ↓
   merge(theirs, mine)  →  base 是共同祖先
```

所以：

| 情况 | 结果 |
|---|---|
| 作者没碰过的文件 | **自动合入** |
| 我没碰过、作者改了的文件 | **保留作者的** |
| 双方都改了同一个文件 | git 自动逐行合；同一处冲突才标出来 |

实测过：作者新增文件 + 改了 `SettingsStore.cs` + 改了边条，合并**零冲突**，编译 0 错误。

---

## 关键文件在哪

| 路径 | 作用 |
|---|---|
| `ClassSoftwareHub-PATCH\` | **补丁仓库**（核心资产）。两个 commit：base + mine |
| `tools\apply-my-changes.sh` | 合并脚本 |
| `tools\api-payload\` | API 源码（只重装 API 时用） |
| `tools\apply-local-api.ps1` | 只重装 API 的轻量脚本 |

> ⚠️ **`ClassSoftwareHub-PATCH\` 一定要备份！** 它记录着"基线 + 我的全部改动"的完整差异。
> 丢了就得从头重做。

---

## 遇到冲突怎么办

脚本会明确列出冲突文件。每个冲突文件里有：

```
<<<<<<< HEAD          （作者的新版本）
=======
>>>>>>> mine         （我的改动）
```

处理完每个文件后：

```bash
git add <文件>
git commit -m "resolved"
```

然后直接编译：

```bash
"C:/Program Files/dotnet/dotnet.exe" build ClassSoftwareHub-Desktop.sln -c Debug -p:Platform=x64
```

**冲突通常出现在**：作者也改了 `ToolSidebarWindow.*`（边条）的地方。那几个文件我拆成了 7 个，
作者如果动了边条，多半会在 `ToolSidebarWindow.xaml.cs` 里冲突——这个文件我已经缩到只剩常量和字段，
冲突面很小。

---

## 只想重装 API（更快）

如果作者的新版本没动结构、只是想要 API 功能：

```powershell
powershell.exe -ExecutionPolicy Bypass -NoProfile -File tools\apply-local-api.ps1 -Source "D:\CSH-1.4.0-Source"
```

只拷两个文件 + 插一个钩子，不做合并。缺点是作者的改动和我的改动不能共存于同一份文件里。

---

## 前提

- 需要 **git**（Git Bash 自带）
- 新源码目录里要有 `ClassSoftwareHub.Desktop.csproj`
- 补丁仓库路径默认在 `tools` 的上两级（`ClassSoftwareHub-PATCH`），
  也可以用环境变量指定：
  ```bash
  CSH_PATCH_REPO=/path/to/ClassSoftwareHub-PATCH bash tools/apply-my-changes.sh <dir>
  ```

如果作者大改了工程结构（改了 csproj 名字、换了框架），脚本里的硬编码路径要改一行——
但那种情况下软件本身也要重编，问题不大。
