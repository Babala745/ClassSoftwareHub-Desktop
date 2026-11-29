#!/usr/bin/env bash
# 把「我的改动」三方合并到作者的新版本源码里。
#
# 用法：
#   bash tools/apply-my-changes.sh <新版本源码目录> [--package]
#
# 原理（git 三方合并，三个 commit 串成一条线）：
#   base   = 改动前的原始源码（补丁仓库的第一个 commit）
#   theirs = 作者的新版本源码（父是 base）
#   mine   = 我的全部改动（父是 base）
#   => merge(theirs, mine) 时 git 自动找到共同祖先 base，
#      作者没碰过的文件自动合入；双方都改的同一处标出冲突。
#
# 结果留在新目录里：作者的新功能 + 我的改动都在。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PATCH_REPO="${CSH_PATCH_REPO:-$(cd "$SCRIPT_DIR/../.." && pwd)/ClassSoftwareHub-PATCH}"
DOTNET="${DOTNET:-C:/Program Files/dotnet/dotnet.exe}"
INNO="${INNO:-C:/Program Files (x86)/Inno Setup 6/ISCC.exe}"

NEW_DIR="${1:-}"
PACKAGE=0
[ "${2:-}" = "--package" ] && PACKAGE=1

if [ -z "$NEW_DIR" ]; then
    echo "usage: bash apply-my-changes.sh <new-source-dir> [--package]"
    exit 1
fi
if [ ! -f "$NEW_DIR/ClassSoftwareHub.Desktop.csproj" ]; then
    echo "ERROR: $NEW_DIR is not a CSH source tree (no ClassSoftwareHub.Desktop.csproj)"
    exit 1
fi
if [ ! -d "$PATCH_REPO/.git" ]; then
    echo "ERROR: patch repo not found at $PATCH_REPO"
    exit 1
fi

cd "$NEW_DIR"
echo "TARGET  = $NEW_DIR"
echo "PATCH   = $PATCH_REPO"

BASE_COMMIT=$(git -C "$PATCH_REPO" rev-list --max-parents=0 HEAD)
MINE_COMMIT=$(git -C "$PATCH_REPO" rev-parse HEAD)
echo "BASE    = ${BASE_COMMIT:0:8}"
echo "MINE    = ${MINE_COMMIT:0:8}"

# ── 1. 快照作者的新版本 ──
SNAP="$(mktemp -d)"
echo "SNAPSHOT= $SNAP"
tar --exclude='./.git' --exclude='./bin' --exclude='./obj' --exclude='./dist' --exclude='./.workbuddy' -cf - . | tar -C "$SNAP" -xf -

# ── 2. 在新目录里建仓库，HEAD 落到 base ──
if [ ! -d .git ]; then
    git init -q
    git config user.email "csh@local"
    git config user.name "CSH Merge"
fi
git remote remove patch 2>/dev/null || true
git remote add patch "$PATCH_REPO"
git fetch -q patch

# 先把工作区清空（作者的新版已经快照过了），否则 checkout 会被未跟踪文件挡下来
find . -mindepth 1 -maxdepth 1 ! -name '.git' -exec rm -rf {} + 2>/dev/null || true

# 先把工作区清空（作者的新版已经快照过了），否则 checkout 会被未跟踪文件挡下来
find . -mindepth 1 -maxdepth 1 ! -name '.git' -exec rm -rf {} + 2>/dev/null || true

# HEAD 与工作区都变成 base（让 base 成为后续 commit 的祖先）
git checkout -q -B work "$BASE_COMMIT"
git clean -fdq -e '*.user' -e '.vs'

# ── 3. 把作者的新版本放回来，提交成 theirs（父 = base）──
tar -C "$SNAP" -cf - . | tar -xf -
# 别把构建产物提交进来
cat > .git/info/exclude <<'EOF'
bin/
obj/
dist/
*.user
.vs/
.workbuddy/
EOF
git add -A
git commit -q -m "theirs: 作者的新版本源码"
THEIRS_COMMIT=$(git rev-parse HEAD)
echo "THEIRS  = ${THEIRS_COMMIT:0:8}"
echo "base 是 theirs 的祖先: $(git merge-base --is-ancestor "$BASE_COMMIT" "$THEIRS_COMMIT" && echo yes || echo no)"

