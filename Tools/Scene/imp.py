import json,glob,struct,numpy as np,subprocess,os,math,sys
from PIL import Image
R='/home/claude/zuujis-cc0/';S=512
TEX=[];TK={}
def tex(p,key):
    if (p,key) in TK:return TK[p,key]
    im=Image.open(p).convert('RGB').resize((1024,1024));a=np.array(im);m=a.max(2);al=np.where(m>26,255,0).astype('u1') if key else np.full(m.shape,255,'u1')
    TEX.append(np.dstack([a,al]));TK[p,key]=len(TEX)-1;return len(TEX)-1
DT=np.dtype([('p','<f4',9),('uv','<f4',6),('tex','<i4'),('tint','<f4',3)])
MC={}
def model(name,idx,keep=1.):
    if (name,idx) in MC:return MC[name,idx]
    f=glob.glob(R+f'polyhaven-models-*/{name}/1k/{name}_1k.gltf')[0];d=os.path.dirname(f)+'/';g=json.load(open(f));B=[np.fromfile(d+b['uri'],'u1') for b in g['buffers']]
    def acc(i):
        a=g['accessors'][i];v=g['bufferViews'][a['bufferView']];n={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4}[a['type']];t={5126:'<f4',5125:'<u4',5123:'<u2',5121:'u1'}[a['componentType']];o=v.get('byteOffset',0)+a.get('byteOffset',0);return np.frombuffer(B[v['buffer']].tobytes() if False else B[v['buffer']],t,a['count']*n,o).reshape(-1,n)
    out=[]
    for p in g['meshes'][idx]['primitives']:
        P=acc(p['attributes']['POSITION']);U=acc(p['attributes']['TEXCOORD_0']);I=acc(p['indices']).reshape(-1,3);m=g['materials'][p['material']];leaf=m.get('alphaMode') in('BLEND','MASK')
        src=g['textures'][m['pbrMetallicRoughness']['baseColorTexture']['index']]['source'];tx=d+g['images'][src]['uri']
        if name=='pine_tree_01' and 'twig' in m['name']:leaf=True
        r=np.zeros(len(I),DT);r['p']=P[I].reshape(-1,9);r['uv']=U[I].reshape(-1,6);r['tex']=tex(tx,leaf);r['tint']=-1. if leaf else 1.;out.append(r)
    MC[name,idx]=np.concatenate(out);return MC[name,idx]
def ez(n):
    r=[]
    for k,t in(('b',R+'../gx/pak/bark_pine.jpg'),('l',R+'../gx/pak/leaf_pine.png')):
        d=open(f'trees/{n}.{k}.bin','rb').read();a,b=struct.unpack('<II',d[:8]);f=np.frombuffer(d,'<f4',a*8,8);P=f[:a*3].reshape(-1,3);U=f[a*6:].reshape(-1,2);I=np.frombuffer(d,'<u4',b,8+a*32).reshape(-1,3);x=np.zeros(len(I),DT);x['p']=P[I].reshape(-1,9);u=U.copy();u[:,1]=1-u[:,1] if k=='l' else u[:,1];x['uv']=u[I].reshape(-1,6)
        if k=='l':
            p=np.array(Image.open(t).convert('RGBA').resize((1024,1024)));TEX.append(p);x['tex']=len(TEX)-1;x['tint']=-1.
        else:x['tex']=tex(t,False);x['tint']=1.
        r.append(x)
    return np.concatenate(r)
def put(tr,s,rot,x=0,z=0,tint=(1,1,1),sy=1.,y=0.,sxz=1.):
    t=tr.copy();p=t['p'].reshape(-1,3).copy();c,q=math.cos(rot),math.sin(rot);X=p[:,0]*c+p[:,2]*q;Z=-p[:,0]*q+p[:,2]*c;p[:,0]=X*s*sxz+x;p[:,1]=p[:,1]*s*sy+y;p[:,2]=Z*s*sxz+z;t['p']=p.reshape(-1,9);l=t['tint'][:,0]<0;t['tint'][l]=tint;return t
def cen(t):
    p=t['p'].reshape(-1,3);t=t.copy();b=p[p[:,1]<p[:,1].max()*.1];q=p-[b[:,0].mean(),0,b[:,2].mean()];t['p']=q.reshape(-1,9);return t
