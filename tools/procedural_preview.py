#!/usr/bin/env python3
"""
Look-development prototype for the procedural surfaces and the planet shading model used by
Assets/Cosmos/Procedural (C#) and Assets/Cosmos/Runtime/Resources/Shaders (HLSL). Renders a contact sheet to a PNG so the
palettes can be judged without opening Unity. The C# code is authoritative; keep both in sync when tuning.
Usage: python3 procedural_preview.py out.png
"""
import math, sys
import numpy as np
from PIL import Image

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t)
def mix(a, b, t): return a + (b - a) * t
def t3(t): return t[..., None]
def C(r, g, b): return np.array([r, g, b], dtype=np.float64)

def hash3(ix, iy, iz, seed):
    h = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761)
    h &= 0xFFFFFFFF; h ^= h >> 13; h = (h * 0x5bd1e995) & 0xFFFFFFFF; h ^= h >> 15; return h

class Noise:
    def __init__(self, seed):
        self.seed = seed; rng = np.random.RandomState(seed & 0x7fffffff); p = np.arange(256); rng.shuffle(p); self.p = np.concatenate([p, p]).astype(np.int64)
    @staticmethod
    def fade(t): return t * t * t * (t * (t * 6 - 15) + 10)
    @staticmethod
    def grad(h, x, y, z):
        h = h & 15; u = np.where(h < 8, x, y); v = np.where(h < 4, y, np.where((h == 12) | (h == 14), x, z))
        return np.where((h & 1) == 0, u, -u) + np.where((h & 2) == 0, v, -v)
    def perlin(self, x, y, z):
        p = self.p; fx, fy, fz = np.floor(x), np.floor(y), np.floor(z)
        X = fx.astype(np.int64) & 255; Y = fy.astype(np.int64) & 255; Z = fz.astype(np.int64) & 255
        x = x - fx; y = y - fy; z = z - fz; u, v, w = self.fade(x), self.fade(y), self.fade(z)
        A = p[X] + Y; AA = p[A] + Z; AB = p[A + 1] + Z; B = p[X + 1] + Y; BA = p[B] + Z; BB = p[B + 1] + Z
        g = self.grad; L = lambda t, a, b: a + t * (b - a)
        return L(w, L(v, L(u, g(p[AA], x, y, z), g(p[BA], x - 1, y, z)), L(u, g(p[AB], x, y - 1, z), g(p[BB], x - 1, y - 1, z))),
                    L(v, L(u, g(p[AA + 1], x, y, z - 1), g(p[BA + 1], x - 1, y, z - 1)), L(u, g(p[AB + 1], x, y - 1, z - 1), g(p[BB + 1], x - 1, y - 1, z - 1))))
    def fbm(self, x, y, z, octaves=6, lac=2.0, gain=0.5):
        s = 0.0; a = 1.0; tot = 0.0; f = 1.0
        for i in range(octaves):
            s = s + a * self.perlin(x * f + i * 17.31, y * f + i * 9.17, z * f + i * 5.53); tot += a; a *= gain; f *= lac
        return s / tot
    def v01(self, x, y, z, octaves=5):
        return np.clip(0.5 + 2.0 * self.fbm(x, y, z, octaves), 0.0, 1.0)
    def ridged(self, x, y, z, octaves=5):
        s = 0.0; a = 0.5; f = 1.0
        for i in range(octaves):
            nn = 1.0 - np.abs(self.perlin(x * f + i * 3.1, y * f + i * 7.7, z * f + i * 1.3)); s = s + a * nn * nn; a *= 0.5; f *= 2.0
        return s
    def cell(self, x, y, z):
        """Worley noise: returns F1, F2 (distances in cell units) and a 0..1 id of the nearest cell."""
        ix, iy, iz = np.floor(x), np.floor(y), np.floor(z); fx, fy, fz = x - ix, y - iy, z - iz
        b1 = np.full(x.shape, 9.0); b2 = np.full(x.shape, 9.0); hid = np.zeros(x.shape)
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for dz in (-1, 0, 1):
                    h = hash3((ix + dx).astype(np.int64), (iy + dy).astype(np.int64), (iz + dz).astype(np.int64), self.seed)
                    d = np.sqrt((dx + (h & 255) / 255.0 - fx) ** 2 + (dy + ((h >> 8) & 255) / 255.0 - fy) ** 2 + (dz + ((h >> 16) & 255) / 255.0 - fz) ** 2)
                    m1 = d < b1; m2 = (~m1) & (d < b2); b2 = np.where(m1, b1, np.where(m2, d, b2)); hid = np.where(m1, ((h >> 24) & 255) / 255.0, hid); b1 = np.where(m1, d, b1)
        return b1, b2, hid

