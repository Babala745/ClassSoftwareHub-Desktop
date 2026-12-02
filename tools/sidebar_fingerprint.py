# -*- coding: utf-8 -*-
"""
ToolSidebarWindow 行为指纹工具（第0步护栏，只读不改产品代码）。
对类里每个成员取「语句骨架」哈希，用于重写前后对比。
key = 方法名(参数类型列表) 或 字段/属性名 —— 不依赖声明顺序，重载用参数区分。
这样 partial 拆分（移动位置/改缩进/分文件）不影响指纹，任何逻辑改动都会变 hash。
用法： python sidebar_fingerprint.py <输出json> <源文件1> [源文件2 ...]
"""
import re, sys, json, hashlib

out = sys.argv[1]
srcs = sys.argv[2:]

decl_re = re.compile(r'^\s{4}(?:public|private|internal|protected)\s')
SKIP = {'private','public','protected','internal','static','readonly','const','new','override',
        'virtual','sealed','extern','volatile','event','partial','async','unsafe','ref','out','in'}

def extract_key(decl):
    # 有参数列表 → 方法/构造：用 名字(参数类型序列)
    m = re.search(r'\b(\w+)\s*\(([^)]*)\)', decl)
    if m:
        name = m.group(1)
        params = m.group(2)
        # 取每个参数的类型部分（去掉参数名和默认值）：粗略但稳定
        types = []
        for p in params.split(','):
            p = p.strip()
            if not p: continue
            p = p.split('=')[0].strip()          # 去默认值
            toks = p.split()
            if len(toks) >= 2: types.append(toks[-2])  # 类型 = 倒数第二个 token（去参数名）
            elif toks: types.append(toks[0])
        return f'{name}({",".join(types)})'
    # 属性/字段
    for pat in [r'\b(\w+)\s*(?:=>)', r'\b(?:struct|class|enum)\s+(\w+)']:
        m = re.search(pat, decl)
        if m: return m.group(1)
    ids = [x for x in re.findall(r'\b[A-Za-z_]\w*\b', decl) if x not in SKIP]
    return ids[-1] if ids else '?'

def normalize(body_lines):
    toks = []
    for l in body_lines:
        s = l.strip()
        if not s or s.startswith('//'): continue
        s = re.sub(r'"(?:[^"\\]|\\.)*"', '"S"', s)
        toks.append(s)
    return re.sub(r'\s+', '', '\n'.join(toks))

members = {}
for src in srcs:
    lines = open(src, encoding='utf-8').read().split('\n')
    cls = next((i for i,l in enumerate(lines) if 'partial class ToolSidebarWindow' in l), None)
    if cls is None: continue
    depth = 0; started = False; close = len(lines)-1
    for k in range(cls, len(lines)):
        depth += lines[k].count('{') - lines[k].count('}')
        if '{' in lines[k]: started = True
        if started and depth == 0 and k > cls: close = k; break
    i = cls + 2
    while i < close:
        if decl_re.match(lines[i]):
            start = i; decl = lines[i].strip(); key = extract_key(decl)
            depth2 = 0; started2 = False; j = i
            while j < close:
                depth2 += lines[j].count('{') - lines[j].count('}')
                if '{' in lines[j]: started2 = True
                if started2 and depth2 <= 0: break
                if not started2 and lines[j].rstrip().endswith(';'): break
                j += 1
            body = lines[start:j+1]
            if key in members:   # 极少数仍冲突，用序号兜底
                n=2
                while f'{key}!{n}' in members: n+=1
                key=f'{key}!{n}'
            members[key] = {'lines': len(body), 'hash': hashlib.sha256(normalize(body).encode()).hexdigest()[:16]}
            i = j + 1
        else:
            i += 1

json.dump(members, open(out,'w',encoding='utf-8'), ensure_ascii=False, indent=1)
print(f'已记录 {len(members)} 个成员指纹 -> {out}')
