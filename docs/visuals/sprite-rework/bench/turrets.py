"""Armoured turret bodies by navy and era, in units of the turret's radius r (x to the muzzles): half outlines from the front round one side
to the back, each edge with how far its plate drops (share of the height) and over what width it slopes. The hitbox stays the one shape."""
import numpy as np
from math import *
def arc(cx,rx,ry,a0,a1,n=9,sq=2.): return [(cx+rx*copysign(abs(cos(radians(a)))**(2/sq),cos(radians(a))),ry*abs(sin(radians(a)))**(2/sq)) for a in np.linspace(a0,a1,n)]
# name: (half outline, front plate, cheek, side, rear) with plates as (drop, slope width); then furniture
P=lambda d,w:(d,w)
S={
 'horseshoe':dict(h=[(.92,.44),(.56,.82)]+arc(-.30,.76,.88,90,180,11),f=P(.45,.30),c=P(.35,.18),s=P(.14,.06),r=P(.12,.06),hoods='front3',seams=2,bag=('#4d463a',2.0),gun='wire'),
 'box':dict(h=[(.86,.70),(.78,.86),(-.98,.86),(-1.08,.74)],f=P(.10,.06),c=P(.10,.06),s=P(.08,.05),r=P(.08,.05),hoods='roof4',seams=3,bag=('#33342f',2.1),gun='plain'),
 'hexagon':dict(h=[(.96,.40),(.18,.90),(-.42,.86),(-1.08,.42)],f=P(.50,.34),c=P(.45,.30),s=P(.40,.26),r=P(.36,.24),hoods='domes',seams=0,bag=None,gun='step'),
 'facet':dict(h=[(.97,.54),(.58,.90),(-.74,.90),(-1.14,.58)],f=P(.50,.38),c=P(.42,.24),s=P(.34,.20),r=P(.28,.20),hoods='domes',seams=1,bag=('#26292b',1.9),gun='step'),
 'slab':dict(h=[(.88,.62),(.74,.82),(-.72,.84)]+arc(-.72,.36,.84,90,180,7,3.2)[1:],f=P(.30,.16),c=P(.12,.05),s=P(.08,.05),r=P(.08,.05),hoods='side',seams=2,bag=('#2a2b2b',2.2),gun='slim'),
 'longslab':dict(h=[(.95,.62),(.46,.88),(-.86,.92),(-1.05,.86),(-1.17,.62)],f=P(.42,.30),c=P(.14,.08),s=P(.08,.05),r=P(.10,.06),hoods='side',seams=3,bag=('#1d1f20',2.4),gun='slim'),
 'egg':dict(h=[(.86,.36)]+arc(-.12,.98,.90,18,180,15)[1:],f=P(.35,.22),c=P(.34,.24),s=P(.34,.24),r=P(.34,.24),hoods='domes',seams=0,bag=('#8d8468',1.9),gun='plain'),
 'octagon':dict(h=[(.95,.42),(.40,.90),(-.62,.90),(-.98,.66),(-1.16,.28)],f=P(.46,.34),c=P(.30,.18),s=P(.14,.07),r=P(.30,.18),hoods='bridge',seams=2,bag=('#a49b80',1.9),gun='plain'),
 'twin':dict(h=[(.86,.66),(.62,.94),(-.28,.94),(-1.08,.40)],f=P(.34,.22),c=P(.20,.10),s=P(.12,.06),r=P(.16,.10),hoods='wall',seams=1,bag=('#3d3f3c',1.9),gun='plain'),
 'oval':dict(h=arc(-.06,1.02,.90,8,180,19,2.3),f=P(.42,.30),c=P(.42,.30),s=P(.42,.30),r=P(.42,.30),hoods='pair',seams=0,bag=None,gun='wire'),
 'wedge':dict(h=[(1.04,.12),(.40,.90),(-.58,.88),(-.80,.70),(-1.18,.62)],f=P(.45,.40),c=P(.42,.34),s=P(.10,.06),r=P(.10,.06),hoods='low',seams=1,bag=None,gun='plain'),
 'pill':dict(h=arc(.30,.62,.80,12,90,7)+arc(-.46,.66,.80,90,180,9),f=P(.16,.07),c=P(.16,.07),s=P(.10,.05),r=P(.12,.06),hoods='centre',seams=3,bag=('#5a5342',1.8),gun='wire'),
 'spade':dict(h=arc(.02,.88,.92,20,100,9)+[(-.55,.80),(-.92,.52),(-1.12,.34)],f=P(.40,.28),c=P(.38,.26),s=P(.30,.20),r=P(.16,.10),hoods='hump',seams=0,bag=('#4b4538',1.8),gun='wire'),
 'shield':dict(h=[(.90,.50),(.52,.84),(-.40,.88),(-.98,.60)],f=P(.40,.26),c=P(.24,.12),s=P(.20,.10),r=P(.20,.10),hoods='one',seams=1,bag=('#5a5342',1.8),gun='plain'),
 'plain':dict(h=[(.85,.50),(.40,.85),(-.55,.85)]+arc(-.55,.42,.85,90,180,8)[1:],f=P(.36,.22),c=P(.20,.10),s=P(.12,.06),r=P(.12,.06),hoods='front2',seams=2,bag=('#3d3f3c',1.9),gun='plain'),
 'drum':dict(h=arc(-.03,.93,.93,0,180,25),f=P(.20,.10),c=P(.20,.10),s=P(.20,.10),r=P(.20,.10),hoods='drum',seams=0,bag=None,gun='short'),
 'barbette':dict(h=arc(-.03,.95,.95,0,180,25),f=P(.1,.03),c=P(.1,.03),s=P(.1,.03),r=P(.1,.03),hoods='pear',seams=0,bag=None,gun='short'),
 'mushroom':dict(h=arc(-.03,.97,.97,0,180,25),f=P(.55,.55),c=P(.55,.55),s=P(.55,.55),r=P(.55,.55),hoods='cone',seams=0,bag=None,gun='short'),
}
MAP={('portsmouth','victorian'):'drum',('portsmouth','great_war'):'horseshoe',('portsmouth','treaty'):'box',('portsmouth','wwii'):'box',('portsmouth','cold_war'):'box',
 ('kiel','victorian'):'hexagon',('kiel','great_war'):'hexagon',('kiel','treaty'):'facet',('kiel','wwii'):'facet',('kiel','cold_war'):'facet',
 ('brooklyn','victorian'):'oval',('brooklyn','great_war'):'slab',('brooklyn','treaty'):'slab',('brooklyn','wwii'):'longslab',('brooklyn','cold_war'):'longslab',
 ('kure','victorian'):'egg',('kure','great_war'):'egg',('kure','treaty'):'octagon',('kure','wwii'):'octagon',('kure','cold_war'):'octagon',
 ('toulon','victorian'):'mushroom',('toulon','great_war'):'twin',('toulon','treaty'):'twin',('toulon','wwii'):'twin',('toulon','cold_war'):'twin',
 ('la_spezia','victorian'):'barbette',('la_spezia','great_war'):'oval',('la_spezia','treaty'):'wedge',('la_spezia','wwii'):'wedge',('la_spezia','cold_war'):'wedge',
 ('kronstadt','*'):'pill',('pola','*'):'spade',('karlskrona','*'):'shield',('suomenlinna','*'):'shield',('generic','victorian'):'drum',('weihaiwei','*'):'drum',('ferrol','*'):'drum',('tersane','*'):'drum'}
