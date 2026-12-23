import json,sys,os
from canvas import *
import turrets as TU, hulls as HU
S=os.environ.get('SHIPS','ships').rstrip('/')+'/'   # Dump.cs's output
ROOFPLANK={'victorian':60,'great_war':60}
# how hard she's been used, by era: grime (cavities, mottling), soot by the funnels, rust, wood wear
WEAR={'victorian':(.35,.35,.15,.25),'great_war':(.9,1.,.6,.5),'treaty':(.5,.5,.25,.3),'wwii':(1.,.7,.8,.55),'cold_war':(.7,.4,.6,.4)}
MATS={'paint':(.6,0),'hull':(.6,0),'levels':(.6,0),'turret':(.55,0),'barrel':(.42,0),'wood':(.85,0),'deck':(.8,0),'soot':(.95,0),'canvas':(.95,0),
 'glass':(.1,0),'brass':(.25,1),'steel':(.45,1),'boat':(.5,0),'fitting':(.55,0),'inside':(.95,0),'funnel':(.65,0),'waterway':(.7,0),'mast':(.6,0),'dark':(.9,0)}
def mix(a,b,t): return a*(1-t)+b*t
def inset(p,d):
    q=np.array(p,float);n=len(q);a=sum(q[i][0]*q[(i+1)%n][1]-q[(i+1)%n][0]*q[i][1] for i in range(n));sg=1 if a>0 else -1;L=[];keep=[]
    for i in range(n):
        e=q[(i+1)%n]-q[i];l=hypot(*e)
        if l<1e-6: continue
        N=np.array([-e[1],e[0]])/l*sg;L.append((q[i]+N*d,e))
    o=[]
    for i in range(len(L)):
        (p0,r),(q0,s)=L[i-1],L[i];den=r[0]*s[1]-r[1]*s[0]
        if abs(den)<1e-9:o.append(tuple(q0));continue
        t=((q0[0]-p0[0])*s[1]-(q0[1]-p0[1])*s[0])/den;o.append((p0[0]+t*r[0],p0[1]+t*r[1]))
    return o
def TUspan(b,x):
    y=[p[1]+(q[1]-p[1])*(x-p[0])/(q[0]-p[0]) for p,q in zip(b,b[1:]+b[:1]) if (p[0]>x)!=(q[0]>x)]
    return max(map(abs,y)) if y else 0
