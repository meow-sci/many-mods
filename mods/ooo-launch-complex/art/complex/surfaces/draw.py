"""A small anti-aliased 2D rasteriser in numpy for the drawn atlases (screens, signs, labels, stencils): shapes from
signed distances, polygons by supersampled point-in-polygon, text from Blender's fonts (glyph outlines turned into
triangles by Blender, filled here). Text needs bpy (run inside Blender); shapes do not.

    c = Canvas(512, 320, '#0b1a2a')                  # w, h, background (hex or RGBA tuple)
    c.rect(10, 10, 200, 40, '#18324c', r=6)          # x, y (top left, pixels, y down), w, h; r rounds the corners
    c.line([(20, 300), (120, 200), (500, 260)], 2.5, '#5fd3ff')
    c.circle(256, 160, 60, '#ffffff', width=3)       # width: a ring of that stroke, else filled
    c.text('T-00:09:12', 256, 120, 64, '#e8f4ff', font='mono', align='center')   # y = baseline
    c.img  -> float32 h x w x 4, straight alpha, sRGB colours

Fonts (Blender's own, free licences): 'sans' (Blender's built-in UI font), 'mono' (DejaVu Sans Mono), 'bold' (the
built-in at bold weight, by an outline offset).
"""
import math
from pathlib import Path

import numpy as np

SS = 4          # supersampling per axis for polygons and text


def rgba(c, a=1.0):
    if isinstance(c, str):
        return np.array([int(c[i:i + 2], 16) / 255 for i in (1, 3, 5)] + [a], np.float32)
    c = list(c)
    return np.array(c + [a] if len(c) == 3 else c, np.float32)


