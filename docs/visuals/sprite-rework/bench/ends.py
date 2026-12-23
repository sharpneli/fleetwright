import os;os.environ.setdefault('PXM','10')
from ship import *;from light import *;from sheets import text
OUTL=(90,230,255)
def dash(im,p,col,on=7,off=6):
    acc=0;q=[p[0]]
    for a,b in zip(p[:-1],p[1:]):
        n=max(1,int(hypot(*(b-a))/1.5));q+=[a+(b-a)*t for t in np.linspace(1/n,1,n)]
    for a,b in zip(q[:-1],q[1:]):
        if acc%(on+off)<on: cv2.line(im,tuple(np.round(a*16).astype(int)),tuple(np.round(b*16).astype(int)),col,1,cv2.LINE_AA,4)
        acc+=hypot(*(b-a))
def foam(s,bg,c):
    """a plain bow wave and side foam off the waterline, so the overhang shows"""
    h,w=bg.shape[:2];m=np.zeros((h,w),np.uint8);x=s.wlx;y=s.wlw;p=np.array([[ (a+c.wm/2)*OUT,(b+c.hm/2)*OUT] for a,b in list(zip(x,y))+list(zip(x[::-1],-y[::-1]))]);cv2.fillPoly(m,[np.round(p*16).astype(np.int32)],255,cv2.LINE_AA,4)
    d=cv2.distanceTransform(255-m,cv2.DIST_L2,5)/OUT;xx=((np.arange(w)+.5)/OUT-c.wm/2)/s.v['L'];r=np.random.default_rng(3);n=sum(cv2.resize(r.random((int(h/q)+2,int(w/q/1.6)+2),dtype=np.float32),(w,h),interpolation=cv2.INTER_CUBIC)*a for q,a in((16,.45),(7,.35),(3,.2)))
    aft=np.clip(.5-xx,0,1)[None];wide=.9+3.2*aft**.8;den=np.exp(-(d/wide)**2)*(.35+.65*np.clip((xx+.05)/.45,0,1)[None])+np.exp(-((d-22*aft-.2)/(.7+3*aft))**2)*np.clip((xx-.22)/.2,0,1)[None]*.9
    f=np.clip((den-(1-n)*.75)/.28,0,1)[...,None]*.8;return bg*(1-f)+np.array([.80,.86,.88],np.float32)*f
def render(n,ends=None,pad=0):
    s=Ship(n,ends=ends);c=s.build();ca,aa,sd=shade(c);h,w=aa.shape;im=over(ca,aa,sd,foam(s,sea(w,h,OUT,seed=6),c));px=lambda q:np.array([[(a+c.wm/2)*OUT,(b+c.hm/2)*OUT] for a,b in q]);return s,c,im,px
def lines(s,im,px):
    i8=(np.clip(im,0,1)*255).astype(np.uint8).copy();h=[tuple(p) for p in s.hull0];dash(i8,px(h+h[:1]),OUTL);dash(i8,px([(a,b) for a,b in zip(s.wlx,s.wlw)]),(255,190,90),3,4);dash(i8,px([(a,-b) for a,b in zip(s.wlx,s.wlw)]),(255,190,90),3,4);return i8/255.
def off(s,sg):
    """how far the drawn deck's edge stands outside the hitbox's outline at one end, and inside it: true distances, m"""
    from scipy.spatial import cKDTree
    L=s.v['L'];d=s.deckform;a=d.xs(n=4000);b=np.linspace(-L/2,L/2,6000);w=d.half(a);h=np.interp(b,*s.base_dk);A=np.stack([a,w],1);H=np.stack([b,h],1)
    caps=lambda e,q:np.stack([np.full(60,e),np.linspace(0,q,60)],1);A=np.vstack([A,caps(d.x0,w[1]),caps(d.x1,0)]);H=np.vstack([H,caps(-L/2,h[1]),caps(L/2,0)])
    A=A[A[:,0]*sg>.1*L];H=H[H[:,0]*sg>.1*L];ih=(np.abs(A[:,0])<L/2)&(A[:,1]<np.interp(A[:,0],b,h));ia=(H[:,0]>d.x0)&(H[:,0]<d.x1)&(H[:,1]<np.interp(H[:,0],a,w))
    o=cKDTree(H).query(A)[0][~ih];i=cKDTree(A).query(H)[0][~ia];return (o.max() if len(o) else 0),(i.max() if len(i) else 0)
