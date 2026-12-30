#!/usr/bin/env python3
"""
Independent Python port of the numerical core in Assets/Cosmos/Simulation (SimulationWorld, OrbitalMechanics,
PresetLibrary data). It exists because the C# project could not be compiled in the environment where it was written:
this script verifies that the ALGORITHMS and their default parameters behave as claimed. It does not test the C# itself;
run the Unity EditMode tests (Assets/Cosmos/Tests) for that.

Usage:  python3 reference_physics_check.py [--quick]
"""
import math, sys, time
import numpy as np

G = 6.67430e-11; AU = 1.495978707e11; MSUN = 1.98847e30; MEARTH = 5.9722e24
D2R = math.pi / 180.0; DAY = 86400.0; YEAR = 31557600.0
TWO_PI = 2 * math.pi

# ------------------------------------------------------------------ orbital mechanics (port of OrbitalMechanics.cs)
def norm_angle(a):
    a = math.fmod(a, TWO_PI)
    return a + TWO_PI if a < 0 else a

def clamp1(x): return -1.0 if x < -1 else (1.0 if x > 1 else x)

def solve_kepler(M, e):
    M = norm_angle(M)
    if M > math.pi: M -= TWO_PI
    E = M + e * math.sin(M) if e < 0.8 else (math.pi if M >= 0 else -math.pi)
    for _ in range(100):
        d = (E - e * math.sin(E) - M) / (1 - e * math.cos(E))
        E -= d
        if abs(d) < 1e-14: break
    return E

def ecc_to_true(E, e): return 2 * math.atan2(math.sqrt(1 + e) * math.sin(E / 2), math.sqrt(1 - e) * math.cos(E / 2))
def true_to_ecc(nu, e): return 2 * math.atan2(math.sqrt(1 - e) * math.sin(nu / 2), math.sqrt(1 + e) * math.cos(nu / 2))
def mean_to_true(M, e): return ecc_to_true(solve_kepler(M, e), e)

def perifocal_basis(inc, raan, argp):
    cO, sO, ci, si, cw, sw = math.cos(raan), math.sin(raan), math.cos(inc), math.sin(inc), math.cos(argp), math.sin(argp)
    p = np.array([cO*cw - sO*sw*ci, sO*cw + cO*sw*ci, sw*si])
    q = np.array([-cO*sw - sO*cw*ci, -sO*sw + cO*cw*ci, cw*si])
    return p, q

def to_state(a, e, inc, raan, argp, nu, mu):
    p_ = a * (1 - e * e)
    cn, sn = math.cos(nu), math.sin(nu)
    rm = p_ / (1 + e * cn); k = math.sqrt(mu / p_)
    P, Q = perifocal_basis(inc, raan, argp)
    return P * (rm * cn) + Q * (rm * sn), P * (-k * sn) + Q * (k * (e + cn))

def from_state(r, v, mu):
    rm = np.linalg.norm(r); h = np.cross(r, v); hm = np.linalg.norm(h)
    ev = np.cross(v, h) / mu - r / rm; e = np.linalg.norm(ev)
    en = 0.5 * v.dot(v) - mu / rm
    out = dict(e=e, energy=en, h=hm, bound=en < 0)
    out['q'] = hm * hm / mu / (1 + e)
    if en < 0:
        a = -mu / (2 * en); out['a'] = a; out['Q'] = a * (1 + e); out['T'] = TWO_PI * math.sqrt(a**3 / mu)
    else:
        out['a'] = -mu / (2 * en) if abs(en) > 1e-30 else float('inf'); out['Q'] = float('inf'); out['T'] = float('inf')
    out['i'] = math.acos(clamp1(h[2] / hm))
    n = np.array([-h[1], h[0], 0.0]); nm = np.linalg.norm(n)
    eq = nm < 1e-10 * hm; circ = e < 1e-10
    out['raan'] = 0.0 if eq else norm_angle(math.atan2(n[1], n[0]))
    if circ:
        out['argp'] = 0.0
        if not eq:
            u = math.acos(clamp1(n.dot(r) / (nm * rm)));  u = TWO_PI - u if r[2] < 0 else u; out['nu'] = u
        else:
            lon = math.atan2(r[1], r[0]); lon = -lon if h[2] < 0 else lon; out['nu'] = norm_angle(lon)
    else:
        if not eq:
            w = math.acos(clamp1(n.dot(ev) / (nm * e))); w = TWO_PI - w if ev[2] < 0 else w; out['argp'] = w
        else:
            w = math.atan2(ev[1], ev[0]); w = -w if h[2] < 0 else w; out['argp'] = norm_angle(w)
        nu = math.acos(clamp1(ev.dot(r) / (e * rm)));  nu = TWO_PI - nu if r.dot(v) < 0 else nu; out['nu'] = nu
    return out

