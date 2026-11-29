"""Aircraft sprites for Fleetwright, first fun pass.

Top-down, nose to +x (right), 10 px/m like the ship sprites (out_sprites/*/sprite.json), flat colours with dark ink
outlines in the ships' style. Each plane is drawn from a few planforms in metres (stations aft of the nose, half-span
outboard), supersampled 4x and box-filtered down.

    python -I tools/aircraft_sprites.py [out_dir]      # default out_aircraft/
"""
import json
import math
import os
import sys

from PIL import Image, ImageDraw

PX_PER_M = 10
SS = 4                      # supersampling
K = PX_PER_M * SS           # supersampled px per metre
PAD_M = 1.0

INK = (34, 36, 38, 255)
GLASS = (92, 120, 135, 255)
GLASS_HI = (150, 178, 190, 255)
METAL = (120, 122, 124, 255)
DARK_METAL = (62, 64, 66, 255)
BLACK = (28, 28, 30, 255)
PROP = (40, 40, 40, 70)     # the spinning disc, edge-on from above


def shade(c, f):
    return tuple(max(0, min(255, int(v * f))) for v in c[:3]) + (c[3] if len(c) > 3 else 255,)


class Canvas:
    """Metres in, supersampled pixels out. s = metres aft of the nose, y = metres to starboard (image down)."""

    def __init__(self, length_m, span_m, fore_m=0.6):
        self.fore = fore_m + PAD_M
        self.w = math.ceil((length_m + fore_m + 2 * PAD_M) * PX_PER_M / 8) * 8
        self.h = math.ceil((span_m + 2 * PAD_M) * PX_PER_M / 8) * 8
        self.im = Image.new("RGBA", (self.w * SS, self.h * SS), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im, "RGBA")
        self.length = length_m

    def xy(self, s, y):
        # nose (s = 0) sits fore_m + PAD inside the right edge
        return ((self.w / PX_PER_M - self.fore - s) * K, (self.h / PX_PER_M / 2 + y) * K)

    def poly(self, pts, fill, ink=INK, lw=1.0):
        q = [self.xy(s, y) for s, y in pts]
        self.d.polygon(q, fill=fill)
        if ink is not None:
            self.d.line(q + [q[0]], fill=ink, width=max(1, int(lw * SS)), joint="curve")

    def line(self, pts, col=INK, lw=1.0):
        self.d.line([self.xy(s, y) for s, y in pts], fill=col, width=max(1, int(lw * SS)), joint="curve")

    def circle(self, s, y, r, fill, ink=INK, lw=1.0):
        cx, cy = self.xy(s, y)
        rr = r * K
        self.d.ellipse([cx - rr, cy - rr, cx + rr, cy + rr], fill=fill,
                       outline=ink, width=max(1, int(lw * SS)) if ink else 0)

    def ellipse(self, s, y, rs, ry, fill, ink=INK, lw=1.0):
        cx, cy = self.xy(s, y)
        self.d.ellipse([cx - rs * K, cy - ry * K, cx + rs * K, cy + ry * K], fill=fill,
                       outline=ink, width=max(1, int(lw * SS)) if ink else 0)

    def rect(self, s0, s1, y0, y1, fill, ink=INK, lw=1.0):
        self.poly([(s0, y0), (s1, y0), (s1, y1), (s0, y1)], fill, ink, lw)

    def done(self):
        return self.im.resize((self.w, self.h), Image.BOX)


# ---- shapes ---------------------------------------------------------------------------------------------------------

def body(stations):
    """A body of revolution or a fuselage from above: [(s, half_width)] nose to tail, mirrored."""
    top = [(s, -w) for s, w in stations]
    bot = [(s, w) for s, w in reversed(stations)]
    return top + bot


def smooth_body(s0, s1, wmax, nose=0.25, tail=0.45, tail_w=0.08, n=40):
    """A streamlined body: rounded nose over the first `nose` of its length, tapering tail over the last `tail`."""
    L = s1 - s0
    st = []
    for i in range(n + 1):
        t = i / n
        if t < nose:
            u = t / nose
            w = wmax * math.sqrt(max(0.0, 1 - (1 - u) ** 2))
        elif t > 1 - tail:
            u = (t - (1 - tail)) / tail
            w = tail_w + (wmax - tail_w) * (1 - u ** 1.6)
        else:
            w = wmax
        st.append((s0 + t * L, w))
    return body(st)


