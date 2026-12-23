import numpy as np,cv2,sys
from light import sea,over,save
from PIL import Image,ImageDraw,ImageFont
import os;O=os.environ.get('OUT','out').rstrip('/')+'/';W='sheets/';os.makedirs(W,exist_ok=True)
F=lambda s,b=False:ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed%s.ttf'%('-Bold' if b else ''),s)
def L(n,cut=True):
    d=np.load(O+n+'.npz');r=d['arr_0'],d['arr_1'],d['arr_2'];h=r[1].shape[0]
    return tuple(q[95:h-30] for q in r) if cut else r
def down(r,k):
    ca,aa,sd=r;h,w=aa.shape;sz=(round(w*k),round(h*k));p=cv2.resize(ca*aa[...,None],sz,interpolation=cv2.INTER_AREA);a=cv2.resize(aa,sz,interpolation=cv2.INTER_AREA);return p/np.maximum(a,1e-3)[...,None],a,cv2.resize(sd,sz,interpolation=cv2.INTER_AREA)
def put(cv,r,cx,cy,op=.62):
    ca,aa,sd=r;h,w=aa.shape;x0,y0=int(cx-w/2),int(cy-h/2);a,b=max(0,-x0),max(0,-y0);e,f=min(w,cv.shape[1]-x0),min(h,cv.shape[0]-y0);s=np.s_[b:f,a:e];t=np.s_[y0+b:y0+f,x0+a:x0+e];cv[t]=over(ca[s],aa[s],sd[s],cv[t],op)
def text(cv,items):
    im=Image.fromarray((np.clip(cv,0,1)*255+.5).astype(np.uint8));d=ImageDraw.Draw(im)
    for x,y,t,s,b in items: d.text((x+1,y+1),t,font=F(s,b),fill=(6,14,18));d.text((x,y),t,font=F(s,b),fill=(226,232,232))
    return im
def ba(n,name):
    a,b=L(n+'_old'),L(n);h,w=a[1].shape;g=46;cv=sea(w,2*(h+g)+10);put(cv,a,w/2,g+h/2);put(cv,b,w/2,2*g+h+h/2+10)
    text(cv,[(24,12,'Today: %s, same light'%name,24,True),(24,h+g+18,'Mockup: same design, same generator data, same light',24,True)]).save(W+'before-after-%s.png'%n.replace('_','-'))
def fleet():
    k=.62;rows=[['iowa'],['lion'],['kongo'],['bismarck'],['derfflinger','v25'],['dante','destroyer'],['iron_duke','mikasa','olympia'][:2]];nm={'iowa':'Iowa, 1943','bismarck':'Bismarck, 1940','lion':'Lion, 1912','derfflinger':'Derfflinger, 1914','olympia':'Olympia, 1895','iron_duke':'Iron Duke, 1914','mikasa':'Mikasa, 1902','kongo':'Kongo, 1913','dante':'Dante Alighieri, 1913','v25':'V25, 1914','destroyer':'Fleet destroyer, WWII'}
    R={n:down(L(n),k) for r in rows for n in r};hs=[max(R[n][1].shape[0] for n in r)+26 for r in rows];ww=max(sum(R[n][1].shape[1]+20 for n in r) for r in rows)+20;cv=sea(ww,sum(hs)+20,seed=5);T=[];y=14
    for r,h in zip(rows,hs):
        tot=sum(R[n][1].shape[1] for n in r);gap=(ww-tot)/(len(r)+1);x=gap
        for n in r: w=R[n][1].shape[1];put(cv,R[n],x+w/2,y+h/2+8);T.append((int(x)+16,y+2,nm[n],17,True));x+=w+gap
        y+=h
    text(cv,T).save(W+'fleet.png')
def zooms():
    a,b=L('derfflinger_old'),L('derfflinger');h,w=a[1].shape;sc=[(1.,'10 px/m'),(.3,'3 px/m'),(.1,'1 px/m')];cv=sea(1500,840,seed=7);T=[];cw=750
    for i,(r,t) in enumerate(((a,'Today'),(b,'Mockup'))):
        x0=i*cw;ca,aa,sd=r;s=np.s_[:, w//2-10:w//2+730];put(cv,(ca[s],aa[s],sd[s]),x0+cw/2,235);T.append((x0+16,12,t+', 10 px/m',22,True))
        put(cv,down(r,.3),x0+cw/2,560);T.append((x0+16,470,'3 px/m',18,True))
        q=down(r,.1)
        for j in range(3): put(cv,q,x0+140+j*230,720)
        T.append((x0+16,660,'1 px/m',18,True))
    cv[:,cw-2:cw+2]=.05;text(cv,T).save(W+'zooms.png')
def lights():
    N=[('derfflinger','Sun 46° up, port quarter',0),('derfflinger_other','Sun 40° up, starboard bow',0),('derfflinger_low','Sun 9° up',2),('derfflinger_moon','High full moon',1)];h,w=L(N[0][0],0)[1].shape;k=.8;hh=int(h*k)+36;cv=np.zeros((hh*4,int(w*k)+40,3),np.float32);T=[]
    for i,(n,t,m) in enumerate(N): cv[i*hh:(i+1)*hh]=sea(cv.shape[1],hh,night=m==1,low=m==2,seed=11);q=cv[i*hh:(i+1)*hh];put(q,down(L(n,0),k),cv.shape[1]/2,hh/2+10,.62 if m!=1 else .4);T.append((20,i*hh+8,t,20,True))
    text(cv,T).save(W+'lights.png')
def layers():
    N=[('albedo','Colour: paint, planks, dirt. No light in it'),('height','Height: solid, plus a floating slab for barrels, yards and rails'),('normal','Normal, from the height'),('rough','Roughness, by material'),('','The four together, under the bench sun')];h,w=L('derfflinger')[1].shape;k=.7;hh=int(h*k)+30;cv=np.full((hh*5,int(w*k)+40,3),.13,np.float32);T=[]
    for i,(n,t) in enumerate(N): r=L('derfflinger'+('_'+n if n else ''));r=down(r,k);put(cv[i*hh:(i+1)*hh],r,cv.shape[1]/2,hh/2+10,0 if n else .6);T.append((20,i*hh+8,t,19,True))
    text(cv,T).save(W+'layers.png')
def navies():
    N=[('iron_duke','Portsmouth'),('derfflinger','Kiel'),('pennsylvania','Brooklyn'),('kongo','Kure'),('courbet','Toulon'),('dante','La Spezia'),('sverige','Karlskrona')];k=.3;R=[down(L(n),k) for n,_ in N];q=[down(L(n),.1) for n,_ in N];row=118;cv=sea(1290,row*len(N)+34,seed=21);T=[]
    for i,((n,t),r,z) in enumerate(zip(N,R,q)): y=i*row+row/2+30;put(cv,r,540,y);put(cv,z,1130,y);T.append((14,int(y)-10,t,17,True))
    T+=[(480,4,'3 px/m',14,False),(1110,4,'1 px/m',14,False)];text(cv,T).save(W+'navies.png')
if __name__=='__main__':
    for a in sys.argv[1:]: eval(a)
