import numpy as np
from scipy import ndimage as nd
from PIL import Image
S=1024
def fn(beta,seed,lo=0,hi=1e9,aniso=1.):
    r=np.random.default_rng(seed);f=np.fft.fft2(r.standard_normal((S,S)));k=np.fft.fftfreq(S)*S;kx,ky=np.meshgrid(k,k);q=np.hypot(kx*aniso,ky);q[0,0]=1
    m=q**(-beta/2.);m[(q<lo)|(q>hi)]=0;m[0,0]=0;v=np.fft.ifft2(f*m).real;return v/v.std()
def g(a,s):return nd.gaussian_filter(a,s,mode='wrap')
def worley(n,seed):
    r=np.random.default_rng(seed);p=(r.random((n*n,2))+np.stack(np.meshgrid(np.arange(n),np.arange(n)),-1).reshape(-1,2))/n*S
    from scipy.spatial import cKDTree
    q=np.concatenate([p+[i*S,j*S] for i in(-1,0,1) for j in(-1,0,1)]);t=cKDTree(q);yy,xx=np.mgrid[0:S,0:S]
    d,i=t.query(np.stack([xx,yy],-1).reshape(-1,2),k=2);return d[:,0].reshape(S,S),d[:,1].reshape(S,S),(i[:,0]%(n*n)).reshape(S,S)
def nrm(h,k,rough,ao):
    dx=(np.roll(h,-1,1)-np.roll(h,1,1))*k;dy=(np.roll(h,-1,0)-np.roll(h,1,0))*k;l=np.sqrt(dx*dx+dy*dy+1)
    return np.stack([.5-dx/l*.5,.5-dy/l*.5,np.broadcast_to(rough,h.shape),np.clip(ao,0,1)],-1)
def save(name,rgb,h,k,rough,cav=8):
    ao=np.clip(1+(h-g(h,cav))*2.2,.25,1);Image.fromarray((np.clip(rgb,0,1)**(1/2.2)*255+.5).astype('uint8')).save(f'pak/{name}.jpg',quality=88)
    n=nrm(h,k,rough,ao);Image.fromarray((n[...,:3]*255+.5).astype('uint8')).save(f'pak/{name}_n.jpg',quality=88)
def srgb(*c):return (np.array(c)/255.)**2.2
# --- stone wall (covers 3 x 3 m)
r=np.random.default_rng(3);h=np.zeros((S,S));col=np.zeros((S,S,3));y=0;rows=[]
while y<S:
    q=int(r.integers(48,92));q=min(q,S-y) if S-y-q>=48 or y+q>=S else S-y;rows.append((y,q));y+=q
wx=(g(r.standard_normal((S,S)),14)*60);wy=(g(r.standard_normal((S,S)),14)*60);yy,xx=np.mgrid[0:S,0:S]
base=[srgb(196,186,166),srgb(178,170,154),srgb(208,198,178),srgb(186,172,146),srgb(168,162,150)]
for y,q in rows:
    x=int(r.integers(0,90));x0=x
    while x<S+x0:
        w=int(r.integers(60,170));
        if S+x0-(x+w)<60:w=S+x0-x
        X=np.arange(x,x+w)%S;Y=np.arange(y,y+q);u=np.minimum(np.arange(w),w-1-np.arange(w));v=np.minimum(np.arange(q),q-1-np.arange(q));d=np.minimum(u[None],v[:,None])
        d=1/(1/(u[None]+1e-3)**2+1/(v[:,None]+1e-3)**2)**.5
        t=np.clip((d-2)/8,0,1);h[np.ix_(Y,X)]=t*(.75+r.random()*.35);c=base[r.integers(5)]*(.8+.35*r.random());col[np.ix_(Y,X)]=c*(t[...,None]*.75+.25)+srgb(150,142,128)*.2*(1-t[...,None])
        x+=w