def planform(sections, round_tip=0.0, n_tip=10):
    """A wing or tailplane: sections [(y, s_le, s_te)] root to tip (y >= 0), mirrored across the centreline.
    round_tip rounds the outermost section into a half-ellipse of that span."""
    secs = list(sections)
    if round_tip > 0:
        y, le, te = secs[-1]
        mid, half = (le + te) / 2, (te - le) / 2
        secs = secs[:-1]
        tip = []
        for i in range(n_tip + 1):
            a = math.pi / 2 * i / n_tip            # 0 at the root of the tip, 90 deg at its end
            tip.append((y - round_tip + round_tip * math.sin(a), mid - half * math.cos(a), mid + half * math.cos(a)))
        secs += tip
    return _stitch(secs)


def _stitch(secs):
    stb_le = [(le, y) for y, le, te in secs]
    stb_te = [(te, y) for y, le, te in reversed(secs)]
    port_te = [(te, -y) for y, le, te in secs]
    port_le = [(le, -y) for y, le, te in reversed(secs)]
    return stb_le + stb_te + port_te + port_le


def half_planform(secs, side):
    """One side only (side = +1 starboard, -1 port), for split surfaces like ailerons."""
    le = [(l, side * y) for y, l, t in secs]
    te = [(t, side * y) for y, l, t in reversed(secs)]
    return le + te


def interp(secs, y):
    for (y0, l0, t0), (y1, l1, t1) in zip(secs, secs[1:]):
        if y0 <= y <= y1:
            u = (y - y0) / (y1 - y0) if y1 != y0 else 0
            return l0 + u * (l1 - l0), t0 + u * (t1 - t0)
    return secs[-1][1], secs[-1][2]


def control_surface(c, secs, y0, y1, frac, fill, side_both=True):
    """Aileron/elevator/flap: the aft `frac` of the chord between y0 and y1, outlined."""
    for side in ((1, -1) if side_both else (1,)):
        pts_le, pts_te = [], []
        for i in range(9):
            y = y0 + (y1 - y0) * i / 8
            le, te = interp(secs, y)
            pts_le.append((te - frac * (te - le), side * y))
            pts_te.append((te, side * y))
        c.poly(pts_le + pts_te[::-1], fill, INK, 0.7)


def rib_lines(c, secs, y0, y1, n, col):
    """Fabric ribs across a doped wing."""
    for i in range(1, n):
        y = y0 + (y1 - y0) * i / n
        le, te = interp(secs, y)
        for side in (1, -1):
            c.line([(le + 0.05, side * y), (te - 0.05, side * y)], col, 0.5)


def prop_disc(c, s, y, dia, blades=2):
    c.rect(s - 0.06, s + 0.06, y - dia / 2, y + dia / 2, PROP, None)
    c.line([(s, y - dia / 2), (s, y + dia / 2)], (30, 30, 30, 110), 0.6)


def spinner(c, s0, s1, r, col):
    c.poly(body([(s0, 0.02), (s0 + (s1 - s0) * 0.35, r * 0.75), (s1, r)]), col, INK, 0.7)


# ---- markings -------------------------------------------------------------------------------------------------------

RED = (178, 34, 38, 255)
WHITE = (236, 234, 226, 255)
BLUE_RAF = (34, 52, 120, 255)
YELLOW = (222, 180, 40, 255)
HINO = (190, 30, 40, 255)
US_BLUE = (30, 44, 90, 255)


def roundel_raf(c, s, y, r, yellow_ring=False):
    if yellow_ring:
        c.circle(s, y, r * 1.12, YELLOW, None)
    c.circle(s, y, r, BLUE_RAF, None)
    c.circle(s, y, r * 0.66, WHITE, None)
    c.circle(s, y, r * 0.33, RED, None)


def hinomaru(c, s, y, r, border=False):
    if border:
        c.circle(s, y, r * 1.1, WHITE, None)
    c.circle(s, y, r, HINO, None)


def us_star_bars(c, s, y, r):
    """1943-on star and bar on an upper wing: the bars run spanwise (along y), the star's point to the nose."""
    bw = r * 0.5   # bar chord
    c.rect(s - bw / 2 - 0.06, s + bw / 2 + 0.06, y - 2 * r - 0.06, y + 2 * r + 0.06, US_BLUE, None)
    c.circle(s, y, r + 0.06, US_BLUE, None)
    c.rect(s - bw / 2, s + bw / 2, y - 2 * r, y + 2 * r, WHITE, None)
    c.circle(s, y, r, US_BLUE, None)
    # the star's point faces the nose (+x in image = smaller s)
    pts = []
    for i in range(10):
        a = i * math.pi / 5
        rr = r * 0.95 if i % 2 == 0 else r * 0.95 * 0.382
        pts.append((s - rr * math.cos(a), y + rr * math.sin(a)))
    c.poly(pts, WHITE, None)


