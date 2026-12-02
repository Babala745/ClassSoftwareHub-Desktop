# -*- coding: utf-8 -*-
"""
稳健的 C# 成员切割计划：用状态机扫描括号，正确处理字符串/字符/注释，避免插值字符串里的 {} 干扰。
输出 _plan.json（基于当前主文件行号）。
"""
import re, sys, io, json
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', line_buffering=True)
W = r'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-MERGED'
src = W + r'\Views\ToolSidebarWindow.xaml.cs'
lines = open(src, encoding='utf-8').read().split('\n')
# 合并处理：把每行按字符扫描，统计"有效"大括号深度
# 先构造一个按字符的扫描，返回每行结束时的 net brace delta 和是否遇到行尾时仍在字符串中

def scan_deltas(lines):
    """返回每行的净 { 数（忽略字符串/字符/注释中的括号）。"""
    deltas = []
    in_block_comment = False
    for line in lines:
        i = 0; n = len(line); delta = 0
        in_str = False      # 普通字符串
        in_verbatim = False # @"..." 逐字
        in_char = False
        while i < n:
            c = line[i]
            if in_block_comment:
                if c == '*' and i+1 < n and line[i+1] == '/':
                    in_block_comment = False; i += 2; continue
                i += 1; continue
            if in_str:
                if c == '\\': i += 2; continue
                if c == '"': in_str = False
                i += 1; continue
            if in_verbatim:
                if c == '"':
                    if i+1 < n and line[i+1] == '"': i += 2; continue
                    in_verbatim = False
                i += 1; continue
            if in_char:
                if c == '\\': i += 2; continue
                if c == "'": in_char = False
                i += 1; continue
            # 普通状态
            if c == '/' and i+1 < n and line[i+1] == '/':
                break  # 行注释到行尾
            if c == '/' and i+1 < n and line[i+1] == '*':
                in_block_comment = True; i += 2; continue
            if c == '@' and i+1 < n and line[i+1] == '"':
                in_verbatim = True; i += 2; continue
            if c == '$' and i+1 < n and line[i+1] == '"':
                in_str = True; i += 2; continue
            if c == '"': in_str = True; i += 1; continue
            if c == "'": in_char = True; i += 1; continue
            if c == '{': delta += 1
            elif c == '}': delta -= 1
            i += 1
        deltas.append(delta)
    return deltas

deltas = scan_deltas(lines)

cls = next(i for i,l in enumerate(lines) if 'partial class ToolSidebarWindow' in l)
# 找类体 open brace 行 = cls+1
open_line = cls + 1
depth = 0; started = False; close = len(lines)-1
for k in range(open_line, len(lines)):
    depth += deltas[k]
    if '{' in lines[k]: started = True
    if started and depth == 0 and k > open_line:
        close = k; break

decl_re = re.compile(r'^\s{4}(?:public|private|internal|protected)\s')
SKIP={'private','public','protected','internal','static','readonly','const','new','override','virtual','sealed','extern','volatile','event','partial','async','unsafe','ref','out','in'}
def name_of(decl):
    m=re.search(r'\b(\w+)\s*\(',decl)
    if m and '=' not in decl.split('(')[0]: return m.group(1)
    for pat in [r'\b(\w+)\s*(?:=>)',r'\b(?:struct|class|enum)\s+(\w+)']:
        m=re.search(pat,decl)
        if m:return m.group(1)
    ids=[x for x in re.findall(r'\b[A-Za-z_]\w*\b',decl) if x not in SKIP]
    return ids[-1] if ids else '?'

members=[]; i=open_line+1
while i<close:
    if decl_re.match(lines[i]):
        st=i; attr_start=i
        while attr_start-1>cls and lines[attr_start-1].strip().startswith('['): attr_start-=1
        d2=0;s2=False;j=i
        while j<close:
            d2+=deltas[j]
            if '{' in lines[j]: s2=True
            if s2 and d2<=0: break
            # 表达式体/单行成员：无 { 且行尾 ;
            if not s2 and lines[j].rstrip().endswith(';'): break
            j+=1
        decl=lines[st].strip()
        members.append({'attr_start':attr_start,'start':st,'end':j,'name':name_of(decl),'decl':decl})
        i=j+1
    else:i+=1

# 校验：每个成员块有效括号平衡
bad=[]
for m in members:
    d=sum(deltas[m['attr_start']:m['end']+1])
    if d!=0: bad.append((m['name'],m['attr_start']+1,m['end']+1,d))
if bad:
    print('❌ 仍有不平衡成员:',bad)
else:
    print('✅ 全部成员括号平衡')

def is_field_or_type(decl,name):
    if 'extern' in decl: return True
    if re.search(r'\b(struct|class|enum)\b',decl): return True
    if 'const' in decl.split('(')[0]: return True
    if '=>' not in decl and '(' not in decl and ('=' in decl or decl.rstrip().endswith(';')): return True
    if name=='ToolSidebarWindow': return True
    return False
def classify_method(name, decl):
    n=name.lower()
    if any(k in n for k in ['flyout','logout','confirmplacement']): return 'Flyouts'
    if any(k in n for k in ['pointer','drag','logsource','ismousepointer','docktonearest']): return 'Drag'
    if any(k in n for k in ['build','modulebutton','pinnedbutton','loadpinnedicon','tool_click','openmodulewindow','togglevolume','togglebrightness','labelof','rebuildmodule','appiconimage','visiblefooter','pinnedapp','showpinnederror','softwaretile','softwarebar','topsoftware']): return 'ToolBuilder'
    if any(k in n for k in ['expand','collapse','fade','opacity','tween','slide','play','reassert','finishcollapse','present','holdopaque','applypanelbrush','touch','resetpanel']): return 'Animator'
    if any(k in n for k in ['rectof','is_edgepresent','anchorinstance','syncinstances','desirededges','showsidebar','hidesidebar','closeforexit','applysetting','applycollapsedgap','applyheightratio','applymodules','applyfooter']): return 'Pool'
    if any(k in n for k in ['layout','size','position','dpi','scale','edge','footer','roundregion','measure','planned','windowrect','offset','height','moveToedge','configure','partner','accentcolor','pinnedabove','columns','isflat','isd','isfree','compact','cell','toolbutton','toolicon','toollabel','toolgap','flat']): return 'Geometry'
    return None
for m in members:
    if is_field_or_type(m['decl'],m['name']): m['cat']='Main'
    else:
        c=classify_method(m['name'],m['decl']); m['cat']=c if c else 'Main'
from collections import Counter
print('分类:',dict(Counter(m['cat'] for m in members)))
json.dump([{'cat':m['cat'],'attr_start':m['attr_start'],'end':m['end'],'name':m['name']} for m in members], open(W+r'\tools\_plan.json','w',encoding='utf-8'),ensure_ascii=False)
print('已写 _plan.json, 成员数:', len(members))
