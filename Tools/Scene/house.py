import numpy as np, math
STONE,RUBBLE,PLASTER,TILES,WOOD,ROCK,PAVE,GLASS,DOME,WHITE,CLOTH=0,1,2,3,5,6,12,20,21,22,23
UV={STONE:1/3.4,RUBBLE:1/2.6,PLASTER:1/4.,TILES:1/2.6,WOOD:1.,ROCK:1/6.,PAVE:1/3.,GLASS:1.,DOME:.3,WHITE:.2,CLOTH:1.,10:1.}
class M:
    def __init__(s):s.v=[];s.i=[]
    def poly(s,p,mat,uv=None,ao=None):
        p=[np.array(q,float) for q in p];n=np.cross(p[1]-p[0],p[2]-p[0]);l=np.linalg.norm(n)
        if l<1e-9:return
        n/=l;k=len(s.v)
        t=np.array([0,1.,0]) if abs(n[1])<.98 else np.array([0,0,1.]);u=np.cross(t,n);u/=np.linalg.norm(u);w=np.cross(n,u)
        for j,q in enumerate(p):
            a=uv[j] if uv else (np.dot(q,u)*UV[mat],-np.dot(q,w)*UV[mat]);s.v.append([*q,*n,*a,mat,1. if ao is None else ao[j]])
        for j in range(1,len(p)-1):s.i+= [k,k+j,k+j+1]
    def box(s,c,h,mat,skip='',rot=0,uv01=False):
        x,y,z=c;a,b,d=h;ca,sa=math.cos(rot),math.sin(rot)
        P=lambda i,j,k:(x+ca*i*a-sa*k*d,y+j*b,z+sa*i*a+ca*k*d)
        F={'f':[(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)],'b':[(1,-1,-1),(-1,-1,-1),(-1,1,-1),(1,1,-1)],'l':[(-1,-1,-1),(-1,-1,1),(-1,1,1),(-1,1,-1)],'r':[(1,-1,1),(1,-1,-1),(1,1,-1),(1,1,1)],'t':[(-1,1,1),(1,1,1),(1,1,-1),(-1,1,-1)],'d':[(-1,-1,-1),(1,-1,-1),(1,-1,1),(-1,-1,1)]}
        for k,q in F.items():
            if k not in skip:s.poly([P(*t) for t in q],mat,[(0,1),(1,1),(1,0),(0,0)] if uv01 else None)
    def prism(s,c,r0,r1,y0,y1,n,mat,cap=True,ph=0):
        A=[(math.cos(2*math.pi*(k+ph)/n),math.sin(2*math.pi*(k+ph)/n)) for k in range(n)]
        for k in range(n):
            a,b=A[k],A[(k+1)%n];per=2*math.pi*max(r0,r1)/n
            q=[(c[0]+b[0]*r0,y0,c[1]+b[1]*r0),(c[0]+a[0]*r0,y0,c[1]+a[1]*r0),(c[0]+a[0]*r1,y1,c[1]+a[1]*r1),(c[0]+b[0]*r1,y1,c[1]+b[1]*r1)];h=math.hypot(y1-y0,r0-r1)*UV[mat]
            u0=k*per*UV[mat];u1=u0+per*UV[mat];s.poly(q if r1>1e-6 else q[:3],mat,([(u1,h),(u0,h),(u0,0),(u1,0)] if r1>1e-6 else [(u1,h),(u0,h),((u0+u1)/2,0)]))
        if cap and r1>1e-6:s.poly([(c[0]+a[0]*r1,y1,c[1]+a[1]*r1) for a in A[::-1]],mat)
    def dome(s,c,r,y0,h,mat,n=20,m=7):
        for j in range(m):
            t0,t1=j/m*math.pi/2,(j+1)/m*math.pi/2
            for k in range(n):
                def P(k,t):a=2*math.pi*k/n;return (c[0]+r*math.cos(t)*math.cos(a),y0+h*math.sin(t),c[1]+r*math.cos(t)*math.sin(a))
                q=[P(k+1,t0),P(k,t0),P(k,t1),P(k+1,t1)];b=len(s.v);s.poly(q[:3] if j==m-1 else q,mat)
                for z in range(b,len(s.v)):
                    v=s.v[z];nn=np.array([(v[0]-c[0])/r**2,(v[1]-y0)/h**2,(v[2]-c[1])/r**2]);v[3:6]=list(nn/np.linalg.norm(nn))
    def roof(s,w,d,y,hh,kind,ov=.45,x0=0,z0=0,mat=TILES):
        a,b=w/2+ov,d/2+ov;e=y-hh*ov/(d/2);t=.16
        ins=0 if kind=='g' else min(d/2,w/2-.4)
        R0=(x0-w/2-(ov if ins==0 else 0)+ins,y+hh,z0);R1=(x0+w/2+(ov if ins==0 else 0)-ins,y+hh,z0);sl=math.hypot(b,hh)/2.6
        s.poly([(x0-a,e,z0+b),(x0+a,e,z0+b),R1,R0],mat,[(-a/2.6,sl),(a/2.6,sl),((R1[0]-x0)/2.6,0),((R0[0]-x0)/2.6,0)])
        s.poly([(x0+a,e,z0-b),(x0-a,e,z0-b),R0,R1],mat,[(a/2.6,sl),(-a/2.6,sl),((R0[0]-x0)/2.6,0),((R1[0]-x0)/2.6,0)])
        if ins:
            for sg in(1,-1):
                R=R1 if sg>0 else R0;s.poly([(x0+sg*a,e,z0+sg*b),(x0+sg*a,e,z0-sg*b),R],mat,[(-b/2.6,sl),(b/2.6,sl),(0,0)])
        else:
            for sg in(1,-1):
                X=x0+sg*w/2;s.poly([(X,y,z0+sg*d/2),(X,y,z0-sg*d/2),(X,y+hh-.05,z0)],s.wm)
        for q in([(x0-a,z0+b),(x0+a,z0+b)],[(x0+a,z0-b),(x0-a,z0-b)],[(x0+a,z0+b),(x0+a,z0-b)],[(x0-a,z0-b),(x0-a,z0+b)]):
            if ins==0 and q[0][0]==q[1][0]:continue
            (p,r),(u,v)=q;s.poly([(p,e-t,r),(u,e-t,v),(u,e,v),(p,e,r)],PLASTER)
        s.poly([(x0-a,e-t,z0-b),(x0+a,e-t,z0-b),(x0+a,e-t,z0+b),(x0-a,e-t,z0+b)],WOOD)
    def window(s,x,y,z,nx,nz,w,h,det,shut=1,door=False):
        tx,tz=nz,-nx # tangent to the right seen from outside
        def P(a,b,o):return (x+tx*a+nx*o,y+b,z+tz*a+nz*o)
        s.poly([P(-w/2,-h/2,.03),P(w/2,-h/2,.03),P(w/2,h/2,.03),P(-w/2,h/2,.03)],WOOD if door else GLASS,[(0,1),(1,1),(1,0),(0,0)])
        if not det:
            if shut and not door:
                for sg in(-1,1):s.poly([P(sg*(w*.78)-w*.24,-h/2,.05),P(sg*(w*.78)+w*.24,-h/2,.05),P(sg*(w*.78)+w*.24,h/2,.05),P(sg*(w*.78)-w*.24,h/2,.05)],WOOD,[(0,1),(1,1),(1,0),(0,0)])
            return
        rot=math.atan2(tz,tx)
        f=.13
        for a,b,ww,hh in((-w/2-f/2,0,f/2,h/2+f),(w/2+f/2,0,f/2,h/2+f),(0,h/2+f/2,w/2,f/2)):s.box(P(a,b,.04),(ww,hh,.09),PLASTER,rot=rot,skip='b')
        s.box(P(0,-h/2-.07,.08),(w/2+.2,.07,.16),PLASTER,rot=rot,skip='b')
        if not door:
            s.box(P(0,0,.05),(.03,h/2,.02),WHITE,rot=rot,skip='btd');s.box(P(0,h*.12,.05),(w/2,.025,.02),WHITE,rot=rot,skip='blr')
            if shut:
                if shut==2:  # closed for the heat of the day
                    for sg in(-1,1):s.box(P(sg*w*.245,0,.13),(w*.24,h/2,.025),WOOD,rot=rot,skip='b',uv01=True)
                else:
                    g=.12 if shut==1 else .75
                    for sg in(-1,1):s.box(P(sg*(w/2+f*.6+math.cos(g)*w*.245),0,.10+math.sin(g)*w*.245),(w*.245,h/2,.025),WOOD,rot=rot+sg*g,skip='',uv01=True)
    def arr(s):return np.array(s.v,'f4'),np.array(s.i,'u4')