def sphere_grid(w, h):
    lon = (np.arange(w) + 0.5) / w * 2 * math.pi; lat = (0.5 - (np.arange(h) + 0.5) / h) * math.pi
    LON, LAT = np.meshgrid(lon, lat); return np.cos(LAT) * np.cos(LON), np.sin(LAT), np.cos(LAT) * np.sin(LON)

def craters(n, X, Y, Z, strength=1.0):
    dh = 0.0; da = 0.0
    for freq, amp in ((3.0, 1.0), (7.0, 0.8), (16.0, 0.6), (36.0, 0.45)):
        f1, f2, hid = n.cell(X * freq + 13.0, Y * freq + 7.0, Z * freq + 3.0)
        exists = (hid > 0.35).astype(np.float64); rad = 0.16 + 0.26 * (hid - 0.35) / 0.65; rho = f1 / rad
        bowl = 1.0 - smoothstep(0.0, 1.0, rho); rim = np.exp(-((rho - 1.0) / 0.13) ** 2); halo = np.exp(-((rho - 1.6) / 0.45) ** 2)
        dh = dh + amp * exists * (-0.8 * bowl + 0.55 * rim) * strength; da = da + amp * exists * (-0.20 * bowl + 0.24 * rim + 0.07 * halo) * strength
    return dh, da

SEA_EARTH = 0.529; SEA_OCEAN = 0.612   # 70th / 95th percentile of the base height field (measured)

def earthlike(n, X, Y, Z, variant=0, sea=SEA_EARTH, cover=0.55, veg=None):
    wx = n.fbm(X * 1.6 + 3.3, Y * 1.6, Z * 1.6, 4); wy = n.fbm(X * 1.6, Y * 1.6 + 5.1, Z * 1.6, 4); wz = n.fbm(X * 1.6, Y * 1.6, Z * 1.6 + 8.7, 4)
    qx, qy, qz = X + 0.45 * wx, Y + 0.45 * wy, Z + 0.45 * wz
    h = 0.5 + 0.5 * n.fbm(qx * 1.9, qy * 1.9, qz * 1.9, 7); mt = n.ridged(qx * 5.0, qy * 5.0, qz * 5.0, 5)
    land = smoothstep(sea - 0.004, sea + 0.004, h); elev = np.clip((h - sea) / 0.12, 0, 1)
    relief = elev * 0.9 + mt * 0.30 * smoothstep(0.0, 0.18, elev); ay = np.abs(Y)
    temp = 1.0 - ay ** 1.25 + 0.14 * n.fbm(X * 3 + 9, Y * 3, Z * 3, 3) - 0.30 * elev
    moist = n.v01(X * 2.4 + 21, Y * 2.4, Z * 2.4, 5)
    grass = veg if veg is not None else C(0.20, 0.33, 0.11); forest = (grass * 0.42) if veg is not None else C(0.07, 0.20, 0.08)
    sav = C(0.50, 0.45, 0.20); des = C(0.76, 0.63, 0.40); tun = C(0.46, 0.49, 0.42); rock = C(0.40, 0.35, 0.30); snowc = C(0.95, 0.96, 0.98)
    fo = smoothstep(0.50, 0.70, moist) * smoothstep(0.35, 0.70, temp); dry = smoothstep(0.50, 0.36, moist) * smoothstep(0.30, 0.55, temp)
    sv = smoothstep(0.38, 0.50, moist) * (1 - smoothstep(0.50, 0.62, moist)) * smoothstep(0.55, 0.8, temp); cold = smoothstep(0.40, 0.18, temp)
    c = mix(grass, forest, t3(fo)); c = mix(c, sav, t3(sv * 0.8)); c = mix(c, des, t3(dry)); c = mix(c, tun, t3(cold)); c = mix(c, rock, t3(smoothstep(0.35, 0.7, relief)))
    c = mix(c, snowc, t3(np.clip(smoothstep(0.62, 0.85, relief + 0.25 * (0.5 - temp)), 0, 1))); c = c * t3(0.88 + 0.28 * n.fbm(X * 30, Y * 30, Z * 30, 3))
    depth = np.clip((sea - h) / 0.10, 0, 1)
    oc = mix(C(0.04, 0.28, 0.45), C(0.01, 0.04, 0.15), t3(smoothstep(0, 1, depth) ** 0.6)); oc = mix(oc, C(0.12, 0.50, 0.55), t3((1 - smoothstep(0, 0.12, depth)) * 0.55))
    alb = mix(oc, c, t3(land)); ice = smoothstep(0.83, 0.90, ay + 0.04 * n.fbm(X * 6, Y * 6, Z * 6, 4)); alb = mix(alb, C(0.92, 0.95, 0.98), t3(ice))
    cw = n.fbm(X * 2.2 + 40, Y * 2.2, Z * 2.2, 4); cl = 0.5 + 0.5 * n.fbm((X + 0.5 * cw) * 2.6, (Y * 1.6 + 0.25 * cw) * 2.6, (Z + 0.5 * cw) * 2.6, 7)
    band = 0.80 + 0.20 * np.cos(ay * math.pi * 2.2); thr = 0.462 + (0.55 - cover) * 0.08; fine = 0.5 + 0.5 * n.fbm(X * 14, Y * 14, Z * 14, 4); cloud = smoothstep(thr - 0.045, thr + 0.07, cl * band) * (0.62 + 0.55 * fine); cloud = np.clip(cloud, 0, 0.92)
    pop = smoothstep(0.515, 0.560, 0.5 + 0.5 * n.fbm(X * 3.0 + 70, Y * 3.0, Z * 3.0, 4)); spots = smoothstep(0.575, 0.620, 0.5 + 0.5 * n.fbm(X * 48, Y * 48, Z * 48, 3))
    lights = land * pop * spots * (1 - smoothstep(0.72, 0.86, ay)) * (1 - ice)
    data = np.stack([0.3 + 0.7 * land * np.clip(relief, 0, 1), (1 - land) * (1 - ice), lights, cloud], -1)
    return alb, data

