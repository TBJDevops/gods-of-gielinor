# Usage: in a folder with list.json and Poly Haven 1K photos named <surface>_col.jpg and <surface>_nor.jpg:  python pack.py <client/Assets/Game/Resources/Stuff>
# Packs the photos into two sheets of 4 x 4: colour (as a ratio to its own average, 0.4 = average) and relief (x, y of the normal).
import json, numpy as np, sys
from PIL import Image
S=512
names=[]; [names.append(x[0]) for x in json.load(open('list.json')) if x[0] not in names]
chroma=dict(leafy_grass=.25,clay_roof_tiles_02=.55,tree_bark_03=.15,cobblestone_floor_04=.5,sandstone_blocks_05=.5,medieval_blocks_03=.3)
flat=dict(leafy_grass=.8,snow_02=.6,tree_bark_03=.6,dirt_floor=.5,rock_boulder_dry=.45,white_plaster_02=.3,rock_face_03=.4,cobblestone_floor_04=.3)
def lin(a): return np.where(a<=.04045,a/12.92,((a+.055)/1.055)**2.4)
def srgb(a): a=np.clip(a,0,1); return np.where(a<=.0031308,a*12.92,1.055*a**(1/2.4)-.055)
def blur(l,s): # wraps round
    f=np.fft.fftfreq(l.shape[0])[:,None]**2+np.fft.fftfreq(l.shape[1])[None]**2
    return np.real(np.fft.ifft2(np.fft.fft2(l)*np.exp(-2*(np.pi*s)**2*f)))
def half(a): return a.reshape(S,2,S,2,-1).mean((1,3))
col=np.full((4*S,4*S,3),.4); nor=np.full((4*S,4*S,3),.5)
for i,n in enumerate(names):
    c=lin(np.asarray(Image.open(n+'_col.jpg').convert('RGB'))/255.); r=np.asarray(Image.open(n+'_nor.jpg').convert('RGB'))/255.
    if n=='roof_slates_03': # without the ridge at its top
        def cut(a): return np.asarray([np.asarray(Image.fromarray((a[...,k]*65535).astype(np.int32)).crop((0,100,1024,1024)).resize((1024,1024),Image.BICUBIC))/65535. for k in range(3)]).transpose(1,2,0)
        c,r=cut(c),cut(r)
    l=np.maximum(c@[.2126,.7152,.0722],1e-3); f=flat.get(n,0)
    if f: l2=l*(l.mean()/blur(l,60))**f
    else: l2=l
    tone=c/l[...,None]; tone/=tone.mean((0,1)); k=chroma.get(n,.3)
    v=(l2/l2.mean())[...,None]*(1+(tone-1)*k)
    if n=='snow_02': v=1+(np.clip(v,.7,2)-1)
    v=half(v); v/=v.mean((0,1))
    if n=='cobblestone_floor_04': v=1+(v-1)*.68
    r=half(r)
    y,x=i//4*S,i%4*S; col[y:y+S,x:x+S]=v*.4; nor[y:y+S,x:x+S,:2]=r[...,:2]
    print(i+1,n,'spread',round(float(v.std()),2),'cut off',round(float((v>2.5).mean()),4))
Image.fromarray((srgb(col)*255+.5).astype(np.uint8)).save(sys.argv[1]+'/colour.png'); Image.fromarray((np.clip(nor,0,1)*255+.5).astype(np.uint8)).save(sys.argv[1]+'/relief.png')
