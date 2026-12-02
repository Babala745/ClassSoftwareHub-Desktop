# -*- coding: utf-8 -*-
"""
把主文件里指定名字的成员，移动到已存在的 partial 文件的类体内（末尾）。
零逻辑改动：原样搬运成员块。用状态机数括号，正确处理字符串。
用法: python _move.py <目标partial文件名> <名字1> <名字2> ...
"""
import re, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', line_buffering=True)
W = r'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-MERGED'
src = W + r'\Views\ToolSidebarWindow.xaml.cs'
target_file = W + '\\Views\\' + sys.argv[1]
names = set(sys.argv[2:])

def scan_deltas(lines):
    deltas=[]; in_block=False
    for line in lines:
        i=0;n=len(line);delta=0;in_str=in_verb=in_chr=False
        while i<n:
            c=line[i]
            if in_block:
                if c=='*' and i+1<n and line[i+1]=='/': in_block=False;i+=2;continue
                i+=1;continue
            if in_str:
                if c=='\\':i+=2;continue
                if c=='"':in_str=False
                i+=1;continue
            if in_verb:
                if c=='"':
                    if i+1<n and line[i+1]=='"':i+=2;continue
                    in_verb=False
                i+=1;continue
            if in_chr:
                if c=='\\':i+=2;continue
                if c=="'":in_chr=False
                i+=1;continue
            if c=='/' and i+1<n and line[i+1]=='/':break
            if c=='/' and i+1<n and line[i+1]=='*':in_block=True;i+=2;continue
            if c=='@' and i+1<n and line[i+1]=='"':in_verb=True;i+=2;continue
            if c=='$' and i+1<n and line[i+1]=='"':in_str=True;i+=2;continue
            if c=='"':in_str=True;i+=1;continue
            if c=="'":in_chr=True;i+=1;continue
            if c=='{':delta+=1
            elif c=='}':delta-=1
            i+=1
        deltas.append(delta)
    return deltas

def extract_name(decl):
    m=re.search(r'\b(\w+)\s*\(',decl)
    if m and '=' not in decl.split('(')[0]: return m.group(1)
    for pat in [r'\b(\w+)\s*(?:=>)',r'\b(?:struct|class|enum)\s+(\w+)']:
        m=re.search(pat,decl)
        if m:return m.group(1)
    SKIP={'private','public','protected','internal','static','readonly','const','new','override','virtual','sealed','extern','volatile','event','partial','async','unsafe','ref','out','in'}
    ids=[x for x in re.findall(r'\b[A-Za-z_]\w*\b',decl) if x not in SKIP]
    return ids[-1] if ids else '?'

lines = open(src, encoding='utf-8').read().split('\n')
deltas = scan_deltas(lines)
cls = next(i for i,l in enumerate(lines) if 'partial class ToolSidebarWindow' in l)
open_line = cls+1
depth=0;started=False;close=len(lines)-1
for k in range(open_line,len(lines)):
    depth+=deltas[k]
    if '{' in lines[k]:started=True
    if started and depth==0 and k>open_line: close=k;break
decl_re=re.compile(r'^\s{4}(?:public|private|internal|protected)\s')

# 找要移动的成员块
moves=[]; delete=set(); i=open_line+1
while i<close:
    if decl_re.match(lines[i]):
        st=i; attr=i
        while attr-1>cls and lines[attr-1].strip().startswith('['): attr-=1
        d2=0;s2=False;j=i
        while j<close:
            d2+=deltas[j]
            if '{' in lines[j]:s2=True
            if s2 and d2<=0:break
            if not s2 and lines[j].rstrip().endswith(';'):break
            j+=1
        nm=extract_name(lines[st].strip())
        if nm in names:
            moves.append((nm, lines[attr:j+1]))
            for ln in range(attr,j+1): delete.add(ln)
            if j+1<len(lines) and lines[j+1].strip()=='' and j+1<close: delete.add(j+1)
        i=j+1
    else:i+=1

print('找到并移动:', [m[0] for m in moves])
if len(moves)!=len(names):
    print('⚠️ 未找到:', names-set(m[0] for m in moves))

# 从主文件删除
kept=[lines[i] for i in range(len(lines)) if i not in delete]
open(src,'w',encoding='utf-8').write('\n'.join(kept))

# 追加到目标文件：找目标文件的最后一个 }（类结束），插在它前面
tlines = open(target_file, encoding='utf-8').read().split('\n')
# 最后一个非空行应为 '}'
last = max(k for k,l in enumerate(tlines) if l.strip()=='}')
insert = []
for nm, blk in moves:
    insert.extend(blk)
    insert.append('')
tlines[last:last] = insert
open(target_file,'w',encoding='utf-8').write('\n'.join(tlines))
print(f'主文件 {len(lines)} -> {len(kept)} 行; 目标 {sys.argv[1]} 追加 {len(moves)} 成员')