def worn(w): return w/.6*(.85+.42*w*w)   # 1 at the default 0.6, about 2.1 at the end of the slider
class Ship:
    def __init__(s,n,train=None,wear=.6,look=None,deckpaint=.5,ends=None):
        s.v=v=json.load(open(S+n+'/view.json'));s.n=n;s.wear=wear;s.deckpaint=deckpaint;pal=v['pal'];s.era=v['look']['Era'];s.train=train or {};s.tl=look or TU.style(v['look']['Navy'],v['look']['Era']);s.room()
        s.c={k:lin(p[0]) for k,p in pal.items()};s.lv=[lin(x) for x in pal['levels']]
        # the regrade: one ramp of greys (depth is the light's job), guns in the ship's paint
        s.lv=[mix(s.lv[0],l,.35) for l in s.lv]
        s.c['gun']=s.c['barrel'] if s.era=='victorian' else mix(s.c['turret'],s.c['barrel'],.28)
        s.lino=v['look']['Navy']=='kure' and s.era!='victorian'
        s.c['roof']=s.lv[0]*.94
        reach=max([abs(m['y'])+v['types'][m['Type']]['reach'] for m in v['mounts']]+[v['B']/2])
        s.cv=Cv(v['L']+22,2*max(reach,v['B']/2)+26,v['id'],MATS)
        s.shape(ends);s.D=np.array(v['deck']);s.wood=v['dress']['Deck']=='wood'
    def shape(s,ends):
        """the deck's edge in her navy's shape; the waterline and every part stay where they are"""
        v=s.v;L,B=v['L'],v['B'];W=np.array(v['wl']);x,wl,dk,hu=W.T;s.wlx,s.wlw=x,wl;s.ends=ends or HU.style(v['look']['Navy'],v['look']['Era'],B)
        if s.ends=='none' or v['flight']: s.deckform=None;return
        need=np.zeros(1201);g=np.linspace(-L/2,L/2,1201)   # what stands on deck keeps its footing
        def keep(x0,x1,y): k=(g>x0-.3)&(g<x1+.3);need[k]=np.maximum(need[k],y)
        for m in v['mounts']:
            if m['Mount']!='casemate': r=v['types'][m['Type']]['R'];[keep(m['x']+r*cos(a),m['x']+r*cos(a),abs(m['y'])+r*abs(sin(a))+.25) for a in np.linspace(0,pi,25)]
        for b in v['blocks']:
            for p,q in zip(b['outline'],b['outline'][1:]+b['outline'][:1]):
                for f in np.linspace(0,1,12): keep(p[0]+(q[0]-p[0])*f,p[0]+(q[0]-p[0])*f,abs(p[1]+(q[1]-p[1])*f)+.2)
        for a in v['aa']: keep(a['X']-a['R'],a['X']+a['R'],abs(a['Y'])+a['R'])
        for k in v['clutter']: keep(k['X']-k['L']/2,k['X']+k['L']/2,abs(k['Y'])+k['W']/2+.15)
        nd=lambda q:np.interp(q,g,need);mk=lambda w:HU.Deck(L,B,lambda q:np.interp(q,x,w),lambda q:np.interp(q,x,wl),*s.ends,need=nd)
        s.deckform=D=mk(dk);s.hullform=mk(hu);s.base_dk=(x,dk);s.ram=HU.BOW[s.ends[0]].get('ram')
        s.hull0=v['hull'];v['deck']=D.poly();v['hull']=s.hullform.poly()
        for r in v['raised']: r['outline']=D.poly(None if r['X0']<-L/2+1 else r['X0'],None if r['X1']>L/2-1.5 else r['X1'],.3)
    def beak(s):
        """a ram's stem: the hull's own end ahead of the shortened deck, falling to the waterline"""
        v=s.v;c=s.cv;L=v['L'];x0=s.deckform.x1-5.;x1=L/2+.2;top=v['deckM']+max([0]+[r['Top'] for r in v['raised'] if r['X1']>L/2-1.5]);g=np.linspace(x0,x1,40);x,dk=s.base_dk
        w=np.interp(g,x,dk)*.80;w=np.minimum(w,.10+.30*(x1-g));n=26
        for i in range(n):   # a stair of thin slices makes the slope
            f=i/(n-1);a=x0+(x1-x0)*0;e=x1-(x1-s.deckform.x1+.4)*f;k=g<=e;q=[(p,-h*(1-.45*f)-.02) for p,h in zip(g[k],w[k])]+[(e,0)]+[(p,h*(1-.45*f)+.02) for p,h in zip(g[k][::-1],w[k][::-1])]
            c.poly(q,.8+(top-1.0)*f**.8,s.c['hull'],'hull',bev=.25,slope=1.6)
    def room(s):
        """how far from its pivot each turret type may reach before something fixed stands in its way, in radii"""
        v=s.v;D=v['deckM'];s.cap={}
        for m in v['mounts']:
            t=v['types'][m['Type']]
            if t['Shape']!='bb':continue
            z=m['TopM']-t['h']+.3;p=np.array([m['x'],m['y']]);d=9*t['R']
            for top,q in [(b['Top'],b['outline']) for b in v['blocks']]+[(f['Top'],f['outline']) for f in v['funnels']]:
                if D+top>z: d=min(d,0 if TU.inside(p,q) else min(TU.seg(p,q[i-1],q[i]) for i in range(len(q))))
            s.cap[m['Type']]=max(1.0,min(s.cap.get(m['Type'],9),d/t['R']-.02))
    def hw(s,x):
        d=s.D[s.D[:,1]>=0];o=np.argsort(d[:,0]);return float(np.interp(x,d[o,0],d[o,1]))
    def lcol(s,i): return s.lv[min(max(i,1),len(s.lv))-1]
    # ---------------------------------------------------------------- hull and decks
    def deck(s,out,z,edge=.5):
        c=s.cv;c.poly(out,z,mix(s.c['hull'],s.lv[0],.35),'waterway',bev=.12)
        q=inset(out,edge) if len(out)<60 else [(x*(1-2*edge/s.v['L']),np.sign(y)*max(0,abs(y)-edge*(1.0 if abs(x)<.47*s.v['L'] else 1.15))) for x,y in out]
        c.poly(q,z+.03,s.c['wood'] if s.wood else s.c['deck'],'wood' if s.wood else 'deck',bev=0)
    def hull(s):
        v=s.v;c=s.cv
        if s.deckform and s.ram: s.beak()
        c.poly(v['hull'],v['knuckle'],s.c['hull'],'hull',bev=.12)
        if v['deckM']-v['knuckle']>.05:   # tumblehome: the side leans up to the deck
            for f in np.linspace(.1,1,10):
                p=np.array(v['hull'])*(1-f)+np.array(v['deck'])*f if len(v['hull'])==len(v['deck']) else v['deck']
                c.poly([tuple(a) for a in p],v['knuckle']+(v['deckM']-v['knuckle'])*f,s.c['hull'],'hull',bev=.15)
        s.deck([tuple(p) for p in v['deck']],v['deckM'])
        for r in v['raised']: s.deck([tuple(p) for p in r['outline']],v['deckM']+r['Top'],.45)
    def rail(s,p,step=1.8,z=None,close=True,h=1.):
        """guardrail: stanchions and two wires, on the floating layer (they cast a hair of shadow)"""
        c=s.cv;p=list(p)+([p[0]] if close else []);acc=0
        for (x0,y0),(x1,y1) in zip(p[:-1],p[1:]):
            l=hypot(x1-x0,y1-y0)
            if l<1e-6: continue
            t=step-acc
            while t<=l:
                x,y=x0+(x1-x0)*t/l,y0+(y1-y0)*t/l;b=c.base(x,y) if z is None else z
                c.cap(x,y,x+.01,y,.05,.05,b+h,s.c['mast']*2.2,'mast');t+=step
            acc=(acc+l)%step
        c.line(p,'#14181b',.05,.5)
    def deckgear(s):
        v=s.v;c=s.cv;d=v['dress'];L=v['L'];fit=s.c['fitting'];ch=s.c['chain']
        bx=d['ChainX']
        if bx:
            xh=L/2-(d['HawseBack'] or 6);yh=s.hw(xh)-.6
            for q in(1,-1):
                z=c.base(bx,q*1.6);n=int((xh-bx)/.36);c.box((bx+xh)/2,q*(1.6+yh)/2,xh-bx,.95,z+.05,s.c['hull']*.8,'steel' if 0 else 'waterway',ang=q*degrees(atan2(yh-1.6,xh-bx)),bev=0)
                for i in range(n):
                    t=i/n;c.box(bx+(xh-bx)*t,q*(1.6+(yh-1.6)*t),.34,.24 if i%2 else .11,z+.22,ch*.8,'steel',bev=.05)
                c.ell(bx,q*1.6,.95,.95,z+.9,fit,'fitting',bev=.2);c.dome(bx,q*1.6,.55,.55,z+1.3,.3,fit*1.5,'brass' if 'brass' in v['pal'] else 'fitting')
                c.ell(xh,q*yh,.75,.5,z+.25,'#1a1c1d','dark',bev=.1);c.ell(xh,q*yh,.42,.26,z+.3,'#060606','dark',bev=0)
        bw=d['BreakwaterX']
        if bw:
            w=s.hw(bw)-1.2;z=c.base(bw-1,0)
            for q in(1,-1):
                p=[(bw,0),(bw-w*.55,q*w),(bw-w*.55-.22,q*w),(bw-.28,0)];c.poly(p,z+1.15,s.lv[0],'levels',bev=.05)
                for t in np.linspace(.15,.9,6): x,y=bw-w*.55*t-.5,q*w*t;c.box(x,y,.8,.1,z+.7,s.lv[0]*.8,'levels',bev=.05)
        xs=list(d['Bollards'] or []);xs+=[L*f for f in(-.32,-.17,.17,.3)]
        for x in xs:
            for q in(1,-1):
                y=q*(s.hw(x)-1.15);
                if s.busy(x+.4,y,1.4):continue
                z=c.base(x,y);c.box(x+.4,y,1.7,.6,z+.12,fit*.8,'fitting')
                for e in(0,.85):c.ell(x+e,y,.25,.25,z+.65,fit,'fitting',bev=.05)
        for h in d['Hatches'] or []:
            z=c.base(h['X'],h['Y']);c.box(h['X'],h['Y'],h['L'],h['W'],z+1.1,s.c['hatch_coaming'],bev=.1);c.box(h['X'],h['Y'],h['L']-.6,h['W']-.6,z+1.25,s.c['hatch'],'canvas',bev=.3,slope=.4)
    def busy(s,x,y,r):
        v=s.v
        for m in v['mounts']:
            if hypot(m['x']-x,m['y']-y)<v['types'][m['Type']]['R']*1.15+r:return True
        for b in v['blocks']:
            if b['X0']-r<x<b['X1']+r and abs(y-b['Y'])<b['W']/2+r:return True
        return any(abs(k['X']-x)<k['L']/2+r and abs(k['Y']-y)<k['W']/2+r for k in v['clutter'])
    # ---------------------------------------------------------------- superstructure
    def blocks(s):
        v=s.v;c=s.cv;D=v['deckM'];bl=sorted([b for b in v['blocks'] if not b['dir']],key=lambda b:b['Top'])
        for i,b in enumerate(bl):
            p=[tuple(q) for q in b['outline']];z=D+b['Top'];col=s.lcol(b['Level']);area=abs(np.dot([a[0] for a in p],np.roll([a[1] for a in p],-1))-np.dot([a[1] for a in p],np.roll([a[0] for a in p],-1)))/2
            above=[a for a in bl if a['Top']>b['Top'] and a['outline']==b['outline']]
            if above: c.poly(p,z,col,'levels',bev=.05);continue
            rp=ROOFPLANK.get(s.era,0);isbr='ridge' in b['Id'] or 'control' in b['Id'] or 'ower' in b['Id']
            if isbr:   # a splinter bulwark round an open platform
                c.poly(p,z+.95,col,'levels',bev=.05);q=inset(p,.17);c.well(q,z,s.c['wood'] if rp and area>=rp else s.c['roof'],'wood' if rp and area>=rp else 'levels')
            else:
                c.poly(p,z,col,'levels',bev=.1);q=inset(p,.45);c.poly(q,z+.02,s.c['wood'] if rp and area>=rp else s.c['roof'],'wood' if rp and area>=rp else 'levels',bev=0);s.rail(inset(p,.2))
        for k in v['casings']: c.poly([tuple(q) for q in k['outline']],D+k['Top'],s.lv[0],'levels',bev=.12)
        if v['ct']:
            t=v['ct'];z=D+t['Top']
            if c.base(t['X'],t['Y'])<z+.3:
                c.ell(t['X'],t['Y'],t['R'],t['R'],z+.1,s.c['turret'],'turret',bev=.35,slope=.8);c.ell(t['X'],t['Y'],t['R']*.72,t['R']*.72,z+.25,s.c['turret'],'turret',bev=.08)
        for x,y,r,t in v['barb']:
            if t>.3: c.ell(x,y,r,r,D+t,s.c['barbette']*1.25,'turret',bev=.18)
    def director(s,b):
        c=s.cv;x=(b['X0']+b['X1'])/2;y=b['Y'];l=b['X1']-b['X0'];z=s.v['deckM']+b['Top'];col=s.c['turret'];rf=b['rf'] or 0
        if rf:
            w=min(b['W']*.62,l*.95);r=min(.42,.09*rf+.12)
            c.ell(x,y,l*.52,w*.55,z-.9,col,'turret',bev=.15)
            c.cap(x,y-b['W']/2+.35,x,y+b['W']/2-.35,r,r,z-.75,col,'turret')
            for q in(1,-1): c.box(x,y+q*(b['W']/2-.4),r*2.6,.8,z-.1,col,'turret',bev=.12);c.box(x+r*1.3,y+q*(b['W']/2-.4),.1,.5,z-.25,'#0b1013','glass',bev=0)
            c.poly([(x-l*.48,y-w*.32),(x-l*.3,y-w*.5),(x+l*.22,y-w*.5),(x+l*.48,y-w*.28),(x+l*.48,y+w*.28),(x+l*.22,y+w*.5),(x-l*.3,y+w*.5),(x-l*.48,y+w*.32)],z,col,'turret',bev=.35,slope=1.2)
            c.dome(x-l*.12,y,l*.13,l*.13,z+.3,.3,col*.9,'turret');c.line([(x+l*.12,y-w*.45),(x+l*.12,y+w*.45)],'#15181b',.05,.5)
        else:
            r=min(l,b['W'])/2;c.ell(x,y,r,r,z,col,'turret',bev=.05);c.well(c.epts(x,y,r-.15,r-.15),z-.8,s.c['roof']*.7,'levels');c.box(x,y,r*.7,r*.6,z+.1,col,'turret',bev=.1);c.cap(x,y-r*.6,x,y+r*.6,.1,.1,z+.1,s.c['gun'],'barrel')
    def funnel(s,f):
        c=s.cv;v=s.v;D=v['deckM'];x,y,l,w=f['X'],f['Y'],f['L'],f['W'];z=D+f['Top'];col=s.c['funnel'];sq={'box':5,'oval':2.4,'capped':3}.get(v['shapes'].get('Funnel'),2.6)
        E=lambda d,zz,cc,m='funnel',**k:c.poly(c.epts(x,y,l/2+d,w/2+d,0,sq),zz,cc,m,**k)
        z0=c.base(x+l/2+.8,y);E(.55,z0+1.1,s.lv[0],'levels',bev=.35,slope=1)            # the casing's foot
        band=s.c['funnel_band'] if 'funnel_band' in s.c and s.era!='wwii' else s.c['funnel_cap']
        E(0,z,band,'soot',bev=.1);c.well(c.epts(x,y,l/2-.2,w/2-.2,0,sq),z-.55,s.c['funnel_cap']*.8,'soot')      # the lip and the cap plate
        n=max(1,f['Pipes']);pl=(l-1.)/n
        for i in range(n):
            cx=x-l/2+.5+pl*(i+.5);c.well(c.epts(cx,y,pl/2-.12,w/2-.55,0,2.4),z-5,'#050505','inside')
            for u in(-.55,0,.55): h=sqrt(1-u*u)*(w/2-.6);c.cap(cx+u*pl/2,y-h,cx+u*pl/2,y+h,.06,.06,z-.35,'#2a2d30','fitting')
        c.cap(x-l/2+.4,y,x+l/2-.4,y,.06,.06,z-.3,'#2a2d30','fitting')
        for q in(1,-1):   # steam pipes up the side
            for u in(-.18,.22): c.cap(x+u*l,y+q*(w/2+.22),x+u*l+.02,y+q*(w/2+.22),.2,.2,z-1.2,col,'funnel',fl=False)
        if v['shapes'].get('FunnelCap')=='pan': c.poly(c.epts(x-l*.2,y,l*.42,w*.54),z+.7,col*.85,'soot',bev=.2,thick=.3)
    def mast(s,m):
        c=s.cv;x,y=m['X'],m['Y'];D=s.v['deckM'];z=D+m['Top'];col=s.c['mast']*1.5
        if m['Kind']=='tripod':
            for q in(1,-1): fx,fy=x-5.2*.87,y+q*3.9;c.cap(x,y,fx,fy,.32,.38,D+m['Top']*.62,col,'mast',z1=c.base(fx,fy))
        if m['Kind']=='lattice' or m['Kind']=='cage':
            r=2.4
            for a in range(0,360,30):
                a0,a1=radians(a),radians(a+70);c.cap(x+r*cos(a0),y+r*sin(a0),x+.45*r*cos(a1),y+.45*r*sin(a1),.08,.08,c.base(x,y)+.5,col,'mast',z1=z*.8)
        for r,b,t in m['tops']:
            c.ell(x,y,r,r,D+t,s.lv[0],'levels',bev=.06,thick=t-b);c.ell(x,y,r-.2,r-.2,D+t+.02,s.c['roof']*.8,'levels',bev=0,thick=t-b)
        for b in m['Booms'] or []: c.cap(x,y,b[0],b[1],.2,.14,D+4,col,'mast')
        c.cap(x,y,x+.01,y,m['R']*.6,m['R']*.6,z-.4,col,'mast',fl=False)
        if m['Yard']:
            c.cap(x,y-m['Yard']/2,x,y,.09,.17,z-1.4,col,'mast');c.cap(x,y,x,y+m['Yard']/2,.17,.09,z-1.4,col,'mast')
    def light(s,l):
        c=s.cv;x,y,r,z=l['X'],l['Y'],l['R'],s.v['deckM']+l['Top'];a=0 if abs(y)<.5 else(35 if y>0 else -35)
        c.ell(x,y,r*1.15,r*1.15,z-1.3,s.lv[0],'levels',bev=.06);ca,sa=cos(radians(a)),sin(radians(a))
        c.cap(x-r*.35*ca,y-r*.35*sa,x+r*.3*ca,y+r*.3*sa,r*.62,r*.66,z-r*.66,s.c['fitting']*1.3,'fitting');c.box(x+r*.75*ca,y+r*.75*sa,r*.45,r*1.15,z-.12,'#cfd8d6','glass',ang=a,bev=.1)
    def aa(s,a):
        c=s.cv;t=a['Type'];n=8 if 'oct' in t else 4 if 'quad' in t else 3 if 'triple' in t else 2 if 'twin' in t else 1;r=a['R'];z0=c.base(a['X'],a['Y']);col=s.lv[0]
        c.at(a['X'],a['Y'],a['Dir'],z0);R=max(r*1.05,.8)
        c.ell(0,0,R,R,1.0,col,'levels',bev=.05);c.well(c.epts(0,0,R-.13,R-.13),.05,s.c['roof']*.6,'levels')
        k=max(1,n//2 if n>=4 else n);sp=min(.34,R*.9/max(k,1))
        c.box(-.1*R,0,R*.75,min(R*1.15,k*sp+.5),1.05,s.c['turret'],'turret',bev=.12)
        for i in range(k):
            yy=(i-(k-1)/2)*sp;c.cap(R*.2,yy,R*1.9 if n<4 else R*1.45,yy,.085,.055,1.35,'#20262a','barrel')
        c.at()
    # ---------------------------------------------------------------- boats and small gear
    def boat(s,x,y,l,w,kind='cutter',ang=0,nest=False):
        c=s.cv;z=c.base(x,y);col=s.c['boat'];c.at(x,y,ang,z+.35);dbl=kind in('whaler','gig')
        for u in(-.28,.24): c.box(u*l,0,.35,w+.4,.35,s.c['fitting'],'fitting')
        u=np.linspace(-1,1,31);hb=np.array([max(0,1-abs(t)**(2.4 if dbl or t>0 else 6))**.8*(1 if dbl or t>0 else .82+.18*(1+t)) for t in u])*w/2
        up=[(t*l/2,h) for t,h in zip(u,hb)];o=up+[(a,-b) for a,b in up[::-1]];i=[(a*.94,b*.82) for a,b in o]
        c.poly(o,1.05,col,'boat',bev=.18,slope=1.2)
        if kind in('pinnace','launch','whaleboat'):
            c.poly(i,1.1,mix(col,s.c['wood'],.55),'wood',bev=0)
            c.box(-.05*l if kind=='launch' else -.2*l,0,.32*l,w*.6,1.85,col,'boat',bev=.15);c.box(-.05*l if kind=='launch' else -.2*l,0,.28*l,w*.5,1.9,mix(col,s.c['wood'],.3),'boat',bev=.05)
            if kind=='pinnace': c.ell(.08*l,0,.26,.26,2.6,s.c['funnel'],'funnel',bev=.05);c.well(c.epts(.08*l,0,.17,.17),2.,'#080808','inside')
        else:
            c.well(i,.4,'#6d5436','wood')
            for t in(-.3,-.12,.08,.26): c.box(t*l,0,.26,w*.8*(1-.6*abs(t)),.85,'#a9875a','wood',bev=.03)
            c.cap(-l*.42,0,l*.42,0,.05,.05,.55,'#4c3a26','wood')
            for q in(1,-1): c.cap(-l*.3,q*w*.2,l*.28,q*w*.14,.05,.05,.92,'#b99c6e','wood')
            if nest and kind=='cutter':
                c.poly([(a*.5,b*.55) for a,b in o],1.25,col*.95,'boat',bev=.12);c.well([(a*.46,b*.43) for a,b in o],.8,'#6d5436','wood')
                for t in(-.12,.08): c.box(t*l,0,.2,w*.42,1.05,'#a9875a','wood',bev=.03)
        c.at()
    def item(s,k):
        c=s.cv;x,y,l,w,h=k['X'],k['Y'],k['L'],k['W'],k['H'];z=c.base(x,y);K=k['Kind'];col=s.lcol(max(1,k['Level']));fit=s.c['fitting'];ln=lambda a,b,**q:c.line([a,b],'#101416',.05,.5)
        if K=='boat': return s.boat(x,y,l,w,k['Boat'],0,k['Nest'])
        if K in('cowl','cowl_small','boiler_cowl'):
            r=l/2;a={1:0,-1:180,0:90 if y>=0 else -90}[k['Face']];ca,sa=cos(radians(a)),sin(radians(a));top=z+h
            c.ell(x-ca*r*.25,y-sa*r*.25,r*.62,r*.62,top-r*.9,col,'levels',bev=.05);c.dome(x-ca*r*.05,y-sa*r*.05,r*.95,r*.92,top,r*.8,col,'levels',ang=a)
            c.ell(x+ca*r*.72,y+sa*r*.72,r*.36,r*.8,top-r*.35,lin('#5a1c14') if s.era in('victorian','great_war') else '#141618','inside',ang=a,bev=.04);return
        if K=='mushroom': c.ell(x,y,l*.3,l*.3,z+h*.5,col,'levels',bev=.05);return c.dome(x,y,l/2,l/2,z+h,.3,col,'levels')
        if K=='vent_box':
            c.box(x,y,l,w,z+h,col,'levels',bev=.12)
            for u in(-.3,-.1,.1,.3): ln((x+u*l,y-w*.36),(x+u*l,y+w*.36))
            return
        if K in('skylight','engine_skylight'):
            c.box(x,y,l,w,z+h*.6,mix(s.c['wood'],fit,.3) if s.wood else fit,'fitting',bev=.08)
            for q in(1,-1):
                n=max(2,int(l/.75))
                for i in range(n): c.box(x-l/2+.2+(l-.4)*(i+.5)/n,y+q*w*.23,(l-.4)/n-.12,w*.36,z+h*.62+.02,'#31434b','glass',bev=0)
            return c.cap(x-l/2+.1,y,x+l/2-.1,y,.08,.08,z+h,fit*1.2,'fitting',fl=False)
        if K=='hatch':
            c.box(x,y,l,w,z+h*.75,col,'levels',bev=.08);c.box(x-l*.08,y,l*.72,w*.8,z+h*.85,col*.95,'levels',bev=.12);return ln((x+l*.3,y-w*.4),(x+l*.3,y+w*.4))
        if K=='capstan':
            c.ell(x,y,l/2,l/2,z+.25,fit,'fitting',bev=.1);c.ell(x,y,l*.3,l*.3,z+h,fit*1.3,'brass' if 'brass' in s.v['pal'] else 'fitting',bev=.1)
            for a in range(0,180,45): r=l*.27;c.line([(x-r*cos(radians(a)),y-r*sin(radians(a))),(x+r*cos(radians(a)),y+r*sin(radians(a)))],'#121517',.05,.6)
            return
        if K=='reel':
            c.cap(x-l*.32,y,x+l*.32,y,w*.4,w*.4,z+.25,'#7b6a4c','canvas',fl=False)
            for u in np.linspace(-.28,.28,6): c.line([(x+u*l,y-w*.4),(x+u*l,y+w*.4)],'#2a241a',.04,.5)
            for q in(1,-1): c.box(x+q*l*.42,y,.12,w,z+.95,fit,'fitting',bev=.03)
            return
        if K=='locker': c.box(x,y,l,w,z+h,col,'levels',bev=.08);c.box(x,y,l*.86,w*.78,z+h+.05,col,'levels',bev=.03);return ln((x,y-w*.4),(x,y+w*.4))
        if K=='float':
            f=lin('#8d8a78');r=.2
            c.poly(c.epts(x,y,l/2,w/2,0,3.2),z+h,f,'canvas',bev=.2,slope=1);c.well(c.epts(x,y,l/2-.32,w/2-.3,0,3),z+.12,f*.35,'canvas')
            for u in(-.25,0,.25): c.line([(x+u*l,y-w*.25),(x+u*l,y+w*.25)],'#a39d85',.04,.6)
            return
        if K=='raft': return c.cap(x,y-w/2+l/2,x,y+w/2-l/2,l/2,l/2,z+.35,'#d9d7cf','boat',fl=False)
        if K=='fan_house':
            c.box(x,y,l,w,z+h,col,'levels',bev=.12);c.box(x,y,l-1,w-1.1,z+h+.25,col,'levels',bev=.12)
            for i in range(1,10):
                xx=x-l/2+l*i/10
                for q in(1,-1): c.line([(xx,y+q*(w/2-.42)),(xx,y+q*(w/2-.12))],'#0e1113',.09,.75)
            return
        if K=='scuttle': c.ell(x,y,.3,.3,z+.06,fit,'brass' if 'brass' in s.v['pal'] else 'fitting',bev=0);return
        if K=='paravane':
            c.cap(x-l*.45,y,x+l*.42,y,.14,.24,z+.3,fit*1.5,'fitting');c.poly([(x-l*.2,y-w*.7),(x+.05*l,y-w*.7),(x+.12*l,y),(x+.05*l,y+w*.7),(x-l*.2,y+w*.7)],z+.45,fit*1.5,'fitting',bev=.03);return
        if K=='dc_rack':
            for q in(1,-1): c.cap(x-l/2,y+q*w/2,x+l/2,y+q*w/2,.05,.05,z+1,fit,'fitting')
            for i in range(5): c.cap(x-l/2+.4+i*(l-.8)/4,y-w*.36,x-l/2+.4+i*(l-.8)/4,y+w*.36,.35,.35,z+.4,fit*.8,'fitting')
    # ---------------------------------------------------------------- guns
    def finder(s,t,r,h,col,look):
        """the long rangefinder across the back: a bar through the house, its hoods where the hitbox's bar ends"""
        c=s.cv;rf=t['RangefinderM'] or 0
        if rf*.5+.25<.55*r: s.rfin=rf;return
        s.rfin=0;e=rf/2+.25;x=-.60*r if look in('hexagon','egg','horseshoe') else -.70*r;w=.17*r
        c.cap(x,-e+.3,x,e-.3,w*.5,w*.5,h*.62,col,'turret')
        for q in(1,-1): c.box(x,q*(e-.45),w*1.5,.95,h*.62+w*.62,col,'turret',bev=.14);c.box(x+w*.78,q*(e-.45),.12,.5,h*.62+w*.35,'#0b1013','glass',bev=0)
    def roof(s,sp,r,h,col,k,wd,n,gy,body):
        c=s.cv;H=sp['hoods'];gl=lambda x,y,w,z:c.box(x,y,.13,w,z,'#0b1013','glass',bev=0)
        hood=lambda x,y,l=1.1,w=.85,z=.6:(c.box(x,y,l*k,w*k,h+z*k,col*.97,'turret',bev=.16*k),gl(x+l*.5*k,y,w*.62*k,h+z*.7*k))
        dom=lambda x,y,q=.5:c.dome(x,y,q*k,q*k,h+.45*k,.36*k,col*.95,'turret')
        xs=[q[0] for q in body];f,b=max(xs),min(xs)
        for i in range(sp['seams']):
            u=.45*r-(i+.5)*(.45*r-b*.8)/sp['seams'];y=TUspan(body,u)*.93;c.line([(u,-y),(u,y)],'#12161a',.055,.5)
        if sp['seams']: c.line([(b*.88,0),(.42*r,0)],'#12161a',.05,.35)
        if H=='front3': [hood(.40*r,y) for y in(-.50*r,0,.50*r)];c.box(-.72*r,0,.26*r,.62*r,h+.32*k,col*.97,'turret',bev=.12);dom(-.22*r,.3*r,.36);dom(-.22*r,-.3*r,.36)
        elif H=='roof4': [c.box(x,q*.46*r,.9*k,.75*k,h+.4*k,col*.96,'turret',bev=.1) for x in(.45*r,-.15*r) for q in(1,-1)];c.box(-.45*r,0,1.3*k,1.*k,h+.5*k,col*.96,'turret',bev=.12);[c.line([(b*.93,q*.82*wd),(.70*r,q*.82*wd)],'#12161a',.05,.45) for q in(1,-1)]
        elif H=='domes': [dom(.22*r,q*.36*r,.62) for q in(1,-1)];dom(-.30*r,0,.45);[c.line([(x*.98,y*.98),(x*.66,y*.66)],'#12161a',.05,.45) for x,y in body if len(body)<12]
        elif H=='side':
            for q in(1,-1): hood(.18*r,q*.66*r,1.4,.7,.7);c.box(-.46*r,q*.34*r,.8*k,.6*k,h+.25*k,col*.95,'turret',bev=.08)
            c.dome(-.30*r,0,.5*k,.5*k,h+.3*k,.25*k,col*.95,'turret')
        elif H=='bridge':
            c.cap(-.52*r,-.74*wd,-.52*r,.74*wd,.085*r,.085*r,h+.10*r,col,'turret',fl=False);[c.box(-.52*r,q*.74*wd,.24*r,.16*r,h+.17*r,col,'turret',bev=.1) for q in(1,-1)];hood(.10*r,0,1.5,1.1,.7);[dom(.12*r,q*.50*r,.4) for q in(1,-1)]
        elif H=='wall':
            c.box((f+b)/2*.6,0,(f-b)*.80,.30*k,h+.22*k,col*.93,'turret',bev=.06);[hood(.28*r,q*.48*r,1.5,.8,.55) for q in(1,-1)];[c.box(-.42*r,q*.32*r,.9*k,.7*k,h+.3*k,col*.95,'turret',bev=.1) for q in(1,-1)]
        elif H=='pair': [c.dome(.20*r,q*.42*r,.95*k,.5*k,h+.5*k,.45*k,col*.96,'turret') for q in(1,-1)];dom(-.40*r,0,.55)
        elif H=='low': [c.dome(.14*r,q*.50*r,.9*k,.45*k,h+.42*k,.38*k,col*.96,'turret') for q in(1,-1)];c.box(-.88*r,0,.34*r,1.0*r,h+.18*k,col*.98,'turret',bev=.1);dom(-.35*r,0,.42)
        elif H=='centre': [hood(.30*r,q*.40*r,1.2,.9,.5) for q in(1,-1)];c.ell(-.35*r,0,.24*r,.24*r,h+.5*k,col*.97,'turret',bev=.12);dom(-.35*r,0,.5);[c.box(-.78*r,q*.38*r,.8*k,.6*k,h+.25*k,col*.95,'turret',bev=.08) for q in(1,-1)]
        elif H=='hump': c.poly([(.30*r,-.18*r),(.42*r,0),(.30*r,.18*r),(-.62*r,.22*r),(-.92*r,.12*r),(-.92*r,-.12*r),(-.62*r,-.22*r)],h+.75*k,col*.98,'turret',bev=.45*k,slope=1.2);[dom(.12*r,q*.52*r,.42) for q in(1,-1)]
        elif H=='one': c.dome(-.05*r,0,.95*k,.95*k,h+.7*k,.6*k,col*.96,'turret');[c.box(-.50*r,q*.36*r,.8*k,.6*k,h+.25*k,col*.95,'turret',bev=.08) for q in(1,-1)]
        elif H=='front2': [hood(.30*r,q*.42*r) for q in(1,-1)];dom(-.18*r,0,.4);c.box(-.6*r,0,.9*k,.8*k,h+.35*k,col*.95,'turret',bev=.1)
        elif H=='drum':
            c.dome(-.03*r,0,.80*r,.80*r,h+.10*r,.10*r,col,'turret')
            for q in(1,-1): c.dome(.34*r,q*.44*r,.62*k,.55*k,h+.95*k,.6*k,col*1.05,'turret');gl(.34*r+.55*k,q*.44*r,.35*k,h+.6*k)
            c.ell(-.38*r,0,.16*r,.16*r,h+.10*r+.12,col*1.1,'turret',bev=.08);[c.box((-.03+.86*cos(radians(a)))*r,.86*sin(radians(a))*r,.14,.14,h*.93,col*.7,'turret',bev=0) for a in range(0,360,20)]
        elif H=='pear':
            c.well(c.epts(-.03*r,0,.80*r,.80*r),h*.30,col*.42,'inside');[c.line([(-.03*r+.80*r*cos(radians(a)),.80*r*sin(radians(a))),(-.03*r+.55*r*cos(radians(a)),.55*r*sin(radians(a)))],'#000000',.08,.5) for a in range(0,360,30)]
            w=min(.62*r,(abs(gy[-1])+.32*r));hc=s.c.get('turret_hood',col*1.25);p=[(.66*r,-w*.72),(.76*r,0),(.66*r,w*.72),(.28*r,w),(-.40*r,w*.62),(-.62*r,0),(-.40*r,-w*.62),(.28*r,-w)];c.poly(p,h*1.12,hc,'turret',bev=.34*r,slope=.55)
            for y in gy: c.box(.42*r,y,.5*r,.42*k,h*1.02,hc*.8,'turret',bev=.1)
            dom(-.18*r,0,.5)
        elif H=='cone':
            for q in(.70,.44): c.ell(-.03*r,0,q*r,q*r,h+(.75-q)*.42*r,col,'turret',bev=.24*r,slope=.42)
            c.ell(-.03*r,0,.20*r,.20*r,h+.34*r,col*1.05,'turret',bev=.12);c.box(.12*r,0,.24*r,.14*r,h+.32*r,col*1.05,'turret',bev=.05);gl(.24*r,0,.10*r,h+.30*r);[c.box((-.03+.90*cos(radians(a)))*r,.90*sin(radians(a))*r,.13,.13,h*.62,col*.75,'turret',bev=0) for a in range(0,360,18)]
    def barrel(s,x0,y,x1,r,z,kind='plain'):
        c=s.cv;g=s.c['gun'];L=x1-x0;q=lambda a,b,u,v:c.cap(x0+L*a,y,x0+L*b,y,r*u,r*v,z,g,'barrel')
        if kind=='wire': q(0,.45,1.32,1.16);q(.43,1,1.05,.78);q(.955,1,.96,.98)      # one long taper, a swelled muzzle
        elif kind=='step': q(0,.30,1.30,1.28);q(.29,.56,1.12,1.10);q(.55,.80,.95,.93);q(.79,1,.80,.76)   # hooped: clear steps, no swell
        elif kind=='slim': q(0,.25,1.35,1.10);q(.24,1,1.0,.66);q(.965,1,.80,.86)
        elif kind=='short': q(0,.5,1.35,1.25);q(.49,1,1.12,.92);q(.93,1,1.06,1.06)
        else: q(0,.42,1.22,1.08);q(.40,1,.95,.72);q(.96,1,.86,.88)
        c.cap(x1-.02,y,x1+.05,y,r*.5,r*.5,z+r*.45,'#070808','inside')
    def mount(s,m):
        c=s.cv;t=s.v['types'][m['Type']];r=t['R'];n=t['Barrels'];h=t['h'];sh=t['Shape'];a=s.train.get(m['Id'],m['RestDeg']);z=m['TopM']-h;col=s.c['turret'];bw=t['BarrelW']/2;gy=[(i-(n-1)/2)*t['Spacing'] for i in range(n)]
        c.at(m['x'],m['y'],a,z);look=s.v['turretLook'];seam=lambda p,al=.5:c.line(p,'#12161a',.05,al)
        if sh=='bb':
            sp=TU.S[s.tl];pts,pl=TU.body(s.tl,s.cap.get(m['Type'],9),r);body=[(x*r,y*r) for x,y in pts];xf=max(q[0] for q in body);x1=.5*r+t['shown'];zb=h*.52;k=min(1.,r/5.2);wd=max(q[1] for q in body)
            for y in gy:
                fx=xf-.10*r;s.barrel(xf-.4*r,y,x1,bw,zb,sp['gun'])
                if sp['bag']: c.cap(fx-.1*r,y,fx+.24*r,y,bw*sp['bag'][1],bw*1.3,zb,sp['bag'][0],'canvas')
                else: c.cap(fx-.1*r,y,fx+.12*r,y,bw*1.75,bw*1.65,zb,col*.9,'turret')
            s.finder(t,r,h,col,s.tl);c.plated(body,pl,h,r,col)
            s.roof(sp,r,h,col,k,wd,n,gy,body)
            B=s.v['shapes'].get('TurretBands')
            if B:
                w=wd
                for i,kk in enumerate(B): cc=s.c[kk] if kk in s.c else lin(kk);bx=(-.1-.26*i)*r;c.fill([(bx-.1*r,-w*1.0),(bx+.1*r,-w*1.0),(bx+.1*r,w*1.0),(bx-.1*r,w*1.0)],cc,.88,['turret'])
        elif sh=='dp':
            for y in gy: s.barrel(.45*r,y,.3*r+t['shown'],bw,h*.6);c.cap(.6*r,y,.95*r,y,bw*2,bw*1.5,h*.6,'#33342f','canvas')
            c.poly([tuple(q) for q in t['body']],h,col,'turret',bev=.32,slope=1.1);c.poly(inset(t['body'],.36),h+.05,col*1.03,'turret',bev=.05);c.box(-.4*r,.3*r,.55,.5,h+.35,col,'turret');c.box(.05*r,-.35*r,.5,.45,h+.35,col,'turret');seam([(-.6*r,0),(.6*r,0)],.4)
        elif sh=='open':
            c.ell(0,0,r,r,.12,s.c['tub'],'levels',bev=.05)
            for y in gy: s.barrel(-.1*r,y,-.3*r+t['shown'],bw*1.1,h*.62)
            th=np.linspace(-1.15,1.15,17);o=[(.62*r*cos(q)+.02*r,.78*r*sin(q)) for q in th];i=[(.62*r*cos(q)-.14,(.78*r-.1)*sin(q)) for q in th[::-1]]
            c.poly(o+i,h,col,'turret',bev=.04);c.poly([(.1*r,-.6*r),(.5*r,-.5*r),(.5*r,.5*r),(.1*r,.6*r)],h*.98,col,'turret',bev=.06,thick=.1);c.box(-.25*r,0,.9*r,.45*r,h*.55,s.c['gun'],'barrel',bev=.12);c.box(-.2*r,.36*r,.4,.35,h*.7,col,'turret')
        elif sh=='casemate':
            c.at(m['x'],m['y'],a,z)
            for y in gy: s.barrel(0,y,t['shown'],bw,h*.5)
            rc=t['rc'];c.dome(0,0,rc,rc,h*.9,h*.45,s.c['hull'],'hull');c.box(rc*.62,0,rc*.55,(n-1)*t['Spacing']+bw*4,h*.72,s.c['hull']*.35,'inside',bev=0)
        else:   # torpedo tubes
            c.ell(0,0,r*.8,r*.8,.25,s.c['tub'],'levels',bev=.05);l=t['BarrelLen']
            for y in gy: c.cap(-l/2,y,l/2,y,bw,bw,.75,s.c['turret'],'barrel');c.cap(l/2-.03,y,l/2+.03,y,bw*.75,bw*.75,.95,'#0a0b0c','inside');[c.line([(u*l,y-bw),(u*l,y+bw)],'#0f1315',.06,.5) for u in(-.35,-.1,.15,.35)]
            c.box(-.05*l,0,1.0,n*t['Spacing'] if n>1 else 1,1.35,s.c['turret'],'turret',bev=.1)
        c.at()
    # ---------------------------------------------------------------- paint on the finished shape
    def surface(s):
        c=s.cv;h,w=c.h,c.w;K=c.K;g,so,ru,we=[k*worn(s.wear) for k in WEAR[s.era]];c.stream('surface');yy=np.arange(h)/P;xx=np.arange(w)/P
        m=K==KEYS.get('wood',0)
        A0=c.A[m].mean(0) if m.any() else None
        if m.any() and s.lino:   # linoleum in strips across the deck under brass edging
            q=xx/1.8;k=q.astype(int);t=(.94+.12*c.rng.random(k.max()+1))[k];br=(q-k)*1.8<.07;t=np.broadcast_to(t[None],(h,w))*(1+.5*we*c.noise(P*5,4));c.A[m]*=t[m][:,None].astype(np.float32)
            n=np.broadcast_to(br[None],(h,w))&m;c.A[n]=lin('#8f7440')
        elif m.any():
            pk=.26;row=(yy/pk).astype(int);fr=yy/pk-row;off=c.rng.random(row.max()+1)*7;u=xx[None]+off[row][:,None];k=(u/7).astype(int);tone=c.rng.random((row.max()+1,k.max()+2)).astype(np.float32)[row[:,None],k]
            t=.84+.30*tone;t*=np.where((fr<.15)[:,None],.60,1);t=np.where(u-k*7<.06,t*.65,t);t*=1+we*c.noise(P*9,5,sx=2.5);gr=1+.10*c.noise(P*.8,3,sx=14);c.A[m]*=(t*gr)[m][:,None]
            bl=np.clip(c.noise(P*14,4,sx=2),0,1)[m][:,None]*we*.9;c.A[m]=c.A[m]*(1-bl)+(c.A[m].mean(1,keepdims=True)*np.array([1.05,1,.93],np.float32))*bl    # sun- and salt-bleached
        if m.any(): c.A[m]*=(A0/np.maximum(c.A[m].mean(0),1e-4))[None]   # the texture keeps the look's colour
        for ks,pl,pw,am in((('deck',),6.,1.6,.12),(('levels','waterway'),3.6,1.7,.07)):
            m=np.isin(K,[KEYS.get(k,255) for k in ks])
            if m.any():
                r=(yy/pw).astype(int);o=(r%2)*pl/2;q=((xx[None]+o[:,None])/pl);k=q.astype(int);t=1+am*(c.rng.random((r.max()+1,k.max()+2)).astype(np.float32)[r[:,None],k]-.5)*2
                t=np.where(((yy/pw-r)*pw<.045)[:,None]|((q-k)*pl<.045),t*.80,t);c.A[m]*=t[m][:,None]
        if s.v['dazzle']:
            sh=s.v['shapes'];dk=(sh.get('DazzleDecks') or 0)*s.deckpaint;up=sh.get('DazzleUpperworks');up=1 if up is None else up
            for d in s.v['dazzle']:
                c.fill(d['pts'],d['col'],.92,['hull','waterway'])
                if dk: c.fill(d['pts'],d['col'],dk*.9,['wood','deck'])
                if up: c.fill(d['pts'],d['col'],up*.9,['levels','funnel'])
        c.stream('soot')
        if 1:
            for f in s.v['funnels']: s.soot(f['X']-f['L']*.3,f['Y'],13,f['W']*.75,.50*so)
            for m in s.v['mounts']:
                t=s.v['types'][m['Type']]
                if t['Shape']=='bb' and t['CalibreMm']>200: pass
        c.stream('rust');d=s.v['dress'];L=s.v['L'];rs=c.rng;hx=L/2-(d['HawseBack'] or 6)-1.5
        for i in range(int(L/2.2)+6):   # every spot has a wear it breaks out at, so rust spreads as the number rises and never jumps about
            at=rs.uniform(.15,1.05) if i>5 else rs.uniform(0,.5);x=hx if i<6 else rs.uniform(-.47,.47)*L;q=1 if rs.random()<.5 else -1;y=q*(s.hw(x)-rs.uniform(.15,1.));l=rs.uniform(.3,1.7);sk=[(rs.normal()*.2,rs.uniform(.3,1),rs.uniform(-.1,.5)) for _ in range(5)]
            a=np.clip((s.wear-at)/.3,0,1)*ru*.5
            if a>0:
                for dx,k,e in sk: c.line([(x+dx,y),(x+dx-l*k,y-q*e)],'#5a3018',.13,min(a,.55))
        c.stream('chips');n=c.noise(P*1.1,4)+.5*c.noise(P*7,2);k=np.clip((n-(.62-.42*s.wear))/.07,0,1)*np.isin(K,[KEYS.get(q,255) for q in('levels','deck','waterway','turret')])*.5*min(1,g)   # paint gone to primer and chalk
        c.A=c.A*(1-k[...,None]*.55)+(c.A*.6+lin('#6b5a4c')*.4)*(k[...,None]*.55)
    def soot(s,x,y,l,w,al):
        c=s.cv;f=4;h,W=c.h//f,c.w//f;X,Y=c.pts([(x,y)])[0]/f;yy,xx=np.mgrid[0:h,0:W].astype(np.float32);u=(X-xx)*f/P/l;v=(yy-Y)*f/P/w/(.45+np.clip(u,0,2));m=np.where(u>-.25,np.exp(-np.abs(u)*1.9-v*v*1.8),0)*al*(1+1.2*c.noise(P*3/f,4,h=h,w=W));m=cv2.resize(np.clip(m,0,.8),(c.w,c.h))[...,None];c.A=c.A*(1-m)+lin('#1b1b1c')*m
    def build(s):
        v=s.v;c=s.cv
        for m in v['mounts']:
            if m['Mount']=='casemate': s.mount(m)
        s.hull();s.deckgear();
        d=[tuple(p) for p in v['deck']]
        s.blocks()
        low=[k for k in v['clutter']];[s.item(k) for k in sorted(low,key=lambda k:k['Level'])]
        for b in v['dress']['Boats'] or []: s.boat(b['X'],b['Y'],b['L'],b['W'],'cutter')
        for f in v['dress']['Fittings'] or []: z=c.base(f['X'],f['Y']);c.box(f['X'],f['Y'],f['L'],f['W'],z+1,s.c.get(f['Color'],s.lv[0]),'fitting',bev=.12)
        for f in v['funnels']: s.funnel(f)
        for a in v['aa']: s.aa(a)
        s.surface()
        for b in v['blocks']:
            if b['dir']: s.director(b)
        for l in v['lights']: s.light(l)
        for m in sorted([m for m in v['mounts'] if m['Mount']!='casemate'],key=lambda m:m['Z']): s.mount(m)
        for k in v['dress']['Cranes'] or []:
            z=c.base(k['X'],k['Y']);a=radians(k['Dir']);c.ell(k['X'],k['Y'],k['R'],k['R'],z+2.5,s.c['crane']*1.6,'mast',bev=.1);c.cap(k['X'],k['Y'],k['X']+k['Jib']*cos(a),k['Y']+k['Jib']*sin(a),.3,.16,z+2.6,s.c['crane']*1.6,'mast',z1=z+6)
        for m in v['masts']: s.mast(m)
        s.rail([(x,np.sign(y)*max(0,abs(y)-.18)) for x,y in d],step=2.4)
        s.grime();return c
    def grime(s):
        c=s.cv;c.stream('grime');g=WEAR[s.era][0]*worn(s.wear);Z=np.maximum(c.H,c.T);lo=cv2.GaussianBlur(cv2.resize(Z,(c.w//4,c.h//4),interpolation=cv2.INTER_AREA),(0,0),P*.45/4);cav=np.clip(cv2.resize(lo,(c.w,c.h))-Z,0,1.4)/1.4
        n=1+.07*g+g*(.40*c.noise(P*6,6)+.22*c.noise(P*.5,3)-.42*cav-.40*np.clip(c.noise(P*3.2,5)-.09,0,1)*3);c.A*=np.clip(n,.35,1.5)[...,None]
        c.R=np.clip(c.R+.12*g*cav,0,1)