def stats(s,sg): o,i=off(s,sg);return 'off the hitbox: %.1f m out, %.1f m in'%(o,i)
BOWS=[('pennsylvania','straight','Generic, Great War'),('iron_duke','plough','Portsmouth, Great War'),('derfflinger','ram','Kiel to 1918; the Victorians'),('courbet','bluff','Toulon, Great War'),('kongo','clipper','Kure, Great War; Brooklyn'),('nagato','spoon','Kure, treaty; Kronstadt; Karlskrona'),('bismarck','atlantic','Kiel, WWII; Toulon, WWII'),('iowa','needle','Brooklyn, WWII'),('yamato','wave','Kure, WWII')]
STERNS=[('derfflinger','round','Kiel'),('iron_duke','oval','Portsmouth; La Spezia'),('courbet','canoe','Toulon to 1918; Kure to 1936'),('pennsylvania','counter','Brooklyn to 1936'),('iowa','broad','Brooklyn, WWII; La Spezia'),('richelieu','transom','Toulon, WWII; Portsmouth, WWII'),('yamato','narrow','Kure, WWII')]
if __name__=='__main__':
    import sys;os.makedirs('ends',exist_ok=True)
    W,H=520,400;tiles=[];C={}
    for lst,sg in((BOWS,1),(STERNS,-1)) if len(sys.argv)>1 else ():
        for n,e,who in lst:
            if len(sys.argv)>1 and sys.argv[1]!=n: continue
            st=HU.style(json.load(open(S+n+'/view.json'))['look']['Navy'],json.load(open(S+n+'/view.json'))['look']['Era'],30);en=(e,st[1]) if sg>0 else (st[0],e);ky=(n,en)
            if ky not in C: C.clear();s,c,im,px=render(n,en);C[ky]=(s,lines(s,im,px))
            s,im=C[ky];h,w=im.shape[:2];x=int((s.v['L']/2*sg+s.cv.wm/2)*OUT);x0=(x-W+70) if sg>0 else x-70;t=im[h//2-H//2:h//2-H//2+H,x0:x0+W] if h>=H else np.pad(im,((H,H),(0,0),(0,0)),mode='edge')[h//2+H-H//2:h//2+H-H//2+H,x0:x0+W]
            np.savez('ends/%d_%s.npz'%(sg,e),t=t,x=[e,who+' ('+s.v['name'].split('-like')[0].split(' (')[0]+')',stats(s,sg)]);print(n,en,stats(s,sg),flush=True)
    if len(sys.argv)>1: raise SystemExit
    for lst,sg in((BOWS,1),(STERNS,-1)):
        for n,e,who in lst: z=np.load('ends/%d_%s.npz'%(sg,e));tiles.append([sg,z['t'],*map(str,z['x'])])
    import ship as SH
    class NoCv:
        def __init__(s,*a): pass
    SH.Cv=NoCv
    for t,(n,e,_) in zip(tiles,BOWS+STERNS): v=json.load(open(S+n+'/view.json'))['look'];st=HU.style(v['Navy'],v['Era'],30);t[4]=stats(Ship(n,ends=(e,st[1]) if t[0]>0 else (st[0],e)),t[0]);print(e,t[4])
    for sg,nm in((1,'bows'),(-1,'sterns')):
        q=[t for t in tiles if t[0]==sg];cols=3;rows=(len(q)+2)//3;cv=np.full((rows*(H+6)-6,cols*(W+6)-6,3),.05,np.float32);T=[]
        for i,(_,t,e,who,st) in enumerate(q): y,x=(i//3)*(H+6),(i%3)*(W+6);cv[y:y+H,x:x+W]=t;T+=[(x+12,y+8,e.capitalize(),20,True),(x+12,y+34,who,15,False),(x+12,y+H-26,st,14,False)]
        text(cv,T).save('sheets/%s.png'%nm)
