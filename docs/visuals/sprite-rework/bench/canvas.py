"""A canvas in ship metres: solid height H, a floating slab T/B, albedo A (linear), material R (roughness), M (metal), K (paint key)."""
import numpy as np, cv2, ctypes, zlib, os
from math import *
lib=ctypes.CDLL(os.path.join(os.path.dirname(os.path.abspath(__file__)),'shade.so'))
OUT=int(os.environ.get('PXM',10)); SS=int(os.environ.get('SSAA',3)); P=OUT*SS
def lin(h):
    h=h.lstrip('#'); v=np.array([int(h[i:i+2],16)/255 for i in(0,2,4)]); return np.where(v<=.04045,v/12.92,((v+.055)/1.055)**2.4).astype(np.float32)
def srgb(c): c=np.clip(c,0,1); return np.where(c<=.0031308,c*12.92,1.055*np.power(c,1/2.4)-.055)
KEYS={}
def key(k): return KEYS.setdefault(k,len(KEYS)+1)
class Cv:
    def __init__(s,wm,hm,seed,mats):
        s.wm,s.hm=wm,hm; s.w,s.h=int(round(wm*OUT))*SS,int(round(hm*OUT))*SS
        s.H=np.zeros((s.h,s.w),np.float32);s.T=np.full_like(s.H,-99);s.B=np.full_like(s.H,99)
        s.A=np.zeros((s.h,s.w,3),np.float32);s.R=np.full_like(s.H,.6);s.M=np.zeros_like(s.H);s.K=np.zeros((s.h,s.w),np.uint8)
        s.tf=(0,0,0,0);s.mats=mats;s.seed=seed;s.stream('')
    def stream(s,tag): s.rng=np.random.default_rng(zlib.crc32((s.seed+'/'+tag).encode()))   # a feature's own stream: one knob never moves another's dice
    def noise(s,cell,oct=4,sx=1,h=None,w=None):
        h=h or s.h;w=w or s.w;o=np.zeros((h,w),np.float32);a=1;t=0
        for k in range(oct):
            c=max(cell/2**k,1.01);g=s.rng.random((int(h/c)+3,int(w/c/sx)+3),dtype=np.float32)
            o+=a*cv2.resize(g,(w,h),interpolation=cv2.INTER_CUBIC);t+=a;a*=.55
        return o/t-.5
    def at(s,x=0,y=0,a=0,z=0): s.tf=(x,y,a,z);return s
    def pts(s,q):
        X,Y,a,_=s.tf;a=radians(a);q=np.asarray(q,float);x,y=q[:,0],q[:,1]
        return np.stack([(X+x*cos(a)-y*sin(a)+s.wm/2)*P,(Y+x*sin(a)+y*cos(a)+s.hm/2)*P],1)
    def base(s,x,y):
        q=s.pts([(x,y)])[0].astype(int);return float(s.H[min(max(q[1],0),s.h-1),min(max(q[0],0),s.w-1)])
    def bb(s,q,pad):
        x0,y0=np.floor(q.min(0)-pad).astype(int);x1,y1=np.ceil(q.max(0)+pad).astype(int);return max(x0,0),max(y0,0),min(x1,s.w),min(y1,s.h)
    def mask(s,q,b):
        x0,y0,x1,y1=b;m=np.zeros((y1-y0,x1-x0),np.uint8);cv2.fillPoly(m,[np.round((q-[x0,y0])*16).astype(np.int32)],255,shift=4);return m
    def put(s,b,m,z,col,mat,thick=None):
        x0,y0,x1,y1=b;z=(z+s.tf[3]).astype(np.float32) if isinstance(z,np.ndarray) else np.full(m.shape,z+s.tf[3],np.float32);sl=np.s_[y0:y1,x0:x1]
        if isinstance(col,str): col=lin(col)
        w=m&(z>=np.maximum(s.H[sl],s.T[sl])-1e-4)
        if thick is None: s.H[sl]=np.where(m&(z>s.H[sl]),z,s.H[sl]); s.T[sl][w]=-99
        else: s.T[sl]=np.where(w,z,s.T[sl]);s.B[sl]=np.where(w,z-thick,s.B[sl])
        s.A[sl][w]=col;r,mt=s.mats.get(mat,s.mats['paint']);s.R[sl][w]=r;s.M[sl][w]=mt;s.K[sl][w]=key(mat)
    def poly(s,p,z,col,mat='paint',bev=.1,slope=1.,thick=None):
        q=s.pts(p);b=s.bb(q,3)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=s.mask(q,b);Z=np.float32(z)
        if bev: d=cv2.distanceTransform(cv2.copyMakeBorder(m,1,1,1,1,cv2.BORDER_CONSTANT),cv2.DIST_L2,5)[1:-1,1:-1]/P;Z=z-np.maximum(0,bev-d)*slope
        s.put(b,m>0,np.broadcast_to(Z,m.shape).astype(np.float32),col,mat,thick)
    def plated(s,p,plates,h,r,col,mat='turret'):
        """a body of flat plates: each edge's plate rises from h less its drop to the roof over its width"""
        q=s.pts(p);b=s.bb(q,3)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=s.mask(q,b)>0;yy,xx=np.mgrid[b[1]:b[3],b[0]:b[2]].astype(np.float32);C=s.pts([(0,0)])[0];xx=(xx+.5-C[0])/P;yy=(yy+.5-C[1])/P;a=radians(s.tf[2]);u=xx*cos(a)+yy*sin(a);v=-xx*sin(a)+yy*cos(a);Z=np.full(m.shape,h,np.float32)
        for e in plates:
            if e is None: continue
            mx,my,nx,ny,d,w=e;t=((mx*r-u)*nx+(my*r-v)*ny)/(w*r);Z=np.minimum(Z,h*(1-d)+np.maximum(t,0)*h*d)
        s.put(b,m,Z.astype(np.float32),col,mat)
    def dome(s,x,y,rx,ry,z,rise,col,mat='paint',ang=0):
        n=max(20,int(max(rx,ry)*16));c,k=cos(radians(ang)),sin(radians(ang));t=np.linspace(0,2*pi,n,endpoint=False)
        p=[(x+rx*cos(a)*c-ry*sin(a)*k,y+rx*cos(a)*k+ry*sin(a)*c) for a in t];q=s.pts(p);b=s.bb(q,2)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=s.mask(q,b)>0;C=s.pts([(x,y)])[0];yy,xx=np.mgrid[b[1]:b[3],b[0]:b[2]].astype(np.float32);xx=(xx+.5-C[0])/P;yy=(yy+.5-C[1])/P
        a=radians(ang+s.tf[2]);u=(xx*cos(a)+yy*sin(a))/rx;v=(-xx*sin(a)+yy*cos(a))/ry;d=np.clip(u*u+v*v,0,1)
        s.put(b,m,(z-rise*(1-np.sqrt(1-d))).astype(np.float32),col,mat)
    def well(s,p,z,col,mat='paint'):
        q=s.pts(p);b=s.bb(q,2)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=s.mask(q,b)>0;sl=np.s_[b[1]:b[3],b[0]:b[2]];s.H[sl][m]=z+s.tf[3];s.T[sl][m]=-99;s.A[sl][m]=lin(col) if isinstance(col,str) else col
        r,mt=s.mats.get(mat,s.mats['paint']);s.R[sl][m]=r;s.M[sl][m]=mt;s.K[sl][m]=key(mat)
    def ell(s,x,y,rx,ry,z,col,mat='paint',ang=0,**k): s.poly(s.epts(x,y,rx,ry,ang),z,col,mat,**k)
    @staticmethod
    def epts(x,y,rx,ry,ang=0,sq=2.):
        c,k=cos(radians(ang)),sin(radians(ang));o=[]
        for a in np.linspace(0,2*pi,max(20,int(max(rx,ry)*16)),endpoint=False):
            u=rx*copysign(abs(cos(a))**(2/sq),cos(a));v=ry*copysign(abs(sin(a))**(2/sq),sin(a));o.append((x+u*c-v*k,y+u*k+v*c))
        return o
    def box(s,x,y,l,w,z,col,mat='paint',ang=0,**k):
        c,n=cos(radians(ang)),sin(radians(ang));s.poly([(x+u*c-v*n,y+u*n+v*c) for u,v in((-l/2,-w/2),(l/2,-w/2),(l/2,w/2),(-l/2,w/2))],z,col,mat,**k)
    def cap(s,x0,y0,x1,y1,r0,r1,z,col,mat='paint',z1=None,fl=True):
        a,c=s.pts([(x0,y0),(x1,y1)])/P;b=s.bb(np.array([a,c])*P,max(r0,r1)*P+2)
        if b[2]<=b[0] or b[3]<=b[1]:return
        yy,xx=np.mgrid[b[1]:b[3],b[0]:b[2]].astype(np.float32);xx=(xx+.5)/P-a[0];yy=(yy+.5)/P-a[1];v=c-a;L2=v@v+1e-9
        t=np.clip((xx*v[0]+yy*v[1])/L2,0,1);d=np.hypot(xx-t*v[0],yy-t*v[1]);r=r0+(r1-r0)*t;zz=z+((z if z1 is None else z1)-z)*t
        s.put(b,d<np.maximum(r,.6/P),(zz+np.sqrt(np.maximum(r*r-d*d,0))).astype(np.float32),col,mat,2*max(r0,r1) if fl else None)
    def line(s,p,col,w=.06,al=.6,close=False,mat=None):
        q=s.pts(p);b=s.bb(q,w*P+3)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=np.zeros((b[3]-b[1],b[2]-b[0]),np.uint8);cv2.polylines(m,[np.round((q-[b[0],b[1]])*16).astype(np.int32)],close,255,max(1,round(w*P)),cv2.LINE_AA,4)
        m=(m/255.*al)[...,None].astype(np.float32);R=s.A[b[1]:b[3],b[0]:b[2]];R[:]=R*(1-m)+(lin(col) if isinstance(col,str) else col)*m
    def fill(s,p,col,al=1.,keys=None):
        q=s.pts(p);b=s.bb(q,2)
        if b[2]<=b[0] or b[3]<=b[1]:return
        m=s.mask(q,b)/255.*al;K=s.K[b[1]:b[3],b[0]:b[2]]
        if keys is not None: m=m*np.isin(K,[KEYS.get(k,255) for k in keys])
        m=m[...,None].astype(np.float32);R=s.A[b[1]:b[3],b[0]:b[2]];R[:]=R*(1-m)+(lin(col) if isinstance(col,str) else col)*m
