import ship as SH
class NoCv:
    def __init__(s,*a): pass
SH.Cv=NoCv
from ship import *
R=[];F=[]
for n in sorted(os.listdir(S)):
    if n=='gangut': continue
    s=Ship(n)
    if s.deckform is None: F.append(n);continue
    v=s.v;L,B=v['L'],v['B'];x=np.linspace(-L/2,L/2,3000);b=np.interp(x,*s.base_dk);w=s.deckform.half(x);wl=np.interp(x,s.wlx,s.wlw);hw=lambda q:np.interp(q,x,w)
    mid=np.abs(x)<L/2-max(4,.02*L);bad=0
    for m in v['mounts']:
        if m['Mount']!='casemate' and abs(m['y'])>.5:
            r=v['types'][m['Type']]['R'];over=lambda f:abs(m['y'])+r-f(m['x']);bad=max(bad,over(hw)-max(0,over(lambda q:np.interp(q,x,b))))
    for a in v['aa']: bad=max(bad,abs(a['Y'])+a['R']-hw(a['X'])-max(0,abs(a['Y'])+a['R']-np.interp(a['X'],x,b)))
    from ends import off;P=[off(s,1),off(s,-1)]
    R.append((n,(w-b)[mid].max(),(b-w)[mid].max(),s.deckform.fb,s.deckform.ft,(wl-w)[mid].max(),bad,B,max(p[0] for p in P),max(p[1] for p in P)))
A=np.array([r[1:] for r in R]);print(len(R),'designs; carriers left alone',F)
print('side out max %.2f, in max %.2f; bow end %.1f..%.1f; stern end %.1f..%.1f; waterline past the deck max %.2f; a mount or gun newly over the side max %.2f'%(A[:,0].max(),A[:,1].max(),A[:,2].min(),A[:,2].max(),A[:,3].min(),A[:,3].max(),A[:,4].max(),A[:,5].max()))
for i in(0,1,4,5): print(sorted(R,key=lambda r:-r[i+1])[:3])

print('true distance: out max %.2f (%s), in max %.2f (%s); medians %.2f, %.2f'%(A[:,7].max(),R[int(A[:,7].argmax())][0],A[:,8].max(),R[int(A[:,8].argmax())][0],np.median(A[:,7]),np.median(A[:,8])));print('over 2 m out:',sum(A[:,7]>2),'over 4:',sum(A[:,7]>4.05))