# ── 4. 三方合并 ──
echo ""
echo "=== MERGING (theirs x mine) ==="
set +e
git merge --no-edit "$MINE_COMMIT"
MERGE_CODE=$?
set -e

echo ""
echo "=== RESULT ==="
git log --oneline -4
echo ""

if [ "$MERGE_CODE" != "0" ]; then
    echo "MERGE: CONFLICTS. Files with markers:"
    git diff --name-only --diff-filter=U | sed 's/^/    /'
    echo ""
    cat <<EOF
每个冲突文件里会看到：

    <<<<<<< HEAD          （作者的新版本）
    =======
    >>>>>>> mine         （我的改动）

处理完每个文件后：
    git add <file>
    git commit -m "resolved"
然后直接编译：
    "$DOTNET" build ClassSoftwareHub-Desktop.sln -c Debug -p:Platform=x64
EOF
    exit 2
fi

echo "MERGE: clean, no conflicts."
echo ""
echo "=== 合并结果（相对作者新版本多出来的 = 我的改动）==="
git diff --name-only "$THEIRS_COMMIT" HEAD | head -50 | sed 's/^/    + /'

# ── 4b. 保险：作者的改动有没有被合并悄悄吃掉？────────────
# git 的 ort 策略有时会把"同一处"的双方改动合成一个看着合理、其实丢了作者内容的版本。
# 这里逐个文件比对：作者版里独有的行，在合并结果里应该还在。
echo ""
echo "=== SANITY: 逐文件核对作者版的内容有没有丢 ==="
LOST=0
while IFS= read -r f; do
    [ -f "$f" ] || continue
    # 只看代码文件；作者版独有的"新增行"（相对 base）
    added=$(git diff "$BASE_COMMIT" "$THEIRS_COMMIT" -- "$f" | grep '^+' | grep -v '^+++' | sed 's/^+//' | sed 's/[[:space:]]*$//' | grep -v '^$' || true)
    [ -z "$added" ] && continue
    miss=0
    while IFS= read -r line; do
        [ -z "$line" ] && continue
        grep -Fqx "$line" "$f" 2>/dev/null || { miss=$((miss+1)); }
    done <<< "$added"
    if [ "$miss" -gt 0 ]; then
        echo "    ! $f : 作者新增的 $miss 行在合并结果里找不到"
        LOST=$((LOST+1))
    fi
done < <(git diff --name-only "$BASE_COMMIT" "$THEIRS_COMMIT")
if [ "$LOST" = "0" ]; then
    echo "    OK  作者在每个文件里新增的行都还在"
else
    echo ""
    echo "    ^^ 这 $LOST 个文件里，作者新增的内容没有全部保留。"
    echo "       多半是双方改了同一处、被 git 自动合并掉了。人工核对一下："
    echo "       git diff $THEIRS_COMMIT HEAD -- <文件>"
fi

# ── 5. 编译 ──
echo ""
echo "=== BUILD ==="
if [ -f ClassSoftwareHub-Desktop.sln ]; then
    "$DOTNET" build ClassSoftwareHub-Desktop.sln -c Debug -p:Platform=x64 --nologo -v:q
else
    "$DOTNET" build ClassSoftwareHub.Desktop.csproj -c Debug -p:Platform=x64 --nologo -v:q
fi
echo "BUILD OK"

# ── 6.（可选）发布 + 打包 ──
if [ "$PACKAGE" = "1" ]; then
    echo ""
    echo "=== PUBLISH ==="
    "$DOTNET" publish ClassSoftwareHub.Desktop.csproj -c Release -p:Platform=x64 --self-contained true -r win-x64 -o dist/app --nologo -v:q
    if [ -f installer/ClassSoftwareHub.iss ] && [ -f "$INNO" ]; then
        echo "=== PACKAGE (Inno) ==="
        "$INNO" installer/ClassSoftwareHub.iss /Q
        PKG="dist/installer/ClassSoftwareHub-Setup-dv1.3.0.exe"
        if [ -f "$PKG" ]; then
            echo "PACKAGE: $(stat -c%s "$PKG") bytes"
            echo "SHA256: $(sha256sum "$PKG" | cut -d' ' -f1)"
        fi
    else
        echo "WARN: installer/ClassSoftwareHub.iss or Inno Setup missing, skipped packaging"
    fi
fi

echo ""
echo "DONE. $NEW_DIR now has the author's new version with your changes merged in."
