import numpy as np,json,os,cv2
from PIL import Image
W='/home/claude/gx/';c=Image.new('RGB',(2048,1024),(120,150,180));tot=0
for k in range(16):
    d=np.fromfile(W+f'imp/{k}.bin','u1').reshape(2,8,512,512,4);col=np.concatenate(list(d[0]),1);nr=np.concatenate(list(d[1]),1);a=col[...,3:].astype('f4')/255
    def spread(rgb):
        acc=rgb.astype('f4')*a;out=acc.copy()/np.maximum(a,1e-3)*(a>.02);ow=(a[...,0]>.02)
        for s in(2,6,18,50):
            b=cv2.GaussianBlur(acc,(0,0),s);bw=cv2.GaussianBlur(a[...,0],(0,0),s);m=(~ow)&(bw>2e-3);out[m]=b[m]/bw[m][:,None];ow|=m
        return np.clip(np.where(a>.02,rgb,out),0,255).astype('u1')
    Image.fromarray(spread(col[...,:3])).save(W+f'pak/imp{k}.jpg',quality=86);nn=nr.copy();nn[a[...,0]==0]=[128,160,220,128];Image.fromarray(spread(nn[...,:3])).save(W+f'pak/imp{k}_n.jpg',quality=84)
    ao=spread(np.repeat(nr[...,3:],3,2))[...,0];Image.fromarray(np.dstack([col[...,3],ao,ao*0])).save(W+f'pak/imp{k}_a.png');tot+=sum(os.path.getsize(W+f'pak/imp{k}{e}') for e in('.jpg','_n.jpg','_a.png'))
    im=Image.fromarray(np.dstack([(col[:512,:512,:3]*(.35+.65*nr[:512,:512,3:]/255.)).astype('u1'),col[:512,:512,3]]),'RGBA').resize((256,256),Image.LANCZOS)
    c.paste(im,(k%8*256,k//8*256),im);b=im.resize((64,64),Image.LANCZOS);c.paste(b,(k%8*256,600+k//8*80),b)
c.crop((0,0,2048,760)).save('/tmp/im.png');print('MB',tot/1e6,json.load(open(W+'imp/half.json')))