def rocky(n, X, Y, Z, variant=1):
    h = n.v01(X * 2.5, Y * 2.5, Z * 2.5, 7); dh, da = craters(n, X, Y, Z)
    base = [C(0.46, 0.42, 0.38), C(0.55, 0.54, 0.53), C(0.20, 0.19, 0.18)][variant % 3]
    alb = t3(0.88 + 0.24 * h) * base * t3(1 + da)
    if variant == 1:
        maria = smoothstep(0.50, 0.34, n.v01(X * 1.3 + 5, Y * 1.3, Z * 1.3, 4)); alb = mix(alb, alb * C(0.52, 0.53, 0.57), t3(maria))
    return np.clip(alb, 0, 1), np.stack([np.clip(0.5 + 0.4 * h + 0.9 * dh, 0, 1), 0 * h, 0 * h, 0 * h], -1)

def desert(n, X, Y, Z, variant=0):
    h = n.v01(X * 2.2, Y * 2.2, Z * 2.2, 7); dh, da = craters(n, X, Y, Z, 0.5)
    if variant == 1:   # thick yellow haze (Venus-like): swirling bands
        t = n.fbm(X * 1.5, Y * 0.8, Z * 1.5, 5); b = 0.5 + 0.5 * np.sin(Y * 8 + 3.2 * t) * (0.7 + 0.3 * n.fbm(X * 4, Y * 2, Z * 4, 3))
        alb = mix(C(0.78, 0.60, 0.32), C(0.95, 0.88, 0.68), t3(b)); return np.clip(alb, 0, 1), np.stack([0.5 + 0 * h, 0 * h, 0 * h, 0 * h], -1)
    dark = smoothstep(0.50, 0.32, n.v01(X * 1.7 + 11, Y * 1.7, Z * 1.7, 5))
    base = mix(C(0.60, 0.30, 0.16), C(0.76, 0.48, 0.29), t3(0.25 + 0.5 * h)); alb = mix(base, C(0.34, 0.21, 0.15), t3(dark * 0.55)) * t3(1 + da)
    cap = smoothstep(0.93, 0.97, np.abs(Y) + 0.02 * n.fbm(X * 8, Y * 8, Z * 8, 3)); alb = mix(alb, C(0.93, 0.94, 0.96), t3(cap))
    return np.clip(alb, 0, 1), np.stack([np.clip(0.5 + 0.5 * h + 0.7 * dh, 0, 1), 0 * h, 0 * h, 0 * h], -1)

