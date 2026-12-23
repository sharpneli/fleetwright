"""The deck's edge by navy and era: the hull's own planform plus an offset, metre by metre from the ends, held inside a leeway.
The waterline (the wakes, the hitbox, flooding) is never touched. Offsets are for a 30 m beam and scale with the beam."""
import numpy as np
from math import *
# s: distance from the end over the beam -> how far the deck's edge moves out (+) or in (-), m; tip: how far the end moves (+ outward), m; R: the nose's radius, m
BOW={
 'straight':dict(d={0:0,.3:-.3,.8:-.3,1.4:0},tip=0,R=.35),                         # an upright stem, fine straight sides
 'plough':dict(d={0:0,.2:.4,.6:.5,1.2:.2,1.8:0},tip=-2.2,R=.9,ram=1),              # the stem leaning forward to the waterline
 'ram':dict(d={0:0,.15:.7,.5:.9,1.0:.5,1.8:0},tip=-4.0,R=1.7,ram=1),              # a short rounded deck, the beak ahead of it
 'bluff':dict(d={0:0,.15:1.0,.5:1.9,1.0:1.4,1.7:.5,2.4:0},tip=0,R=2.2),           # upright and full
 'clipper':dict(d={0:0,.12:.6,.35:.5,.8:-.4,1.3:-.3,2:0},tip=2.6,R=.7),            # raked, a hollow behind it
 'atlantic':dict(d={0:0,.12:1.0,.35:2.0,.8:1.8,1.3:1.0,2.1:0},tip=3.6,R=2.1),     # raked and flared, a wide round deck
 'spoon':dict(d={0:0,.12:1.2,.35:1.7,.8:.9,1.4:.2,2:0},tip=1.0,R=3.4),            # rounded right off
 'needle':dict(d={0:0,.12:.2,.4:-.9,.9:-1.5,1.4:-1.0,1.9:.2,2.5:.7,3.2:0},tip=4.,R=1.0),   # a long narrow neck, then the shoulders
 'wave':dict(d={0:0,.12:.8,.35:.7,.8:-.9,1.3:-1.3,1.8:-.4,2.4:.5,3.:0},tip=3.0,R=1.7),   # a flared head on a hollow neck
}
STERN={
 'round':dict(d={0:0},tip=0,R=0),
 'oval':dict(d={0:-.6,.1:-1.0,.4:-1.1,.9:-.5,1.5:0},tip=1.2,R=3.2),
 'canoe':dict(d={0:-1.5,.1:-1.5,.4:-1.5,.9:-1.1,1.6:0},tip=2.4,R=1.3),             # drawn out to a point
 'counter':dict(d={0:.2,.1:.4,.4:-.5,.9:-.7,1.5:0},tip=1.6,R=4.6),
 'broad':dict(d={0:1.2,.1:1.7,.4:1.4,.9:.7,1.6:0},tip=.4,R=8.),
 'transom':dict(d={0:1.8,.1:1.9,.4:1.3,.9:.6,1.6:0},tip=-3.4,R=0,flat=1),        # cut square
 'narrow':dict(d={0:.2,.1:.2,.4:-.9,.9:-1.2,1.5:-.4,2.2:0},tip=-1.8,R=0,flat=1),   # a small square end on a waist
}
MAP={('portsmouth','victorian'):('ram','round'),('portsmouth','great_war'):('plough','oval'),('portsmouth','treaty'):('straight','oval'),('portsmouth','wwii'):('bluff','transom'),('portsmouth','cold_war'):('clipper','transom'),
 ('kiel','victorian'):('ram','round'),('kiel','great_war'):('ram','round'),('kiel','treaty'):('clipper','round'),('kiel','wwii'):('atlantic','round'),('kiel','cold_war'):('atlantic','transom'),
 ('brooklyn','victorian'):('ram','counter'),('brooklyn','great_war'):('clipper','counter'),('brooklyn','treaty'):('clipper','counter'),('brooklyn','wwii'):('needle','broad'),('brooklyn','cold_war'):('needle','transom'),
 ('kure','victorian'):('ram','oval'),('kure','great_war'):('clipper','canoe'),('kure','treaty'):('spoon','canoe'),('kure','wwii'):('wave','narrow'),('kure','cold_war'):('wave','transom'),
 ('toulon','victorian'):('ram','canoe'),('toulon','great_war'):('bluff','canoe'),('toulon','treaty'):('atlantic','transom'),('toulon','wwii'):('atlantic','transom'),('toulon','cold_war'):('atlantic','transom'),
 ('la_spezia','victorian'):('ram','oval'),('la_spezia','great_war'):('ram','oval'),('la_spezia','treaty'):('clipper','broad'),('la_spezia','wwii'):('clipper','broad'),('la_spezia','cold_war'):('clipper','transom'),
 ('kronstadt','victorian'):('ram','canoe'),('kronstadt','*'):('spoon','canoe'),('pola','*'):('ram','oval'),('karlskrona','*'):('spoon','round'),('suomenlinna','*'):('spoon','round'),
 ('generic','great_war'):('straight','round'),('generic','wwii'):('clipper','broad'),('generic','treaty'):('straight','round'),('generic','cold_war'):('clipper','transom'),
 ('weihaiwei','*'):('ram','round'),('ferrol','*'):('ram','round'),('tersane','*'):('ram','round'),('generic','victorian'):('ram','round')}