def warp(a):return nd.map_coordinates(a,[(yy+wy)%S,(xx+wx)%S],order=1,mode='wrap')
h=warp(h);col=np.stack([warp(col[...,k]) for k in range(3)],-1);n=fn(1.6,5,6);m=fn(2.2,6,1)
h=h+n*.07;col*=(1+.10*n+.10*m)[...,None];save('stone',col,h,2.2,.86)
# --- plaster (old, stained)
m=fn(2.6,8,1);n=fn(1.4,9,12);h=n*.12+m*.1;c=srgb(214,204,184)*(1+.07*m+.035*n)[...,None];st=np.clip(fn(2.4,10,1,1e9,5.)-.5,0,1.5);c*=(1-.16*st)[...,None];pat=np.clip((fn(2.4,12,2)-1.35)*3,0,1);c=c*(1-pat[...,None])+np.roll(col,300,0)*pat[...,None];save('plaster',c,h-pat*.4,1.2,.9)
# --- barrel tiles (covers 2.4 m x 2.8 m : 12 columns, 8 rows)
r=np.random.default_rng(4);u=xx/S*12;v=yy/S*8;ci=u.astype(int);jit=r.random(12)*.0;vv=(v+jit[ci])%8;ri=vv.astype(int);fu=u%1;fv=vv%1
arch=np.abs(np.sin(np.pi*fu));top=np.where(fu<.62,np.sin(np.pi*np.clip(fu/.62,0,1))**.7,-.55*np.sin(np.pi*np.clip((fu-.62)/.38,0,1)));h=top*.9+fv*.42
q=r.random((8,12));q2=r.random((8,12));tc=srgb(176,104,72)[None,None]*(.62+.6*q[ri,ci])[...,None];tc=tc*(1-.35*(q2[ri,ci]>.75)[...,None])+srgb(196,158,120)*.35*(q2[ri,ci]>.75)[...,None]
n=fn(1.6,14,5);m=fn(2.3,15,1);tc*=(1+.12*n+.14*m)[...,None];lic=np.clip((fn(1.9,16,6)-1.0)*1.4,0,.75)[...,None];tc=tc*(1-lic)+srgb(142,138,122)*lic;tc*=np.clip(.55+.5*(h-h.min())/(h.max()-h.min())*1.5,.35,1.1)[...,None]
save('tiles',tc,h+n*.05,5.,.8)
# --- wood shutters / doors (louvres) 1 x 1
v=yy/S*22;fv=v%1;h=fv*.8;fr=(xx<70)|(xx>S-70)|(yy<60)|(yy>S-60)|(np.abs(yy-S/2)<34);h=np.where(fr,1.,h);n=fn(1.8,20,3,1e9,.12);c=np.ones((S,S,3))*srgb(200,200,200)*(1+.10*n)[...,None]*np.where(fr,1,.55+.45*fv)[...,None];save('wood',c,h,4,.6)
# --- limestone rock (karst): 9 m
d1,d2,i1=worley(9,31);e1,e2,_=worley(26,32);w1=fn(2.3,33,1);w2=fn(1.7,34,8);str_=fn(2.0,35,2,1e9,.22)
crack=np.clip((d2-d1)/16,0,1)**.6;cr2=np.clip((e2-e1)/7,0,1)**.7;ii=np.random.default_rng(36).random(81)[i1];h=crack*.55+cr2*.22+ii*.55+w1*.22+w2*.10+str_*.22
h=g(h,.8);t=(h-h.min())/(h.max()-h.min());c=(srgb(120,116,108)*(1-t[...,None])+srgb(212,208,198)*t[...,None])*(1+.06*w2+.10*(ii-.5))[...,None]
rust=np.clip(fn(2.2,37,1)-.9,0,1)[...,None]*.5;c=c*(1-rust)+srgb(176,146,112)*rust;blk=np.clip(fn(2.0,38,2,1e9,2.6)-1.0,0,1)[...,None]*.45;c=c*(1-blk)+srgb(92,90,86)*blk;save('rock',c,h,4.2,.88,14)
# --- dry ground with stones and low scrub: 7 m
d1,d2,i1=worley(24,41);sz=np.random.default_rng(42).random(576)[i1];n=fn(1.5,43,6);stone=np.clip((sz*15-d1-5*fn(2.4,46,8)-2.5*n)/3,0,1)*(sz>.6);m=fn(2.3,44,1);h=stone*.7+n*.16+m*.1
c=srgb(150,130,98)*(1+.14*n+.14*m)[...,None];gr=np.clip(fn(1.7,45,5)+.1,0,1)[...,None];c=c*(1-gr*.75)+srgb(104,108,62)*(1+.2*n)[...,None]*gr*.75;c=c*(1-stone[...,None])+srgb(196,190,178)*(.85+.3*sz)[...,None]*stone[...,None];save('ground',c,h,3.4,.95)
# --- noise for the shaders: fbm, ridged, blobs, fine
a=[fn(2.6,51,1),1-np.abs(fn(2.2,52,2)),fn(2.0,53,4),fn(1.2,54,16)]
out=np.stack([np.clip(.5+.17*(x-x.mean())/x.std(),0,1) for x in a],-1);Image.fromarray((out*255).astype('uint8'),'RGBA').save('pak/noise.png')
B='package/src/lib/assets/'
for n,s in(('oak','bark/oak'),('pine','bark/pine')):
    Image.open(B+s+'_color_1k.jpg').convert('RGB').resize((S,S)).save(f'pak/bark_{n}.jpg',quality=85);Image.open(B+s+'_normal_1k.jpg').convert('RGB').resize((S,S)).save(f'pak/bark_{n}_n.jpg',quality=85)
for n in('pine','ash','oak'):
    im=Image.open(B+f'leaves/{n}_color.png').convert('RGBA');p=np.array(im).astype(float);a=p[...,3:]/255
    # colour bled under the transparent area, so the smaller mip levels have no dark edge
    c=p[...,:3]*a;w=a.copy()
    for s_ in(2,6,20,70):
        cc=np.stack([nd.gaussian_filter(c[...,k],s_) for k in range(3)],-1);ww=nd.gaussian_filter(w[...,0],s_)[...,None];f=cc/np.maximum(ww,1e-4);m=(w<.5)&(ww>1e-3);c=np.where(m,f*1.,c);w=np.where(m,1.,w)
    rgb=np.where(a>.5,p[...,:3],np.clip(c,0,255));Image.fromarray(np.concatenate([rgb,p[...,3:]],-1).astype('uint8'),'RGBA').save(f'pak/leaf_{n}.png')
sh=Image.new('RGB',(1536,1024))
for i,n in enumerate(['stone','plaster','tiles','wood','rock','ground']):sh.paste(Image.open(f'pak/{n}.jpg').resize((512,512)),((i%3)*512,i//3*512))
sh.save('tex.png')