def iron_cross(c, s, y, a):
    """Cross patee on a white square, a = half-size (WW1 1916)."""
    c.rect(s - a, s + a, y - a, y + a, WHITE, None)
    a2 = a * 0.92
    n = a2 * 0.32   # arm half-width at the centre
    e = a2 * 0.62   # arm half-width at the end
    pts = [(s - n, y - n), (s - e, y - a2), (s + e, y - a2), (s + n, y - n),
           (s + a2, y - e), (s + a2, y + e), (s + n, y + n),
           (s + e, y + a2), (s - e, y + a2), (s - n, y + n),
           (s - a2, y + e), (s - a2, y - e)]
    c.poly(pts, BLACK, None)


# ---- the aircraft ---------------------------------------------------------------------------------------------------

def short_184():
    """Short Type 184 (1915): RNAS torpedo/recon seaplane; Engadine's flew at Jutland. 12.38 m long, 19.36 m span."""
    L, SPAN = 12.38, 19.36
    c = Canvas(L, SPAN, fore_m=0.4)
    linen = (204, 190, 152, 255)
    linen_d = shade(linen, 0.86)
    # main floats ahead of the wing
    for y in (-1.55, 1.55):
        c.poly([(s, y + w) for s, w in [(0.9, 0.0), (1.2, -0.3), (1.8, -0.36), (6.2, -0.36), (6.6, -0.2), (6.6, 0.2),
                                        (6.2, 0.36), (1.8, 0.36), (1.2, 0.3)]], (150, 140, 118, 255))
        c.line([(1.4, y), (6.3, y)], shade(linen, 0.7), 0.5)
    # lower wing, hidden mostly
    lw = [(0.0, 2.9, 4.75), (8.0, 2.9, 4.75)]
    c.poly(planform(lw), linen_d)
    # fuselage
    fus = body([(0.0, 0.38), (0.35, 0.52), (1.6, 0.56), (4.5, 0.55), (7.5, 0.42), (10.5, 0.2), (12.38, 0.06)])
    c.poly(fus, linen)
    c.rect(0.0, 1.7, -0.5, 0.5, METAL, INK, 0.8)                  # engine cowling plates
    c.rect(0.55, 1.15, -0.42, 0.42, (70, 82, 78, 255), INK, 0.8)  # the tall radiator on the nose
    for i in range(6):
        c.line([(0.6 + i * 0.1, -0.38), (0.6 + i * 0.1, 0.38)], (110, 120, 115, 255), 0.4)
    c.line([(1.3, 0.56), (4.2, 0.62)], DARK_METAL, 0.9)          # exhaust pipe
    # tail float and tailplane
    c.poly(body([(9.6, 0.05), (9.9, 0.28), (11.2, 0.28), (11.5, 0.1)]), (150, 140, 118, 255))
    tp = [(0.0, 10.6, 12.2), (2.3, 10.8, 12.15)]
    c.poly(planform(tp, round_tip=0.35), linen)
    control_surface(c, tp, 0.25, 2.1, 0.38, linen_d)
    c.poly(body([(10.4, 0.04), (10.9, 0.09), (12.3, 0.07)]), linen_d, INK, 0.6)  # fin, edge-on
    # cockpits aft of the upper wing
    c.ellipse(5.25, 0, 0.45, 0.32, BLACK, INK, 0.6)
    c.ellipse(6.4, 0, 0.42, 0.3, BLACK, INK, 0.6)
    c.ellipse(6.4, 0, 0.42, 0.3, None, (90, 70, 50, 255), 0.9)
    # upper wing, overhang
    uw = [(0.0, 2.7, 4.6), (SPAN / 2 - 0.25, 2.7, 4.6)]
    c.poly(planform(uw, round_tip=0.25), linen)
    rib_lines(c, uw, 0.6, SPAN / 2 - 0.3, 16, shade(linen, 0.92))
    control_surface(c, uw, 4.9, SPAN / 2 - 0.3, 0.3, linen_d)
    c.line([(2.75, -SPAN / 2 + 0.3), (2.75, SPAN / 2 - 0.3)], shade(linen, 0.8), 0.6)  # LE spar
    roundel_raf(c, 3.65, -7.4, 0.8)
    roundel_raf(c, 3.65, 7.4, 0.8)
    prop_disc(c, -0.15, 0, 3.0)
    return c, dict(name="Short 184 seaplane (1915)", length_m=L, span_m=SPAN, era="WW1", role="torpedo / recon seaplane")