def style(navy,era,B):
    b,t=MAP.get((navy,era)) or MAP.get((navy,'*')) or ('straight','round')
    if B<16: b={'ram':'straight','plough':'straight','bluff':'clipper','needle':'clipper'}.get(b,b);t='transom' if era in('wwii','cold_war') else t   # torpedo craft had no rams; the late ones were cut square
    return b,t
def leeway(B): return min(.075*B,2.0),min(.05*B,1.5)      # out, in: m
def tipway(L): return min(.018*L,4.0)
def smooth(k,v,s): 
    x=np.clip(s,k[0],k[-1]);return np.interp(x,k,v)
class Deck:
    """half(x): the drawn deck's half-width, the base planform's moved by its ends' offsets and held in the leeway, never inside need(x)"""
    def __init__(s,L,B,base,wl,bow,stern,need=None):
        s.L,s.B,s.base,s.wl=L,B,base,wl;s.b,s.t=BOW[bow],STERN[stern];k=B/30;tw=tipway(L);s.k=k
        s.fb=float(np.clip(s.b['tip']*k**.5,-tw,tw));s.ft=float(np.clip(s.t['tip']*k**.5,-tw,tw));s.x1=L/2+s.fb;s.x0=-L/2-s.ft;s.need=need or (lambda x:0*x);s.out,s.inn=leeway(B)
    def half(s,x,clear=True):
        x=np.asarray(x,float);L,B,k=s.L,s.B,s.k;s.slid=np.zeros_like(x)
        def end(e,tip,sg):
            d=(x-s.x0) if sg<0 else (s.x1-x);K=sorted(e['d']);off=np.interp(np.maximum(d,0)/B,K,[e['d'][q]*k for q in K]);fade=np.clip(d/(1.6*B),0,1);bx=x-sg*tip*(1-fade*fade*(3-2*fade))*(0 if e.get('flat') else 1)   # the base slid to the new end, the slide fading out aft
            bw=s.base(np.clip(bx,-L/2,L/2));s.slid=np.maximum(s.slid,np.where(x*sg>=0,bw,0));w=bw+off
            if e.get('flat'): r=1.3*k;w=np.where(d<r,np.minimum(w,w-(r-np.sqrt(np.maximum(r*r-(r-np.maximum(d,0))**2,0)))),w);return np.where(d<0,0,w)
            R=e['R']*k;d0=np.maximum(d,0)
            if R>0: w=np.sqrt(np.maximum(w,0)**2*np.clip(d0/(.5*R),0,1)+2*R*d0*np.exp(-d0/(2.2*R)))   # rounded off: a circle's start, dying away into the side
            return np.where(d<0,0,w)
        w=np.where(x>=0,end(s.b,s.fb,1),end(s.t,s.ft,-1));inside=(x>-L/2)&(x<L/2);b=s.base(np.clip(x,-L/2,L/2))
        hi=np.maximum(b,s.slid)+s.out*(1+.4*np.clip(1-(s.x1-x)/(.6*B),0,1));lo=b-s.inn
        w=np.minimum(w,hi);away=np.minimum(x-s.x0,s.x1-x);w=np.where(inside&(away>.12*B),np.maximum(w,lo),w)
        if clear: w=np.where(inside,np.maximum(w,np.minimum(s.need(x),b)*(away>0)),w)
        w=np.maximum(w,np.where(inside,np.minimum(s.wl(x),b)*(away>.03*B),0))      # never inside the waterline, away from a ram's beak
        return np.where((x<s.x0)|(x>s.x1),0,np.maximum(w,0))
    def xs(s,a=None,b=None,n=360):
        a=s.x0 if a is None else a;b=s.x1 if b is None else b;return a+(b-a)*(1-np.cos(np.pi*np.arange(n+1)/n))/2
    def poly(s,a=None,b=None,inset=0):
        x=s.xs(a,b);w=s.half(x);w=np.maximum(cv_smooth(w),0)-inset;k=w>.01;k[0]|=False;x,w=x[k],w[k];return [(float(p),-float(q)) for p,q in zip(x,w)]+[(float(p),float(q)) for p,q in zip(x[::-1],w[::-1])]
def cv_smooth(w):
    q=np.convolve(np.pad(w,3,mode='edge'),np.array([1,2,3,4,3,2,1])/16,mode='valid');i=np.arange(len(w));e=np.minimum(i,len(w)-1-i);t=np.clip((e-8)/10,0,1);return w*(1-t)+q*t
