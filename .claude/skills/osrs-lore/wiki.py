"""Print the plain text of OSRS Wiki pages: wiki.py <characters> "Page" ["Page" ...]"""
import sys,json,urllib.request,urllib.parse,re
sys.stdout.reconfigure(encoding="utf-8")
for t in sys.argv[2:]:
    u='https://oldschool.runescape.wiki/api.php?'+urllib.parse.urlencode(dict(action='query',prop='extracts',explaintext=1,format='json',redirects=1,titles=t))
    r=urllib.request.Request(u,headers={'User-Agent':'autochess-content-research/1.0'})
    try:
        for p in json.load(urllib.request.urlopen(r,timeout=30))['query']['pages'].values():
            x=p.get('extract','(none)'); x=re.sub(r'\n{2,}','\n',x)
            print('#####',p['title'],len(x)); print(x[:int(sys.argv[1])])
    except Exception as e: print('#####',t,e)
