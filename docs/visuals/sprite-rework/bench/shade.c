// sun visibility (soft, several samples) and AO over a solid height H plus one floating slab (T top, B bottom; T<-50 none)
#include <math.h>
#include <stdlib.h>
void shade(const float*H,const float*T,const float*B,int w,int h,float ppm,const float*sun,int ns,float*sh,float*ao){
 float hm=0;for(long i=0;i<(long)w*h;i++){if(H[i]>hm)hm=H[i];if(T[i]>hm)hm=T[i];}
 int cw=w/16+1,chh=h/16+1;float*G=calloc(cw*chh,4),*Q=calloc(cw*chh,4);
 for(int y=0;y<h;y++)for(int x=0;x<w;x++){long i=(long)y*w+x;float m=fmaxf(H[i],T[i]);float*g=&G[(y/16)*cw+x/16];if(m>*g)*g=m;}
 for(int y=0;y<chh;y++)for(int x=0;x<cw;x++){float m=0;for(int j=-1;j<2;j++)for(int i=-1;i<2;i++){int Y=y+j,X=x+i;if(X>=0&&Y>=0&&X<cw&&Y<chh&&G[Y*cw+X]>m)m=G[Y*cw+X];}Q[y*cw+x]=m;}
 #pragma omp parallel for schedule(dynamic,8)
 for(int y=0;y<h;y++)for(int x=0;x<w;x++){
  long i=(long)y*w+x;float z0=fmaxf(H[i],T[i]);int hit=0;
  for(int k=0;k<ns;k++){float lx=sun[3*k],ly=sun[3*k+1],lz=sun[3*k+2],hl=sqrtf(lx*lx+ly*ly),dx=lx/hl,dy=ly/hl,sl=lz/hl/ppm;
   float d=1.5f+((x*7+y*13+k*5)%8)*.15f;
   for(;;){float z=z0+.05f+d*sl;if(z>hm)break;int X=x+dx*d+.5f,Y=y+dy*d+.5f;if(X<0||Y<0||X>=w||Y>=h)break;if(z>Q[(Y/16)*cw+X/16]){d+=15;continue;}long j=(long)Y*w+X;
    if(H[j]>z||(T[j]>z&&B[j]<z)){hit++;break;}d+=d<60?1.2f:2.2f;}}
  sh[i]=1.f-(float)hit/ns;
  if((x&1)||(y&1))continue;
  float a=0;for(int k=0;k<12;k++){float t=(k+((x/2+y/2*2)%4)*.25f)*.5236f,dx=cosf(t),dy=sinf(t),m=0;
   for(float d=2;d<ppm*6;d*=1.45f){int X=x+dx*d,Y=y+dy*d;if(X<0||Y<0||X>=w||Y>=h)break;long j=(long)Y*w+X;float q=(H[j]-z0)*ppm/d;if(q>m)m=q;}
   a+=1.f-m/sqrtf(1+m*m);}
  a/=12;ao[i]=a;if(x+1<w)ao[i+1]=a;if(y+1<h){ao[i+w]=a;if(x+1<w)ao[i+w+1]=a;}
 } free(G);free(Q);}
