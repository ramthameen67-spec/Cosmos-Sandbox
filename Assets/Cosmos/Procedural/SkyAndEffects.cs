using System;
using System.Diagnostics;

namespace Cosmos.Procedural
{
    /// <summary>Background generation job: finished when Done; Run() may be called on a worker thread.</summary>
    public interface IGenerationJob
    {
        bool Done { get; }
        bool Failed { get; }
        void Run();
        bool Step(double budgetMilliseconds);
    }

    /// <summary>Sky geometry shared by the Milky Way texture and the point-star field so they line up. Frame: Y up.</summary>
    public static class SkyFrame
    {
        public static readonly double[] GalacticNormal = Normalize(0.25, 0.88, 0.40);
        static double[] Normalize(double x, double y, double z)
        {
            double m = Math.Sqrt(x * x + y * y + z * z);
            return new double[] { x / m, y / m, z / m };
        }
    }

    /// <summary>Equirectangular Milky Way (sRGB-encoded RGBA): diffuse band, galactic bulge, dust lanes, faint emission nebulae.</summary>
    public sealed class MilkyWayJob : IGenerationJob
    {
        public readonly int Width, Height;
        public readonly byte[] Pixels;
        volatile bool done;
        volatile bool failed;
        public bool Done { get { return done; } }
        public bool Failed { get { return failed; } }
        readonly Noise3D n;
        int nextRow;

        public MilkyWayJob(int width, int seed)
        {
            Width = Math.Max(64, width);
            Height = Width / 2;
            Pixels = new byte[Width * Height * 4];
            n = new Noise3D(seed);
        }

        public void Run()
        {
            try { Step(double.PositiveInfinity); }
            catch (Exception) { failed = true; done = true; }
        }

