using System;

namespace Cosmos.Procedural
{
    /// <summary>RGB triple in 0..1 (double) with the few operators the generators need.</summary>
    public struct V3
    {
        public double r, g, b;
        public V3(double r, double g, double b) { this.r = r; this.g = g; this.b = b; }
        public static V3 operator +(V3 a, V3 c) { return new V3(a.r + c.r, a.g + c.g, a.b + c.b); }
        public static V3 operator *(V3 a, double s) { return new V3(a.r * s, a.g * s, a.b * s); }
        public static V3 operator *(V3 a, V3 c) { return new V3(a.r * c.r, a.g * c.g, a.b * c.b); }
        public double Luma { get { return 0.299 * r + 0.587 * g + 0.114 * b; } }
    }

    public static class M
    {
        public static double Clamp01(double x) { return x < 0.0 ? 0.0 : (x > 1.0 ? 1.0 : x); }
        public static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        /// <summary>GLSL-style smoothstep; edge0 may be larger than edge1 (reversed ramp).</summary>
        public static double Smooth(double a, double b, double x)
        {
            double t = Clamp01((x - a) / (b - a));
            return t * t * (3.0 - 2.0 * t);
        }
        public static V3 Mix(V3 a, V3 b, double t) { return new V3(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t); }
        public static byte ToByte(double v) { return (byte)(Clamp01(v) * 255.0 + 0.5); }
        public static double WrapPi(double a) { return a - 2.0 * Math.PI * Math.Floor((a + Math.PI) / (2.0 * Math.PI)); }
    }

    /// <summary>Seeded improved Perlin noise, fBm, ridged noise and Worley (cellular) noise. Instances are immutable after construction, so one per job is thread-safe.</summary>
    public sealed class Noise3D
    {
        readonly int[] p = new int[512];
        readonly int seed;

        public Noise3D(int seed)
        {
            this.seed = seed;
            Random rng = new Random(seed);
            int[] perm = new int[256];
            for (int i = 0; i < 256; i++) perm[i] = i;
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int t = perm[i]; perm[i] = perm[j]; perm[j] = t;
            }
            for (int i = 0; i < 512; i++) p[i] = perm[i & 255];
        }

        static double Fade(double t) { return t * t * t * (t * (t * 6.0 - 15.0) + 10.0); }

        static double Grad(int hash, double x, double y, double z)
        {
            int h = hash & 15;
            double u = h < 8 ? x : y;
            double v = h < 4 ? y : ((h == 12 || h == 14) ? x : z);
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        public double Perlin(double x, double y, double z)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
            int X = (int)fx & 255, Y = (int)fy & 255, Z = (int)fz & 255;
            x -= fx; y -= fy; z -= fz;
            double u = Fade(x), v = Fade(y), w = Fade(z);
            int A = p[X] + Y, AA = p[A] + Z, AB = p[A + 1] + Z;
            int B = p[X + 1] + Y, BA = p[B] + Z, BB = p[B + 1] + Z;
            return M.Lerp(
                M.Lerp(M.Lerp(Grad(p[AA], x, y, z), Grad(p[BA], x - 1, y, z), u),
                       M.Lerp(Grad(p[AB], x, y - 1, z), Grad(p[BB], x - 1, y - 1, z), u), v),
                M.Lerp(M.Lerp(Grad(p[AA + 1], x, y, z - 1), Grad(p[BA + 1], x - 1, y, z - 1), u),
                       M.Lerp(Grad(p[AB + 1], x, y - 1, z - 1), Grad(p[BB + 1], x - 1, y - 1, z - 1), u), v), w);
        }

        /// <summary>Fractal Brownian motion, normalised by total amplitude (roughly -0.6..0.6, std about 0.08).</summary>
        public double Fbm(double x, double y, double z, int octaves)
        {
            double s = 0.0, a = 1.0, tot = 0.0, f = 1.0;
            for (int i = 0; i < octaves; i++)
            {
                s += a * Perlin(x * f + i * 17.31, y * f + i * 9.17, z * f + i * 5.53);
                tot += a; a *= 0.5; f *= 2.0;
            }
            return s / tot;
        }

        /// <summary>fBm remapped with contrast to 0..1 (std about 0.16) so thresholds behave like percentiles.</summary>
        public double V01(double x, double y, double z, int octaves)
        {
            return M.Clamp01(0.5 + 2.0 * Fbm(x, y, z, octaves));
        }

        public double Ridged(double x, double y, double z, int octaves)
        {
            double s = 0.0, a = 0.5, f = 1.0;
            for (int i = 0; i < octaves; i++)
            {
                double nn = 1.0 - Math.Abs(Perlin(x * f + i * 3.1, y * f + i * 7.7, z * f + i * 1.3));
                s += a * nn * nn; a *= 0.5; f *= 2.0;
            }
            return s;
        }

        static uint Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(seed * 374761393);
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return h;
            }
        }

        /// <summary>Worley noise: distances to the nearest (f1) and second nearest (f2) feature point in cell units, plus a 0..1 id of the nearest cell.</summary>
        public void Cell(double x, double y, double z, out double f1, out double f2, out double id)
        {
            double fxFloor = Math.Floor(x), fyFloor = Math.Floor(y), fzFloor = Math.Floor(z);
            int ix = (int)fxFloor, iy = (int)fyFloor, iz = (int)fzFloor;
            double fx = x - fxFloor, fy = y - fyFloor, fz = z - fzFloor;
            f1 = 9.0; f2 = 9.0; id = 0.0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        uint h = Hash(ix + dx, iy + dy, iz + dz, seed);
                        double ox = dx + (h & 255) / 255.0 - fx;
                        double oy = dy + ((h >> 8) & 255) / 255.0 - fy;
                        double oz = dz + ((h >> 16) & 255) / 255.0 - fz;
                        double d = Math.Sqrt(ox * ox + oy * oy + oz * oz);
                        if (d < f1) { f2 = f1; f1 = d; id = ((h >> 24) & 255) / 255.0; }
                        else if (d < f2) f2 = d;
                    }
        }
    }

    /// <summary>Blackbody and display colours for stars.</summary>
    public static class StarColors
    {
        /// <summary>Approximate blackbody RGB (Tanner Helland fit, valid for roughly 1000-40000 K), normalised so the largest channel is 1.</summary>
        public static V3 Blackbody(double kelvin)
        {
            double t = Math.Max(1000.0, Math.Min(40000.0, kelvin)) / 100.0;
            double r = t <= 66.0 ? 255.0 : 329.698727446 * Math.Pow(t - 60.0, -0.1332047592);
            double g = t <= 66.0 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60.0, -0.0755148492);
            double b = t >= 66.0 ? 255.0 : (t <= 19.0 ? 0.0 : 138.5177312231 * Math.Log(t - 10.0) - 305.0447927307);
            V3 c = new V3(Clamp255(r) / 255.0, Clamp255(g) / 255.0, Clamp255(b) / 255.0);
            double m = Math.Max(c.r, Math.Max(c.g, c.b));
            return m > 0.0 ? c * (1.0 / m) : c;
        }

        static double Clamp255(double v) { return v < 0.0 ? 0.0 : (v > 255.0 ? 255.0 : v); }

        /// <summary>Blackbody colour with boosted saturation: the way a star "looks" (a G star reads golden rather than white).</summary>
        public static V3 Display(double kelvin)
        {
            V3 c = Blackbody(kelvin);
            double lum = c.Luma;
            return new V3(M.Clamp01(lum + (c.r - lum) * 3.2), M.Clamp01(lum + (c.g - lum) * 3.2), M.Clamp01(lum + (c.b - lum) * 3.2));
        }
    }
}
