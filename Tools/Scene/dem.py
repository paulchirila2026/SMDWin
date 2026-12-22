# The relief of the scene. Coast line: ASTER Water Body Dataset (NASA / METI, free to use). Heights: known summits, ridges, passes and
# plains, joined into a smooth surface; dem2.py adds the fine forms and the erosion.
import numpy as np, math
from PIL import Image
from scipy import ndimage as nd
from scipy.interpolate import RBFInterpolator
Image.MAX_IMAGE_PIXELS=None
att=np.array(Image.open('dem/ASTWBDV001_N42E018_att.tif'));lat0,lon0=42.4866,18.6910;SIZE=24576.;N=2048;px=SIZE/N;kx=111320*math.cos(math.radians(lat0))
j=(np.arange(N)+.5)*px-SIZE/2;xx,zz=np.meshgrid(j,j);r=(43-(lat0-zz/111100.))*3600;c=(lon0+xx/kx-18)*3600
w=nd.map_coordinates((att==1).astype(float),[r,c],order=1);np.save('water.npy',w.astype('f4'));W=w>.5
sd=(nd.distance_transform_edt(~W)-nd.distance_transform_edt(W))*px
L=[[(42.4965,18.6905,330),(42.5005,18.697,640),(42.503,18.7075,873),(42.505,18.721,810),(42.5045,18.737,760),(42.500,18.751,620),(42.4965,18.762,400)],
[(42.515,18.712,560),(42.528,18.728,640),(42.545,18.745,760),(42.56,18.78,980),(42.575,18.81,1100)],[(42.528,18.69,330),(42.54,18.70,600),(42.556,18.69,720),(42.58,18.70,640)],
[(42.503,18.775,760),(42.495,18.787,930),(42.478,18.791,1010),(42.462,18.795,1050),(42.447,18.796,1020),(42.437,18.794,1098),(42.425,18.797,960),(42.415,18.804,965),(42.408,18.812,1300),(42.399,18.818,1749),(42.394,18.836,1657)],
[(42.525,18.785,1010),(42.515,18.81,1080),(42.485,18.815,1000),(42.455,18.82,930),(42.433,18.826,890)],
[(42.4755,18.6965,190),(42.466,18.709,500),(42.4555,18.7215,690),(42.447,18.7305,765),(42.435,18.742,720),(42.421,18.7545,480),(42.406,18.765,230),(42.392,18.775,160)],
[(42.4765,18.677,210),(42.4775,18.66,480),(42.4785,18.640,770),(42.478,18.615,690),(42.4785,18.59,600),(42.483,18.565,760)],
[(42.569,18.545,1894),(42.552,18.55,1700),(42.535,18.553,1660),(42.53,18.565,1300),(42.542,18.60,1120),(42.526,18.62,900),(42.511,18.632,690)],[(42.499,18.553,1380),(42.51,18.57,1150),(42.516,18.60,880)],
[(42.391,18.595,330),(42.380,18.62,480),(42.377,18.64,560),(42.383,18.665,330)]]
F=[(42.422,18.716,8),(42.411,18.722,10),(42.400,18.728,14),(42.388,18.740,22),(42.493,18.640,30),(42.503,18.652,210),(42.5175,18.696,40),(42.418,18.7705,14),(42.4895,18.768,60),(42.56,18.65,860),(42.585,18.62,1050),(42.59,18.75,850),(42.47,18.565,190),(42.462,18.60,90),(42.459,18.64,60)]
P=[];H=[]
def add(la,lo,h):P.append(((lo-lon0)*kx,-(la-lat0)*111100));H.append(h)
for l in L:
    for a,b in zip(l[:-1],l[1:]):
        for t in np.linspace(0,1,5)[:-1]:add(*(np.array(a)*(1-t)+np.array(b)*t))
    add(*l[-1])
for f in F:add(*f)
edge=W&~nd.binary_erosion(W);ey,ex=np.nonzero(edge);s=np.random.default_rng(1).permutation(len(ey))[:900]
P+=[(j[ex[i]],j[ey[i]]) for i in s];H+=[0.]*len(s);P=np.array(P);H=np.array(H,float)
g=np.linspace(-SIZE/2,SIZE/2,257);gx,gz=np.meshgrid(g,g);v=RBFInterpolator(P/1000,H,kernel='linear',smoothing=.02)(np.stack([gx.ravel(),gz.ravel()],1)/1000).reshape(257,257)
b=nd.zoom(v,N/257,order=3)[:N,:N];b=nd.gaussian_filter(b,5);b=np.maximum(b,0)
np.save('base.npy',b.astype('f4'));print(b.max(),b[(np.abs(zz+1820)<60)&(np.abs(xx-1370)<60)].mean())
