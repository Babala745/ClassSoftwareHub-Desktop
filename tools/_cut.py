# -*- coding: utf-8 -*-
"""
按 _plan.json 把指定分类的成员从主文件搬到新 partial 文件（原样搬运，零改动）。
用法: python _cut.py <category>
"""
import re, sys, io, json
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', line_buffering=True)
W = r'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-MERGED'
cat = sys.argv[1]
src = W + r'\Views\ToolSidebarWindow.xaml.cs'
lines = open(src, encoding='utf-8').read().split('\n')

plan = json.load(open(W + r'\tools\_plan.json', encoding='utf-8'))
targets = [m for m in plan if m['cat'] == cat]
if not targets:
    print('无此分类成员'); sys.exit(1)
targets.sort(key=lambda m: m['attr_start'])

# 头部：类声明前的所有行（using + namespace + 空行），以及类声明行 + { 行
cls = next(i for i,l in enumerate(lines) if 'partial class ToolSidebarWindow' in l)
header = lines[:cls+1]           # 到 'public sealed partial class ...' 行
open_brace_line = cls + 1        # '{' 行
assert lines[open_brace_line].strip() == '{'

# 提取每个目标成员块（attr_start..end），并记录要从主文件删除的行号集合
blocks = []
delete_lines = set()
for m in targets:
    blk = lines[m['attr_start']:m['end']+1]
    blocks.append(blk)
    for ln in range(m['attr_start'], m['end']+1):
        delete_lines.add(ln)
    # 连同成员后紧跟的一个空行也删（避免一堆空行）
    nxt = m['end']+1
    if nxt < len(lines) and lines[nxt].strip()=='':
        delete_lines.add(nxt)

# 生成新文件名
file_map = {
 'Flyouts':'ToolSidebarWindow.Flyouts.cs',
 'Drag':'ToolSidebarWindow.Drag.cs',
 'Animator':'ToolSidebarWindow.Animator.cs',
 'ToolBuilder':'ToolSidebarWindow.ToolBuilder.cs',
 'Geometry':'ToolSidebarWindow.Geometry.cs',
 'Pool':'ToolSidebarWindow.Pool.cs',
}
new_file = W + '\\Views\\' + file_map[cat]

# 新文件内容：header 里取 using + namespace（到 namespace 行），再拼类壳 + 成员块
ns_line = next(i for i,l in enumerate(header) if l.startswith('namespace '))
using_ns = header[:ns_line+1]   # using... + namespace ...;
body = []
for blk in blocks:
    body.extend(blk)
    body.append('')             # 块间空行

new_content = []
new_content.extend(using_ns)
new_content.append('')
new_content.append('public sealed partial class ToolSidebarWindow : Window')
new_content.append('{')
new_content.extend(body)
# 去掉末尾多余空行再加 }
while new_content and new_content[-1]=='': new_content.pop()
new_content.append('}')
open(new_file,'w',encoding='utf-8').write('\n'.join(new_content))
print(f'新文件 {new_file}: {len(new_content)} 行')

# 从主文件删除这些行
kept = [lines[i] for i in range(len(lines)) if i not in delete_lines]
open(src,'w',encoding='utf-8').write('\n'.join(kept))
print(f'主文件行数: {len(lines)} -> {len(kept)}（删除 {len(delete_lines)} 行, {len(targets)} 成员）')