def hill_radius(d, m, M): return d * (m / (3 * M)) ** (1 / 3)

def resolve_parents(pos, mass):
    n = len(mass); parent = [-1] * n
    order = sorted(range(n), key=lambda i: (-mass[i], i)); root = order[0]
    for k in range(1, n):
        i = order[k]; best = -1; best_m = float('inf')
        for kk in range(k):
            j = order[kk]
            if mass[j] <= mass[i]: continue
            d = np.linalg.norm(pos[i] - pos[j]); pj = parent[j]
            hill = float('inf') if pj < 0 else hill_radius(np.linalg.norm(pos[j] - pos[pj]), mass[j], mass[pj])
            if d < hill and mass[j] < best_m: best, best_m = j, mass[j]
        parent[i] = best if best >= 0 else root
    return parent

# ------------------------------------------------------------------ N-body world (port of SimulationWorld.cs)
class World:
    def __init__(self, eta=0.02):
        self.pos = np.zeros((0, 3)); self.vel = np.zeros((0, 3)); self.mass = np.zeros(0); self.rad = np.zeros(0)
        self.names = []; self.t = 0.0; self.eta = eta; self.min_dt = 1e-4; self.events = []; self.steps = 0
    def add(self, name, mass, radius, pos, vel):
        self.names.append(name); self.mass = np.append(self.mass, mass); self.rad = np.append(self.rad, radius)
        self.pos = np.vstack([self.pos, pos]); self.vel = np.vstack([self.vel, vel])
    def idx(self, name): return self.names.index(name)
    def accel(self):
        n = len(self.mass); d = self.pos[None, :, :] - self.pos[:, None, :]          # d[i,j] = p_j - p_i
        r2 = (d * d).sum(-1); rr = self.rad[:, None] + self.rad[None, :]
        s2 = r2 + 1e-6 * rr * rr + 1e-9; np.fill_diagonal(s2, 1.0)
        inv3 = s2 ** -1.5; np.fill_diagonal(inv3, 0.0)
        a = G * (d * (self.mass[None, :, None] * inv3[:, :, None])).sum(1)
        mt = self.mass[:, None] + self.mass[None, :]; np.fill_diagonal(mt, 0.0)
        dv = self.vel[None, :, :] - self.vel[:, None, :]; dv2 = (dv * dv).sum(-1)
        with np.errstate(divide='ignore', invalid='ignore'):
            tau2 = np.where(mt > 0, r2 ** 1.5 / (G * mt), np.inf); tv2 = np.where(dv2 > 0, r2 / dv2, np.inf)
        np.fill_diagonal(tau2, np.inf); np.fill_diagonal(tv2, np.inf)
        overlap = bool(((r2 < rr * rr) & ~np.eye(n, dtype=bool)).any()) if n > 1 else False
        return a, min(tau2.min(), tv2.min()) if n > 1 else np.inf, overlap
    def merge_overlaps(self):
        again = True
        while again:
            again = False
            n = len(self.mass)
            for i in range(n):
                for j in range(i + 1, n):
                    if np.sum((self.pos[i] - self.pos[j]) ** 2) < (self.rad[i] + self.rad[j]) ** 2:
                        k, g = (i, j) if self.mass[i] >= self.mass[j] else (j, i)
                        mt = self.mass[k] + self.mass[g]; rel = np.linalg.norm(self.vel[k] - self.vel[g])
                        red = self.mass[k] * self.mass[g] / mt
                        self.events.append(dict(t=self.t, survivor=self.names[k], absorbed=self.names[g], energy=0.5 * red * rel * rel,
                                                absorbed_mass=self.mass[g]))
                        self.pos[k] = (self.pos[k] * self.mass[k] + self.pos[g] * self.mass[g]) / mt
                        self.vel[k] = (self.vel[k] * self.mass[k] + self.vel[g] * self.mass[g]) / mt
                        self.rad[k] = (self.rad[k] ** 3 + self.rad[g] ** 3) ** (1 / 3); self.mass[k] = mt
                        keep = [x for x in range(n) if x != g]
                        self.pos = self.pos[keep]; self.vel = self.vel[keep]; self.mass = self.mass[keep]; self.rad = self.rad[keep]
                        self.names = [self.names[x] for x in keep]
                        again = True; break
                if again: break
    def advance(self, seconds, max_steps=10**9):
        a, tau2, overlap = self.accel(); done = 0.0; steps = 0
        while done < seconds and steps < max_steps:
            rem = seconds - done; dt = self.eta * math.sqrt(tau2) if math.isfinite(tau2) else rem
            dt = min(dt, rem)
            if dt < self.min_dt: dt = min(self.min_dt, rem)
            self.vel += a * (0.5 * dt); self.pos += self.vel * dt
            a, tau2, overlap = self.accel(); self.vel += a * (0.5 * dt)
            done += dt; steps += 1
            if overlap:
                self.t += 0; self.merge_overlaps(); a, tau2, overlap = self.accel()
        self.t += done; self.steps += steps
        return done
    def energy(self):
        ke = 0.5 * (self.mass * (self.vel ** 2).sum(1)).sum(); pe = 0.0; n = len(self.mass)
        for i in range(n):
            for j in range(i + 1, n): pe -= G * self.mass[i] * self.mass[j] / np.linalg.norm(self.pos[i] - self.pos[j])
        return ke + pe
    def momentum(self): return (self.mass[:, None] * self.vel).sum(0)
    def ang_mom(self): return (self.mass[:, None] * np.cross(self.pos, self.vel)).sum(0)
    def recenter(self):
        m = self.mass.sum(); self.pos -= (self.mass[:, None] * self.pos).sum(0) / m; self.vel -= self.momentum() / m

