# photographed materials (Poly Haven, CC0): colour + direction of the surface with the hollows in the third channel
import numpy as np, glob
from PIL import Image
R='/home/claude/zuujis-cc0/'
def P(n,k):
    f=glob.glob(R+f'polyhaven-textures-*/{n}/1k/{n}_{k}_1k.jpg');return f[0] if f else None
def lin(a):return (a/255.)**2.2
def go(out,n,sat=1.,gain=1.,tint=(1,1,1),contrast=1.,nk=1.,size=1024):
    c=lin(np.array(Image.open(P(n,'diff') or P(n,'diffuse') or P(n,'col') or P(n,'color')).convert('RGB').resize((size,size),Image.LANCZOS)).astype('f4'));l=c@np.array([.2126,.7152,.0722]);c=l[...,None]+(c-l[...,None])*sat;m=l.mean();c=np.maximum(m*np.maximum(c/m,1e-3)**contrast*1.,0)*gain*np.array(tint)
    Image.fromarray((np.clip(c,0,1)**(1/2.2)*255+.5).astype('u1')).save(f'pak/{out}.jpg',quality=88)
    d=np.array(Image.open(P(n,'nor_dx') or P(n,'nor_gl')).convert('RGB').resize((size,size),Image.LANCZOS)).astype('f4');
    if not P(n,'nor_dx'):d[...,1]=255-d[...,1]
    d[...,:2]=np.clip(127.5+(d[...,:2]-127.5)*nk,0,255);ao=P(n,'ao') or P(n,'arm') or P(n,'rough_ao');a=np.array(Image.open(ao).convert('RGB').resize((size,size),Image.LANCZOS))[...,0] if ao else np.full((size,size),255);d[...,2]=a
    Image.fromarray(d.astype('u1')).save(f'pak/{out}_n.jpg',quality=86);print(out,n,'mean',np.round((c).mean((0,1)),3))
go('stone','medieval_blocks_05',.72,1.05,(1.0,1.0,1.02),1.05);go('rubble','stone_wall',.8,.95);go('plaster','white_plaster_02',.7,1.15,(1.05,1.,.92))
go('tilesA','clay_roof_tiles_02',.72,1.35,(1.,1.05,1.1));go('tilesB','ceramic_roof_01',.75,1.1,(1.12,1.,.92))
go('rockA','marble_cliff_05',.8,1.25,(1.04,1.,.95),1.1);go('rockB','marble_cliff_03',.22,1.25,(1.02,1.,.96),1.15);go('slabs','aerial_rocks_02',.7,1.2,(1.,1.,1.),1.1)
go('scree','rocky_trail',.7,1.1);go('grass','forrest_ground_01',.7,.85,(1.08,1.,.85));go('soil','forest_ground_04',.8,.9);go('pave','stone_pavers',.6,1.5,(1.04,1.,.92));go('old','damaged_plaster',.7,1.1,(1.05,1.,.93))
c=Image.new('RGB',(1792,512))
for i,n in enumerate('stone rubble plaster tilesA tilesB wood rockA rockB slabs scree grass soil pave old'.split()):c.paste(Image.open(f'pak/{n}.jpg').resize((256,256)),(i%7*256,i//7*256))
c.save('/tmp/mt.png')
