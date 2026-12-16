"""Lists every clip in skin.ron that belongs to another skeleton than its NPC's: it tears the model apart when it plays.
Usage: check_clips.py [cache-export.exe] [cache folder]"""
import os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
EXE = sys.argv[1] if len(sys.argv) > 1 else r'E:\osrs-cache\exporter-autochess\cache-export.exe'
CACHE = sys.argv[2] if len(sys.argv) > 2 else r'E:\osrs-cache\2752\cache'
s=open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'skin.ron'), encoding='utf-8').read()
L=[]
for m in re.finditer(r'"model\.unit\.(\w+)": (?:NpcAnims|Worn)\((\d+), (?:\[[^\]]*\], )?\{([^}]*)\}',s):
    L.append((m[1],m[2],dict((k,int(v)) for k,v in re.findall(r'"(\w+)": (\d+)',m[3]))))
print(len(L))
def go(i):
    o=subprocess.run([EXE,'npc-anims','--cache',CACHE,'--filter',i],capture_output=True,text=True).stdout
    out={}
    for part in re.split(r'(?m)^npc ',o)[1:]: out[part.split()[0]]=set(map(int,re.findall(r'(?m)^\s+(\d+)\s+\d+ keyframes',part)))
    return i,out.get(i)
ids=sorted({x[1] for x in L})
with ThreadPoolExecutor(8) as ex: R=dict(ex.map(go,ids))
for n,i,c in L:
    if R[i] is None: print(n,i,'no list'); continue
    bad={k:v for k,v in c.items() if v not in R[i]}
    if bad: print(n,i,bad)