def sopwith_camel():
    """Sopwith 2F.1 Camel (1918): the ship's Camel, flown off turret platforms and towed lighters. 5.72 m, 8.2 m."""
    L, SPAN = 5.72, 8.20
    c = Canvas(L, SPAN, fore_m=0.4)
    pc10 = (92, 84, 52, 255)
    pc10_d = shade(pc10, 0.85)
    alu = (178, 180, 176, 255)
    lw = [(0.0, 1.55, 2.95), (3.9, 1.55, 2.95)]
    c.poly(planform(lw, round_tip=0.2), pc10_d)
    fus = body([(0.0, 0.48), (0.55, 0.5), (0.9, 0.42), (2.8, 0.41), (4.2, 0.26), (5.72, 0.05)])
    c.poly(fus, pc10)
    c.poly(body([(0.0, 0.2), (0.12, 0.42), (0.35, 0.52), (0.75, 0.52), (0.9, 0.44)]), alu, INK, 0.8)  # Clerget cowl
    c.circle(0.04, 0, 0.12, DARK_METAL, INK, 0.6)
    c.rect(0.9, 1.55, -0.34, 0.34, alu, INK, 0.7)                 # metal top decking
    tp = [(0.0, 4.95, 5.65), (1.25, 5.05, 5.6)]
    c.poly(planform(tp, round_tip=0.3), pc10)
    control_surface(c, tp, 0.15, 1.15, 0.45, pc10_d)
    c.line([(4.8, 0), (5.72, 0)], INK, 0.8)
    uw = [(0.0, 1.25, 2.62), (SPAN / 2 - 0.2, 1.25, 2.62)]
    c.poly(planform(uw, round_tip=0.2), pc10)
    c.ellipse(2.62, 0, 0.45, 0.42, BLACK, INK, 0.6)               # the centre-section cut-out over the cockpit
    c.ellipse(2.95, 0, 0.35, 0.32, (70, 48, 32, 255), INK, 0.6)   # cockpit
    rib_lines(c, uw, 0.45, SPAN / 2 - 0.25, 9, shade(pc10, 1.08))
    control_surface(c, uw, 1.6, SPAN / 2 - 0.25, 0.3, pc10_d)
    c.rect(1.0, 2.2, -0.07, 0.07, BLACK, None)                    # Lewis on the centre section
    roundel_raf(c, 1.95, -2.75, 0.55)
    roundel_raf(c, 1.95, 2.75, 0.55)
    prop_disc(c, -0.1, 0, 2.6)
    return c, dict(name="Sopwith 2F.1 Camel (1918)", length_m=L, span_m=SPAN, era="WW1", role="shipboard fighter")


def ff33():
    """Friedrichshafen FF.33 (1915): the German navy's patrol seaplane. 10.3 m long, 16.75 m span."""
    L, SPAN = 10.3, 16.75
    c = Canvas(L, SPAN, fore_m=0.4)
    linen = (210, 198, 166, 255)
    linen_d = shade(linen, 0.86)
    for y in (-1.45, 1.45):
        c.poly([(s, y + w) for s, w in [(0.7, 0.0), (1.0, -0.28), (1.5, -0.34), (5.2, -0.34), (5.6, -0.18),
                                        (5.6, 0.18), (5.2, 0.34), (1.5, 0.34), (1.0, 0.28)]], (156, 150, 132, 255))
    lw = [(0.0, 2.4, 4.2), (6.6, 2.5, 4.2)]
    c.poly(planform(lw, round_tip=0.4), linen_d)
    fus = body([(0.0, 0.32), (0.3, 0.46), (1.5, 0.52), (4.0, 0.5), (6.5, 0.36), (9.0, 0.14), (10.3, 0.05)])
    c.poly(fus, linen)
    c.rect(0.0, 1.9, -0.44, 0.44, METAL, INK, 0.8)
    c.rect(1.0, 1.5, -0.12, 0.12, DARK_METAL, INK, 0.6)           # the Benz's exhaust stack
    tp = [(0.0, 8.6, 10.1), (2.0, 9.0, 10.0)]
    c.poly(planform(tp, round_tip=0.5), linen)
    control_surface(c, tp, 0.2, 1.8, 0.4, linen_d)
    c.poly(body([(8.4, 0.04), (9.0, 0.08), (10.25, 0.06)]), linen_d, INK, 0.6)
    uw = [(0.0, 2.15, 4.05), (SPAN / 2 - 0.45, 2.1, 4.05)]
    c.poly(planform(uw, round_tip=0.45), linen)
    rib_lines(c, uw, 0.6, SPAN / 2 - 0.5, 14, shade(linen, 0.92))
    control_surface(c, uw, 4.3, SPAN / 2 - 0.5, 0.3, linen_d)
    c.ellipse(4.55, 0, 0.42, 0.33, BLACK, INK, 0.6)               # observer under the TE
    c.ellipse(5.55, 0, 0.4, 0.31, BLACK, INK, 0.6)
    iron_cross(c, 3.1, -6.2, 0.75)
    iron_cross(c, 3.1, 6.2, 0.75)
    prop_disc(c, -0.15, 0, 2.8)
    return c, dict(name="Friedrichshafen FF.33 (1915)", length_m=L, span_m=SPAN, era="WW1", role="patrol seaplane")