        public bool Step(double budgetMilliseconds)
        {
            if (done) return true;
            Stopwatch sw = Stopwatch.StartNew();
            double[] g = SkyFrame.GalacticNormal;
            // e1 = normalize(g x (0,0,1)), e2 = g x e1
            double e1x = g[1], e1y = -g[0], e1z = 0.0;
            double m = Math.Sqrt(e1x * e1x + e1y * e1y);
            e1x /= m; e1y /= m;
            double e2x = g[1] * e1z - g[2] * e1y, e2y = g[2] * e1x - g[0] * e1z, e2z = g[0] * e1y - g[1] * e1x;

            while (nextRow < Height)
            {
                double lat = (0.5 - (nextRow + 0.5) / Height) * Math.PI;
                double cl = Math.Cos(lat), sl = Math.Sin(lat);
                for (int x = 0; x < Width; x++)
                {
                    double lon = (x + 0.5) / Width * 2.0 * Math.PI;
                    double X = cl * Math.Cos(lon), Y = sl, Z = cl * Math.Sin(lon);
                    double sb = X * g[0] + Y * g[1] + Z * g[2];
                    double b = Math.Asin(Math.Max(-1.0, Math.Min(1.0, sb)));
                    double l = Math.Atan2(X * e2x + Y * e2y + Z * e2z, X * e1x + Y * e1y + Z * e1z);
                    double r = 0.0, gr = 0.0, bl = 0.0;
                    if (Math.Abs(b) < 0.75)
                    {
                        double clump = n.V01(X * 4, Y * 4, Z * 4, 6);
                        double band = Math.Exp(-Sq(b / 0.24)) * (0.45 + 0.55 * clump);
                        double core = Math.Exp(-Sq(b / 0.10)) * (0.30 + 0.70 * Math.Exp(-Sq(l / 0.9)));
                        double bulge = Math.Exp(-(b * b / 0.05 + l * l / 0.35)) * 1.2;
                        // warped coordinates give wispy, cloud-like shapes instead of round blobs
                        double px = X + (n.V01(X * 2.5 + 17, Y * 2.5, Z * 2.5, 3) - 0.5) * 0.32;
                        double py = Y + (n.V01(X * 2.5, Y * 2.5 + 31, Z * 2.5, 3) - 0.5) * 0.32;
                        double pz = Z + (n.V01(X * 2.5, Y * 2.5, Z * 2.5 + 47, 3) - 0.5) * 0.32;
                        double dust = M.Smooth(0.54, 0.80, n.V01(px * 6 + 4, py * 6, pz * 6, 5)) * Math.Exp(-Sq(b / 0.09));
                        double sp = M.Smooth(0.62, 0.90, n.V01(X * 60, Y * 60, Z * 60, 3));
                        double inten = Math.Min(2.0, Math.Max(0.0, (band * 0.55 + core * 0.7 + bulge * 0.8) * (1.0 - 0.75 * dust) + 0.35 * sp * band));
                        double warm = Math.Exp(-Sq(l / 1.2));
                        r = M.Lerp(0.62, 1.0, warm) * inten * 0.55;
                        gr = M.Lerp(0.74, 0.80, warm) * inten * 0.55;
                        bl = M.Lerp(1.0, 0.55, warm) * inten * 0.55;
                        double neb = M.Smooth(0.72, 0.92, n.V01(X * 3.5 + 40, Y * 3.5, Z * 3.5, 5)) * Math.Exp(-Sq(b / 0.15));
                        r += 0.16 * neb; gr += 0.035 * neb; bl += 0.06 * neb;
                        // blue, violet and magenta emission clouds with filaments (artistic, like long-exposure photos)
                        double fil = 1.0 - Math.Abs(2.0 * n.V01(px * 5.0, py * 5.0 + 5, pz * 5.0, 4) - 1.0);
                        fil *= fil;
                        double blue = M.Smooth(0.50, 0.84, n.V01(px * 1.8 + 9, py * 1.8, pz * 1.8, 5)) * Math.Exp(-Sq(b / 0.32));
                        double violet = M.Smooth(0.54, 0.86, n.V01(px * 2.4 + 71, py * 2.4, pz * 2.4, 4)) * Math.Exp(-Sq(b / 0.24));
                        double rose = M.Smooth(0.64, 0.90, n.V01(px * 3.6, py * 3.6 + 23, pz * 3.6, 4)) * Math.Exp(-Sq(b / 0.17));
                        // fade to nothing before the |b| < 0.75 cut-off, so there is no visible edge
                        double lit = (1.0 - 0.6 * dust) * (0.65 + 0.8 * fil) * (1.0 - M.Smooth(0.45, 0.74, Math.Abs(b)));
                        r += (0.016 * blue + 0.090 * violet + 0.19 * rose) * lit;
                        gr += (0.055 * blue + 0.018 * violet + 0.040 * rose) * lit;
                        bl += (0.175 * blue + 0.170 * violet + 0.090 * rose) * lit;
                    }
                    int i = (nextRow * Width + x) * 4;
                    Pixels[i] = M.ToByte(Math.Pow(M.Clamp01(r), 1.0 / 2.2));
                    Pixels[i + 1] = M.ToByte(Math.Pow(M.Clamp01(gr), 1.0 / 2.2));
                    Pixels[i + 2] = M.ToByte(Math.Pow(M.Clamp01(bl), 1.0 / 2.2));
                    Pixels[i + 3] = 255;
                }
                nextRow++;
                if (sw.Elapsed.TotalMilliseconds > budgetMilliseconds) break;
            }
            if (nextRow >= Height) done = true;
            return done;
        }

        static double Sq(double v) { return v * v; }
    }

    /// <summary>Point stars: unit directions, angular radius (rad) and colour. Denser towards the galactic plane.</summary>
    public sealed class StarfieldData
    {
        public float[] Directions;   // xyz triples
        public float[] Radii;
        public byte[] Colors;        // rgba

        public static StarfieldData Generate(int count, int seed)
        {
            Random rng = new Random(seed);
            StarfieldData d = new StarfieldData();
            d.Directions = new float[count * 3];
            d.Radii = new float[count];
            d.Colors = new byte[count * 4];
            double[] g = SkyFrame.GalacticNormal;
            int i = 0;
            while (i < count)
            {
                double z = rng.NextDouble() * 2.0 - 1.0, a = rng.NextDouble() * 2.0 * Math.PI;
                double s = Math.Sqrt(1.0 - z * z);
                double x = s * Math.Cos(a), y = s * Math.Sin(a);
                double b = Math.Asin(Math.Max(-1.0, Math.Min(1.0, x * g[0] + y * g[1] + z * g[2])));
                if (rng.NextDouble() > 0.28 + 0.72 * Math.Exp(-(b / 0.35) * (b / 0.35))) continue;
                double bright = Math.Pow(rng.NextDouble(), 6.0);                      // many faint, few bright
                double teff = 2900.0 + 22000.0 * Math.Pow(rng.NextDouble(), 2.6);     // cool stars are most common
                V3 c = M.Mix(StarColors.Blackbody(teff), new V3(1, 1, 1), 0.35);
                double lum = 0.18 + 0.82 * Math.Pow(bright, 0.55);
                d.Directions[i * 3] = (float)x; d.Directions[i * 3 + 1] = (float)y; d.Directions[i * 3 + 2] = (float)z;
                d.Radii[i] = (float)(0.00065 + 0.0022 * bright);
                d.Colors[i * 4] = M.ToByte(c.r); d.Colors[i * 4 + 1] = M.ToByte(c.g); d.Colors[i * 4 + 2] = M.ToByte(c.b);
                d.Colors[i * 4 + 3] = M.ToByte(lum);
                i++;
            }
            return d;
        }
    }

