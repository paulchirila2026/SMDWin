import numpy as np, struct, zipfile, io, os
from house import *
Z=zipfile.ZipFile('scene.pak','w',zipfile.ZIP_DEFLATED,compresslevel=9)
def put(name,vi,quant=True):
    v,i=vi;Z.writestr('m/'+name,struct.pack('<II',len(v),len(i))+v.astype('<f4').tobytes()+i.astype('<u4').tobytes());print(name,len(v),len(i)//3,end='  ')
def tree(n,scale,leafmat,barkmat,lod,widen=1.,yo=0.):
    def rd(k):
        d=open(f'trees/{n}.{k}.bin','rb').read();a,b=struct.unpack('<II',d[:8]);f=np.frombuffer(d,'<f4',a*8,8);return f[:a*3].reshape(-1,3),f[a*3:a*6].reshape(-1,3),f[a*6:].reshape(-1,2),np.frombuffer(d,'<u4',b,8+a*32)
    p,q,u,i=rd('b');P,Q,U,I=rd('l');h=P[:,1].max();c=np.array([0,h*.55,0]);R=np.array([np.abs(P[:,0]).max(),h*.5,np.abs(P[:,2]).max()])
    # branches; far version keeps only the thick ones (large triangles)
    t=i.reshape(-1,3)
    if lod:
        a=np.linalg.norm(np.cross(p[t[:,1]]-p[t[:,0]],p[t[:,2]]-p[t[:,0]]),axis=1);t=t[np.argsort(-a)[:len(t)//6]]
    used,inv=np.unique(t,return_inverse=True);bv=np.concatenate([p[used],q[used],u[used]*[1,1],np.full((len(used),1),barkmat),np.clip(.35+.65*np.linalg.norm((p[used]-c)/R,axis=1),.3,1)[:,None]],1);bi=inv.reshape(-1)
    # leaves: quads of 4 vertices; lit like a round crown (normals away from the middle), darker inside
    nq=len(P)//4;keep=np.arange(nq);g=1.
    if lod:
        rng=np.random.default_rng(1);keep=np.sort(rng.permutation(nq)[:nq//4]);g=1.75
    L=P.reshape(nq,4,3)[keep];m=L.mean(1,keepdims=True);L=m+(L-m)*g;dirn=(L-c)/R;ln=np.linalg.norm(dirn,axis=2,keepdims=True);nn=dirn/np.maximum(ln,1e-3)+Q.reshape(nq,4,3)[keep]*.25+[0,.25,0];nn/=np.linalg.norm(nn,axis=2,keepdims=True)
    ao=np.clip((ln-.15)*1.15,.18,1)*np.clip(.62+.38*(L[...,1:2]/h),.4,1);UU=U.reshape(nq,4,2)[keep]
    lv=np.concatenate([L,nn,UU,np.full(ao.shape,leafmat),ao],2).reshape(-1,10);tri=I.reshape(nq,6)-np.arange(nq)[:,None]*4;li=(tri[keep]+np.arange(len(keep))[:,None]*4).reshape(-1)
    v=np.concatenate([bv,lv]);v[:,:3]*=scale;v[:,[0,2]]*=widen;v[:,1]+=yo;return v.astype('f4'),np.concatenate([bi,li+len(bv)]).astype('u4')
T=[('oak',.105,4,0,1,0),('oak2',.1,4,0,1.15,0),('pine',.24,2,1,1.15,0),('cypress',.29,2,1,.85,0),('olive',.105,3,0,1.1,0),('bush1',.095,4,0,1.1,-.35),('bush2',.09,3,0,1.2,-.4),('bush3',.11,4,0,1.15,-.35)]
for k,(n,s,l,b,w,y) in enumerate(T):
    for lod in(0,1):put(f't{k}_{lod}',tree(n,s,l,b,lod,w,y))
print()
for k in range(20):
    for lod in(0,1):put(f'h{k}_{lod}',house(100+k,lod==0).arr())
print()
for n,m in(('nikola',nikola()),('gospa',gospa()),('djordje',djordje()),('boat0',boat(0)),('boat1',boat(1))):put(n,m.arr())
q_=np.load('quay.npz');put('quay',(q_['v'],q_['i']))
for n in('houses','boats','tower'):Z.writestr(n,np.load(n+'.npy').astype('<f4').tobytes())
Z.write('cloud.u1','cloud')
H=np.load('H.npy');q=np.round((H+64)*24).clip(0,65535).astype('u2')
d=q.astype('i4');d[:,1:]-=q[:,:-1].astype('i4');d=(d&0xffff).astype('<u2');b=np.frombuffer(d.tobytes(),'u1').reshape(-1,2);Z.writestr('height',b[:,0].tobytes()+b[:,1].tobytes())
F=np.load('F.npy');from scipy import ndimage as nd
f=nd.zoom(F,.5,order=1);Z.writestr('flow',(np.clip(f/np.percentile(f,99.5),0,1)*255).astype('u1').tobytes())
from PIL import Image
for f in sorted(os.listdir('pak')):
    if f.startswith('leaf'):
        b=io.BytesIO();Image.open('pak/'+f).resize((512,512),Image.LANCZOS).save(b,'PNG');Z.writestr('x/'+f,b.getvalue(),zipfile.ZIP_STORED)
    elif f=='noise.png':
        b=io.BytesIO();Image.open('pak/'+f).resize((512,512),Image.LANCZOS).save(b,'PNG');Z.writestr('x/'+f,b.getvalue(),zipfile.ZIP_STORED)
    else:Z.write('pak/'+f,'x/'+f,zipfile.ZIP_STORED)
Z.close();print('\npak',os.path.getsize('scene.pak')/1e6)
for i in Z.infolist():
    if i.compress_size>300000:print(i.filename,i.compress_size)