class Canvas:
    def __init__(self, w, h, bg=(0, 0, 0, 0)):
        self.w, self.h = w, h
        self.img = np.zeros((h, w, 4), np.float32)
        self.img[...] = rgba(bg)

    # -- compositing --------------------------------------------------------------------------------------------------------------
    def paint(self, cov, colour, x0=0, y0=0, opacity=1.0):
        """Blend colour over the canvas by coverage cov (a h x w block placed at x0, y0), straight alpha."""
        c = rgba(colour)
        h, w = cov.shape
        xa, ya = max(x0, 0), max(y0, 0)
        xb, yb = min(x0 + w, self.w), min(y0 + h, self.h)
        if xa >= xb or ya >= yb:
            return
        a = np.clip(cov[ya - y0:yb - y0, xa - x0:xb - x0], 0, 1)[..., None] * c[3] * opacity
        dst = self.img[ya:yb, xa:xb]
        out_a = a + dst[..., 3:] * (1 - a)
        rgb = (c[:3] * a + dst[..., :3] * dst[..., 3:] * (1 - a)) / np.maximum(out_a, 1e-6)
        dst[..., :3] = rgb
        dst[..., 3:] = out_a

    def _block(self, x0, y0, x1, y1, pad=2):
        x0, y0 = int(math.floor(max(x0 - pad, 0))), int(math.floor(max(y0 - pad, 0)))
        x1, y1 = int(math.ceil(min(x1 + pad, self.w))), int(math.ceil(min(y1 + pad, self.h)))
        if x1 <= x0 or y1 <= y0:
            return None
        ys, xs = np.mgrid[y0:y1, x0:x1].astype(np.float32) + .5
        return x0, y0, xs, ys

    def _sdf(self, bbox, fn, colour, width=None, opacity=1.0):
        b = self._block(*bbox, pad=(width or 0) + 2)
        if b is None:
            return
        x0, y0, xs, ys = b
        d = fn(xs, ys)
        if width is not None:
            d = np.abs(d) - width / 2
        self.paint(np.clip(.5 - d, 0, 1), colour, x0, y0, opacity)

    # -- shapes ------------------------------------------------------------------------------------------------------------------
    def fill(self, colour):
        self.paint(np.ones((self.h, self.w), np.float32), colour)

    def rect(self, x, y, w, h, colour, r=0.0, width=None, opacity=1.0):
        cx, cy, hx, hy = x + w / 2, y + h / 2, w / 2, h / 2

        def fn(xs, ys):
            qx, qy = np.abs(xs - cx) - hx + r, np.abs(ys - cy) - hy + r
            return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r
        self._sdf((x, y, x + w, y + h), fn, colour, width, opacity)

    def circle(self, cx, cy, r, colour, width=None, opacity=1.0):
        self._sdf((cx - r, cy - r, cx + r, cy + r), lambda xs, ys: np.hypot(xs - cx, ys - cy) - r, colour, width, opacity)

    def arc(self, cx, cy, r, a0, a1, colour, width=2.0, opacity=1.0):
        """Arc of radius r from angle a0 to a1 (degrees, counter-clockwise from +x, y up on screen)."""
        def fn(xs, ys):
            ang = np.degrees(np.arctan2(-(ys - cy), xs - cx)) % 360
            lo, span = a0 % 360, (a1 - a0) % 360 or 360
            inside = ((ang - lo) % 360) <= span
            d_ring = np.abs(np.hypot(xs - cx, ys - cy) - r)
            ends = []
            for a in (a0, a1):
                ex, ey = cx + r * math.cos(math.radians(a)), cy - r * math.sin(math.radians(a))
                ends.append(np.hypot(xs - ex, ys - ey))
            return np.where(inside, d_ring, np.minimum(*ends)) - width / 2
        self._sdf((cx - r, cy - r, cx + r, cy + r), fn, colour, None, opacity)

    def line(self, pts, width, colour, opacity=1.0, closed=False):
        """A polyline of the given stroke width with round joins."""
        pts = list(pts) + ([pts[0]] if closed else [])
        xs_, ys_ = [p[0] for p in pts], [p[1] for p in pts]
        b = self._block(min(xs_), min(ys_), max(xs_), max(ys_), pad=width + 2)
        if b is None:
            return
        x0, y0, xs, ys = b
        d = np.full(xs.shape, 1e9, np.float32)
        for (ax, ay), (bx, by) in zip(pts, pts[1:]):
            ex, ey = bx - ax, by - ay
            ln = ex * ex + ey * ey
            t = np.clip(((xs - ax) * ex + (ys - ay) * ey) / ln, 0, 1) if ln > 0 else 0
            d = np.minimum(d, np.hypot(xs - ax - t * ex, ys - ay - t * ey))
        self.paint(np.clip(.5 - (d - width / 2), 0, 1), colour, x0, y0, opacity)

    def polygon(self, pts, colour, opacity=1.0):
        """Filled polygon (any, even-odd), supersampled."""
        cov, x0, y0 = poly_coverage([pts], self.w, self.h)
        if cov is not None:
            self.paint(cov, colour, x0, y0, opacity)

    def triangles(self, tris, colour, opacity=1.0):
        cov, x0, y0 = tri_coverage(tris, self.w, self.h)
        if cov is not None:
            self.paint(cov, colour, x0, y0, opacity)

    def gradient(self, x, y, w, h, top, bottom, opacity=1.0):
        t = np.linspace(0, 1, int(h), dtype=np.float32)[:, None, None]
        block = rgba(top) * (1 - t) + rgba(bottom) * t
        cov = np.ones((int(h), int(w)), np.float32)
        for i in range(int(h)):
            self.paint(cov[i:i + 1], block[i, 0], int(x), int(y) + i, opacity)

    # -- text --------------------------------------------------------------------------------------------------------------------
    def text(self, s, x, y, size, colour, font='sans', align='left', opacity=1.0, spacing=0.0, max_width=None, angle=0.0):
        """Text with its baseline at y; size = em in px; angle in degrees counter-clockwise about (x, y). Returns (width, size)."""
        tris, w = glyph_tris(s, font, spacing)
        k = size
        if max_width and w * k > max_width:
            k = max_width / w
        dx = {'left': 0, 'center': -w * k / 2, 'right': -w * k}[align]
        p = tris * k + np.array([dx, 0], np.float32)                   # y up, origin on the baseline
        a = math.radians(angle)
        c, sn = math.cos(a), math.sin(a)
        xr = p[..., 0] * c - p[..., 1] * sn
        yr = p[..., 0] * sn + p[..., 1] * c
        pts = np.stack([x + xr, y - yr], -1)
        if len(pts):
            self.triangles(pts, colour, opacity)
        return w * k, k

    def text_arc(self, s, cx, cy, r, mid_deg, size, colour, font='bold', spacing=0.0, inside=False):
        """Text along a circle of radius r (baseline), centred on angle mid_deg (counter-clockwise from +x, y up);
        read from outside (top arc) or from inside (inside=True, bottom arc)."""
        widths = [glyph_tris(ch, font)[1] * size if ch != ' ' else .3 * size for ch in s]
        total = sum(widths) + spacing * size * (len(s) - 1)
        ang = math.radians(mid_deg) + (total / 2 / r if not inside else -total / 2 / r)
        for ch, w in zip(s, widths):
            step = (w / 2) / r
            ang += -step if not inside else step
            px, py = cx + r * math.cos(ang), cy - r * math.sin(ang)
            rot = math.degrees(ang) - 90 if not inside else math.degrees(ang) + 90
            if ch != ' ':
                self.text(ch, px, py, size, colour, font=font, align='center', angle=rot)
            ang += -(step + spacing * size / r) if not inside else (step + spacing * size / r)

    def text_width(self, s, size, font='sans', spacing=0.0):
        return glyph_tris(s, font, spacing)[1] * size


