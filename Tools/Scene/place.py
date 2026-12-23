# the villages: houses side by side along the lines of equal distance from the shore, streets, terrace walls
import numpy as np, cv2, math, json
from scipy import ndimage as nd
from house import *
N=2048;px=12.;S=N*px;H=np.load('H.npy');sd=np.fromfile('sd.f4','f4').reshape(N,N)
F3=3;big=cv2.resize(nd.gaussian_filter(sd,1.6),(N*F3,N*F3),interpolation=cv2.INTER_CUBIC);q=px/F3
def smp(A,x,z,o=1):x=np.atleast_1d(np.asarray(x,float));z=np.atleast_1d(np.asarray(z,float));return nd.map_coordinates(A,[(z+S/2)/px-.5,(x+S/2)/px-.5],order=o,mode='nearest')
lat0,lon0=42.4866,18.6910
def ll(la,lo):return (lo-lon0)*111320*math.cos(math.radians(lat0)),-(la-lat0)*111100
V=[('Perast',42.4866,18.6995,640,.97,7),('Perast2',42.4850,18.7065,460,.72,5),('Risan',42.5140,18.6955,560,.7,9),('Orahovac',42.4880,18.7640,520,.5,5),('Ljuta',42.4830,18.7660,420,.45,4),('Dobrota',42.4470,18.7630,1700,.6,5),('Kotor',42.4260,18.7690,620,.95,9),('Prcanj',42.4570,18.7440,1100,.6,4),('Stoliv',42.4740,18.7130,900,.55,4),('Verige',42.4745,18.6880,350,.35,3),('Kostanjica',42.4850,18.6700,700,.4,4),('Morinj',42.4890,18.6500,420,.45,6),('Lipci',42.4960,18.6590,450,.35,4),('Strp',42.5030,18.6720,500,.3,4),('Drazin',42.4840,18.7160,700,.4,3),('Kamenari',42.4600,18.6740,500,.45,5),('Lepetane',42.4680,18.6880,500,.45,4)]
NV=30;ext=[]
for k in range(NV):
    v=np.array(house(100+k,False).v);w=v[:,3:6];ext.append((float(np.percentile(np.abs(v[:,0]),97)),float(v[:,1].max())))
rng=np.random.default_rng(12)
def contours(l):
    cs,_=cv2.findContours((big>l).astype('u1'),cv2.RETR_LIST,cv2.CHAIN_APPROX_NONE);o=[]
    for c in cs:
        P=c[:,0,:].astype(float)*q+q/2-S/2
        if len(P)<60:continue
        P=nd.gaussian_filter1d(P,7,axis=0,mode='wrap');o.append(P[::2])
    return o
C={}
def cont(l):
    if l not in C:C[l]=contours(l)
    return C[l]
