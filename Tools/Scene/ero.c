#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <string.h>
#define N 2048
static float h[N*N],flow[N*N],w[N*N];
static unsigned long long s=88172645463325252ULL;static inline float rnd(){s^=s<<13;s^=s>>7;s^=s<<17;return (s>>40)/16777216.f;}
int main(){FILE*f=fopen("h0.f4","rb");fread(h,4,N*N,f);fclose(f);f=fopen("sd.f4","rb");fread(w,4,N*N,f);fclose(f);
 const float cs=12.f;
 for(long d=0;d<9000000;d++){float x=rnd()*(N-3)+1,y=rnd()*(N-3)+1,dx=0,dy=0,v=1,wat=1,sed=0;
  for(int k=0;k<70;k++){int ix=x,iy=y;float fx=x-ix,fy=y-iy;int i=iy*N+ix;if(w[i]<0)break;
   float a=h[i],b=h[i+1],c=h[i+N],e=h[i+N+1];float gx=(b-a)*(1-fy)+(e-c)*fy,gy=(c-a)*(1-fx)+(e-b)*fx;
   float hh=a*(1-fx)*(1-fy)+b*fx*(1-fy)+c*(1-fx)*fy+e*fx*fy;
   dx=dx*.12f-gx*.88f;dy=dy*.12f-gy*.88f;float l=sqrtf(dx*dx+dy*dy);if(l<1e-4f)break;dx/=l;dy/=l;
   float nx=x+dx,ny=y+dy;if(nx<1||ny<1||nx>=N-2||ny>=N-2)break;int jx=nx,jy=ny;float gx2=nx-jx,gy2=ny-jy;int j=jy*N+jx;
   float h2=h[j]*(1-gx2)*(1-gy2)+h[j+1]*gx2*(1-gy2)+h[j+N]*(1-gx2)*gy2+h[j+N+1]*gx2*gy2;float dh=h2-hh;
   float cap=fmaxf(-dh/cs,.02f)*v*wat*5.f; flow[i]+=wat;
   if(sed>cap||dh>0){float q=dh>0?fminf(dh,sed):(sed-cap)*.25f;sed-=q;h[i]+=q*(1-fx)*(1-fy);h[i+1]+=q*fx*(1-fy);h[i+N]+=q*(1-fx)*fy;h[i+N+1]+=q*fx*fy;}
   else{float q=fminf((cap-sed)*.22f,-dh);sed+=q;
     for(int yy=-1;yy<=2;yy++)for(int xx=-1;xx<=2;xx++){int m=i+yy*N+xx;if(m<0||m>=N*N)continue;float r=hypotf(xx-fx,yy-fy);float ww=fmaxf(0,1.8f-r)/7.2f;h[m]-=q*ww;}}
   v=sqrtf(fmaxf(.1f,v*v-dh*.3f));if(v>4)v=4;wat*=.975f;x=nx;y=ny;}}
 f=fopen("h1.f4","wb");fwrite(h,4,N*N,f);fclose(f);f=fopen("flow.f4","wb");fwrite(flow,4,N*N,f);fclose(f);}
