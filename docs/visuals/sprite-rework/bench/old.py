"""Today's sprite (the generator's own SVGs) under the same light: its height map's columns, turrets as plateaus with round barrels."""
import subprocess
from ship import *
def raster(p,scale):
    o=subprocess.run(['rsvg-convert','-z',str(scale),p],capture_output=True,check=True).stdout
    im=cv2.imdecode(np.frombuffer(o,np.uint8),cv2.IMREAD_UNCHANGED);im=im if im.shape[2]==4 else np.dstack([im,np.full(im.shape[:2],255,np.uint8)])
    return im[...,[2,1,0,3]].astype(np.float32)/255
def old(n,like,train=None):
    s=Ship(n,train);v=s.v;c=s.cv;d=S+n;hull=raster(d+'/hull.svg',SS);ht=raster(d+'/height.svg',SS)[...,0]*255*.25
    def place(im,cx,cy):   # paste centred at pixel cx,cy: returns slices
        h,w=im.shape[:2];x0,y0=int(round(cx-w/2)),int(round(cy-h/2));a,b=max(0,-x0),max(0,-y0);e,f=min(w,c.w-x0),min(h,c.h-y0);return np.s_[y0+b:y0+f,x0+a:x0+e],np.s_[b:f,a:e]
    def turret(m):
        t=v['types'][m['Type']];im=raster(d+'/turrets/'+m['Type']+'.svg',SS);a=s.train.get(m['Id'],m['RestDeg']);k=cv2.getRotationMatrix2D(((im.shape[1]-1)/2,(im.shape[0]-1)/2),-a,1);im[...,:3]*=im[...,3:];im=cv2.warpAffine(im,k,im.shape[1::-1]);im[...,:3]/=np.maximum(im[...,3:],1e-3)
        z=m['TopM']-t['h'];c.at(m['x'],m['y'],a,z);A0=c.A.copy()
        c.poly([tuple(q) for q in t['body']] or c.epts(0,0,t['R'],t['R']),t['h'] if t['Shape'] not in('open','torp') else .3,'#000000',bev=0)
        for i in range(t['Barrels']): y=(i-(t['Barrels']-1)/2)*t['Spacing'];c.cap(0,y,t['reach'],y,t['BarrelW']/2,t['BarrelW']/2,t['h']*.55,'#000000')
        c.at();c.A[:]=A0;return m,im
    def blit(m,im,below=False):
        q=c.pts([(m['x'],m['y'])])[0];a,b=place(im,*q);w=im[b][...,3:]
        if below: w=w*(c.K[a]==0)[...,None]
        c.A[a]=c.A[a]*(1-w)+lin3(im[b][...,:3])*w;ex=(w[...,0]>.5)&(np.maximum(c.H[a],c.T[a])<.1);c.T[a]=np.where(ex,m['TopM']-1,c.T[a]);c.B[a]=np.where(ex,m['TopM']-1.4,c.B[a])
    a,b=place(hull,c.w/2,c.h/2);c.A[a]=lin3(hull[b][...,:3]);c.H[a]=np.where(hull[b][...,3]>.5,ht[b],0);c.K[a]=hull[b][...,3]>.5
    for m in v['mounts']:
        if m['Mount']=='casemate': blit(*turret(m),below=True)
    for m in sorted([m for m in v['mounts'] if m['Mount']!='casemate'],key=lambda m:m['Z']): blit(*turret(m))
    return c
def lin3(c): return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