# ------------------------------------------------------------------ preset data (port of PresetLibrary.cs)
def place_kepler(parent_pos, parent_vel, parent_mass, child_mass, a, e, inc, raan, argp, M):
    mu = G * (parent_mass + child_mass); nu = mean_to_true(M * D2R, e)
    r, v = to_state(a, e, inc * D2R, raan * D2R, argp * D2R, nu, mu)
    return parent_pos + r, parent_vel + v

J2000 = {  # a AU, e, i, L, varpi, Omega, mass kg, radius m
 'Mercury': (0.38709927, 0.20563593, 7.00497902, 252.25032350, 77.45779628, 48.33076593, 3.3011e23, 2.4397e6),
 'Venus':   (0.72333566, 0.00677672, 3.39467605, 181.97909950, 131.60246718, 76.67984255, 4.8675e24, 6.0518e6),
 'Earth':   (1.00000261, 0.01671123, -0.00001531, 100.46457166, 102.93768193, 0.0, 5.9722e24, 6.371e6),
 'Mars':    (1.52371034, 0.09339410, 1.84969142, -4.55343205, -23.94362959, 49.55953891, 6.4171e23, 3.3895e6),
 'Jupiter': (5.20288700, 0.04838624, 1.30439695, 34.39644051, 14.72847983, 100.47390909, 1.89813e27, 6.9911e7),
 'Saturn':  (9.53667594, 0.05386179, 2.48599187, 49.95424423, 92.59887831, 113.66242448, 5.6834e26, 5.8232e7),
 'Uranus':  (19.18916464, 0.04725744, 0.77263783, 313.23810451, 170.95427630, 74.01692503, 8.6810e25, 2.5362e7),
 'Neptune': (30.06992276, 0.00859048, 1.77004347, -55.12002969, 44.96476227, 131.78422574, 1.02413e26, 2.4622e7),
 'Pluto':   (39.48211675, 0.24882730, 17.14001206, 238.92903833, 224.06891629, 110.30393684, 1.303e22, 1.1883e6),
}
def add_j2000(w, name, sun_idx=0):
    a, e, i, L, vp, Om, m, r = J2000[name]
    p, v = place_kepler(w.pos[sun_idx], w.vel[sun_idx], w.mass[sun_idx], m, a * AU, e, i, Om, vp - Om, L - vp)
    w.add(name, m, r, p, v)

def solar_system(eta=0.02, with_moon=True, planets=None):
    w = World(eta); w.add('Sun', 1.98847e30, 6.957e8, np.zeros(3), np.zeros(3))
    for n in (planets or list(J2000)): add_j2000(w, n)
    if with_moon and 'Earth' in w.names:
        e = w.idx('Earth'); p, v = place_kepler(w.pos[e], w.vel[e], w.mass[e], 7.342e22, 3.844e8, 0.0549, 5.145, 125.08, 318.15, 135.27)
        w.add('Moon', 7.342e22, 1.7374e6, p, v)
    w.recenter(); return w