def gasgiant(n, X, Y, Z, variant=0):
    pal = {0: [C(0.93, 0.89, 0.80), C(0.80, 0.55, 0.34), C(0.53, 0.36, 0.26), C(0.90, 0.78, 0.62), C(0.70, 0.45, 0.30)],
           1: [C(0.90, 0.84, 0.64), C(0.80, 0.70, 0.48), C(0.68, 0.58, 0.40), C(0.93, 0.89, 0.72), C(0.76, 0.66, 0.46)],
           2: [C(0.70, 0.64, 0.58), C(0.46, 0.38, 0.32), C(0.30, 0.25, 0.22), C(0.78, 0.72, 0.64), C(0.40, 0.33, 0.28)]}[variant % 3]
    t = n.fbm(X * 2.5, Y * 0.9, Z * 2.5, 5); t2 = n.fbm(X * 7, Y * 2.2, Z * 7, 4)
    b = 0.5 + 0.5 * (0.55 * np.sin(Y * 11 + 3 * t) + 0.30 * np.sin(Y * 24 + 5 * t + 1.3) + 0.15 * np.sin(Y * 43 + 7 * t2)); b = np.clip(b + 0.10 * t2, 0, 0.9999)
    k = b * (len(pal) - 1); i0 = np.floor(k).astype(int); f = k - i0; P = np.stack(pal, 0); alb = mix(P[i0], P[np.minimum(i0 + 1, len(pal) - 1)], t3(f))
    lat = np.arcsin(np.clip(Y, -1, 1)); lon = np.arctan2(Z, X)
    for lat0, lon0, rw, rh, col in ((-0.38, 2.2, 0.50, 0.14, C(0.76, 0.34, 0.22)), (0.42, 4.5, 0.20, 0.06, C(0.95, 0.93, 0.90)), (-0.55, 5.4, 0.16, 0.05, C(0.95, 0.93, 0.90))):
        dx = ((lon - lon0 + math.pi) % (2 * math.pi) - math.pi) / rw; dy = (lat - lat0) / rh; d = dx * dx + dy * dy
        swirl = 0.85 + 0.15 * np.sin(8 * np.sqrt(d) + 6 * np.arctan2(dy, dx)); alb = mix(alb, col * t3(swirl), t3(smoothstep(1.0, 0.35, d) * 0.9))
    return np.clip(alb, 0, 1), np.stack([0.5 + 0 * t, 0 * t, 0 * t, 0 * t], -1)

def icegiant(n, X, Y, Z, variant=1):
    base = [C(0.55, 0.80, 0.84), C(0.20, 0.36, 0.78), C(0.25, 0.60, 0.62)][variant % 3]; t = n.fbm(X * 2.2, Y * 0.8, Z * 2.2, 5)
    b = 0.5 + 0.5 * np.sin(Y * 9 + 2.5 * t); alb = base * t3(0.86 + 0.20 * b)
    if variant % 3 == 1:
        streak = smoothstep(0.70, 0.9, n.ridged(X * 1.1, Y * 11.0, Z * 1.1, 4) + 0.2 * t); alb = mix(alb, C(0.80, 0.90, 1.0), t3(streak * 0.30))
        lat = np.arcsin(np.clip(Y, -1, 1)); lon = np.arctan2(Z, X); d = (((lon - 1.0 + math.pi) % (2 * math.pi) - math.pi) / 0.38) ** 2 + ((lat + 0.35) / 0.14) ** 2; alb = mix(alb, C(0.08, 0.14, 0.38), t3(smoothstep(1.0, 0.3, d) * 0.8))
    return np.clip(alb, 0, 1), np.stack([0.5 + 0 * t, 0 * t, 0 * t, 0 * t], -1)

def blackbody(T):
    t = T / 100.0
    r = 255.0 if t <= 66 else 329.698727446 * (t - 60) ** -0.1332047592
    g = 99.4708025861 * math.log(t) - 161.1195681661 if t <= 66 else 288.1221695283 * (t - 60) ** -0.0755148492
    b = 255.0 if t >= 66 else (0.0 if t <= 19 else 138.5177312231 * math.log(t - 10) - 305.0447927307)
    return C(*[min(255.0, max(0.0, v)) / 255.0 for v in (r, g, b)])

def star_color(teff):
    c = blackbody(teff); c = c / c.max(); lum = (c * C(0.299, 0.587, 0.114)).sum(); return np.clip(lum + (c - lum) * 3.2, 0, 1)

def star(n, X, Y, Z, teff=5772.0):
    f1, f2, hid = n.cell(X * 38 + 3, Y * 38 + 3, Z * 38 + 3); lane = smoothstep(0.0, 0.22, f2 - f1)
    g = 0.62 + 0.38 * lane * (1.0 - 0.35 * f1) + 0.10 * n.fbm(X * 6, Y * 6, Z * 6, 4) + 0.06 * (hid - 0.5)
    spots = smoothstep(0.86, 0.95, n.v01(X * 3 + 50, Y * 3, Z * 3, 4)) * smoothstep(0.55, 0.30, np.abs(Y))
    g = g * (1 - 0.55 * spots); col = star_color(teff); dark = col * C(0.80, 0.42, 0.18); return np.clip(mix(dark, col, t3(np.clip(g, 0, 1) ** 1.3)), 0, 1), np.stack([0 * g] * 4, -1)

