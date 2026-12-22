import numpy as np, cv2, math
from scipy import ndimage as nd
from house import M,STONE,PLASTER
N=2048;px=12.;S=N*px;H=np.load('H.npy');sd=np.fromfile('sd.f4','f4').reshape(N,N)
def w2i(x,z):return (z+S/2)/px-.5,(x+S/2)/px-.5
def smp(A,x,z,o=1):r,c=w2i(np.asarray(x,float),np.asarray(z,float));return nd.map_coordinates(A,[np.atleast_1d(r),np.atleast_1d(c)],order=o,mode='nearest')
lat0,lon0=42.4866,18.6910
def ll(la,lo):return (lo-lon0)*111320*math.cos(math.radians(lat0)),-(la-lat0)*111100
# name, lat, lon, radius along, density, depth inland
V=[('Perast',42.4866,18.6995,620,1.,120),('Perast2',42.4850,18.7065,420,.5,80),('Risan',42.5140,18.6955,560,.8,260),('Orahovac',42.4880,18.7640,520,.55,130),('Ljuta',42.4830,18.7660,420,.5,90),('Dobrota',42.4470,18.7630,1700,.7,130),('Kotor',42.4260,18.7690,620,1.,220),('Prcanj',42.4570,18.7440,1100,.7,90),('Stoliv',42.4740,18.7130,900,.7,85),('Verige',42.4745,18.6880,350,.35,70),('Kostanjica',42.4850,18.6700,700,.45,80),('Morinj',42.4890,18.6500,420,.6,170),('Lipci',42.4960,18.6590,450,.4,90),('Strp',42.5030,18.6720,500,.35,80),('Drazin',42.4840,18.7160,700,.42,75),('Kamenari',42.4600,18.6740,500,.5,120),('Lepetane',42.4680,18.6880,500,.5,90)]
gz,gx=np.gradient(nd.gaussian_filter(sd,1.5),px)
rng=np.random.default_rng(9);out=[];occ={}
def free(x,z,r):
    k=(int(x//14),int(z//14))
    for a in range(-1,2):
        for b in range(-1,2):
            for (u,v,q) in occ.get((k[0]+a,k[1]+b),[]):
                if math.hypot(u-x,v-z)<r+q:return False
    return True
cnt={}
for n,la,lo,R,den,dep in V:
    cx,cz=ll(la,lo);c0=len(out)
    # rows parallel to the shore
    m=int(R*dep*2*den/(60 if n.startswith('Perast') else 105))
    X=rng.normal(cx,R*.55,m*4);Z=rng.normal(cz,R*.55,m*4);s=smp(sd,X,Z);ok=(s>13)&(s<dep*1.6);X,Z,s=X[ok],Z[ok],s[ok];o=np.argsort(s+rng.random(len(s))*6);h=smp(H,X,Z)
    for i in o:
        if len(out)-c0>m*.5:break
        row=(s[i]-14)/19.;p=math.exp(-max(0,s[i]-20)/(dep*.62))
        if rng.random()>p or h[i]>120:continue
        x,z=X[i],Z[i];t=(round(row)-row)*19*.8;g=np.array([smp(gx,x,z)[0],smp(gz,x,z)[0]]);g/=np.hypot(*g)+1e-6;x+=g[0]*t;z+=g[1]*t
        r=5.6 if n.startswith('Perast') or n=='Kotor' else 7.
        if not free(x,z,r):continue
        y=smp(H,x,z)[0]
        if y<.8:y=1.2
        occ.setdefault((int(x//14),int(z//14)),[]).append((x,z,r))
        out.append((x,y,z,math.atan2(-g[0],-g[1])+rng.normal(0,.07),rng.integers(20),rng.uniform(.92,1.1),rng.random(),0))
    cnt[n]=len(out)-c0
print(cnt,len(out))
A=np.array(out,'f4')
# bell tower of St Nicholas in the middle of Perast, on the front row
cx,cz=ll(42.4869,18.6985);best=min(out,key=lambda q:math.hypot(q[0]-cx,q[2]-cz)+ (0 if smp(sd,q[0],q[2])[0]<40 else 500));print('tower',best[:4])
keep=np.hypot(A[:,0]-best[0],A[:,2]-best[2])>27;A=A[keep]
# quay of Perast
big=cv2.resize(nd.gaussian_filter(sd,2),(N*3,N*3),interpolation=cv2.INTER_CUBIC);q=px/3
def contour(l):
    cs,_=cv2.findContours((big>l).astype('u1'),cv2.RETR_LIST,cv2.CHAIN_APPROX_NONE);return cs
m=M();cs=contour(0);pc=(best[0]+250,best[2]+60);bestc=None
for c in cs:
    P=c[:,0,:].astype(float)*q+q/2-S/2;d=np.hypot(P[:,0]-pc[0],P[:,1]-pc[1])
    if d.min()<400 and len(P)>500:
        k=d.argmin();P=np.roll(P,-k+len(P)//2,0);k=len(P)//2;a=np.cumsum(np.r_[0,np.hypot(*np.diff(P[k-500:k+500],axis=0).T)]);P=P[k-500:k+500]
        P=nd.gaussian_filter1d(P,5,axis=0);bestc=P[::3]
P=bestc;t=np.gradient(P,axis=0);t/=np.linalg.norm(t,axis=1)[:,None];nn=np.stack([t[:,1],-t[:,0]],1)
if smp(sd,*(P+nn*15).T).mean()<0:nn=-nn
print('quay pts',len(P),'inland sd',smp(sd,*(P+nn*15).T).mean())
for i in range(len(P)-1):
    a,b=P[i]-nn[i]*2.2,P[i+1]-nn[i+1]*2.2;a2,b2=P[i]+nn[i]*11,P[i+1]+nn[i+1]*11
    f=lambda p,y:(p[0],y,p[1]);s=[f(a,-4),f(b,-4),f(b,1.25),f(a,1.25)];cr=np.cross(np.subtract(s[1],s[0]),np.subtract(s[2],s[0]))
    if cr[0]*nn[i][0]+cr[2]*nn[i][1]>0:s=s[::-1]
    m.poly(s,STONE);y=max(1.3,smp(H,*a2)[0]+.3);u=[f(a,1.25),f(b,1.25),f(b2,1.45),f(a2,1.45)];c=np.cross(np.subtract(u[1],u[0]),np.subtract(u[2],u[0]));m.poly(u if c[1]>0 else u[::-1],9)
np.save('houses.npy',A);np.save('tower.npy',np.array(best[:4],'f4'));Q=m.arr()
np.savez('quay.npz',v=Q[0],i=Q[1]);print(len(A),Q[0].shape)
# boats moored near Perast and between the islands
bs=[]
for k in range(46):
    i=rng.integers(20,len(P)-20);o=rng.uniform(6,60)**1.;p=P[i]-nn[i]*o;bs.append((p[0],0,p[1],math.atan2(-t[i][1],t[i][0])+rng.normal(0,.5)+(rng.random()<.5)*3.14,int(o>24 and rng.random()<.6),1,rng.random(),0))
np.save('boats.npy',np.array(bs,'f4'))
import json;json.dump(P.tolist(),open('front.json','w'))
# cloud noise 128^3, periodic
def per(freqs,seed,W=128):
    r=np.random.default_rng(seed);f=np.fft.fftn(r.standard_normal((W,)*3));k=np.fft.fftfreq(W)*W;q=np.sqrt(k[:,None,None]**2+k[None,:,None]**2+k[None,None,:]**2);q[0,0,0]=1;v=np.fft.ifftn(f*q**-3.0*(q>=freqs)*(q<26)).real;return v/v.std()
from scipy.spatial import cKDTree
def wor(n,seed,W=128):
    r=np.random.default_rng(seed);p=(r.random((n**3,3))+np.stack(np.meshgrid(*[np.arange(n)]*3),-1).reshape(-1,3))/n*W;q=np.concatenate([p+[i*W,j*W,k*W] for i in(-1,0,1) for j in(-1,0,1) for k in(-1,0,1)]);g=np.stack(np.meshgrid(*[np.arange(W)]*3,indexing='ij'),-1).reshape(-1,3);return 1-np.clip(cKDTree(q).query(g,workers=-1)[0].reshape((W,)*3)/(W/n),0,1)
w=wor(4,1)*.60+wor(8,2)*.27+wor(15,3)*.13;c=per(2,5)*.13+w;c=(c-c.min())/(c.max()-c.min());c=nd.gaussian_filter(c,.7,mode='wrap');(c*255).astype('u1').tofile('cloud.u1');print('cloud',c.mean())
