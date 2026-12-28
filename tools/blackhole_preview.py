#!/usr/bin/env python3
"""Preview of the black-hole ray tracer used by CosmosBlackHole.shader and BlackHoleImageJob (units: Schwarzschild radius = 1)."""
import math, sys
import numpy as np
from PIL import Image

R_IN, R_OUT, R_B = 2.6, 13.0, 25.0

def hash3(p):
    p = np.modf(p * 0.3183099 + 0.1)[0]; p = np.where(p < 0, p + 1, p) * 17.0
    v = p[..., 0] * p[..., 1] * p[..., 2] * (p[..., 0] + p[..., 1] + p[..., 2]); v = v - np.floor(v); return v

def noise3(x):
    i = np.floor(x); f = x - i; f = f * f * (3 - 2 * f)
    def h(a, b, c): return hash3(i + np.array([a, b, c], float))
    x00 = h(0, 0, 0) * (1 - f[..., 0]) + h(1, 0, 0) * f[..., 0]; x10 = h(0, 1, 0) * (1 - f[..., 0]) + h(1, 1, 0) * f[..., 0]
    x01 = h(0, 0, 1) * (1 - f[..., 0]) + h(1, 0, 1) * f[..., 0]; x11 = h(0, 1, 1) * (1 - f[..., 0]) + h(1, 1, 1) * f[..., 0]
    return (x00 * (1 - f[..., 1]) + x10 * f[..., 1]) * (1 - f[..., 2]) + (x01 * (1 - f[..., 1]) + x11 * f[..., 1]) * f[..., 2]

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def disk_emission(q, ray, t):
    r = np.linalg.norm(q, axis=-1); ang = np.arctan2(q[..., 2], q[..., 0]) - t * 6.0 / r ** 1.5    # Keplerian shear
    c = np.stack([np.cos(ang), np.sin(ang)], -1)
    n1 = noise3(np.stack([r * 2.2, c[..., 0] * 3.0, c[..., 1] * 3.0], -1)); n2 = noise3(np.stack([r * 7.0, c[..., 0] * 6.0, c[..., 1] * 6.0], -1))
    streak = 0.35 + 1.0 * n1 * n1 + 0.55 * n2
    profile = smoothstep(R_IN, R_IN + 0.7, r) * smoothstep(R_OUT, R_OUT - 5.0, r) * (R_IN / r) ** 1.7
    # relativistic beaming (orbital speed of a circular Schwarzschild orbit) and gravitational redshift
    beta = np.sqrt(0.5 / np.maximum(r - 1.0, 0.2)); vel = np.stack([-q[..., 2], 0 * r, q[..., 0]], -1) / np.maximum(r[..., None], 1e-6)
    cos = -(vel * ray).sum(-1) / np.maximum(np.linalg.norm(ray, axis=-1), 1e-6)
    doppler = np.sqrt(np.clip(1 - beta ** 2, 0, 1)) / (1 - beta * cos)
    inten = profile * streak * doppler ** 2.0 * np.sqrt(np.clip(1 - 1 / r, 0, 1)) * 2.6
    heat = np.clip((R_IN / r) ** 0.9 * doppler, 0, 1.4)
    hot = np.array([1.0, 0.95, 0.86]); warm = np.array([1.0, 0.66, 0.36]); cool = np.array([0.70, 0.30, 0.12])
    col = np.where(heat[..., None] > 0.55, warm + (hot - warm) * np.clip((heat - 0.55) / 0.45, 0, 1)[..., None], cool + (warm - cool) * np.clip(heat / 0.55, 0, 1)[..., None])
    return col * inten[..., None], np.clip(inten * 0.9, 0, 0.94)

def sky(d, stars=True):
    u = np.arctan2(d[..., 2], d[..., 0]) / (2 * math.pi); v = 0.5 - np.arcsin(np.clip(d[..., 1], -1, 1)) / math.pi
    band = np.exp(-((d @ np.array([0.25, 0.88, 0.40]) / 1.0) / 0.22) ** 2) * (0.4 + 0.6 * noise3(d * 6.0))
    s = (hash3(np.floor(d * 260.0)) > 0.9965) * hash3(np.floor(d * 260.0) + 7.0)
    return (band[..., None] * np.array([0.16, 0.14, 0.15]) + s[..., None] * np.array([0.9, 0.92, 1.0]))

def render(w=640, h=360, dist=23.0, elev=0.105, fov=55.0, steps=180, t=0.0):
    cam = np.array([math.cos(elev), math.sin(elev), 0.0]) * dist; fwd = -cam / np.linalg.norm(cam)
    right = np.cross(np.array([0, 1.0, 0]), fwd); right /= np.linalg.norm(right); up = np.cross(fwd, right)
    xs, ys = np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, 1 - (np.arange(h) + 0.5) / h * 2); tf = math.tan(math.radians(fov) / 2)
    d = fwd + xs[..., None] * tf * right * (w / h) * 0.72 + ys[..., None] * tf * up * 0.72; d /= np.linalg.norm(d, axis=-1, keepdims=True)
    d = d.reshape(-1, 3); N = d.shape[0]; b = d @ cam; c = cam @ cam - R_B ** 2; disc = b * b - c
    t0 = np.maximum(-b - np.sqrt(np.maximum(disc, 0)), 0.0); p = cam + d * t0[:, None]; v = d.copy(); hv = np.cross(p, v); h2 = (hv * hv).sum(1); impact = np.sqrt(h2)
    col = np.zeros((N, 3)); alpha = np.zeros(N); captured = np.zeros(N, bool); active = disc > 0; prev = p[:, 1].copy()
    for k in range(steps):
        idx = np.nonzero(active)[0]
        if idx.size == 0: break
        P = p[idx]; V = v[idx]; r2 = (P * P).sum(1); r = np.sqrt(r2)
        cap = r < 1.0; esc = (r > R_B * 1.05) & ((P * V).sum(1) > 0); captured[idx[cap]] = True; active[idx[cap | esc]] = False
        keep = ~(cap | esc); idx = idx[keep]; P = P[keep]; V = V[keep]; r2 = r2[keep]; r = r[keep]
        if idx.size == 0: continue
        step = np.clip(0.11 * r, 0.035, 1.6)
        V = V - (1.5 * h2[idx] / (r2 * r2 * r))[:, None] * P * step[:, None]; Pn = P + V * step[:, None]
        side = Pn[:, 1]; cross = side * prev[idx] < 0
        if cross.any():
            ci = idx[cross]; f = prev[ci] / (prev[ci] - side[cross]); q = P[cross] + (Pn[cross] - P[cross]) * f[:, None]; rq = np.linalg.norm(q, axis=1); inside = (rq > R_IN) & (rq < R_OUT)
            if inside.any():
                em, a = disk_emission(q[inside], V[cross][inside], t); j = ci[inside]
                col[j] += (1 - alpha[j])[:, None] * em; alpha[j] += (1 - alpha[j]) * a
        prev[idx] = side; p[idx] = Pn; v[idx] = V
    dn = v / np.linalg.norm(v, axis=1, keepdims=True); bg = sky(dn); weight = np.where(captured, 0.0, 1.0)
    col += ((1 - alpha) * weight)[:, None] * bg; col = 1 - np.exp(-col * 1.25)
    return (np.clip(col, 0, 1) ** (1 / 2.2) * 255).astype(np.uint8).reshape(h, w, 3)

if __name__ == '__main__':
    Image.fromarray(render()).save(sys.argv[1] if len(sys.argv) > 1 else 'blackhole.png')