def zeppelin_r():
    """A Zeppelin of the R-class (L 30, 1916): 198 m long, 23.9 m across."""
    L, D = 198.0, 23.9
    FINS = 36.0
    c = Canvas(L, FINS, fore_m=0.0)
    skin = (168, 170, 166, 255)
    skin_d = shade(skin, 0.88)
    st = []
    for i in range(241):
        s = L * (1 - math.cos(math.pi * i / 240)) / 2      # dense at the nose and tail
        if s < 30:
            u = s / 30
            w = (D / 2) * math.sqrt(1 - (1 - u) ** 2)
        elif s < 120:
            w = D / 2
        else:
            u = (s - 120) / (L - 120)
            w = 0.4 + (D / 2 - 0.4) * (1 - u ** 1.7)
        st.append((s, w))
    # fins and elevators
    fin = [(s, w) for s, w in [(163, 0), (172, 9.0), (193, 12.8), (197.5, 12.8), (197.5, 0)]]
    for side in (1, -1):
        c.poly([(s, side * w) for s, w in fin], skin_d, INK, 1.0)
        c.poly([(s, side * w) for s, w in [(191, 4.0), (191, 12.8), (197.5, 12.8), (197.5, 4.0)]],
               shade(skin, 0.8), INK, 0.8)
    c.poly(body(st), skin, INK, 1.2)
    # the hull's sheen: a band down the top, darker edges
    def w_at(s):
        for (s0, w0), (s1, w1) in zip(st, st[1:]):
            if s0 <= s <= s1:
                return w0 + (w1 - w0) * (s - s0) / (s1 - s0)
        return 0.0
    for frac, f in ((0.92, 0.9), (0.75, 0.95)):
        c.poly(body([(s, w * frac) for s, w in st]), None, shade(skin, f), 0.8)
    c.poly(body([(s, w * 0.18) for s, w in st[2:-3]]), shade(skin, 1.07), None)
    # main rings every 10 m
    for s in range(10, int(L) - 4, 10):
        w = w_at(s)
        c.line([(s, -w + 0.3), (s, w - 0.3)], shade(skin, 0.9), 0.6)
    # longitudinals
    for f in (-0.55, 0.55):
        c.line([(s, w * f) for s, w in st[3:-3]], shade(skin, 0.93), 0.5)
    # the top gun platform near the nose, and the ridge walkway hatch
    c.circle(19.0, 0, 1.6, (120, 120, 116, 255), INK, 0.8)
    c.circle(19.0, 0, 1.2, (90, 90, 88, 255), None)
    c.rect(18.5, 19.5, -0.1, 0.1, BLACK, None)
    c.rect(150, 152.5, -0.9, 0.9, (110, 110, 106, 255), INK, 0.6)
    # wing-car propellers poke out abeam, aft
    for side in (1, -1):
        prop_disc(c, 120.0, side * 13.2, 3.4)
    return c, dict(name="Zeppelin R-class (L 30, 1916)", length_m=L, span_m=D, era="WW1",
                   role="naval scouting airship")


