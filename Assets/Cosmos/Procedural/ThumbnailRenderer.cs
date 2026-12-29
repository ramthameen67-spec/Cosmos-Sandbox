using System;

namespace Cosmos.Procedural
{
    /// <summary>Software-renders a lit sphere from a generated surface: the icons in the object library and inspector header.</summary>
    public static class ThumbnailRenderer
    {
        public static byte[] Render(SurfaceJob s, int size, V3 atmoColor, double atmo, bool isStar)
        {
            byte[] px = new byte[size * size * 4];
            const double zoom = 0.86;
            double lx = -0.55, ly = 0.35, lz = 0.76;
            double lm = Math.Sqrt(lx * lx + ly * ly + lz * lz);
            lx /= lm; ly /= lm; lz /= lm;
            double ct = Math.Cos(-0.3), st = Math.Sin(-0.3), cr = Math.Cos(-0.8), sr = Math.Sin(-0.8);
            V3 atmoLin = Lin(atmoColor);
            double pixel = 2.0 / size / zoom;
            V3 starCol = isStar ? Average(s) : new V3(1, 1, 1);

            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    double x = ((i + 0.5) / size * 2.0 - 1.0) / zoom;
                    double y = ((j + 0.5) / size * 2.0 - 1.0) / zoom;   // row 0 = bottom (Unity texture order)
                    double r = Math.Sqrt(x * x + y * y);
                    double cover = M.Clamp01((1.0 - r) / pixel + 0.5);
                    V3 col = new V3(0, 0, 0);
                    double alpha = 0.0;
                    if (cover > 0.0)
                    {
                        double z = Math.Sqrt(Math.Max(0.0, 1.0 - x * x - y * y));
                        double ox = x * ct - y * st, oy = x * st + y * ct;
                        double px2 = ox * cr + z * sr, pz2 = -ox * sr + z * cr;
                        double u = Math.Atan2(pz2, px2) / (2.0 * Math.PI);
                        double v = 0.5 - Math.Asin(Math.Max(-1.0, Math.Min(1.0, oy))) / Math.PI;
                        V3 a = Lin(Sample(s.Albedo, s.Width, s.Height, u, v));
                        if (isStar)
                        {
                            double limb = 0.40 + 0.60 * Math.Pow(z, 0.6);
                            col = a * (limb * 1.5);
                        }
                        else
                        {
                            double cloud = SampleA(s.Data, s.Width, s.Height, u, v);
                            V3 baseC = M.Mix(a, new V3(0.9, 0.9, 0.92), cloud);
                            double ndl = x * lx + y * ly + z * lz;
                            col = baseC * (Math.Max(0.0, ndl) * 2.3 + 0.02);
                            double rim = Math.Pow(1.0 - z, 2.6) * M.Clamp01(ndl * 0.8 + 0.2);
                            col = col + atmoLin * (atmo * rim * 1.4);
                        }
                        col = Tone(col);
                        alpha = cover;
                    }
                    if (r > 1.0 && (isStar || atmo > 0.01))
                    {
                        double edge = isStar ? Math.Exp(-(r - 1.0) / 0.07) * 0.9 : Math.Exp(-(r - 1.0) / 0.035) * atmo;
                        double ndl = (x * lx + y * ly) / Math.Max(r, 1e-6);
                        if (!isStar) edge *= M.Smooth(-0.25, 0.6, ndl);
                        V3 gc = isStar ? starCol : atmoColor;
                        double a2 = M.Clamp01(edge) * (1.0 - cover);
                        if (a2 > 0.0)
                        {
                            double total = alpha + a2;
                            col = total > 0 ? (col * alpha + gc * a2) * (1.0 / total) : gc;
                            alpha = Math.Min(1.0, total);
                        }
                    }
                    int k = (j * size + i) * 4;
                    px[k] = M.ToByte(col.r); px[k + 1] = M.ToByte(col.g); px[k + 2] = M.ToByte(col.b); px[k + 3] = M.ToByte(alpha);
                }
            return px;
        }

        static V3 Lin(V3 c) { return new V3(Math.Pow(c.r, 2.2), Math.Pow(c.g, 2.2), Math.Pow(c.b, 2.2)); }

        static V3 Tone(V3 c)
        {
            return new V3(Math.Pow(1.0 - Math.Exp(-c.r * 1.15), 1 / 2.2), Math.Pow(1.0 - Math.Exp(-c.g * 1.15), 1 / 2.2), Math.Pow(1.0 - Math.Exp(-c.b * 1.15), 1 / 2.2));
        }

        static V3 Average(SurfaceJob s)
        {
            double r = 0, g = 0, b = 0;
            int step = 4 * 97, count = 0;
            for (int k = 0; k + 2 < s.Albedo.Length; k += step) { r += s.Albedo[k]; g += s.Albedo[k + 1]; b += s.Albedo[k + 2]; count++; }
            double f = count > 0 ? 1.0 / (255.0 * count) : 0.0;
            return new V3(r * f, g * f, b * f);
        }

        static V3 Sample(byte[] data, int w, int h, double u, double v)
        {
            int x = (int)(((u % 1.0) + 1.0) % 1.0 * w) % w;
            int y = Math.Max(0, Math.Min(h - 1, (int)(v * h)));
            int k = (y * w + x) * 4;
            return new V3(data[k] / 255.0, data[k + 1] / 255.0, data[k + 2] / 255.0);
        }

        static double SampleA(byte[] data, int w, int h, double u, double v)
        {
            int x = (int)(((u % 1.0) + 1.0) % 1.0 * w) % w;
            int y = Math.Max(0, Math.Min(h - 1, (int)(v * h)));
            return data[(y * w + x) * 4 + 3] / 255.0;
        }
    }
}
