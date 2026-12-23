from ship import *;from light import *

W=[0,.25,.5,.75,1.];R=[]
for w in W:
    c=Ship('bismarck',wear=w).build();ca,aa,sd=shade(c);h,W2=aa.shape;x0=W2//2-200;s=np.s_[130:h-125,x0:x0+1000];R.append(over(ca[s],aa[s],sd[s],sea(1000,h-255,seed=4)))
from sheets import text
h=R[0].shape[0];im=np.concatenate([np.concatenate([r,np.full((5,1000,3),.04,np.float32)]) for r in R]);nm=['0: from the yard','0.25','0.5','0.75','1: the end of a long war']
text(im,[(14,i*(h+5)+8,'Wear '+n,20,True) for i,n in enumerate(nm)]).save('sheets/wear.png')
p=None;o=[]
for i in range(11):
    c=Ship('v25',wear=i/10).build();a=cv2.resize(np.clip(c.A,0,1),None,fx=1/3,fy=1/3,interpolation=cv2.INTER_AREA);m=c.H[::3,::3][:a.shape[0],:a.shape[1]]>.1
    if p is not None: d=np.abs(srgb(a)-srgb(p))[m]*255;o.append((round(float(d.mean()),2),round(float(np.percentile(d,99.9)),1)))
    p=a
print('change per 0.1 of wear, 8-bit levels (mean, 99.9th pct):',o)