gz,gx=np.gradient(nd.gaussian_filter(sd,1.2),px);houses=[];streets=[];walls=[];occ={}
def free(x,z,r):
    a,b=int(x//12),int(z//12)
    return all(math.hypot(u-x,v-z)>=r+p for i in range(-2,3) for j in range(-2,3) for u,v,p in occ.get((a+i,b+j),[]))
tw=None;pcx,pcz=ll(42.4869,18.6985);cnt={}
for name,la,lo,R,fill,rows in V:
    cx,cz=ll(la,lo);n0=len(houses);first=13 if name.startswith('Perast') else 17
    for r in range(rows):
        lev=first+r*17.5
        for P in cont(round(lev,1)):
            d=np.hypot(P[:,0]-cx,P[:,1]-cz);idx=np.nonzero(d<R*(1-.07*r))[0]
            if len(idx)<8:continue
            for run in np.split(idx,np.nonzero(np.diff(idx)>1)[0]+1):
                if len(run)<8:continue
                L=P[run];seg=np.hypot(*np.diff(L,axis=0).T);A=np.r_[0,np.cumsum(seg)];s=rng.uniform(0,6);last_wall=-1e9
                at=lambda t:np.array([np.interp(t,A,L[:,0]),np.interp(t,A,L[:,1])])
                if r in(1,) and fill>.6:streets.append((lev-9.5,cx,cz,R*.95))
                while s<A[-1]-6:
                    k=int(rng.integers(NV));
                    if name in('Perast','Kotor') and r<2 and rng.random()<.35:k=int(rng.choice([0,3,7,10,13,17,20,23,27]))
                    e,h=ext[k];sc=rng.uniform(.94,1.06);w=2*e*sc-.75;mid=s+w/2;p=at(mid);dd=math.hypot(p[0]-cx,p[1]-cz)/R;dens=fill*(1-.55*dd**3)*(1-.085*r)
                    if rng.random()>dens:s+=rng.uniform(5,13);continue
                    y=smp(H,*p)[0]
                    if y>105:s+=8;continue
                    if name=='Perast' and r==0 and tw is None and abs(p[0]-pcx)<26:
                        g=np.array([smp(gx,*p)[0],smp(gz,*p)[0]]);tw=(p[0]-6,max(y,1.3),p[1]+2,math.atan2(-g[0],-g[1]));occ.setdefault((int(p[0]//12),int(p[1]//12)),[]).append((p[0]+4,p[1]-2,19));s+=44;continue
                    g=np.array([smp(gx,*p)[0],smp(gz,*p)[0]]);t0=at(mid-w/2);t1=at(mid+w/2);tn=t1-t0;tn/=np.hypot(*tn)+1e-6;nn=np.array([tn[1],-tn[0]]);nn*=np.sign(nn@g) or 1
                    if free(p[0],p[1],5.2) :
                        occ.setdefault((int(p[0]//12),int(p[1]//12)),[]).append((p[0],p[1],3.9))
                        lo_=min(smp(H,*(p-nn*4))[0],y);houses.append((p[0],max(lo_+.25,1.25),p[1],math.atan2(-nn[0],-nn[1])+rng.normal(0,.012),k,sc,rng.random(),0))
                    s+=w+(0 if rng.random()<.62 else rng.uniform(1.6,3.2) if rng.random()<.6 else rng.uniform(5,12))
            if r>0 and fill>.5:walls.append((lev-10.5,cx,cz,R*(1-.06*r)))
    cnt[name]=len(houses)-n0
A=np.array(houses,'f4');print(cnt,len(A),'tower',tw)
m=M()
def ribbon(lev,cx,cz,R,fn,step=3):
    for P in cont(round(lev,1)):
        d=np.hypot(P[:,0]-cx,P[:,1]-cz);idx=np.nonzero(d<R)[0]
        for run in np.split(idx,np.nonzero(np.diff(idx)>1)[0]+1):
            if len(run)>8:fn(P[run][::step])
def nrm(L):
    t=np.gradient(L,axis=0);t/=np.hypot(*t.T)[:,None]+1e-9;n=np.stack([t[:,1],-t[:,0]],1);s=np.sign((n*np.stack([smp(gx,*L.T),smp(gz,*L.T)],1)).sum())or 1;return n*s
def quad(p,mat,up=None):
    c=np.cross(np.subtract(p[1],p[0]),np.subtract(p[2],p[0]))
    if up is not None and np.dot(c,up)<0:p=p[::-1]
    m.poly(p,mat)
def wall(L):
    n=nrm(L);y=smp(H,*L.T);b=smp(H,*(L-n*3).T);top=y+1.0+.5*np.sin(np.arange(len(L))*.35)*.4;r=rng.random(len(L)+20);r=nd.uniform_filter1d(r,7)
    for i in range(len(L)-1):
        if r[i]<.44:continue
        a,c=L[i],L[i+1];f=lambda p,yy,o=0,nn=None:(p[0]+(nn[0]*o if nn is not None else 0),yy,p[1]+(nn[1]*o if nn is not None else 0));u=-n[i]
        quad([f(a,b[i]-.8),f(c,b[i+1]-.8),f(c,top[i+1]),f(a,top[i])],RUBBLE,(u[0],0,u[1]));quad([f(a,top[i]),f(c,top[i+1]),f(c,top[i+1],.55,n[i+1]),f(a,top[i],.55,n[i])],PAVE,(0,1,0));quad([f(a,y[i]-.5,.55,n[i]),f(c,y[i+1]-.5,.55,n[i+1]),f(c,top[i+1],.55,n[i+1]),f(a,top[i],.55,n[i])],RUBBLE,(-u[0],0,-u[1]))
def street(L,w=2.6):
    n=nrm(L);l,r_=L-n*w,L+n*w;yl=smp(H,*l.T)+.22;yr=smp(H,*r_.T)+.22;y=np.maximum(yl,yr)
    for i in range(len(L)-1):
        quad([(l[i][0],y[i],l[i][1]),(l[i+1][0],y[i+1],l[i+1][1]),(r_[i+1][0],y[i+1],r_[i+1][1]),(r_[i][0],y[i],r_[i][1])],PAVE,(0,1,0))
        quad([(l[i][0],y[i]-3,l[i][1]),(l[i+1][0],y[i+1]-3,l[i+1][1]),(l[i+1][0],y[i+1],l[i+1][1]),(l[i][0],y[i],l[i][1])],RUBBLE,(-n[i][0],0,-n[i][1]))
for w in walls:ribbon(*w,wall)
for w in streets:ribbon(*w,street)
def quay(L):
    n=nrm(L);a=L-n*1.6;c=L+n*10
    for i in range(len(L)-1):
        f=lambda p,y:(p[0],y,p[1]);quad([f(a[i],-4),f(a[i+1],-4),f(a[i+1],1.25),f(a[i],1.25)],STONE,(-n[i][0],0,-n[i][1]));e=n[i]*.7
        quad([f(a[i],1.25),f(a[i+1],1.25),f(a[i+1]+e,1.25),f(a[i]+e,1.25)],STONE,(0,1,0));quad([f(a[i]+e,1.22),f(a[i+1]+e,1.22),f(c[i+1],1.42),f(c[i],1.42)],PAVE,(0,1,0))
px0,pz0=ll(42.4866,18.6995)
ribbon(0.,px0+150,pz0,1050,quay);kx_,kz_=ll(42.4260,18.7690);ribbon(0.,kx_,kz_,520,quay)
bx=[]
# wooden landing stages in front of the villages, with boats tied to them
piers=0
for (cx,cz,R,cnt_) in((px0+120,pz0,760,9),(kx_,kz_,480,5),(*ll(42.4470,18.7630),1200,7),(*ll(42.4570,18.7440),900,5),(*ll(42.5140,18.6955),450,3)):
    for P in cont(0.):
        d=np.hypot(P[:,0]-cx,P[:,1]-cz);i=np.nonzero(d<R)[0]
        if len(i)<30:continue
        L=P[i];n=nrm(L);want=max(1,round(cnt_*len(L)*q*2/1.7/R/2)) if cnt_ else 0
        for c in range(min(cnt_,want)):
            j=int((c+.5+rng.uniform(-.25,.25))*len(L)/min(cnt_,want));j=min(max(j,4),len(L)-5);o=L[j];u=-n[j]
            if tw is not None and math.hypot(o[0]-tw[0],o[1]-tw[2])<22 or math.hypot(o[0]-px0,o[1]-pz0)<0:continue
            ln=rng.uniform(9,17);wd=rng.uniform(.8,1.15);rot=math.atan2(u[1],u[0])
            if smp(H,*(o+u*(ln+2)))[0]>-1.2:continue
            mid=o+u*(ln/2+.8);m.box((mid[0],1.02,mid[1]),(ln/2+1,.07,wd),WOOD,rot=rot)
            v=np.array([-u[1],u[0]])
            for t in np.arange(1.5,ln+1.6,2.6):
                for sg in(1,-1):w=o+u*t+v*sg*(wd-.1);m.prism((w[0],w[1]),.09,.09,-3.5,1.45 if t>ln-1 else 1.0,6,WOOD)
            piers+=1
            for sg in(1,-1):
                for t in np.arange(4.,ln,3.4):
                    if rng.random()<.72:w=o+u*t+v*sg*(wd+2.9);
                    else:continue
                    if smp(H,*w)[0]<-1.0 and smp(H,*(w+v*sg*2))[0]<-.8:bx.append((w[0],0,w[1],-math.atan2(v[1]*sg,v[0]*sg)+rng.normal(0,.07)+(rng.random()<.25)*3.1416,int(rng.random()<.12)*2,rng.uniform(.85,1.05),rng.random(),0))
print('piers',piers,'boats at them',len(bx))
for P in cont(0.):
    d=np.hypot(P[:,0]-px0,P[:,1]-pz0);i=np.nonzero(d<900)[0]
    if len(i)>30:
        L=P[i];n=nrm(L)
        for k in range(54):
            j=int(rng.integers(5,len(L)-5));o=rng.uniform(5,14) if rng.random()<.7 else rng.uniform(20,70);p=L[j]-n[j]*o;t=math.atan2(n[j][0],n[j][1])+1.5708;bx.append((p[0],0,p[1],t+rng.normal(0,.35)+(rng.random()<.5)*3.14,int(o>18 and rng.random()<.6),1,rng.random(),0))
Q=m.arr();print('streets and walls',len(Q[0]),len(Q[1])//3,'boats',len(bx))
np.save('houses.npy',A);np.save('tower.npy',np.array(tw,'f4'));np.save('boats.npy',np.array(bx,'f4'));np.savez('quay.npz',v=Q[0],i=Q[1])