def style(navy,era): return MAP.get((navy,era)) or MAP.get((navy,'*')) or 'plain'
HB=[(.85,.5),(.4,.85)]+[(-.55+.45*0,.85)]+[(-.64,.77),(-.72,.68),(-.79,.58),(-.85,.47),(-.89,.36),(-.93,.24),(-.95,.12),(-.95,0)]   # Geometry.TurretShapesOf's bb body
HB=[(x,-y) for x,y in HB]+[(x,y) for x,y in HB[-2::-1]]
def leeway(r): return min(.25,1.5/r)   # a quarter of the radius, never over 1.5 m
def fit(p,lim):
    """a point further than lim outside the hitbox's outline, drawn back to it"""
    if inside(p,HB): return p
    best=min((seg(np.array(p),HB[i-1],HB[i]),i) for i in range(len(HB)));d,i=best
    if d<=lim: return p
    a,b=np.array(HB[i-1]),np.array(HB[i]);e=b-a;t=np.clip(((np.array(p)-a)@e)/(e@e),0,1);q=a+t*e;q=q+(np.array(p)-q)*lim/d;return tuple(q)
def body(name,cap=9.,r=5.):
    """(outline, plates) closed from the front port corner round the back; no point further than cap from the pivot"""
    s=S[name];h=[(x,y) for x,y in s['h']]
    h=[fit(p,leeway(r)-.004) for p in h]
    h=[(x*min(1,cap/hypot(x,y)),y*min(1,cap/hypot(x,y))) for x,y in h];R=[(x,y) for x,y in h[::-1] if y>1e-6];L=[(x,-y) for x,y in h];pts=L+R;pl=[];n=len(pts)
    for i in range(n):
        a,b=np.array(pts[i]),np.array(pts[(i+1)%n]);e=b-a;l=hypot(*e)
        if l<1e-9: pl.append(None);continue
        m=np.array([e[1],-e[0]])/l;mid=(a+b)/2;m=m if m@(mid-np.array([-.05,0]))>0 else -m
        k='f' if m[0]>.86 else 'c' if m[0]>.30 else 's' if m[0]>-.34 else 'r';pl.append((*mid,*m,*s[k]))
    return pts,pl
def seg(p,a,b):
    a=np.array(a);b=np.array(b);d=b-a;t=np.clip(((p-a)@d)/(d@d+1e-12),0,1);return hypot(*(a+t*d-p))
def inside(p,q):
    c=False
    for i in range(len(q)):
        (x1,y1),(x2,y2)=q[i-1],q[i]
        if (y1>p[1])!=(y2>p[1]) and p[0]<(x2-x1)*(p[1]-y1)/(y2-y1)+x1:c=not c
    return c
def dense(q,n=12): return [tuple(np.array(q[i-1])*(1-t)+np.array(q[i])*t) for i in range(len(q)) for t in np.linspace(0,1,n,endpoint=False)]
def deviation(a,b):
    """furthest a's edge stands outside b, and furthest b's stands outside a"""
    f=lambda p,q:max([0]+[min(seg(np.array(x),q[i-1],q[i]) for i in range(len(q))) for x in dense(p) if not inside(x,q)])
    return f(a,b),f(b,a)