def house(seed,det):
    r=np.random.default_rng(seed);e=np.random.default_rng(seed+900);sh=lambda:int(e.choice([1,1,1,1,2,3])) if det else 1;m=M();pal=seed%10 in(0,3,7)
    if pal:fl=3;bays=int(r.integers(5,7));bw=r.uniform(2.35,2.7);d=r.uniform(9.,11.)      # the palaces of the captains: wide, regular, all stone
    else:fl=int(r.choice([2,2,2,3]));bays=int(r.integers(2,5));bw=r.uniform(2.3,2.9);d=r.uniform(6.6,9.2)
    w=bays*bw+.8;H=fl*r.uniform(2.9,3.3)+.3
    wm=STONE if pal or r.random()<.66 else PLASTER;m.wm=wm;B=7.
    for sg,ax in((1,'z'),(-1,'z'),(1,'x'),(-1,'x')):
        if ax=='z':p=[(-sg*w/2,-B,sg*d/2),(sg*w/2,-B,sg*d/2),(sg*w/2,H,sg*d/2),(-sg*w/2,H,sg*d/2)]
        else:p=[(sg*w/2,-B,sg*d/2),(sg*w/2,-B,-sg*d/2),(sg*w/2,H,-sg*d/2),(sg*w/2,H,sg*d/2)]
        m.poly(p,wm)
    hh=d/2*r.uniform(.42,.56);kind='h' if pal or r.random()<.4 else 'g';m.roof(w,d,H,hh,kind)
    if det and wm==PLASTER:
        for a in(-1,1):
            for b in(-1,1):m.box((a*w/2,H/2-1,b*d/2),(.22,H/2+1,.22),STONE,skip='td')
    fh=(H-.3)/fl;db=int(r.integers(bays))
    for f in range(fl):
        for b in range(bays):
            x=(b-(bays-1)/2)*bw;y=f*fh+fh*.54
            if f==0 and b==db:m.window(x,1.05,d/2,0,1,1.15,2.1,det,0,True)
            else:m.window(x,y,d/2,0,1,.95,1.45 if f or fl==1 else 1.15,det,sh())
            if b%2==0:m.window(-x,y,-d/2,0,-1,.85,1.2,det,sh())
        for sg in(1,-1):
            for q in(-1,1):
                if r.random()<.72:m.window(sg*w/2,f*fh+fh*.54,q*d*.23,sg,0,.85,1.3,det,sh())
    # small things that make every house its own: an awning, a step, flower pots, a bench, a low garden wall
    dx=(db-(bays-1)/2)*bw;m.box((dx,.02,d/2+.35),(.8,.16,.35),STONE,skip='bd')
    if seed%3==1:
        aw=min(1.5,w/2-abs(dx)-.1) if w/2-abs(dx)>1 else 1.;y0=2.75;y1=2.15;z0=d/2+.04;z1=d/2+1.75
        m.poly([(dx-aw,y1,z1),(dx+aw,y1,z1),(dx+aw,y0,z0),(dx-aw,y0,z0)],CLOTH,[(0,1),(aw*2.2,1),(aw*2.2,0),(0,0)]);m.poly([(dx-aw,y1-.01,z1),(dx-aw,y0-.01,z0),(dx+aw,y0-.01,z0),(dx+aw,y1-.01,z1)],CLOTH,[(0,1),(0,0),(aw*2.2,0),(aw*2.2,1)]);m.poly([(dx-aw,y1-.25,z1),(dx+aw,y1-.25,z1),(dx+aw,y1,z1),(dx-aw,y1,z1)],CLOTH,[(0,1),(aw*2.2,1),(aw*2.2,.8),(0,.8)])
        if det:
            for q in(-1,1):m.box((dx+q*(aw-.05),1.,z1-.05),(.025,1.15,.025),GLASS,skip='td')
    if det:
        for q in(-1,1):
            if e.random()<.6:m.prism((dx+q*1.05,d/2+.35),.17,.24,0,.42,8,TILES);m.dome((dx+q*1.05,d/2+.35),.34,.4,.5,10,8,3)
    if fl>1 and (pal or r.random()<.45):
        b=(int(r.integers(bays))-(bays-1)/2)*bw;y=fh*1.02;m.box((b,y,d/2+.55),(1.25,.08,.55),STONE,skip='b')
        if det:
            for k in range(11):m.box((b-1.2+.24*k,y+.5,d/2+1.05),(.018,.45,.018),GLASS,skip='td')
            m.box((b,y+.95,d/2+1.05),(1.25,.025,.03),GLASS)
    for _ in range(int(r.integers(1,3))):
        cx=r.uniform(-w*.32,w*.32);cz=r.uniform(-d*.2,d*.2);top=H+hh*(1-abs(cz)/(d/2))+.75;m.box((cx,top-.9,cz),(.32,.9,.32),PLASTER,skip='d');m.box((cx,top+.05,cz),(.4,.06,.4),TILES)
    if not pal and r.random()<.0:
        aw=w*.55;ah=2.7;m.box((w/2+aw/2-.2,ah/2-B/2,-.4),(aw/2,ah/2+B/2,d*.36),wm,skip='td');o=M();m.roof(aw,d*.72,ah,d*.36*.45,'h',.35,w/2+aw/2-.2,-.4);m.window(w/2+aw*.5,1.45,d*.36-.4,0,1,.9,1.2,det)
    if pal: # a stone band between the floors and a small gable in the middle of the roof
        for f in range(1,fl+1):m.box((0,f*fh+.05,0),(w/2+.09,.10,d/2+.09),STONE,skip='')
        m.box((0,H+.95,d/2-1.3),(1.5,.95,1.3),wm,skip='d');k=M();k.wm=wm;m.roof(3.0,2.6,H+1.9,.8,'g',.25,0,d/2-1.3);m.window(0,H+.95,d/2,0,1,.9,1.1,det,0)
    return m