def milky_way(n, w=1024, h=512):
    X, Y, Z = sphere_grid(w, h); ng = np.array([0.25, 0.88, 0.40]); ng /= np.linalg.norm(ng); e1 = np.cross(ng, [0, 0, 1.0]); e1 /= np.linalg.norm(e1); e2 = np.cross(ng, e1)
    sb = X * ng[0] + Y * ng[1] + Z * ng[2]; b = np.arcsin(np.clip(sb, -1, 1)); l = np.arctan2(X * e2[0] + Y * e2[1] + Z * e2[2], X * e1[0] + Y * e1[1] + Z * e1[2])
    clump = 0.5 + 0.5 * n.fbm(X * 5, Y * 5, Z * 5, 6); clump = n.v01(X * 4, Y * 4, Z * 4, 6); band = np.exp(-(b / 0.24) ** 2) * (0.25 + 0.75 * clump); core = np.exp(-(b / 0.10) ** 2) * (0.30 + 0.70 * np.exp(-(l / 0.9) ** 2))
    bulge = np.exp(-(b * b / 0.05 + l * l / 0.35)) * 1.2; dust = smoothstep(0.55, 0.78, n.v01(X * 7 + 4, Y * 7, Z * 7, 5)) * np.exp(-(b / 0.09) ** 2)
    sp = smoothstep(0.62, 0.9, n.v01(X * 60, Y * 60, Z * 60, 3)); inten = np.clip((band * 0.55 + core * 0.7 + bulge * 0.8) * (1 - 0.8 * dust) + 0.35 * sp * band, 0, 2)
    warm = np.clip(np.exp(-(l / 1.2) ** 2), 0, 1); col = mix(C(0.62, 0.74, 1.0), C(1.0, 0.80, 0.55), t3(warm)); return np.clip(t3(inten) * col * 0.55, 0, 1)

def bilerp(img, u, v):
    h, w = img.shape[:2]; x = (u % 1.0) * w - 0.5; y = np.clip(v, 0, 1) * h - 0.5; x0 = np.floor(x).astype(int); y0 = np.floor(y).astype(int); fx = (x - x0)[..., None]; fy = (y - y0)[..., None]
    x0w = x0 % w; x1w = (x0 + 1) % w; y0c = np.clip(y0, 0, h - 1); y1c = np.clip(y0 + 1, 0, h - 1)
    return (img[y0c, x0w] * (1 - fx) + img[y0c, x1w] * fx) * (1 - fy) + (img[y1c, x0w] * (1 - fx) + img[y1c, x1w] * fx) * fy

