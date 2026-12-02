# -*- coding: utf-8 -*-
import re, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', line_buffering=True)
W = r'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-MERGED'
lines = open(W + r'\Views\ToolSidebarWindow.xaml.cs', encoding='utf-8').read().split('\n')
cls = next(i for i,l in enumerate(lines) if 'partial class ToolSidebarWindow' in l)
depth=0;started=False;close=len(lines)-1
for k in range(cls,len(lines)):
    depth+=lines[k].count('{')-lines[k].count('}')
    if '{' in lines[k]:started=True
    if started and depth==0 and k>cls: close=k;break
decl_re=re.compile(r'^\s{4}(?:public|private|internal|protected)\s')
SKIP={'private','public','protected','internal','static','readonly','const','new','override','virtual','sealed','extern','volatile','event','partial','async','unsafe','ref','out','in'}
def name_of(decl):
    m=re.search(r'\b(\w+)\s*\(',decl)
    if m and '=' not in decl.split('(')[0]: return m.group(1)
    for pat in [r'\b(\w+)\s*(?:=>)',r'\b(?:struct|class|enum)\s+(\w+)']:
        m=re.search(pat,decl)
        if m:return m.group(1)
    ids=[x for x in re.findall(r'\b[A-Za-z_]\w*\b',decl) if x not in SKIP]
    return ids[-1] if ids else '?'

members=[]; i=cls+2
while i<close:
    if decl_re.match(lines[i]):
        st=i; attr_start=i
        while attr_start-1>cls and lines[attr_start-1].strip().startswith('['): attr_start-=1
        d2=0;s2=False;j=i
        while j<close:
            d2+=lines[j].count('{')-lines[j].count('}')
            if '{' in lines[j]:s2=True
            if s2 and d2<=0:break
            if not s2 and lines[j].rstrip().endswith(';'):break
            j+=1
        decl=lines[st].strip()
        members.append({'attr_start':attr_start,'start':st,'end':j,'name':name_of(decl),'decl':decl})
        i=j+1
    else:i+=1

def is_field_or_type(decl,name):
    if 'extern' in decl: return True
    if re.search(r'\b(struct|class|enum)\b',decl): return True
    if 'const' in decl.split('(')[0]: return True
    # 字段：有 = 且（行尾 ; 或 类型后直接名字;），且不是属性(=>)
    if '=>' not in decl and ('=' in decl or decl.rstrip().endswith(';')) and '(' not in decl: return True
    if name=='ToolSidebarWindow': return True   # 构造函数
    return False

def classify_method(name, decl):
    n=name.lower()
    if any(k in n for k in ['flyout','logout','confirmplacement']): return 'Flyouts'
    if any(k in n for k in ['pointer','drag','logsource','ismousepointer','docktonearest']): return 'Drag'
    if any(k in n for k in ['build','modulebutton','pinnedbutton','loadpinnedicon','tool_click','openmodulewindow','togglevolume','togglebrightness','labelof','rebuildmodule','appiconimage','visiblefooter','pinnedapp','showpinnederror','softwaretile','softwarebar','topsoftware']): return 'ToolBuilder'
    if any(k in n for k in ['expand','collapse','fade','opacity','tween','slide','play','reassert','finishcollapse','present','holdopaque','applypanelbrush','touch','resetpanel']): return 'Animator'
    if any(k in n for k in ['rectof','is_edgepresent','anchorinstance','syncinstances','desirededges','showsidebar','hidesidebar','closeforexit','applysetting','applycollapsedgap','applyheightratio','applymodules','applyfooter']): return 'Pool'
    if any(k in n for k in ['layout','size','position','dpi','scale','edge','footer','roundregion','measure','planned','windowrect','offset','height','appearance','moveToedge','configure','partner','accentcolor','pinnedabove','columns','isflat','isd','isfree','compact','cell','toolbutton','toolicon','toollabel','toolgap','flat']): return 'Geometry'
    return None

for m in members:
    if is_field_or_type(m['decl'],m['name']): m['cat']='Main'
    else:
        c=classify_method(m['name'],m['decl'])
        m['cat']=c if c else 'Main'

from collections import Counter
c=Counter(m['cat'] for m in members)
print('分类:',dict(c))
# 领空检查：每个 cat 覆盖的行
for cat in ['Pool','Geometry','Animator','ToolBuilder','Flyouts','Drag','Main']:
    ms=[m for m in members if m['cat']==cat]
    nl=sum(m['end']-m['attr_start']+1 for m in ms)
    print(f'  {cat}: {len(ms)}成员, {nl}行, 名称={[x["name"] for x in ms][:6]}{"..." if len(ms)>6 else ""}')
import json
json.dump([{'cat':m['cat'],'attr_start':m['attr_start'],'end':m['end'],'name':m['name']} for m in members], open(W+r'\tools\_plan.json','w',encoding='utf-8'),ensure_ascii=False)
print('计划已存 _plan.json')