def arches(m,c,r,y0,y1,n,ph,wd,det):
    for k in range(n):
        a=2*math.pi*(k+ph)/n;x,z=c[0]+math.cos(a)*r,c[1]+math.sin(a)*r
        nx,nz=math.cos(a),math.sin(a);tx,tz=nz,-nx;P=lambda u,v:(x+tx*u+nx*.03,v,z+tz*u+nz*.03);h=y1-y0-wd/2;pts=[P(-wd/2,y0),P(wd/2,y0),P(wd/2,y0+h)]+[P(math.cos(t)*wd/2,y0+h+math.sin(t)*wd/2) for t in np.linspace(0,math.pi,7)[1:-1]]+[P(-wd/2,y0+h)];m.poly(pts,GLASS,[(0,0)]*len(pts))
def tower(m,x,z,w,H,floors,spire,dome=False):
    m.wm=STONE;m.box((x,H/2-3,z),(w/2,H/2+3,w/2),STONE,skip='d')
    for f in range(1,floors+1):
        y=H*f/floors;m.box((x,y,z),(w/2+.28,.18,w/2+.28),PLASTER)
        for sx,sz in((0,1),(0,-1),(1,0),(-1,0)):
            big=f==floors;n=2 if big else 1
            for q in range(n):
                o=(q-(n-1)/2)*w*.42;yy=H*(f-1)/floors+H/floors*.5;m.window(x+sx*w/2+(sz*o),yy,z+sz*w/2-(sx*o),sx,sz,w*(.26 if big else .14),H/floors*(.6 if big else .3),1,0)
    y=H+.2
    if spire:m.prism((x,z),w*.46,w*.42,y,y+w*.75,8,STONE,ph=.5);arches(m,(x,z),w*.44*math.cos(math.pi/8),y+w*.12,y+w*.62,8,0,w*.17,1);m.prism((x,z),w*.5,0,y+w*.75,y+w*2.2,8,STONE,False,.5);m.box((x,y+w*2.35,z),(.05,.9,.05),GLASS);m.box((x,y+w*2.42,z),(.3,.05,.05),GLASS)
