import numpy as np
from scipy import ndimage as nd
from PIL import Image
import subprocess,os
N=2048;px=12.
b=np.load('base.npy').astype('f8');w=np.load('water.npy')>.5
w=nd.binary_opening(w,iterations=1)
sd=(nd.distance_transform_edt(~w)-nd.distance_transform_edt(w))*px
sd=nd.gaussian_filter(sd,1.0)
rng=np.random.default_rng(5)
def noise(scale,ridge,seed):
    r=np.random.default_rng(seed);n=int(N*px/scale)+4
    g=r.standard_normal((n,n));t=(np.arange(N))*px/scale+1.5
    v=nd.map_coordinates(g,np.meshgrid(t+warpx/scale*.0,t,indexing='ij') if False else [T0/scale+1.5,T1/scale+1.5],order=3,mode='reflect')
    v/=v.std();return 1-np.abs(v)*1.1 if ridge else v
yy,xx=np.mgrid[0:N,0:N]*px
def smooth(s,seed):
    r=np.random.default_rng(seed);n=int(N*px/s)+4;g=r.standard_normal((n,n));return nd.map_coordinates(g,[yy/s+1,xx/s+1],order=3,mode='reflect')
T0=np.clip(yy+smooth(500,1)*110,0,N*px);T1=np.clip(xx+smooth(500,2)*110,0,N*px)
gy,gx=np.gradient(nd.gaussian_filter(b,3),px);sl=np.hypot(gx,gy)
amp=np.clip(sl*1.6,.04,1)
d=noise(1500,True,21)*95+noise(620,True,11)*62+noise(290,True,12)*28+noise(130,True,13)*11+noise(60,False,14)*3.2+noise(30,False,15)*1.5
land=np.clip(sd/420,0,1);land=land*land*(3-2*land)
h=b*np.clip(sd/110,0,1)**.8+d*amp*land
h=np.where(sd>0,np.maximum(h,0)*1+np.minimum(sd*.16,5.5),0)
h=np.where(sd>0,h,np.maximum(sd*.13,-42))
h.astype('f4').tofile('h0.f4');sd.astype('f4').tofile('sd.f4')
subprocess.run(['./ero'],check=True)
h1=np.fromfile('h1.f4','f4').reshape(N,N);fl=np.fromfile('flow.f4','f4').reshape(N,N)
h1=np.where(sd>0,np.maximum(h1,np.minimum(sd*.1,2.2)),h)
# despeckle
med=nd.median_filter(h1,3);h1=np.where(np.abs(h1-med)>9,med,h1)
np.save('H.npy',h1.astype('f4'));np.save('F.npy',np.log1p(fl).astype('f4'))
sh=np.clip(.55+(np.gradient(h1,axis=1)-np.gradient(h1,axis=0))/px*.7,0,1)*255
im=np.stack([sh]*3,-1);im[sd<=0]=(40,80,150)
c=im[500:1300,900:1800].astype('uint8');Image.fromarray(c).save('dem2.png');print(h1.min(),h1.max())