def swordfish():
    """Fairey Swordfish Mk I (1936): the Stringbag. 10.87 m long, 13.87 m span."""
    L, SPAN = 10.87, 13.87
    c = Canvas(L, SPAN, fore_m=0.5)
    alu = (182, 184, 182, 255)
    alu_d = shade(alu, 0.86)
    lw = [(0.0, 2.6, 4.35), (6.5, 2.95, 4.65)]
    c.poly(planform(lw, round_tip=0.35), alu_d)
    fus = body([(0.0, 0.25), (0.2, 0.62), (0.9, 0.7), (1.4, 0.62), (3.5, 0.6), (6.5, 0.5), (9.2, 0.22), (10.87, 0.06)])
    c.poly(fus, alu)
    c.poly(body([(0.0, 0.25), (0.2, 0.66), (0.9, 0.7), (1.35, 0.6)]), (96, 98, 98, 255), INK, 0.8)  # Pegasus cowl
    c.circle(0.0, 0, 0.18, DARK_METAL, INK, 0.6)
    for side in (1, -1):
        c.line([(1.4, side * 0.58), (3.0, side * 0.62)], DARK_METAL, 0.8)
    c.rect(7.2, 7.55, -0.5, 0.5, YELLOW, None)                    # a fleet band
    tp = [(0.0, 9.35, 10.75), (2.55, 9.65, 10.7)]
    c.poly(planform(tp, round_tip=0.45), alu)
    control_surface(c, tp, 0.2, 2.3, 0.42, alu_d)
    c.poly(body([(9.0, 0.04), (9.6, 0.09), (10.8, 0.07)]), alu_d, INK, 0.6)
    # the three open cockpits
    c.ellipse(4.15, 0, 0.42, 0.34, BLACK, INK, 0.6)
    c.poly(body([(5.0, 0.36), (6.6, 0.36), (6.9, 0.2)]), BLACK, INK, 0.6)
    c.rect(6.75, 6.95, -0.04, 0.04, METAL, None)                  # the rear Lewis
    uw = [(0.0, 2.3, 4.05), (SPAN / 2 - 0.3, 2.55, 4.3)]
    c.poly(planform(uw, round_tip=0.35), alu)
    c.poly(body([(3.45, 0.0), (3.55, 0.45), (4.1, 0.55)]), (60, 50, 40, 255), INK, 0.6)   # the TE cut-out
    rib_lines(c, uw, 0.6, SPAN / 2 - 0.4, 12, shade(alu, 0.93))
    control_surface(c, uw, 3.3, SPAN / 2 - 0.4, 0.3, alu_d)
    c.line([(2.35, -SPAN / 2 + 0.4), (2.6, -0.4)], shade(alu, 0.82), 0.5)
    c.line([(2.35, SPAN / 2 - 0.4), (2.6, 0.4)], shade(alu, 0.82), 0.5)
    roundel_raf(c, 3.3, -5.0, 0.7)
    roundel_raf(c, 3.3, 5.0, 0.7)
    prop_disc(c, -0.15, 0, 3.2)
    return c, dict(name="Fairey Swordfish Mk I (1936)", length_m=L, span_m=SPAN, era="interwar / WW2",
                   role="torpedo-spotter-reconnaissance")