def nikola():
    m=M();tower(m,0,0,7.2,38,6,True);m.wm=STONE;m.box((13,5,-6),(9.,8.,7.),STONE,skip='td');m.roof(18,14,13,4.2,'g',.4,13,-6)
    for x in(7.5,13,18.5):m.window(x,7,1.,0,1,1.2,2.6,1,0)
    m.prism((23.,-6),6.4,6.4,-5,15,16,STONE);return m
def quay(m,pts,y0,y1,inset=1.1):
    n=len(pts);c=np.mean(pts,0)
    for k in range(n):
        a,b=pts[k],pts[(k+1)%n];A=[c[0]+(a[0]-c[0])*1.02,c[1]+(a[1]-c[1])*1.03];B=[c[0]+(b[0]-c[0])*1.02,c[1]+(b[1]-c[1])*1.03]
        m.poly([(B[0],y0,B[1]),(A[0],y0,A[1]),(a[0],y1,a[1]),(b[0],y1,b[1])],STONE)
    m.poly([(p[0],y1,p[1]) for p in pts[::-1]],PLASTER)
def gospa(): # Our Lady of the Rocks: +x towards the bell tower end
    m=M();P=[(-46,-7),(-30,-15),(4,-17),(34,-15),(45,-8),(46,3),(34,10),(2,12),(-34,8),(-46,2)];quay(m,P,-4,1.15)
    m.wm=STONE;m.box((8,4.6,-3),(9.5,3.6,5.4),STONE,skip='td');m.roof(19,10.8,8.2,3.2,'g',.35,8,-3)
    m.prism((20.5,-3),5.6,5.6,1,11.6,8,STONE,ph=.5);m.prism((20.5,-3),6.,6.,11.5,11.9,8,PLASTER,ph=.5);arches(m,(20.5,-3),5.62*math.cos(math.pi/8),7.2,10.4,8,0,1.3,1);m.dome((20.5,-3),5.5,11.9,5.3,DOME);m.prism((20.5,-3),.55,.55,17.,18.3,8,STONE);m.dome((20.5,-3),.6,18.3,.7,DOME,10,3)
    c=(27.5,-3.2);m.prism(c,2.3,2.2,1,15.4,18,STONE);m.prism(c,2.55,2.55,15.4,15.8,18,PLASTER);m.prism(c,2.1,2.1,15.8,19.4,12,STONE);arches(m,c,2.12*math.cos(math.pi/12),16.2,18.9,12,0,.62,1);m.prism(c,2.5,2.5,19.4,19.8,18,PLASTER);m.dome(c,2.15,19.8,2.7,DOME,16,5);m.prism(c,.06,.06,22.4,24.2,5,GLASS)
    for x in(2,8,14):m.window(x,5.4,2.4,0,1,1.,1.9,1,0)
    m.window(-1.5,4.,-3,-1,0,1.5,3.,1,0,True)
    for x0,w,d,h in((-11,16,7.,4.6),(-25,11,6.4,3.6)):
        m.box((x0,1+h/2,-5),(w/2,h/2,d/2),STONE,skip='td');m.roof(w,d,1+h,1.7,'h',.4,x0,-5)
        for k in range(int(w/3)):m.window(x0-w/2+1.7+k*3,1+h*.52,-5+d/2,0,1,.95,1.4,1,1)
    for k in range(9):m.box((-40+k*2.6,2.2,9.2-.0*k),(.12,1.,.12),STONE)
    return m
