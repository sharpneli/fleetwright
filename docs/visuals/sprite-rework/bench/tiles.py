import os;os.environ['PXM']='20';os.environ['SSAA']='2'
from ship import *;import light as LI,turrets as TU
from sheets import text
T=[('iron_duke','Portsmouth, Great War',None,None),('kgv','Portsmouth, WWII',None,'t4'),('derfflinger','Kiel, Great War',None,None),('bismarck','Kiel, WWII',None,None),('pennsylvania','Brooklyn, Great War',None,None),('iowa','Brooklyn, WWII',None,None),
('kongo','Kure, Great War',None,None),('yamato','Kure, WWII',None,None),('danton','Toulon, Great War',None,None),('richelieu','Toulon, WWII',None,None),('dante','La Spezia, Great War',None,None),('littorio','La Spezia, WWII',None,None),
('borodino','Kronstadt',None,None),('tegetthoff','Pola','spade',None),('sverige','Karlskrona, Suomenlinna',None,None),('dingyuan','Drum: Weihaiwei, Ferrol',None,None),('duilio','La Spezia, Victorian',None,None),('brennus','Toulon, Victorian',None,None)]
W,H=500,330;UR=92;cols=3;rows=6
def tile(n,name,look,want):
    s=Ship(n,look=look,wear=.45);v=s.v;ts=[(k,t) for k,t in v['types'].items() if t['Shape']=='bb' and (not want or k.startswith(want))];k,t=max(ts,key=lambda q:q[1]['CalibreMm']*10+q[1]['Barrels']);r=t['R'];s.cap={}
    w=W*r/UR+2;h=H*r/UR+2;s.cv=c=Cv(w,h,n+'tile',MATS);wood=s.wood;c.poly([(-w/2,-h/2),(w/2,-h/2),(w/2,h/2),(-w/2,h/2)],4,s.c['wood'] if wood else s.c['deck'],'wood' if wood else 'deck',bev=0)
    dz,s.v['dazzle'],s.v['funnels']=v['dazzle'],[],[];s.v['L']=0.1
    s.surface.__func__;s.rustfree=True
    try: s.surface()
    except Exception as e: print(n,'surface',e)
    ox=-.52*r;c.ell(ox,0,.8*r,.8*r,4.6,s.c['barbette']*1.2,'turret',bev=.15);s.mount(dict(x=ox,y=0,Id='x',Type=k,RestDeg=0,TopM=4.9+t['h']));s.grime()
    ca,aa,sd=LI.shade(c,az=225,el=44,sharp=.25);im=cv2.resize(ca,None,fx=UR/r/OUT,fy=UR/r/OUT,interpolation=cv2.INTER_AREA);y0=(im.shape[0]-H)//2;x0=(im.shape[1]-W)//2;im=im[y0:y0+H,x0:x0+W].copy()
    pts,_=TU.body(s.tl,9,r);hb=[(x/r,y/r) for x,y in t['hbody']];o,i=TU.deviation(pts,hb);L=np.array([((x-.52)*UR+W/2,y*UR+H/2) for x,y in hb]);im8=(im*255).astype(np.uint8).copy();P2=np.round(L*16).astype(np.int32)
    pp=np.vstack([dense for dense in [np.array(TU.dense(hb,24))]]);pp=(np.stack([(pp[:,0]-.52)*UR+W/2,pp[:,1]*UR+H/2],1))
    acc=0
    for a,b in zip(pp,np.roll(pp,-1,0)):
        d=hypot(*(b-a))
        if int(acc/7)%2==0: cv2.line(im8,tuple(np.round(a*16).astype(int)),tuple(np.round(b*16).astype(int)),(90,230,255),1,cv2.LINE_AA,4)
        acc+=d
    print(n,s.tl,'R',r,'out %.2f m in %.2f m'%(o*r,i*r),'max reach %.2f r'%max(hypot(*p) for p in pts));return im8/255.,(name,'%s %d x %d mm.  Off the hitbox: %.1f m out, %.1f m in'%(s.tl,t['Barrels'],round(t['CalibreMm']),o*r,i*r))
if __name__=='__main__':
    cv=np.zeros((rows*(H+6)-6,cols*(W+6)-6,3),np.float32)+.04;tx=[]
    for i,a in enumerate(T): im,(n1,n2)=tile(*a);y,x=(i//cols)*(H+6),(i%cols)*(W+6);cv[y:y+H,x:x+W]=im;tx+=[(x+12,y+8,n1,18,True),(x+12,y+H-26,n2,14,False)]
    text(cv,tx).save('sheets/turrets.png')