def render_sphere(alb, data, size=380, rot=0.0, tilt=0.3, L=(0.85, 0.30, 0.45), atmo=C(0.32, 0.55, 1.0), atmo_k=0.9, cloud_k=1.0, spec_k=0.7, night_k=1.0,
                  bump=0.020, exposure=2.3, ambient=0.012, emissive=0.0, is_star=False, shell=1.07, zoom=0.74):
    ys, xs = np.mgrid[0:size, 0:size]; x = ((xs + 0.5) / size * 2 - 1) / zoom; y = (1 - (ys + 0.5) / size * 2) / zoom; r2 = x * x + y * y; inside = r2 <= 1.0; z = np.sqrt(np.clip(1 - r2, 0, 1))
    N = np.stack([x, y, z], -1); V = np.array([0, 0, 1.0]); Lg = np.array(L, dtype=np.float64); Lg /= np.linalg.norm(Lg)
    c1, s1, c2, s2 = math.cos(-tilt), math.sin(-tilt), math.cos(-rot), math.sin(-rot)
    ox = N[..., 0] * c1 - N[..., 1] * s1; oy = N[..., 0] * s1 + N[..., 1] * c1; oz = N[..., 2]
    px = ox * c2 + oz * s2; pz = -ox * s2 + oz * c2; py = oy; lon = np.arctan2(pz, px); lat = np.arcsin(np.clip(py, -1, 1)); u = lon / (2 * math.pi); v = 0.5 - lat / math.pi
    a = np.clip(bilerp(alb, u, v), 0, 1) ** 2.2; d = bilerp(data, u, v); cloud = d[..., 3] * cloud_k
    ndv = np.clip(N @ V, 0, 1)
    if is_star:
        limb = 0.40 + 0.60 * ndv ** 0.6; col = a * limb[..., None] * 1.25; rr = np.sqrt(r2); fade = np.clip(1 - (rr - 1) / 0.3, 0, 1); glow = (np.exp(-np.clip(rr - 1, 0, None) / 0.06) * 0.55 + np.exp(-np.clip(rr - 1, 0, None) / 0.30) * 0.22) * fade
        col = np.where(inside[..., None], col, (alb.reshape(-1, 3).mean(0) ** 2.2 * glow[..., None]) * 1.2); return (np.clip(1 - np.exp(-col), 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)
    P = N.copy(); dPdx = np.gradient(P, axis=1); dPdy = np.gradient(P, axis=0); H = d[..., 0] * (1 - cloud * 0.8); dHdx = np.gradient(H, axis=1); dHdy = np.gradient(H, axis=0)
    r1 = np.cross(dPdy, N); r2v = np.cross(N, dPdx); det = (dPdx * r1).sum(-1); sg = np.sign(det)[..., None] * (dHdx[..., None] * r1 + dHdy[..., None] * r2v) * bump
    Nb = np.abs(det)[..., None] * N - sg; Nb = Nb / np.maximum(np.linalg.norm(Nb, axis=-1, keepdims=True), 1e-9)
    ndl_g = N @ Lg; w_ = 0.10 * atmo_k; diff = np.clip((Nb @ Lg + w_) / (1 + w_), 0, 1)
    sunset = mix(C(1.0, 0.50, 0.28), C(1, 1, 1), t3(np.clip(ndl_g * 3.0 + 0.15, 0, 1))); lightcol = mix(C(1, 1, 1), sunset, atmo_k)
    base = mix(a, C(1, 1, 1), t3(cloud)); lit = np.where((cloud > 0.05)[..., None], mix(diff[..., None], np.clip(ndl_g, 0, 1)[..., None], t3(cloud)), diff[..., None])
    col = base * lightcol * lit * exposure + ambient * base
    Hh = (Lg + V); Hh /= np.linalg.norm(Hh); col += (np.clip(N @ Hh, 0, 1) ** 140 * d[..., 1] * (1 - cloud) * spec_k * exposure)[..., None] * C(1.0, 0.95, 0.85)
    night = np.clip(1 - ndl_g * 5.0, 0, 1); col += (d[..., 2] * night * (1 - cloud * 0.85) * night_k)[..., None] * C(1.0, 0.72, 0.38) * 1.3
    glow = d[..., 2] * 0 + 0; lum = (a * C(0.299, 0.587, 0.114)).sum(-1); col += a * t3(emissive * np.clip((lum - 0.12) * 4.0, 0, 1)) * 1.5
    rim = (1 - ndv) ** 2.6; day = np.clip(ndl_g * 0.8 + 0.2, 0, 1); col += atmo * (atmo_k * 0.9) * (rim * day)[..., None] * exposure * 0.55
    # atmosphere shell halo outside the disc (analytic chord through the shell, density falls off with altitude)
    rr = np.sqrt(r2); out = (~inside) & (rr < shell); chord = 2 * np.sqrt(np.clip(shell ** 2 - r2, 0, None)); alt = np.clip((rr - 1.0) / (shell - 1.0), 0, 1)
    tau = chord * np.exp(-alt * 3.6) * 5.5; inten = 1 - np.exp(-tau); nrm = np.stack([x / np.maximum(rr, 1e-6), y / np.maximum(rr, 1e-6), 0 * x], -1); ndl_s = nrm @ Lg
    ray = mix(C(1.0, 0.50, 0.25), atmo, t3(smoothstep(-0.05, 0.30, ndl_s))); lightamt = smoothstep(-0.25, 0.6, ndl_s); fwd = 0.75 + 0.25 * np.clip(-(V @ Lg), 0, 1) ** 3
    halo = ray * (inten * lightamt * fwd * atmo_k * exposure)[..., None] * 0.85; col = np.where(out[..., None], halo, col); col = np.where((inside | out)[..., None], col, 0.0)
    return (np.clip(1 - np.exp(-col * 1.15), 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)


def frozen(n, X, Y, Z, variant=0):
    h = n.v01(X * 2.4, Y * 2.4, Z * 2.4, 6); dh, da = craters(n, X, Y, Z, 0.35)
    if variant == 1:   # Pluto-like: tan/pink with dark patches and a bright plain
        alb = C(0.72, 0.60, 0.50) * t3(0.85 + 0.30 * h); dark = smoothstep(0.42, 0.30, n.v01(X * 1.6 + 9, Y * 1.6, Z * 1.6, 5)); alb = mix(alb, C(0.35, 0.22, 0.18), t3(dark * 0.8))
        plain = smoothstep(0.66, 0.74, n.v01(X * 1.1 + 31, Y * 1.1, Z * 1.1, 4)); alb = mix(alb, C(0.93, 0.90, 0.86), t3(plain))
    else:              # Europa-like (0) or blue glacier (2): bright ice with dark fractures
        ice = C(0.72, 0.84, 0.95) if variant == 2 else C(0.86, 0.84, 0.78); crk = C(0.35, 0.55, 0.80) if variant == 2 else C(0.58, 0.36, 0.24)
        alb = ice * t3(0.90 + 0.20 * h); r = n.ridged(X * 3.4 + 2, Y * 3.4, Z * 3.4, 4); crack = smoothstep(0.50, 0.72, r); alb = mix(alb, crk, t3(crack * 0.75))
    return np.clip(alb * t3(1 + da), 0, 1), np.stack([np.clip(0.5 + 0.4 * h + 0.9 * dh, 0, 1), 0 * h, 0 * h, 0 * h], -1)

def volcanic(n, X, Y, Z, variant=0):
    h = n.v01(X * 2.4, Y * 2.4, Z * 2.4, 6); dh, da = craters(n, X, Y, Z, 0.3)
    if variant == 1:   # Io-like sulphur world
        a = mix(C(0.86, 0.78, 0.30), C(0.80, 0.42, 0.12), t3(smoothstep(0.40, 0.62, n.v01(X * 2 + 4, Y * 2, Z * 2, 5)))); a = mix(a, C(0.92, 0.92, 0.85), t3(smoothstep(0.62, 0.80, n.v01(X * 3.3 + 17, Y * 3.3, Z * 3.3, 4)) * 0.8))
        f1, f2, hid = n.cell(X * 9 + 1, Y * 9, Z * 9); pit = (hid > 0.6) * (1 - smoothstep(0.05, 0.16, f1)); ring = (hid > 0.6) * np.exp(-((f1 - 0.24) / 0.05) ** 2)
        a = mix(a, C(0.62, 0.20, 0.08), t3(ring * 0.7)); a = mix(a, C(0.08, 0.06, 0.05), t3(pit * 0.95)); height = 0.5 + 0.2 * h
    else:              # dark basalt crust with glowing lava rivers
        a = C(0.11, 0.09, 0.09) * t3(0.7 + 0.6 * h); a = mix(a, C(0.24, 0.22, 0.22), t3(smoothstep(0.55, 0.7, n.v01(X * 2 + 8, Y * 2, Z * 2, 5)) * 0.6))
        r = n.ridged(X * 2.2, Y * 2.2, Z * 2.2, 5); lava = smoothstep(0.52, 0.66, r); fine = n.v01(X * 12, Y * 12, Z * 12, 3); a = mix(a, C(1.0, 0.42, 0.08) * t3(0.8 + 0.4 * fine), t3(lava)); height = 0.5 + 0.4 * h + 0.9 * dh
    return np.clip(a * t3(1 + da), 0, 1), np.stack([np.clip(height, 0, 1), 0 * h, 0 * h, 0 * h], -1)

def lavaworld(n, X, Y, Z):
    f1, f2, hid = n.cell(X * 5 + 2, Y * 5, Z * 5); lane = smoothstep(0.0, 0.10, f2 - f1)
    crust = C(0.06, 0.04, 0.04) * t3(0.7 + 0.6 * n.v01(X * 8, Y * 8, Z * 8, 4)); lava = C(1.0, 0.45, 0.08) * t3(0.75 + 0.5 * n.v01(X * 14, Y * 14, Z * 14, 3))
    a = mix(lava, crust, t3(lane)); h = n.v01(X * 3, Y * 3, Z * 3, 4)
    return np.clip(a, 0, 1), np.stack([0.4 + 0.4 * lane * h, 0 * h, 0 * h, 0 * h], -1)

def sahara(n, X, Y, Z):
    h = n.v01(X * 2.2, Y * 2.2, Z * 2.2, 7); dunes = n.ridged(X * 7, Y * 3.5, Z * 7, 4); a = mix(C(0.74, 0.55, 0.30), C(0.90, 0.74, 0.48), t3(np.clip(0.3 * h + 0.9 * dunes, 0, 1)))
    rockp = smoothstep(0.58, 0.72, n.v01(X * 1.8 + 6, Y * 1.8, Z * 1.8, 5)); a = mix(a, C(0.36, 0.28, 0.20), t3(rockp * 0.7))
    return np.clip(a, 0, 1), np.stack([np.clip(0.4 + 0.5 * dunes, 0, 1), 0 * h, 0 * h, 0 * h], -1)

def sky_view(mw, centre, fov=100.0, size=(560, 380)):
    cx = np.array(centre, float); cx /= np.linalg.norm(cx); up = np.array([0, 0, 1.0]); r = np.cross(cx, up); r /= np.linalg.norm(r); u = np.cross(r, cx)
    w, h = size; xs, ys = np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, (np.arange(h) + 0.5) / h * 2 - 1); t = math.tan(math.radians(fov) / 2)
    d = cx[None, None, :] + xs[..., None] * t * r + (-ys[..., None]) * t * (h / w) * u; d /= np.linalg.norm(d, axis=-1, keepdims=True)
    lon = np.arctan2(d[..., 2], d[..., 0]); lat = np.arcsin(np.clip(d[..., 1], -1, 1)); return bilerp(mw, lon / (2 * math.pi), 0.5 - lat / math.pi)

def montage2(out):
    W, H = 512, 256; X, Y, Z = sphere_grid(W, H); t = []
    a, d = frozen(Noise(41), X, Y, Z, 0); t.append(render_sphere(a, d, L=(0.9, 0.2, 0.5), atmo_k=0.1, spec_k=0, night_k=0, bump=0.05))
    a, d = volcanic(Noise(43), X, Y, Z, 1); t.append(render_sphere(a, d, L=(0.9, 0.2, 0.5), atmo_k=0.1, spec_k=0, night_k=0, bump=0.02, emissive=0))
    a, d = volcanic(Noise(47), X, Y, Z, 0); t.append(render_sphere(a, d, L=(0.9, 0.2, 0.5), atmo=C(1.0, 0.5, 0.3), atmo_k=0.3, spec_k=0, night_k=0, emissive=1.0))
    a, d = lavaworld(Noise(53), X, Y, Z); t.append(render_sphere(a, d, L=(-0.5, 0.2, 0.8), atmo=C(1.0, 0.4, 0.2), atmo_k=0.4, spec_k=0, night_k=0, emissive=1.4))
    a, d = desert(Noise(59), X, Y, Z, 1); t.append(render_sphere(a, d, L=(0.9, 0.2, 0.5), atmo=C(1.0, 0.88, 0.6), atmo_k=0.6, spec_k=0, night_k=0, bump=0))
    a, d = sahara(Noise(61), X, Y, Z); t.append(render_sphere(a, d, L=(0.9, 0.2, 0.5), atmo=C(1.0, 0.7, 0.45), atmo_k=0.3, spec_k=0, night_k=0, bump=0.03))
    a, d = earthlike(Noise(67), X, Y, Z, sea=SEA_OCEAN, cover=0.6); t.append(render_sphere(a, d, rot=2.0, L=(0.9, 0.2, 0.5), night_k=0))
    a, d = earthlike(Noise(71), X, Y, Z, veg=C(0.10, 0.40, 0.36), cover=0.5); t.append(render_sphere(a, d, rot=0.5, L=(0.9, 0.2, 0.5), night_k=0, atmo=C(0.45, 0.65, 1.0)))
    Image.fromarray(np.concatenate([np.concatenate(t[:4], 1), np.concatenate(t[4:], 1)], 0)).save(out)

if __name__ == '__main__':
    if len(sys.argv) > 2 and sys.argv[2] == 'm2':
        montage2(sys.argv[1]); sys.exit(0)
    out = sys.argv[1] if len(sys.argv) > 1 else 'preview.png'; W, H = 512, 256; X, Y, Z = sphere_grid(W, H); tiles = []
    n = Noise(7); alb, dat = earthlike(n, X, Y, Z); print('earth land fraction %.2f, cloud >0.5: %.2f, lights px %.3f' % ((dat[..., 0] > 0.31).mean(), (dat[..., 3] > 0.5).mean(), (dat[..., 2] > 0.3).mean()))
    tiles.append(render_sphere(alb, dat, rot=3.9, L=(0.95, 0.15, 0.55))); tiles.append(render_sphere(alb, dat, rot=1.2, L=(-0.55, 0.12, -0.80), tilt=0.4))
    a2, d2 = desert(Noise(11), X, Y, Z, 0); tiles.append(render_sphere(a2, d2, L=(0.9, 0.2, 0.5), atmo=C(1.0, 0.7, 0.5), atmo_k=0.25, spec_k=0, night_k=0))
    a3, d3 = rocky(Noise(5), X, Y, Z, 1); tiles.append(render_sphere(a3, d3, L=(0.9, 0.2, 0.5), atmo_k=0.0, spec_k=0, night_k=0, bump=0.06))
    a4, d4 = gasgiant(Noise(19), X, Y, Z, 0); tiles.append(render_sphere(a4, d4, L=(0.9, 0.2, 0.5), atmo=C(0.95, 0.8, 0.6), atmo_k=0.4, spec_k=0, night_k=0, bump=0))
    a5, d5 = icegiant(Noise(31), X, Y, Z, 1); tiles.append(render_sphere(a5, d5, L=(0.9, 0.2, 0.5), atmo=C(0.3, 0.5, 1.0), atmo_k=0.7, spec_k=0, night_k=0, bump=0))
    a6, d6 = star(Noise(7), X, Y, Z, 5772); tiles.append(render_sphere(a6, d6, is_star=True))
    a7, d7 = rocky(Noise(3), X, Y, Z, 0); a7 = a7 * 0 + C(0.5, 0.2, 0.12)  # placeholder for lava preview replaced below
    mwf = milky_way(Noise(2)); ng = np.array([0.25, 0.88, 0.40]); ng /= np.linalg.norm(ng); view = sky_view(mwf, np.cross(ng, [0, 0, 1.0]) + ng * 0.25, 110, (380, 380)); tiles.append((np.clip(view * 1.6, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8))
    sheet = np.concatenate([np.concatenate(tiles[:4], 1), np.concatenate(tiles[4:], 1)], 0); Image.fromarray(sheet).save(out); print('saved', out, sheet.shape)