def tri_coverage(tris, W, H):
    """Coverage of a set of non-overlapping triangles (n x 3 x 2, pixels) supersampled SS x SS."""
    tris = np.asarray(tris, np.float32)
    if not len(tris):
        return None, 0, 0
    x0, y0 = int(max(math.floor(tris[..., 0].min()) - 1, 0)), int(max(math.floor(tris[..., 1].min()) - 1, 0))
    x1, y1 = int(min(math.ceil(tris[..., 0].max()) + 1, W)), int(min(math.ceil(tris[..., 1].max()) + 1, H))
    if x1 <= x0 or y1 <= y0:
        return None, 0, 0
    acc = np.zeros(((y1 - y0) * SS, (x1 - x0) * SS), np.float32)
    off = (np.arange(SS, dtype=np.float32) + .5) / SS
    for t in tris:
        tx0, ty0 = max(int(math.floor(t[:, 0].min())), x0), max(int(math.floor(t[:, 1].min())), y0)
        tx1, ty1 = min(int(math.ceil(t[:, 0].max())), x1), min(int(math.ceil(t[:, 1].max())), y1)
        if tx1 <= tx0 or ty1 <= ty0:
            continue
        xs = (np.arange(tx0, tx1)[:, None] + off[None, :]).ravel()
        ys = (np.arange(ty0, ty1)[:, None] + off[None, :]).ravel()
        X, Y = np.meshgrid(xs, ys)
        (ax, ay), (bx, by), (cx, cy) = t
        area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)
        if abs(area) < 1e-9:
            continue
        s = 1 if area > 0 else -1
        e0 = ((bx - ax) * (Y - ay) - (by - ay) * (X - ax)) * s
        e1 = ((cx - bx) * (Y - by) - (cy - by) * (X - bx)) * s
        e2 = ((ax - cx) * (Y - cy) - (ay - cy) * (X - cx)) * s
        inside = (e0 >= 0) & (e1 >= 0) & (e2 >= 0)
        acc[(ty0 - y0) * SS:(ty1 - y0) * SS, (tx0 - x0) * SS:(tx1 - x0) * SS] += inside
    acc = np.minimum(acc, 1)
    cov = acc.reshape(y1 - y0, SS, x1 - x0, SS).mean((1, 3))
    return cov, x0, y0


def poly_coverage(polys, W, H):
    """Even-odd coverage of polygons (lists of (x, y) pixels), supersampled."""
    allp = np.array([p for poly in polys for p in poly], np.float32)
    x0, y0 = int(max(math.floor(allp[:, 0].min()) - 1, 0)), int(max(math.floor(allp[:, 1].min()) - 1, 0))
    x1, y1 = int(min(math.ceil(allp[:, 0].max()) + 1, W)), int(min(math.ceil(allp[:, 1].max()) + 1, H))
    if x1 <= x0 or y1 <= y0:
        return None, 0, 0
    off = (np.arange(SS, dtype=np.float32) + .5) / SS
    xs = (np.arange(x0, x1)[:, None] + off[None, :]).ravel()
    ys = (np.arange(y0, y1)[:, None] + off[None, :]).ravel()
    X, Y = np.meshgrid(xs, ys)
    inside = np.zeros(X.shape, bool)
    for poly in polys:
        n = len(poly)
        for i in range(n):
            (ax, ay), (bx, by) = poly[i], poly[(i + 1) % n]
            if ay == by:
                continue
            cond = (ay > Y) != (by > Y)
            xint = ax + (Y - ay) * (bx - ax) / (by - ay)
            inside ^= cond & (X < xint)
    cov = inside.astype(np.float32).reshape(y1 - y0, SS, x1 - x0, SS).mean((1, 3))
    return cov, x0, y0


# -- glyphs from Blender ---------------------------------------------------------------------------------------------------------------
_FONTS, _CACHE = {}, {}


def _font(name):
    import bpy
    if name in _FONTS:
        return _FONTS[name]
    f = None
    if name == 'mono':
        root = Path(bpy.utils.system_resource('DATAFILES')) / 'fonts'
        for cand in ('DejaVuSansMono.woff2', 'DejaVuSansMono.ttf', 'bmonofont-i18n.ttf'):
            if (root / cand).exists():
                try:
                    f = bpy.data.fonts.load(str(root / cand), check_existing=True)
                    break
                except RuntimeError:
                    continue
    _FONTS[name] = f                         # None: the built-in font
    return f


def glyph_tris(s, font='sans', spacing=0.0):
    """Triangles (n x 3 x 2) of string s at an em of 1, baseline at y=0, y up; and its advance width."""
    key = (s, font, spacing)
    if key in _CACHE:
        return _CACHE[key]
    import bpy
    cu = bpy.data.curves.new('glyphs', 'FONT')
    cu.body = s
    f = _font(font)
    if f is not None:
        cu.font = f
    cu.space_character = 1 + spacing
    cu.resolution_u = 6
    if font == 'bold':
        cu.offset = .018
    ob = bpy.data.objects.new('glyphs', cu)
    bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    co = np.array([v.co[:2] for v in me.vertices], np.float32).reshape(-1, 2)
    tris = np.array([[co[i] for i in t.vertices] for t in me.loop_triangles], np.float32).reshape(-1, 3, 2)
    width = float(co[:, 0].max()) if len(co) else 0.0
    # the advance: Blender places glyphs from x=0; trailing spaces count by the space width
    width = max(width, 0.0) + (.3 * (len(s) - len(s.rstrip(' '))))
    ev.to_mesh_clear()
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    # flip y: Blender y up; Canvas.text scales by -k, so keep y up here
    _CACHE[key] = (tris, width)
    return _CACHE[key]