def zero():
    """Mitsubishi A6M2 Type 0 (1940). 9.06 m long, 12.0 m span."""
    L, SPAN = 9.06, 12.0
    c = Canvas(L, SPAN, fore_m=0.4)
    ameiro = (178, 174, 148, 255)
    ameiro_d = shade(ameiro, 0.86)
    cowl = (40, 42, 50, 255)
    w = [(0.0, 2.55, 5.1), (1.2, 2.6, 5.0), (5.6, 3.15, 4.5)]
    tip = 0.55
    c.poly(planform(w, round_tip=tip), ameiro)
    control_surface(c, w, 3.4, 5.55, 0.32, ameiro_d)               # ailerons
    control_surface(c, w, 0.7, 3.3, 0.22, ameiro_d)                # flaps
    for side in (1, -1):
        c.line([(3.4, side * 5.45), (4.6, side * 5.45)], shade(ameiro, 0.75), 0.5)   # the folding line
        c.line([(3.1, side * 3.3), (3.15, side * 4.9)], shade(ameiro, 0.8), 0.4)
        c.rect(2.6, 3.2, side * 2.4 - 0.03, side * 2.4 + 0.03, BLACK, None)          # the 20 mm in the wing
    fus = body([(0.3, 0.45), (0.55, 0.6), (1.5, 0.63), (3.0, 0.6), (5.0, 0.52), (7.5, 0.26), (9.06, 0.06)])
    c.poly(fus, ameiro)
    c.poly(body([(0.3, 0.45), (0.55, 0.61), (1.55, 0.64), (1.75, 0.55)]), cowl, INK, 0.8)
    spinner(c, 0.0, 0.32, 0.22, (150, 140, 110, 255))
    c.line([(1.0, -0.12), (2.6, -0.12)], BLACK, 0.6)               # the two 7.7 mm troughs
    c.line([(1.0, 0.12), (2.6, 0.12)], BLACK, 0.6)
    # canopy
    can = body([(2.9, 0.05), (3.25, 0.3), (3.8, 0.36), (5.4, 0.34), (6.0, 0.18), (6.3, 0.06)])
    c.poly(can, GLASS, INK, 0.7)
    c.poly(body([(3.4, 0.03), (3.8, 0.12), (5.2, 0.1), (5.6, 0.03)]), GLASS_HI, None)
    for s in (3.8, 4.3, 4.85, 5.4):
        c.line([(s, -0.34), (s, 0.34)], INK, 0.5)
    tp = [(0.0, 7.6, 8.85), (2.4, 8.2, 8.75)]
    c.poly(planform(tp, round_tip=0.4), ameiro)
    control_surface(c, tp, 0.2, 2.2, 0.45, ameiro_d)
    c.poly(body([(7.3, 0.03), (7.9, 0.07), (9.0, 0.05)]), ameiro_d, INK, 0.5)
    hinomaru(c, 3.55, -4.0, 0.6)
    hinomaru(c, 3.55, 4.0, 0.6)
    prop_disc(c, 0.0, 0, 2.9)
    return c, dict(name="Mitsubishi A6M2 Zero (1940)", length_m=L, span_m=SPAN, era="WW2", role="carrier fighter")


def avenger():
    """Grumman TBF-1 Avenger (1942). 12.48 m long, 16.51 m span."""
    L, SPAN = 12.48, 16.51
    c = Canvas(L, SPAN, fore_m=0.5)
    blue = (58, 74, 100, 255)
    blue_d = shade(blue, 0.85)
    w = [(0.0, 3.0, 6.3), (1.1, 3.05, 6.2), (8.0, 4.4, 5.9)]
    c.poly(planform(w, round_tip=0.6), blue)
    control_surface(c, w, 4.6, 7.9, 0.3, blue_d)
    control_surface(c, w, 1.1, 4.5, 0.24, blue_d)
    for side in (1, -1):
        c.line([(3.2, side * 2.9), (6.05, side * 2.9)], shade(blue, 0.75), 0.6)          # the fold
        c.rect(3.6, 4.1, side * 3.6 - 0.03, side * 3.6 + 0.03, BLACK, None)
    fus = body([(0.35, 0.6), (0.7, 0.75), (2.1, 0.8), (4.0, 0.82), (7.5, 0.7), (10.5, 0.3), (12.48, 0.08)])
    c.poly(fus, blue)
    c.poly(body([(0.35, 0.6), (0.6, 0.74), (1.9, 0.78), (2.1, 0.7)]), shade(blue, 0.78), INK, 0.8)
    spinner(c, 0.0, 0.38, 0.27, shade(blue, 0.7))
    can = body([(3.0, 0.05), (3.35, 0.38), (4.0, 0.44), (7.2, 0.44), (7.7, 0.3), (7.8, 0.05)])
    c.poly(can, GLASS, INK, 0.7)
    c.poly(body([(3.5, 0.03), (3.9, 0.13), (6.0, 0.12), (6.6, 0.03)]), GLASS_HI, None)
    for s in (4.0, 4.7, 5.5, 6.3, 7.0):
        c.line([(s, -0.44), (s, 0.44)], INK, 0.5)
    c.circle(7.75, 0, 0.6, shade(blue, 0.9), INK, 0.7)           # the ball turret
    c.circle(7.75, 0, 0.45, GLASS, INK, 0.5)
    c.rect(6.9, 7.7, -0.06, 0.06, BLACK, None)                    # its .50
    tp = [(0.0, 10.4, 12.25), (3.1, 11.0, 12.15)]
    c.poly(planform(tp, round_tip=0.5), blue)
    control_surface(c, tp, 0.3, 2.9, 0.4, blue_d)
    c.poly(body([(9.6, 0.04), (10.4, 0.1), (12.45, 0.07)]), blue_d, INK, 0.6)
    us_star_bars(c, 4.85, -5.6, 0.68)                             # US insignia: port upper wing only
    prop_disc(c, 0.0, 0, 3.8)
    return c, dict(name="Grumman TBF Avenger (1942)", length_m=L, span_m=SPAN, era="WW2", role="carrier torpedo bomber")