r=np.random.default_rng(3)
G1=(.50,.60,.42);G2=(.40,.52,.36);OL=(.62,.68,.60);PN=(.75,.85,.70);DK=(.34,.46,.32);DRY=(.85,.75,.48)
luc=[cen(model('searsia_lucida',i)) for i in range(5)];oth=[cen(model('othonna_cerarioides',i)) for i in range(4)];bur=[cen(model('searsia_burchellii',i)) for i in range(3)]
i1,i2,sm,jac=[cen(model(n,0)) for n in('island_tree_01','island_tree_02','tree_small_02','jacaranda_tree')]
def bushes(n,R_,h,seed,mix):
    q=np.random.default_rng(seed);o=[]
    for k in range(n):
        a=q.random()*6.283;d=math.sqrt(q.random())*R_;m,s0,tn=mix[q.integers(len(mix))];o.append(put(m,s0*q.uniform(.75,1.25)*h*(1-.35*d/R_),q.random()*6.28,math.cos(a)*d,math.sin(a)*d,np.array(tn)*q.uniform(.8,1.15),y=-.42))
    return np.concatenate(o)
MX=[(luc[0],1.3,G1),(luc[1],1.35,G2),(luc[2],1.3,DK),(oth[0],1.5,OL),(bur[0],.95,OL),(i1,.62,G2),(i2,.6,G1)]
KINDS={ # name: (function, half size)
0:lambda:put(jac,.42,0,tint=DK),1:lambda:put(i1,1.35,0,tint=G2),2:lambda:put(cen(model('pine_tree_01',0)),.62,0,tint=PN,sxz=1.25),3:lambda:put(cen(ez('cypress')),.29,0,tint=(.32,.40,.30),sxz=.9),4:lambda:put(i2,1.45,1,tint=OL),
5:lambda:bushes(7,.9,1.,1,MX[:3]),6:lambda:bushes(6,.8,1.,2,MX[1:4]),7:lambda:bushes(6,1.,1.,3,[MX[0],MX[4],MX[5]]),8:lambda:put(sm,1.35,0,tint=G1),9:lambda:put(cen(model('pine_tree_01',2)),.6,0,tint=PN,sxz=1.25),
10:lambda:np.concatenate([put(oth[k%3],1.15-.10*(k//3),k*2.1,.28*math.cos(k*2.4)*(1-k/14),.28*math.sin(k*2.4)*(1-k/14),DK,1.6,y=(k//3)*1.75) for k in range(14)]),
11:lambda:bushes(26,4.6,1.15,4,MX),12:lambda:np.concatenate([bushes(14,4.6,1.2,5,MX)]+[put(m,s,a,x,z,t) for m,s,a,x,z,t in((i1,1.2,1,-2.2,.6,G2),(i2,1.3,2,2.1,-.9,G1),(jac,.26,.4,.3,2.0,DK),(i1,1.,4,1.5,2.7,DK))]),
13:lambda:np.concatenate([bushes(11,4.4,1.25,6,MX[:6]),put(cen(model('pine_tree_01',1))[::2],.42,1,-1.9,.4,PN,sxz=1.3),put(i2,1.25,3,2.2,.6,G2)]),14:lambda:bushes(17,4.8,1.,7,MX[:4]),15:lambda:np.concatenate([bushes(11,4.6,1.3,8,MX[:5]),put(i2,1.35,5,.4,-.6,G2),put(sm,1.15,2,-2.6,-1.6,G1),put(i1,1.1,2,2.7,1.8,DK)])}
only=[int(x) for x in sys.argv[1:]] or range(16);half=json.load(open('imp/half.json')) if os.path.exists('imp/half.json') else {}
for k in only:
    t=KINDS[k]();p=t['p'].reshape(-1,3);H=max(np.percentile(np.hypot(p[::7,0],p[::7,2]),99.8),p[:,1].max()/2)*1.02;half[str(k)]=float(H);t.tofile('/tmp/tr.bin');del t,p;MC.clear();np.stack(TEX).tofile('/tmp/tx.bin');print(k,'H',round(H,2),subprocess.run(['./bake','/tmp/tr.bin','/tmp/tx.bin',f'imp/{k}.bin',str(S),str(H)],capture_output=True,text=True).stdout.strip(),flush=True)
    json.dump(half,open('imp/half.json','w'))
