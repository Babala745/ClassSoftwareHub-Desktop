# -*- coding: utf-8 -*-
import json
W = r'C:\Users\Administrator\Desktop\CSH-1.3.0-Work\ClassSoftwareHub-MERGED'
lines = open(W + r'\Views\ToolSidebarWindow.xaml.cs', encoding='utf-8').read().split('\n')
p = json.load(open(W + r'\tools\_plan.json', encoding='utf-8'))
for m in p:
    if m['cat'] != 'Animator': continue
    blk = lines[m['attr_start']:m['end']+1]
    ob = sum(l.count('{') for l in blk)
    cb = sum(l.count('}') for l in blk)
    endline = lines[m['end']].strip()
    flag = '' if ob == cb else '  <<< 不平衡'
    print(f"{m['name']:24} {m['attr_start']+1}-{m['end']+1} ob={ob} cb={cb}{flag}  末行={endline[:45]}")