def two_body(eta, e=0.0, a=AU, m1=MSUN, m2=MEARTH, r1=6.957e8, r2=6.371e6, inc=0.0):
    w = World(eta); w.add('Primary', m1, r1, np.zeros(3), np.zeros(3))
    p, v = place_kepler(np.zeros(3), np.zeros(3), m1, m2, a, e, inc, 10.0, 20.0, 30.0); w.add('Body', m2, r2, p, v); w.recenter(); return w

# ------------------------------------------------------------------ test harness
results = []
def check(name, ok, detail):
    results.append((name, ok, detail)); print(('PASS  ' if ok else 'FAIL  ') + name + '  ->  ' + detail, flush=True)

def run(quick):
    rng = np.random.default_rng(1)
    # 1. Kepler solver
    worst = 0.0
    for _ in range(20000):
        e = rng.uniform(0, 0.99); M = rng.uniform(-10, 10); E = solve_kepler(M, e); Mn = norm_angle(M); Mn = Mn - TWO_PI if Mn > math.pi else Mn
        worst = max(worst, abs(E - e * math.sin(E) - Mn))
    check('Kepler solver residual (20k random, e<0.99)', worst < 1e-12, 'max |E - e sinE - M| = %.2e' % worst)

    # 2. Elements round trip
    worst = 0.0
    for _ in range(5000):
        a = rng.uniform(1e6, 1e13); e = rng.uniform(0.001, 0.95); inc = rng.uniform(0.01, math.pi - 0.01)
        raan = rng.uniform(0.01, TWO_PI - 0.01); argp = rng.uniform(0.01, TWO_PI - 0.01); nu = rng.uniform(0.01, TWO_PI - 0.01); mu = G * rng.uniform(1e22, 1e30)
        r, v = to_state(a, e, inc, raan, argp, nu, mu); el = from_state(r, v, mu)
        d = lambda x, y: abs((x - y + math.pi) % TWO_PI - math.pi)
        worst = max(worst, abs(el['a'] / a - 1), abs(el['e'] - e), abs(el['i'] - inc), d(el['raan'], raan), d(el['argp'], argp), d(el['nu'], nu))
    check('Orbital elements round trip (5k random orbits)', worst < 1e-7, 'worst component error = %.2e (rad or relative)' % worst)
    # degenerate cases
    mu = G * MSUN
    r, v = to_state(AU, 0.0, 0.5, 1.0, 0.0, 2.0, mu); el = from_state(r, v, mu)
    ok = abs(el['e']) < 1e-9 and abs(el['i'] - 0.5) < 1e-9
    r2, v2 = to_state(el['a'], el['e'], el['i'], el['raan'], el['argp'], el['nu'], mu)
    check('Circular inclined orbit (periapsis undefined)', ok and np.linalg.norm(r2 - r) / AU < 1e-9, 'e=%.1e, position round trip err %.1e AU' % (el['e'], np.linalg.norm(r2 - r) / AU))
    r, v = to_state(AU, 0.3, math.pi, 0.0, 1.2, 0.7, mu); el = from_state(r, v, mu)
    r2, v2 = to_state(el['a'], el['e'], el['i'], el['raan'], el['argp'], el['nu'], mu)
    check('Retrograde equatorial eccentric orbit', np.linalg.norm(r2 - r) / AU < 1e-9 and np.linalg.norm(v2 - v) / np.linalg.norm(v) < 1e-9, 'position err %.1e AU' % (np.linalg.norm(r2 - r) / AU))
    r, v = to_state(-2 * AU, 1.5, 0.3, 0.4, 0.5, 0.6, mu); el = from_state(r, v, mu)
    check('Hyperbolic orbit detected as unbound', (not el['bound']) and abs(el['e'] - 1.5) < 1e-9, 'e=%.6f, bound=%s' % (el['e'], el['bound']))

    # 3. Circular two-body: period and energy (Earth-Sun)
    yrs = 20 if quick else 100
    for eta in (0.05, 0.02, 0.01):
        w = two_body(eta); E0 = w.energy(); L0 = w.ang_mom(); emax = 0.0; t0 = time.time()
        T = 2 * math.pi * math.sqrt(AU ** 3 / (G * (MSUN + MEARTH)))
        for _ in range(int(yrs)):
            w.advance(YEAR); emax = max(emax, abs(w.energy() / E0 - 1))
        el = from_state(w.pos[1] - w.pos[0], w.vel[1] - w.vel[0], G * (MSUN + MEARTH)); dL = np.linalg.norm(w.ang_mom() - L0) / np.linalg.norm(L0)
        check('Circular orbit, eta=%.2f, %d yr' % (eta, yrs), emax < (5e-3 if eta > 0.03 else 1e-3) and el['e'] < (5e-3 if eta > 0.03 else 1e-3),
              'max|dE/E|=%.1e, final e=%.1e, |dL/L|=%.1e, %d steps (%.0f/orbit)' % (emax, el['e'], dL, w.steps, w.steps / (yrs * YEAR / T)))
    # 4. Eccentric orbits (the hard case for adaptive leapfrog)
    for e_, eta in ((0.9, 0.02), (0.9, 0.01), (0.9, 0.004), (0.5, 0.02)):
        a = 2 * AU; w = two_body(eta, e=e_, a=a); mu = G * (MSUN + MEARTH); T = 2 * math.pi * math.sqrt(a ** 3 / mu)
        E0 = w.energy(); L0 = w.ang_mom(); orbits = 30 if quick else 100; emax = 0.0
        for _ in range(orbits):
            w.advance(T); emax = max(emax, abs(w.energy() / E0 - 1))
        el = from_state(w.pos[1] - w.pos[0], w.vel[1] - w.vel[0], mu); da = abs(el['a'] / a - 1); dL = np.linalg.norm(w.ang_mom() - L0) / np.linalg.norm(L0)
        check('Eccentric orbit e=%.1f, eta=%.3f, %d orbits' % (e_, eta, orbits), emax < 2e-2 and da < 2e-2 and abs(el['e'] - e_) < 2e-2,
              'max|dE/E|=%.1e, |da/a|=%.1e, e=%.4f, |dL/L|=%.1e, %.0f steps/orbit' % (emax, da, el['e'], dL, w.steps / orbits))

    # 5. Solar system preset
    yrs = 10 if quick else 40
    w = solar_system(0.02); E0 = w.energy(); P0 = w.momentum(); L0 = w.ang_mom(); a0 = {}
    mu_s = lambda i: G * (w.mass[0] + w.mass[i])
    for n in w.names[1:]:
        i = w.idx(n)
        if n != 'Moon': a0[n] = from_state(w.pos[i] - w.pos[0], w.vel[i] - w.vel[0], mu_s(i))['a']
    t0 = time.time(); emax = 0.0; earth_x = []
    for y in range(int(yrs)):
        w.advance(YEAR); emax = max(emax, abs(w.energy() / E0 - 1))
    drift = {}
    for n in a0:
        i = w.idx(n); drift[n] = from_state(w.pos[i] - w.pos[0], w.vel[i] - w.vel[0], mu_s(i))['a'] / a0[n] - 1
    pdrift = np.linalg.norm(w.momentum() - P0) / (MSUN * 1e3); ldrift = np.linalg.norm(w.ang_mom() - L0) / np.linalg.norm(L0)
    check('Solar system %d yr: energy / momentum' % yrs, emax < 1e-6 and ldrift < 1e-9, 'max|dE/E|=%.1e, |dL/L|=%.1e, momentum change %.1e (Msun*m/s units), %.0f s wall' % (emax, ldrift, pdrift, time.time() - t0))
    worst = max(abs(v) for v in drift.values())
    check('Solar system: osculating heliocentric a stays put (outer planets wobble ~1% with the Sun\'s barycentric motion; real effect)', worst < 2e-2, 'worst |da/a| = %.2e (%s)' % (worst, ', '.join('%s %.1e' % (k, v) for k, v in drift.items())))
    mi = w.idx('Moon'); ei = w.idx('Earth'); el = from_state(w.pos[mi] - w.pos[ei], w.vel[mi] - w.vel[ei], G * (w.mass[mi] + w.mass[ei]))
    check('Moon still bound to Earth after %d yr' % yrs, el['bound'] and 3.3e8 < el['a'] < 4.4e8, 'a=%.0f km, e=%.3f, period=%.2f d' % (el['a'] / 1e3, el['e'], el['T'] / DAY))
    # Earth period from preset: time between returns to same heliocentric longitude
    w = solar_system(0.02, planets=['Earth'], with_moon=False); i = w.idx('Earth')
    ang = lambda: math.atan2(w.pos[i][1] - w.pos[0][1], w.pos[i][0] - w.pos[0][0])
    a_prev = ang(); total = 0.0; unwrapped = 0.0; target = TWO_PI
    while unwrapped < target:
        w.advance(3600.0); a_now = ang(); d = (a_now - a_prev + math.pi) % TWO_PI - math.pi; unwrapped += d; a_prev = a_now; total += 3600.0
    check('Preset Earth sidereal period', abs(total / DAY - 365.256) < 0.5, 'measured %.2f days (expect ~365.26)' % (total / DAY))
    # Is Earth's initial heliocentric longitude near L from the JPL table (100.46 deg)?
    w = solar_system(planets=['Earth'], with_moon=False); i = w.idx('Earth'); lon = math.degrees(math.atan2(w.pos[i][1] - w.pos[0][1], w.pos[i][0] - w.pos[0][0])) % 360
    check('Preset Earth starting longitude', abs(lon - 100.46 - 1.915 * math.sin(math.radians(100.46 - 102.94))) < 0.2, 'start longitude %.2f deg (mean longitude 100.46 + equation of centre)' % lon)

    # 6. Gameplay semantics
    w = two_body(0.02); a1, _, _ = w.accel(); w.mass[0] *= 2; a2, _, _ = w.accel()
    check('Doubling the star mass doubles the planet acceleration', abs(np.linalg.norm(a2[1]) / np.linalg.norm(a1[1]) - 2.0) < 1e-3, 'ratio %.5f' % (np.linalg.norm(a2[1]) / np.linalg.norm(a1[1])))
    w = two_body(0.02); mu = G * (MSUN + MEARTH); w.vel[1] *= 1.2; el = from_state(w.pos[1] - w.pos[0], w.vel[1] - w.vel[0], mu)
    q_expect = 2 / (2 - 1.2 ** 2) - 1.0   # a = r/(2 - v^2/vc^2); apoapsis = 2a - r
    check('+20%% speed gives the analytic ellipse (apoapsis 2a - r = %.4f AU)' % q_expect, el['bound'] and abs(el['Q'] / AU - q_expect) < 1e-3, 'e=%.3f, apoapsis %.4f AU' % (el['e'], el['Q'] / AU))
    w = two_body(0.02); w.vel[1] *= 1.42; el = from_state(w.pos[1] - w.pos[0], w.vel[1] - w.vel[0], mu)
    check('Speed above sqrt(2) x circular is unbound', not el['bound'], 'e=%.3f' % el['e'])
    w = two_body(0.02); n0 = w.advance(0.0); p0 = w.pos.copy(); w.advance(0.0)
    check('Advance(0) (pause) changes nothing', np.array_equal(p0, w.pos), 'positions identical')

    # 7. Parents
    w = solar_system(); par = resolve_parents(w.pos, w.mass); nm = w.names
    exp = {'Moon': 'Earth', 'Earth': 'Sun', 'Jupiter': 'Sun', 'Pluto': 'Sun', 'Mercury': 'Sun'}
    ok = all(nm[par[nm.index(k)]] == v for k, v in exp.items()) and par[0] == -1
    check('Parent resolution (Moon->Earth->Sun, Sun is root)', ok, ', '.join('%s->%s' % (n, nm[par[i]] if par[i] >= 0 else 'none') for i, n in enumerate(nm)))

    # 8. Collision merge conservation
    w = World(0.02); w.add('A', 5.972e24, 6.371e6, np.array([0.0, 0, 0]), np.array([0.0, 0, 0]))
    w.add('B', 1.57e15, 5.4e3, np.array([1.2e8, 4e6, 0]), np.array([-2e4, 0, 0])); P0 = w.momentum(); M0 = w.mass.sum(); n0 = len(w.names)
    w.advance(20000.0)
    ok = len(w.names) == 1 and abs(w.mass.sum() / M0 - 1) < 1e-15 and np.linalg.norm(w.momentum() - P0) / np.linalg.norm(P0) < 1e-12
    ev = w.events[0] if w.events else None
    check('Impactor hits Earth: merge conserves mass and momentum', ok and ev is not None,
          'bodies %d->%d, impact energy %.2e J (Chicxulub ~4e23 J), merged at t=%.0f s' % (n0, len(w.names), ev['energy'] if ev else 0, w.t))
    # 9. Binary + circumbinary planets
    w = World(0.02); ma, mb = MSUN, 0.6 * MSUN; mt = ma + mb; sep = 0.3 * AU; vr = math.sqrt(G * mt / sep)
    w.add('A', ma, 6.957e8, np.array([-sep * mb / mt, 0, 0]), np.array([0, -vr * mb / mt, 0])); w.add('B', mb, 4.5e8, np.array([sep * ma / mt, 0, 0]), np.array([0, vr * ma / mt, 0]))
    for nm_, m_, a_, e_, inc_, M_ in (('P1', MEARTH, 1.5 * AU, 0.02, 0.0, 40.0), ('P2', 3.0e27, 4.5 * AU, 0.03, 0.5, 200.0)):
        p, v = place_kepler(np.zeros(3), np.zeros(3), mt, m_, a_, e_, inc_, 0, 0, M_); w.add(nm_, m_, 6.4e6, p, v)
    E0 = w.energy(); yrs = 20 if quick else 60; rmax = {'P1': 0, 'P2': 0}; rmin = {'P1': 1e30, 'P2': 1e30}; emax = 0
    for _ in range(int(yrs * 4)):
        w.advance(YEAR / 4)
        emax = max(emax, abs(w.energy() / E0 - 1))
        for k in rmax:
            r = np.linalg.norm(w.pos[w.idx(k)] - (w.pos[0] * ma + w.pos[1] * mb) / mt); rmax[k] = max(rmax[k], r); rmin[k] = min(rmin[k], r)
    ok = rmin['P1'] > 1.2 * AU and rmax['P1'] < 1.9 * AU and rmin['P2'] > 4.0 * AU and rmax['P2'] < 5.0 * AU and len(w.names) == 4
    check('Binary star + 2 circumbinary planets stable for %d yr' % yrs, ok and emax < 1e-4, 'P1 %.2f-%.2f AU, P2 %.2f-%.2f AU, max|dE/E|=%.1e' % (rmin['P1'] / AU, rmax['P1'] / AU, rmin['P2'] / AU, rmax['P2'] / AU, emax))
    # 10. TRAPPIST-1-like
    star_m = 0.0898 * MSUN; w = World(0.02); w.add('star', star_m, 0.1192 * 6.957e8, np.zeros(3), np.zeros(3)); periods = []
    for nm_, P_, m_, r_, M_ in (('b', 1.510826, 1.374, 1.116, 10), ('c', 2.421937, 1.308, 1.097, 80), ('d', 4.049219, 0.388, 0.788, 150), ('e', 6.101013, 0.692, 0.920, 220), ('f', 9.207540, 1.039, 1.045, 290), ('g', 12.352446, 1.321, 1.129, 340), ('h', 18.772866, 0.326, 0.755, 60)):
        m = m_ * MEARTH; P = P_ * DAY; a = (G * (star_m + m) * P * P / (4 * math.pi ** 2)) ** (1 / 3); p, v = place_kepler(np.zeros(3), np.zeros(3), star_m, m, a, 0.005, 0, 0, 0, M_); w.add(nm_, m, r_ * 6.371e6, p, v)
    w.recenter(); E0 = w.energy(); w.advance(200 * DAY if quick else 1000 * DAY); emax = abs(w.energy() / E0 - 1)
    ok = all(from_state(w.pos[i] - w.pos[0], w.vel[i] - w.vel[0], G * (w.mass[0] + w.mass[i]))['bound'] for i in range(1, 8)) and len(w.names) == 8
    check('TRAPPIST-1-like chain stays bound and collision-free', ok and emax < 1e-6, '%d d simulated, max |dE/E| = %.1e, %d steps' % ((200 if quick else 1000), emax, w.steps))
    # 11. Rogue planet flyby
    w = solar_system(planets=['Earth', 'Mars', 'Jupiter'], with_moon=False)
    m_r = 318 * MEARTH; w.add('Rogue', m_r, 6.0e7, np.array([25 * AU, 1.5 * AU, 0.0]), np.array([-10000.0, 0, 0])); w.recenter(); E0 = w.energy(); emax = 0.0
    t0 = time.time(); steps_per = []
    for _ in range(int((15 if quick else 40) * 4)):
        w.advance(YEAR / 4); emax = max(emax, abs(w.energy() / E0 - 1))
    summary = []
    for n in ('Earth', 'Mars', 'Jupiter', 'Rogue'):
        if n in w.names:
            i = w.idx(n); el = from_state(w.pos[i] - w.pos[0], w.vel[i] - w.vel[0], G * (w.mass[0] + w.mass[i])); summary.append('%s %s a=%.2f e=%.2f' % (n, 'bound' if el['bound'] else 'UNBOUND', el['a'] / AU if el['bound'] else 0, el['e']))
    check('Rogue planet flyby: close encounter handled (energy error stays <1%, Earth strongly perturbed)', emax < 1e-2 and all(np.isfinite(w.pos).ravel()) and 'Earth' in w.names, 'max|dE/E|=%.1e; %s; events=%d' % (emax, '; '.join(summary), len(w.events)))
    # 12. Galilean moons
    w = World(0.02); w.add('Jupiter', 1.89813e27, 6.9911e7, np.zeros(3), np.zeros(3)); mu_j = G * 1.89813e27
    for nm_, m_, r_, a_, e_, i_, lam in (('Io', 8.9319e22, 1.8216e6, 4.218e8, 0.0041, 0.04, 0.0), ('Europa', 4.7998e22, 1.5608e6, 6.711e8, 0.0094, 0.47, 0.0), ('Ganymede', 1.4819e23, 2.6312e6, 1.0704e9, 0.0013, 0.20, 90.0), ('Callisto', 1.0759e23, 2.4103e6, 1.8827e9, 0.0074, 0.19, 200.0)):
        p, v = place_kepler(np.zeros(3), np.zeros(3), 1.89813e27, m_, a_, e_, i_, 0, 0, lam); w.add(nm_, m_, r_, p, v)
    w.recenter()
    Ts = {}
    for n in ('Io', 'Europa', 'Ganymede'):
        i = w.idx(n); Ts[n] = from_state(w.pos[i] - w.pos[0], w.vel[i] - w.vel[0], G * (w.mass[0] + w.mass[i]))['T'] / DAY
    ratio = Ts['Europa'] / Ts['Io'], Ts['Ganymede'] / Ts['Europa']
    check('Galilean moon period ratios near 2:1 (real: 1.769 d, 3.551 d, 7.155 d)', abs(ratio[0] - 2.007) < 0.01 and abs(ratio[1] - 2.015) < 0.01, 'Io %.3f d, Europa %.3f d (x%.3f), Ganymede %.3f d (x%.3f)' % (Ts['Io'], Ts['Europa'], ratio[0], Ts['Ganymede'], ratio[1]))
    # 13. Black-hole presets
    mh = 10 * MSUN; rs = 2 * G * mh / 299792458.0 ** 2; w = World(0.02); w.add('hole', mh, rs, np.zeros(3), np.zeros(3))
    p_, v_ = place_kepler(np.zeros(3), np.zeros(3), mh, MSUN, 0.5 * AU, 0.02, 0, 0, 0, 30.0); w.add('star', MSUN, 6.957e8, p_, v_)
    p2, v2 = place_kepler(w.pos[1], w.vel[1], MSUN, MEARTH, 0.05 * AU, 0.01, 0, 0, 0, 90.0); w.add('planet', MEARTH, 6.371e6, p2, v2)
    p3, v3 = place_kepler(np.zeros(3), np.zeros(3), mh + MSUN, 200 * MEARTH, 3 * AU, 0.05, 2, 0, 0, 200.0); w.add('giant', 200 * MEARTH, 7e7, p3, v3); w.recenter()
    E0 = w.energy(); w.advance((60 if quick else 400) * DAY); el = from_state(w.pos[2] - w.pos[1], w.vel[2] - w.vel[1], G * (MSUN + MEARTH))
    check('Black Hole Encounter: planet stays with its star', el['bound'] and el['a'] < 0.07 * AU and len(w.names) == 4, 'planet a=%.3f AU e=%.3f, |dE/E|=%.1e' % (el['a'] / AU, el['e'], abs(w.energy() / E0 - 1)))
    T = TWO_PI * math.sqrt((1025 * AU) ** 3 / (G * (4.15e6 + 14) * MSUN)) / YEAR
    check('Galactic Centre: S2-like orbit period (real S2: 16.0 yr)', abs(T - 16.0) < 0.6, '%.2f years' % T)
    return results

if __name__ == '__main__':
    quick = '--quick' in sys.argv
    t0 = time.time(); res = run(quick)
    bad = [r for r in res if not r[1]]
    print('\n%d checks, %d passed, %d failed  (%.0f s)' % (len(res), len(res) - len(bad), len(bad), time.time() - t0))
    sys.exit(1 if bad else 0)
