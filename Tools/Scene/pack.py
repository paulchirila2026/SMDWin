import numpy as np, struct, zipfile, io, os, json
from house import *
from scipy import ndimage as nd
from PIL import Image
Z=zipfile.ZipFile('scene.pak','w',zipfile.ZIP_DEFLATED,compresslevel=9)
def put(n,vi):
    v,i=vi;Z.writestr('m/'+n,struct.pack('<II',len(v),len(i))+np.asarray(v,'<f4').tobytes()+np.asarray(i,'<u4').tobytes())
tri=[]
for k in range(30):
    for lod in(0,1):
        a=house(100+k,lod==0).arr();tri.append(len(a[1])//3);put(f'h{k}_{lod}',a)
print('house triangles',tri[:12])
for n,m in(('nikola',nikola()),('gospa',gospa()),('djordje',djordje()),('boat0',boat(0)),('boat1',boat(1)),('boat2',ferry())):put(n,m.arr())
q=np.load('quay.npz');put('quay',(q['v'],q['i']))
for n in('houses','boats','tower'):Z.writestr(n,np.load(n+'.npy').astype('<f4').tobytes())
h=json.load(open('imp/half.json'));Z.writestr('kinds',np.array([h[str(k)] for k in range(16)],'<f4').tobytes())
Z.write('cloud.u1','cloud')
H=np.load('H.npy');q=np.round((H+64)*24).clip(0,65535).astype('u2');d=q.astype('i4');d[:,1:]-=q[:,:-1].astype('i4');d=(d&0xffff).astype('<u2');b=np.frombuffer(d.tobytes(),'u1').reshape(-1,2);Z.writestr('height',b[:,0].tobytes()+b[:,1].tobytes())
F=np.load('F.npy');f=nd.zoom(F,.5,order=1);Z.writestr('flow',(np.clip(f/np.percentile(f,99.5),0,1)*255).astype('u1').tobytes())
for f in sorted(os.listdir('pak')):
    if f=='noise.png':
        b=io.BytesIO();Image.open('pak/'+f).resize((512,512),Image.LANCZOS).save(b,'PNG');Z.writestr('x/'+f,b.getvalue(),zipfile.ZIP_STORED)
    else:Z.write('pak/'+f,'x/'+f,zipfile.ZIP_STORED)
Z.close();print('pak MB',os.path.getsize('scene.pak')/1e6)
