using System;

namespace Cosmos.Procedural
{
    public static class ImageResize
    {
        /// <summary>Area-averaged RGBA32 downscale that crops to fill (like CSS "cover"). Rows keep their order.</summary>
        public static byte[] Cover(byte[] rgba, int sw, int sh, int dw, int dh)
        {
            if (rgba == null || sw <= 0 || sh <= 0 || dw <= 0 || dh <= 0 || rgba.Length < sw * sh * 4)
                throw new ArgumentException("Bad image size.");
            double scale = Math.Min((double)sw / dw, (double)sh / dh);      // source pixels per output pixel
            double x0 = (sw - dw * scale) * 0.5, y0 = (sh - dh * scale) * 0.5;
            byte[] dst = new byte[dw * dh * 4];
            for (int y = 0; y < dh; y++)
            {
                int ya = Clamp((int)Math.Floor(y0 + y * scale), sh), yb = Math.Max(ya + 1, Clamp((int)Math.Ceiling(y0 + (y + 1) * scale), sh + 1));
                for (int x = 0; x < dw; x++)
                {
                    int xa = Clamp((int)Math.Floor(x0 + x * scale), sw), xb = Math.Max(xa + 1, Clamp((int)Math.Ceiling(x0 + (x + 1) * scale), sw + 1));
                    int r = 0, g = 0, b = 0, a = 0, count = 0;
                    for (int v = ya; v < Math.Min(yb, sh); v++)
                        for (int u = xa; u < Math.Min(xb, sw); u++)
                        {
                            int i = (v * sw + u) * 4;
                            r += rgba[i]; g += rgba[i + 1]; b += rgba[i + 2]; a += rgba[i + 3]; count++;
                        }
                    int o = (y * dw + x) * 4;
                    if (count == 0) continue;
                    dst[o] = (byte)(r / count); dst[o + 1] = (byte)(g / count); dst[o + 2] = (byte)(b / count); dst[o + 3] = (byte)(a / count);
                }
            }
            return dst;
        }

        static int Clamp(int v, int size) { return v < 0 ? 0 : (v > size - 1 ? size - 1 : v); }
    }
}