def catalina():
    """Consolidated PBY-5 Catalina (1940). 19.46 m long, 31.7 m span."""
    L, SPAN = 19.46, 31.70
    c = Canvas(L, SPAN, fore_m=0.5)
    bg = (84, 98, 112, 255)
    bg_d = shade(bg, 0.86)
    # hull
    hull = body([(0.0, 0.2), (0.4, 0.8), (1.2, 1.15), (2.5, 1.3), (8.0, 1.3), (11.5, 1.1), (15.5, 0.6),
                 (18.5, 0.3), (19.46, 0.1)])
    c.poly(hull, bg)
    c.circle(0.75, 0, 0.55, GLASS, INK, 0.7)                     # bow turret
    c.poly(body([(1.9, 0.05), (2.1, 0.6), (3.6, 0.7), (3.8, 0.1)]), GLASS, INK, 0.6)  # flight deck glazing
    for side in (1, -1):                                          # waist blisters
        c.ellipse(11.2, side * 1.15, 1.0, 0.65, GLASS, INK, 0.7)
    # the tail
    tp = [(0.0, 16.3, 18.8), (3.9, 17.2, 18.6)]
    c.poly(planform(tp, round_tip=0.6), bg)
    control_surface(c, tp, 0.4, 3.6, 0.42, bg_d)
    c.poly(body([(15.2, 0.04), (16.4, 0.12), (19.3, 0.08)]), bg_d, INK, 0.6)
    # wing on its pylon
    w = [(0.0, 5.2, 9.6), (5.0, 5.2, 9.6), (15.85, 6.55, 8.75)]
    c.poly(planform(w, round_tip=0.35), bg)
    control_surface(c, w, 9.0, 15.6, 0.32, bg_d)
    for side in (1, -1):
        c.line([(5.3, side * 5.0), (9.5, side * 5.0)], shade(bg, 0.78), 0.6)
        c.line([(6.2, side * 15.7), (8.9, side * 15.7)], shade(bg, 0.7), 0.6)   # the float that folds to a tip
        # nacelles
        y = side * 3.65
        c.poly([(s, y + d) for s, d in [(1.8, 0.0), (2.0, -0.62), (2.6, -0.72), (6.8, -0.6), (8.0, 0.0),
                                        (6.8, 0.6), (2.6, 0.72), (2.0, 0.62)]], shade(bg, 0.92), INK, 0.8)
        c.circle(2.0, y, 0.25, DARK_METAL, INK, 0.5)
        prop_disc(c, 1.75, y, 3.6)
    c.poly(body([(6.4, 0.0), (6.5, 0.5), (8.2, 0.6), (8.6, 0.0)]), shade(bg, 0.8), INK, 0.6)  # the pylon's top
    us_star_bars(c, 7.6, -11.0, 1.15)
    return c, dict(name="Consolidated PBY-5 Catalina (1940)", length_m=L, span_m=SPAN, era="WW2",
                   role="patrol flying boat")


PLANES = [
    ("short_184", short_184), ("sopwith_camel_2f1", sopwith_camel), ("ff33", ff33), ("zeppelin_r", zeppelin_r),
    ("swordfish", swordfish), ("zero_a6m2", zero), ("avenger_tbf", avenger), ("catalina_pby5", catalina),
]


def main(out):
    os.makedirs(out, exist_ok=True)
    manifest = {"scale_px_per_m": PX_PER_M, "orientation": "nose points +x (right); top-down; port is up",
                "aircraft": {}}
    for key, fn in PLANES:
        c, meta = fn()
        im = c.done()
        im.save(os.path.join(out, f"{key}.png"))
        nose_px = c.w - c.fore * PX_PER_M
        meta.update(file=f"{key}.png", size_px=[c.w, c.h], nose_px=[round(nose_px, 1), c.h / 2],
                    centre_px=[round(nose_px - meta["length_m"] * PX_PER_M / 2, 1), c.h / 2])
        manifest["aircraft"][key] = meta
        print(f"{key:20s} {c.w}x{c.h}")
    with open(os.path.join(out, "aircraft.json"), "w") as f:
        json.dump(manifest, f, indent=2)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "out_aircraft")
