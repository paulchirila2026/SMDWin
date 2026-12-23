// takes "photographs" of a detailed tree from 8 sides: colour, direction of the surface, how much sky it sees
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <string.h>
typedef struct{float p[9],uv[6];int tex;float tint[3];}T; typedef unsigned char u8;
#define G 56
static float D[G][G][G],V[G][G][G];
static float tri(float x,float y,float z){x-=.5f;y-=.5f;z-=.5f;if(x<0)x=0;if(y<0)y=0;if(z<0)z=0;if(x>G-1.01f)x=G-1.01f;if(y>G-1.01f)y=G-1.01f;if(z>G-1.01f)z=G-1.01f;int i=x,j=y,k=z;float a=x-i,b=y-j,c=z-k;
#define Q(p,q,r) V[k+r][j+q][i+p]
 return ((Q(0,0,0)*(1-a)+Q(1,0,0)*a)*(1-b)+(Q(0,1,0)*(1-a)+Q(1,1,0)*a)*b)*(1-c)+((Q(0,0,1)*(1-a)+Q(1,0,1)*a)*(1-b)+(Q(0,1,1)*(1-a)+Q(1,1,1)*a)*b)*c;}
int main(int c,char**a){ // tris.bin tex.bin(1024 rgba x n) out size half
 FILE*f=fopen(a[1],"rb");fseek(f,0,2);long n=ftell(f)/sizeof(T);rewind(f);T*t=malloc(n*sizeof(T));fread(t,sizeof(T),n,f);fclose(f);
 f=fopen(a[2],"rb");fseek(f,0,2);long b=ftell(f);rewind(f);u8*x=malloc(b);fread(x,1,b,f);fclose(f);int S=atoi(a[4]);float H=atof(a[5]);const int SS=4;int W=S*SS;
 float vs=2*H/G; for(long i=0;i<n;i++){float*p=t[i].p;float ax=p[3]-p[0],ay=p[4]-p[1],az=p[5]-p[2],bx=p[6]-p[0],by=p[7]-p[1],bz=p[8]-p[2];float A=.5f*sqrtf(powf(ay*bz-az*by,2)+powf(az*bx-ax*bz,2)+powf(ax*by-ay*bx,2));int X=((p[0]+p[3]+p[6])/3+H)/vs,Y=(p[1]+p[4]+p[7])/3/vs,Z=((p[2]+p[5]+p[8])/3+H)/vs;if(X<0||Y<0||Z<0||X>=G||Y>=G||Z>=G)continue;D[Z][Y][X]+=A*.55f/(vs*vs*vs);}
 for(int z=0;z<G;z++)for(int y=0;y<G;y++)for(int xx=0;xx<G;xx++){float s=0,w=0;for(int k=0;k<17;k++){float el=k<8?.35f:k<16?.95f:1.57f,az=k*.785398f+(k>=8?.39f:0);float dx=cosf(el)*cosf(az),dy=sinf(el),dz=cosf(el)*sinf(az),od=0;for(int j=1;j<26;j++){int X=xx+.5f+dx*j,Y=y+.5f+dy*j,Z=z+.5f+dz*j;if(X<0||Y<0||Z<0||X>=G||Y>=G||Z>=G)break;od+=D[Z][Y][X];}float ww=.35f+dy;s+=ww*expf(-od*vs*.42f);w+=ww;}V[z][y][xx]=s/w;}
 float*z=malloc(W*W*4),*co=malloc(W*W*16),*no=malloc(W*W*16);u8*oc=calloc(S*S*8,4),*on=calloc(S*S*8,4);
 for(int k=0;k<8;k++){float an=-k*.78539816f,cs=cosf(an),sn=sinf(an);for(int i=0;i<W*W;i++)z[i]=-1e9;memset(co,0,W*W*16);memset(no,0,W*W*16);
  for(long i=0;i<n;i++){T*q=&t[i];float X[3],Y[3],Z[3];for(int j=0;j<3;j++){float px=q->p[j*3],py=q->p[j*3+1],pz=q->p[j*3+2];X[j]=((px*cs+pz*sn)/H*.5f+.5f)*W;Y[j]=(1-py/(2*H))*W;Z[j]=-px*sn+pz*cs;}
   float ar=(X[1]-X[0])*(Y[2]-Y[0])-(X[2]-X[0])*(Y[1]-Y[0]);if(fabsf(ar)<1e-7f)continue;float ia=1/ar;int x0=fmaxf(0,floorf(fminf(X[0],fminf(X[1],X[2])))),x1=fminf(W-1,ceilf(fmaxf(X[0],fmaxf(X[1],X[2])))),y0=fmaxf(0,floorf(fminf(Y[0],fminf(Y[1],Y[2])))),y1=fminf(W-1,ceilf(fmaxf(Y[0],fmaxf(Y[1],Y[2]))));
   float nx=0,ny=0,nz=0;int have=0;for(int y=y0;y<=y1;y++)for(int xx=x0;xx<=x1;xx++){float px=xx+.5f,py=y+.5f;float w1=((px-X[0])*(Y[2]-Y[0])-(X[2]-X[0])*(py-Y[0]))*ia,w2=((X[1]-X[0])*(py-Y[0])-(px-X[0])*(Y[1]-Y[0]))*ia,w0=1-w1-w2;if(w0<0||w1<0||w2<0)continue;float zz=w0*Z[0]+w1*Z[1]+w2*Z[2];int o=y*W+xx;if(zz<=z[o])continue;
    float u=w0*q->uv[0]+w1*q->uv[2]+w2*q->uv[4],v=w0*q->uv[1]+w1*q->uv[3]+w2*q->uv[5];u-=floorf(u);v-=floorf(v);u8*m=x+((long)q->tex*1024*1024+(int)(v*1023.99f)*1024+(int)(u*1023.99f))*4;if(m[3]<110)continue;
    if(!have){float ax=q->p[3]-q->p[0],ay=q->p[4]-q->p[1],az=q->p[5]-q->p[2],bx=q->p[6]-q->p[0],by=q->p[7]-q->p[1],bz=q->p[8]-q->p[2];float gx=ay*bz-az*by,gy=az*bx-ax*bz,gz=ax*by-ay*bx,l=sqrtf(gx*gx+gy*gy+gz*gz)+1e-12f;nx=(gx*cs+gz*sn)/l;ny=gy/l;nz=(-gx*sn+gz*cs)/l;if(nz<0){nx=-nx;ny=-ny;nz=-nz;}have=1;}
    z[o]=zz;float wx=w0*q->p[0]+w1*q->p[3]+w2*q->p[6],wy=w0*q->p[1]+w1*q->p[4]+w2*q->p[7],wz=w0*q->p[2]+w1*q->p[5]+w2*q->p[8];int A=(wx+H)/vs,B=wy/vs,C=(wz+H)/vs;A=A<0?0:A>=G?G-1:A;B=B<0?0:B>=G?G-1:B;C=C<0?0:C>=G?G-1:C;
    // half the direction of the leaf itself, half that of the crown seen as a whole (where the foliage thins out)
    float fa=(wx+H)/vs,fb=wy/vs,fc=(wz+H)/vs;float hx=tri(fa+2,fb,fc)-tri(fa-2,fb,fc),hy=tri(fa,fb+2,fc)-tri(fa,fb-2,fc)+.12f,hz=tri(fa,fb,fc+2)-tri(fa,fb,fc-2),hl=sqrtf(hx*hx+hy*hy+hz*hz)+1e-3f;hx/=hl;hy/=hl;hz/=hl;float vx=hx*cs+hz*sn,vz=-hx*sn+hz*cs;
    float mx=nx*.5f+vx*.8f,my=ny*.5f+hy*.8f+.1f,mz=nz*.5f+vz*.8f;float ml=sqrtf(mx*mx+my*my+mz*mz)+1e-6f;no[o*4]=mx/ml;no[o*4+1]=my/ml;no[o*4+2]=mz/ml;no[o*4+3]=tri((wx+H)/vs,wy/vs,(wz+H)/vs);for(int j=0;j<3;j++){float s=m[j]/255.f;co[o*4+j]=s*s*q->tint[j];}co[o*4+3]=1;}}
  for(int y=0;y<S;y++)for(int xx=0;xx<S;xx++){float s[8]={0};for(int j=0;j<SS;j++)for(int i=0;i<SS;i++){int o=((y*SS+j)*W+xx*SS+i)*4;for(int e=0;e<4;e++){s[e]+=co[o+e];s[4+e]+=no[o+e];}}long o=((long)k*S*S+(long)y*S+xx)*4;float A=s[3];if(A>0){for(int e=0;e<3;e++){oc[o+e]=fminf(255,sqrtf(s[e]/A)*255+.5f);on[o+e]=fmaxf(0,fminf(255,(s[4+e]/A*.5f+.5f)*255));}on[o+3]=s[7]/A*255;}oc[o+3]=A/(SS*SS)*255+.5f;}}
 f=fopen(a[3],"wb");fwrite(oc,1,(long)S*S*32,f);fwrite(on,1,(long)S*S*32,f);fclose(f);float mv=0;for(int i=0;i<G*G*G;i++)mv+=((float*)V)[i];printf("%ld tris\n",n);}
