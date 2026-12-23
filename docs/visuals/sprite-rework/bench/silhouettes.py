import ship as SH
class NoCv:
    def __init__(s,*a): pass
SH.Cv=NoCv
from ship import *;from sheets import text
N=[('iron_duke','Portsmouth, Great War'),('derfflinger','Kiel, Great War'),('courbet','Toulon, Great War'),('kongo','Kure, Great War'),('bismarck','Kiel, WWII'),('richelieu','Toulon, WWII'),('iowa','Brooklyn, WWII'),('yamato','Kure, WWII')]
W=1500;row=108;cv=np.zeros((row*len(N)+40,W,3),np.float32)+np.array([.10,.20,.25],np.float32);T=[(300,8,'Today',18,True),(930,8,'New',18,True)]
im=(cv*255).astype(np.uint8)
for i,(n,t) in enumerate(N):
    s=Ship(n);k=560/s.v['L'];y=40+i*row+row/2;T.append((12,int(y)-10,t,15,True))
    for cx,p in((560,s.hull0),(1190,s.v['deck'])):
        if cx>1000 and s.ram: h=s.hull0;m=np.array([[cx+a*k,y+b*k] for a,b in h]);cv2.fillPoly(im,[np.round(m*16).astype(np.int32)],(96,108,114),cv2.LINE_AA,4)
        m=np.array([[cx+a*k,y+b*k] for a,b in p]);cv2.fillPoly(im,[np.round(m*16).astype(np.int32)],(214,218,214),cv2.LINE_AA,4)
text(im/255.,T).save('sheets/silhouettes.png')