def djordje():
    m=M();P=[(-62,-8),(-44,-24),(-10,-29),(28,-27),(56,-16),(64,2),(48,20),(12,27),(-26,24),(-54,12)];quay(m,P,-5,2.4);m.wm=STONE
    for x0,z0,w,d,h,k in((-26,2,30,9,7.4,'g'),(-34,-12,9,20,6.4,'g'),(-6,-13,16,8,5.2,'g')):
        m.box((x0,2+h/2,z0),(w/2,h/2,d/2),STONE,skip='td')
        if w>=d:m.roof(w,d,2+h,d*.27,k,.4,x0,z0)
        else:
            t=M();t.wm=STONE;t.roof(d,w,2+h,w*.27,k,.4)
            b=len(m.v)
            for v in t.v:m.v.append([x0+v[2],v[1],z0-v[0],v[5],v[4],-v[3],*v[6:]])
            m.i+=[b+q for q in t.i]
        for q in range(max(1,int(w/3.4))):
            for f in(0,1) if h>6 else(0,):m.window(x0-w/2+1.8+q*3.4,2+1.7+f*3.1,z0+d/2,0,1,.9,1.3,1,1)
    m.box((-46,6.5,3),(1.,5.5,2.6),STONE);m.window(-46,10.2,5.6,0,1,.9,1.6,1,0)
    n=len(P)
    for k in range(n):
        a,b=np.array(P[k])*.96,np.array(P[(k+1)%n])*.96;mid=(a+b)/2;dl=b-a;L=np.hypot(*dl);m.box((mid[0],3.2,mid[1]),(L/2,1.1,.3),STONE,rot=math.atan2(dl[1],dl[0]),skip='d')
    return m