    /// <summary>Small generated textures for rings, glows and lens flares (RGBA32).</summary>
    public static class EffectTextures
    {
        /// <summary>Radial ring profile, u = 0 (inner) .. 1 (outer), Saturn-like: faint C ring, dense B ring, Cassini gap, A ring, Encke gap.</summary>
        public static byte[] RingProfile(int width, int height, int seed)
        {
            Noise3D n = new Noise3D(seed);
            byte[] px = new byte[width * height * 4];
            for (int x = 0; x < width; x++)
            {
                double u = (x + 0.5) / width;
                double op;
                if (u < 0.28) op = 0.10 + 0.20 * M.Smooth(0.0, 0.28, u);
                else if (u < 0.69) op = 0.72 + 0.24 * M.Smooth(0.28, 0.45, u);
                else if (u < 0.755) op = 0.10;
                else op = 0.62;
                if (u > 0.925 && u < 0.94) op = 0.05;                         // Encke gap
                op *= M.Smooth(0.0, 0.015, u) * M.Smooth(1.0, 0.985, u);
                double ring = n.Fbm(u * 90.0, 0.5, 0.5, 4), ring2 = n.Fbm(u * 420.0, 3.5, 0.5, 3);
                op = M.Clamp01(op * (1.0 + 2.2 * ring + 1.2 * ring2));
                V3 col = M.Mix(new V3(0.66, 0.57, 0.45), new V3(0.90, 0.83, 0.68), M.Clamp01(0.55 + 2.5 * ring + (u > 0.28 && u < 0.69 ? 0.25 : -0.1)));
                for (int y = 0; y < height; y++)
                {
                    int i = (y * width + x) * 4;
                    px[i] = M.ToByte(col.r); px[i + 1] = M.ToByte(col.g); px[i + 2] = M.ToByte(col.b); px[i + 3] = M.ToByte(op);
                }
            }
            return px;
        }

        /// <summary>Soft radial corona glow (white, intensity in RGB, for additive blending).</summary>
        public static byte[] Glow(int size)
        {
            return Radial(size, (x, y, r) => (Math.Exp(-r / 0.16) * 0.85 + Math.Exp(-r / 0.45) * 0.20) * M.Smooth(1.0, 0.7, r));
        }

        /// <summary>Lens flare: hot core, halo, four long diffraction spikes plus fainter diagonals.</summary>
        public static byte[] Flare(int size)
        {
            return Radial(size, (x, y, r) =>
            {
                double core = Math.Exp(-(r / 0.035) * (r / 0.035));
                double halo = 0.30 * Math.Exp(-r / 0.11) + 0.05 * Math.Exp(-r / 0.4);
                double spikes = 0.55 * (Math.Exp(-Math.Abs(y) / 0.0045) * Math.Exp(-Math.Abs(x) / 0.32) + Math.Exp(-Math.Abs(x) / 0.0045) * Math.Exp(-Math.Abs(y) / 0.32));
                double u = (x + y) * 0.7071, v = (x - y) * 0.7071;
                double diag = 0.18 * (Math.Exp(-Math.Abs(v) / 0.004) * Math.Exp(-Math.Abs(u) / 0.18) + Math.Exp(-Math.Abs(u) / 0.004) * Math.Exp(-Math.Abs(v) / 0.18));
                return (core + halo + spikes + diag) * M.Smooth(1.0, 0.6, r);
            });
        }

        static byte[] Radial(int size, Func<double, double, double, double> f)
        {
            byte[] px = new byte[size * size * 4];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    double x = (i + 0.5) / size * 2.0 - 1.0, y = (j + 0.5) / size * 2.0 - 1.0;
                    byte v = M.ToByte(f(x, y, Math.Sqrt(x * x + y * y)));
                    int k = (j * size + i) * 4;
                    px[k] = v; px[k + 1] = v; px[k + 2] = v; px[k + 3] = 255;
                }
            return px;
        }
    }
}
