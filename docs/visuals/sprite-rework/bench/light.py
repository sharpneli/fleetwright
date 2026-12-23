"""The game's light: ShipLight.cs's LightTable numbers and shiplight.glsl's shading, on a bench canvas."""
from canvas import *
SUNZ=np.array([.80,.78,.74]);EXT=np.array([.09,.15,.30]);SKY=np.array([.20,.22,.26]);SEA=np.array([.05,.09,.11]);DUSK=np.array([.17,.135,.13]);SDUSK=np.array([.03,.04,.06])
def shade(c,az=232,el=46,gain=1.28,key_=1.,sky=1.,mode='lit',moon=False,sharp=.35):
    """az: where the light comes from, degrees clockwise from the bow (0 = ahead, 90 = starboard); el its height"""
    e=radians(el);L=np.array([cos(radians(az))*cos(e),sin(radians(az))*cos(e),sin(e)]);S=[]
    for k in range(7): a=k*2.4;r=.03*sqrt((k+.5)/7);S.append(L+np.array([cos(a)*r,sin(a)*r,0]))
    S=np.ascontiguousarray(np.array(S,np.float32));sh=np.zeros_like(c.H);ao=np.ones_like(c.H);f=lambda a:a.ctypes.data_as(ctypes.c_void_p)
    lib.shade(f(c.H),f(c.T),f(c.B),c.w,c.h,ctypes.c_float(P),f(S),len(S),f(sh),f(ao));ao=cv2.GaussianBlur(ao,(0,0),2)
    Z=np.maximum(c.H,c.T);ins=Z>.05;gx=cv2.Sobel(Z,cv2.CV_32F,1,0,ksize=3)*P/8;gy=cv2.Sobel(Z,cv2.CV_32F,0,1,ksize=3)*P/8;g=np.hypot(gx,gy);k=np.minimum(1,1.6/np.maximum(g,1e-6));gx*=k;gy*=k
    nz=1/np.sqrt(1+gx*gx+gy*gy);nx,ny=-gx*nz,-gy*nz;nl=np.clip(nx*L[0]+ny*L[1]+nz*L[2],0,None).astype(np.float32)
    am=1/max(sin(e),.03)-1;sun=(SUNZ*np.exp(-EXT*am)*key_*gain).astype(np.float32);d=min(1,max(0,sin(e)/.35));skc=((DUSK*(1-d)+SKY*d)*sky*gain).astype(np.float32);sec=((SDUSK*(1-d)+SEA*d)*sky*gain).astype(np.float32)
    if moon: sun=np.array([.78,.87,1.],np.float32)*.13;skc=np.array([.018,.024,.036],np.float32);sec=skc*.4
    L=L.astype(np.float32);nz=nz.astype(np.float32);nx=nx.astype(np.float32);ny=ny.astype(np.float32)
    A=np.clip(c.A,0,1);M=c.M[...,None];hem=(nz*.5+.5)[...,None]
    amb=(sec*(1-hem)+skc*hem)*ao[...,None];col=A*(1-M)*amb
    H=L+[0,0,1];H=(H/np.linalg.norm(H)).astype(np.float32);nh=np.clip(nx*H[0]+ny*H[1]+nz*H[2],0,1);a=np.clip(c.R,.05,1)**2;a2=a*a;dd=nh*nh*(a2-1)+1;vis=.5/(nl*np.sqrt(nz*nz*(1-a2)+a2)+nz*np.sqrt(nl*nl*(1-a2)+a2)+1e-5);vh=float(H[2])
    f0=.04*(1-M)+A*M;fr=f0+(1-f0)*(1-vh)**5;sp=np.minimum((a2/(dd*dd))*vis,12)[...,None]*fr
    col+=(A*(1-M)+sp)*sun*(nl*sh)[...,None];col+=f0*skc*ao[...,None]*.8
    if moon: y=(col@np.array([.03,.55,.42],np.float32))[...,None];col=.35*col+.65*y*np.array([.62,.86,1.45],np.float32)
    kn=.8;col=np.minimum(col,kn)+(1-kn)*(1-np.exp(-np.maximum(col-kn,0)/(1-kn)))
    if mode=='albedo': col=A
    if mode=='normal': col=np.dstack([nx*.5+.5,ny*.5+.5,nz*.5+.5])**2.2
    if mode=='height': col=np.repeat((Z/Z.max())[...,None],3,2)**2.2
    if mode=='rough': col=np.repeat((c.R)[...,None],3,2)**2.2
    al=ins.astype(np.float32);sz=(c.w//SS,c.h//SS);ca=cv2.resize(col.astype(np.float32)*al[...,None],sz,interpolation=cv2.INTER_AREA);aa=cv2.resize(al,sz,interpolation=cv2.INTER_AREA)
    ca=srgb(ca/np.maximum(aa,1e-3)[...,None]).astype(np.float32)
    if mode=='lit' and sharp: bl=cv2.GaussianBlur(ca,(0,0),1.);ca=np.clip(ca+sharp*(ca-bl)*(aa>.99)[...,None],0,1)
    sd=cv2.GaussianBlur(cv2.resize(1-sh,sz,interpolation=cv2.INTER_AREA),(0,0),1.2)
    return ca.astype(np.float32),aa,sd
def sea(w,h,ppm=10,night=False,seed=3,low=False):
    r=np.random.default_rng(seed);o=np.zeros((h,w),np.float32);a=1
    for cell,sx in((30,2.2),(14,2),(6,1.8),(2.6,1.6),(1.2,1.3)):
        q=max(cell*ppm/10,1.05);g=r.random((int(h/q)+3,int(w/q*sx/2)+3),dtype=np.float32);o+=a*(cv2.resize(g,(w,h),interpolation=cv2.INTER_CUBIC)-.5);a*=.72
    b=np.array([.105,.215,.265]) if not night else np.array([.022,.036,.055]);b=b if not low else np.array([.10,.17,.21])
    return np.clip(b*(1+.20*o[...,None])+(0.03 if not night else .008)*np.clip(o-.55,0,1)[...,None],0,1).astype(np.float32)
def over(ca,aa,sd,bg,op=.62): b=bg*(1-op*sd[...,None]);return b*(1-aa[...,None])+ca*aa[...,None]
def save(p,im): cv2.imwrite(p,(np.clip(im,0,1)[...,::-1]*255+.5).astype(np.uint8))