def boat(kind):
    m=M();m.wm=WHITE;L=5.4 if kind==0 else 10.5;W=1.0 if kind==0 else 1.6;n=10
    S=[]
    for k in range(n+1):
        t=k/n*2-1;w=W*(1-max(0,t)**2.4)*(.86 if t<-.9 else 1);S.append((t*L/2,w,.62+.28*max(0,t)**2,w*.62))
    for k in range(n):
        a,b=S[k],S[k+1]
        for sg in(1,-1):
            q=[(a[0],-.35,sg*a[3]*.6),(b[0],-.35,sg*b[3]*.6),(b[0],b[2],sg*b[1]),(a[0],a[2],sg*a[1])];m.poly(q if sg>0 else q[::-1],WHITE)
        q=[(a[0],a[2]-.12,a[1]*.93),(b[0],b[2]-.12,b[1]*.93),(b[0],b[2]-.12,-b[1]*.93),(a[0],a[2]-.12,-a[1]*.93)];m.poly(q,WOOD if kind==0 else WHITE)
    a=S[0];m.poly([(a[0],-.35,-a[3]*.6),(a[0],-.35,a[3]*.6),(a[0],a[2],a[1]),(a[0],a[2],-a[1])],WHITE)
    if kind==0:
        for x in(-1.2,.6):m.box((x,.5,0),(.16,.04,.85),WOOD)
        m.box((-2.7,.6,0),(.16,.42,.16),GLASS)
    else:
        m.box((.3,1.15,0),(1.9,.38,.95),WHITE,skip='d');m.box((.5,1.2,0),(1.6,.14,.97),GLASS,skip='td');m.prism((.9,0),.075,.05,.8,14.5,7,WHITE,False);m.box((-1.3,2.3,0),(2.2,.11,.12),WHITE);m.box((-1.3,2.45,0),(2.1,.14,.16),PLASTER)
        for q in((-5.1,.9),(5.2,1.)):  # stays
            a=np.array([q[0],q[1],0.]);b=np.array([.9,14.3,0]);o=np.array([0,0,.012]);m.poly([a-o,a+o,b+o,b-o],GLASS)
    return m

