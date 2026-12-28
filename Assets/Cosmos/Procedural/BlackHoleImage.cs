using System;
using System.Diagnostics;

namespace Cosmos.Procedural
{
    /// <summary>
    /// CPU version of CosmosBlackHole.shader (units: Schwarzschild radius = 1) used for the library icon:
    /// null geodesics via d2x/dl2 = -(3/2) h^2 x / r^5 and a thin Keplerian disk with Doppler beaming.
    /// </summary>
    public sealed class BlackHoleImageJob : IGenerationJob
    {
        const double RIn = 2.6, ROut = 13.0, RBound = 25.0;
        public readonly int Size;
        public readonly byte[] Pixels;
        volatile bool done, failed;
        public bool Done { get { return done; } }
        public bool Failed { get { return failed; } }
        readonly Noise3D noise = new Noise3D(5);
        int row;

        public BlackHoleImageJob(int size)
        {
            Size = size;
            Pixels = new byte[size * size * 4];
        }

        public void Run()
        {
            try { Step(double.PositiveInfinity); }
            catch (Exception) { failed = true; done = true; }
        }

        public bool Step(double budgetMilliseconds)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (!done && row < Size)
            {
                for (int x = 0; x < Size; x++) Trace(x, row);
                row++;
                if (sw.Elapsed.TotalMilliseconds > budgetMilliseconds) break;
            }
            if (row >= Size) done = true;
            return done;
        }

        void Trace(int ix, int iy)
        {
            const double dist = 22.0, elev = 0.13;
            double tf = Math.Tan(32.0 * Math.PI / 180.0);
            double cx = Math.Cos(elev) * dist, cy = Math.Sin(elev) * dist, cz = 0.0;
            double fx = -cx / dist, fy = -cy / dist, fz = 0.0;
            // right = up(0,1,0) x forward, camera up = forward x right
            double rx = fz, ry = 0.0, rz = -fx;
            double rm = Math.Sqrt(rx * rx + rz * rz); rx /= rm; rz /= rm;
            double ux = fy * rz - fz * ry, uy = fz * rx - fx * rz, uz = fx * ry - fy * rx;
            double sx = (ix + 0.5) / Size * 2.0 - 1.0, sy = (iy + 0.5) / Size * 2.0 - 1.0;   // row 0 = bottom
            double vx = fx + sx * tf * rx + sy * tf * ux, vy = fy + sx * tf * ry + sy * tf * uy, vz = fz + sx * tf * rz + sy * tf * uz;
            double vm = Math.Sqrt(vx * vx + vy * vy + vz * vz); vx /= vm; vy /= vm; vz /= vm;

            double b = cx * vx + cy * vy + cz * vz;
            double disc = b * b - (cx * cx + cy * cy + cz * cz - RBound * RBound);
            double t0 = disc > 0 ? Math.Max(-b - Math.Sqrt(disc), 0.0) : 0.0;
            double px = cx + vx * t0, py = cy + vy * t0, pz = cz + vz * t0;
            double hx = py * vz - pz * vy, hy = pz * vx - px * vz, hz = px * vy - py * vx;
            double h2 = hx * hx + hy * hy + hz * hz;

            double r = 0, g = 0, bl = 0, alpha = 0, prev = py;
            bool captured = false;
            for (int k = 0; k < 200 && disc > 0; k++)
            {
                double r2 = px * px + py * py + pz * pz, rr = Math.Sqrt(r2);
                if (rr < 1.0) { captured = true; break; }
                if (rr > RBound * 1.05 && px * vx + py * vy + pz * vz > 0) break;
                double dt = Math.Max(0.035, Math.Min(1.6, 0.11 * rr));
                double a = -1.5 * h2 / (r2 * r2 * rr);
                vx += a * px * dt; vy += a * py * dt; vz += a * pz * dt;
                double nx = px + vx * dt, ny = py + vy * dt, nz = pz + vz * dt;
                if (ny * prev < 0.0)
                {
                    double f = prev / (prev - ny);
                    double qx = px + (nx - px) * f, qz = pz + (nz - pz) * f;
                    double rq = Math.Sqrt(qx * qx + qz * qz);
                    if (rq > RIn && rq < ROut)
                    {
                        double ang = Math.Atan2(qz, qx);
                        double c = Math.Cos(ang), s = Math.Sin(ang);
                        double n1 = noise.V01(rq * 1.2, c * 2.0, s * 2.0, 3), n2 = noise.V01(rq * 3.5, c * 4.0, s * 4.0, 2);
                        double streak = 0.35 + n1 * n1 + 0.55 * n2;
                        double profile = M.Smooth(RIn, RIn + 0.7, rq) * (1.0 - M.Smooth(ROut - 5.0, ROut, rq)) * Math.Pow(RIn / rq, 1.7);
                        double beta = Math.Sqrt(0.5 / Math.Max(rq - 1.0, 0.2));
                        double ox = -qz / rq, oz = qx / rq;
                        double vlen = Math.Sqrt(vx * vx + vy * vy + vz * vz);
                        double cos = -(ox * vx + oz * vz) / Math.Max(vlen, 1e-9);
                        double doppler = Math.Sqrt(Math.Max(0.0, 1 - beta * beta)) / (1 - beta * cos);
                        double inten = profile * streak * doppler * doppler * Math.Sqrt(Math.Max(0.0, 1 - 1 / rq)) * 3.4;
                        double heat = Math.Min(1.4, Math.Pow(RIn / rq, 0.9) * doppler);
                        V3 col = heat > 0.55
                            ? M.Mix(new V3(1.0, 0.66, 0.36), new V3(1.0, 0.95, 0.86), M.Clamp01((heat - 0.55) / 0.45))
                            : M.Mix(new V3(0.70, 0.30, 0.12), new V3(1.0, 0.66, 0.36), M.Clamp01(heat / 0.55));
                        r += (1 - alpha) * col.r * inten; g += (1 - alpha) * col.g * inten; bl += (1 - alpha) * col.b * inten;
                        alpha += (1 - alpha) * Math.Min(inten * 0.9, 0.94);
                    }
                }
                prev = ny;
                px = nx; py = ny; pz = nz;
            }
            if (captured) alpha = 1.0;
            int o = (iy * Size + ix) * 4;
            Pixels[o] = M.ToByte(Math.Pow(1 - Math.Exp(-r * 1.25), 1 / 2.2));
            Pixels[o + 1] = M.ToByte(Math.Pow(1 - Math.Exp(-g * 1.25), 1 / 2.2));
            Pixels[o + 2] = M.ToByte(Math.Pow(1 - Math.Exp(-bl * 1.25), 1 / 2.2));
            Pixels[o + 3] = M.ToByte(alpha);
        }
    }
}