def ferry():
    """The small boats that take people to the island: a wooden hull, benches, a canvas roof on posts."""
    m=M();m.wm=WHITE;L=10.;n=16;S=[]
    for k in range(n+1):
        t=k/n*2-1;w=1.5*(1-max(0,t)**2.2)**.8*(1-.16*max(0,-t)**2);S.append((t*L/2,w,.72+.55*max(0,t)**2+.12*max(0,-t)**2,w*.55))
    for k in range(n):
        a,b=S[k],S[k+1]
        for sg in(1,-1):
            for (ya0,yb0,wa0,wb0),(ya1,yb1,wa1,wb1),mt in((( -.4,-.4,a[3]*.6,b[3]*.6),(.15,.15,a[1]*.9,b[1]*.9),WHITE),((.15,.15,a[1]*.9,b[1]*.9),(a[2],b[2],a[1],b[1]),WHITE),((a[2],b[2],a[1]+.05,b[1]+.05),(a[2]+.1,b[2]+.1,a[1]+.05,b[1]+.05),WOOD)):
                q=[(a[0],ya0,sg*wa0),(b[0],yb0,sg*wb0),(b[0],yb1,sg*wb1),(a[0],ya1,sg*wa1)];m.poly(q if sg>0 else q[::-1],mt)
        m.poly([(a[0],a[2]-.3,a[1]*.94),(b[0],b[2]-.3,b[1]*.94),(b[0],b[2]-.3,-b[1]*.94),(a[0],a[2]-.3,-a[1]*.94)],WOOD)
    a=S[0];m.poly([(a[0],-.4,-a[3]*.6),(a[0],-.4,a[3]*.6),(a[0],a[2],a[1]),(a[0],a[2],-a[1])],WHITE)
    for x in(-3.6,-1.3,1.):
        for z in(-1.15,1.15):m.box((x,1.55,z),(.03,1.05,.03),GLASS,skip='td')
    for sg in(1,-1):
        for up in(0,1):
            q=[(-4.,2.55,sg*1.35),(1.4,2.55,sg*1.35),(1.4,2.75,0),(-4.,2.75,0)];q=[(x,y-.02*(1-up),z) for x,y,z in q];uv=[(0,1),(5.4,1),(5.4,0),(0,0)];fl=(sg>0)==(up==1);m.poly(q if fl else q[::-1],CLOTH,uv if fl else uv[::-1])
        m.poly([(-4.,2.33,sg*1.36),(1.4,2.33,sg*1.36),(1.4,2.55,sg*1.36),(-4.,2.55,sg*1.36)][::sg],CLOTH,[(0,1),(5.4,1),(5.4,.8),(0,.8)][::sg])
    for x in(-3.2,-2.2,-1.2,-.2):m.box((x,.78,0),(.17,.05,1.05),WOOD)
    m.box((1.9,.95,0),(.35,.4,.45),WHITE,skip='d');m.box((2.15,1.5,0),(.03,.22,.42),GLASS)
    return m
