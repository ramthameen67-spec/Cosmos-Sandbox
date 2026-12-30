using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cosmos.Runtime
{
    public enum UiIcon { Menu, Globe, Sun, Cloud, Camera, Layers, Pause, Play, Slower, Faster, Add, Edit, Delete, Duplicate, Focus, View, Tools, Close, Back, Undo, Redo, Save, Film }

    /// <summary>Original icons drawn from signed-distance shapes (no imported art).</summary>
    public static class UiIcons
    {
        static readonly Dictionary<UiIcon, Sprite> Cache = new Dictionary<UiIcon, Sprite>();
        const float W = 0.085f;   // stroke half-width

        public static Sprite Get(UiIcon icon)
        {
            Sprite s;
            if (Cache.TryGetValue(icon, out s)) return s;
            const int n = 96;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            Color32[] px = new Color32[n * n];
            float pixel = 2f / n;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = new Vector2((i + 0.5f) / n * 2f - 1f, (j + 0.5f) / n * 2f - 1f);
                    float a = Mathf.Clamp01(0.5f - Distance(icon, p) / pixel);
                    px[j * n + i] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            s = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            Cache[icon] = s;
            return s;
        }

        static float Seg(Vector2 p, float ax, float ay, float bx, float by, float w)
        {
            Vector2 a = new Vector2(ax, ay), ab = new Vector2(bx - ax, by - ay), ap = p - a;
            float h = Mathf.Clamp01(Vector2.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return (ap - ab * h).magnitude - w;
        }

        static float Disc(Vector2 p, float cx, float cy, float r) { return (p - new Vector2(cx, cy)).magnitude - r; }
        static float Ring(Vector2 p, float cx, float cy, float r) { return Mathf.Abs(Disc(p, cx, cy, r)) - W; }

        static float Box(Vector2 p, float cx, float cy, float hw, float hh, float round)
        {
            float dx = Mathf.Abs(p.x - cx) - hw + round, dy = Mathf.Abs(p.y - cy) - hh + round;
            return new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f) - round;
        }

        // triangle pointing right with its tip at (x1, 0) and base at x0
        static float Tri(Vector2 p, float x0, float x1, float half)
        {
            float t = (p.x - x0) / (x1 - x0);
            float edge = (Mathf.Abs(p.y) - half * (1f - t)) * 0.85f;
            return Mathf.Max(edge, x0 - p.x);
        }

        // ring segment between angles a0..a1 (degrees, counter-clockwise) with round ends
        static float Arc(Vector2 p, float cx, float cy, float r, float a0, float a1)
        {
            float a = Mathf.Atan2(p.y - cy, p.x - cx) * Mathf.Rad2Deg;
            if (a < a0) a += 360f;
            if (a <= a1) return Mathf.Abs(Disc(p, cx, cy, r)) - W;
            float s = a0 * Mathf.Deg2Rad, e = a1 * Mathf.Deg2Rad;
            return Mathf.Min(Disc(p, cx + Mathf.Cos(s) * r, cy + Mathf.Sin(s) * r, W), Disc(p, cx + Mathf.Cos(e) * r, cy + Mathf.Sin(e) * r, W));
        }

        static float Min(params float[] v)
        {
            float m = v[0];
            for (int i = 1; i < v.Length; i++) m = Mathf.Min(m, v[i]);
            return m;
        }

        static float Distance(UiIcon icon, Vector2 p)
        {
            switch (icon)
            {
                case UiIcon.Menu: return Min(Seg(p, -0.6f, 0.45f, 0.6f, 0.45f, W), Seg(p, -0.6f, 0f, 0.6f, 0f, W), Seg(p, -0.6f, -0.45f, 0.6f, -0.45f, W));
                case UiIcon.Globe:
                    float meridian = Mathf.Abs(new Vector2(p.x / 0.33f, p.y / 0.72f).magnitude - 1f) * 0.33f - W * 0.7f;
                    return Min(Ring(p, 0, 0, 0.72f), meridian, Seg(p, -0.72f, 0f, 0.72f, 0f, W * 0.7f));
                case UiIcon.Sun:
                    float rays = 10f;
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * Mathf.PI / 4f;
                        rays = Mathf.Min(rays, Seg(p, Mathf.Cos(a) * 0.55f, Mathf.Sin(a) * 0.55f, Mathf.Cos(a) * 0.82f, Mathf.Sin(a) * 0.82f, W));
                    }
                    return Mathf.Min(rays, Ring(p, 0, 0, 0.32f));
                case UiIcon.Cloud:
                    float c = Min(Disc(p, -0.34f, -0.08f, 0.30f), Disc(p, 0.04f, 0.12f, 0.42f), Disc(p, 0.45f, -0.10f, 0.28f), Box(p, 0.03f, -0.22f, 0.45f, 0.16f, 0.02f));
                    return Mathf.Abs(c) - W;
                case UiIcon.Camera:
                    return Min(Mathf.Abs(Box(p, 0f, -0.08f, 0.74f, 0.48f, 0.14f)) - W, Ring(p, 0f, -0.08f, 0.22f), Box(p, -0.25f, 0.48f, 0.2f, 0.09f, 0.03f));
                case UiIcon.Layers:
                    float d1 = Mathf.Abs((Mathf.Abs(p.x) * 0.55f + Mathf.Abs(p.y - 0.28f)) - 0.42f) - W * 0.8f;
                    float d2 = Mathf.Max(Mathf.Abs((Mathf.Abs(p.x) * 0.55f + Mathf.Abs(p.y + 0.02f)) - 0.42f) - W * 0.8f, p.y - 0.0f);
                    float d3 = Mathf.Max(Mathf.Abs((Mathf.Abs(p.x) * 0.55f + Mathf.Abs(p.y + 0.32f)) - 0.42f) - W * 0.8f, p.y + 0.30f);
                    return Min(d1, d2, d3);
                case UiIcon.Pause: return Min(Box(p, -0.27f, 0f, 0.13f, 0.6f, 0.05f), Box(p, 0.27f, 0f, 0.13f, 0.6f, 0.05f));
                case UiIcon.Play: return Tri(p, -0.45f, 0.65f, 0.65f);
                case UiIcon.Faster: return Mathf.Min(Tri(p, -0.75f, -0.02f, 0.46f), Tri(p, 0.0f, 0.73f, 0.46f));
                case UiIcon.Slower: return Distance(UiIcon.Faster, new Vector2(-p.x, p.y));
                case UiIcon.Add: return Min(Seg(p, -0.62f, 0f, 0.62f, 0f, W), Seg(p, 0f, -0.62f, 0f, 0.62f, W));
                case UiIcon.Edit: return Min(Seg(p, -0.42f, -0.42f, 0.42f, 0.42f, 0.15f), Seg(p, -0.66f, -0.66f, -0.52f, -0.52f, 0.05f), Seg(p, 0.52f, 0.52f, 0.62f, 0.62f, 0.15f));
                case UiIcon.Delete:
                    return Min(Mathf.Abs(Box(p, 0f, -0.14f, 0.42f, 0.55f, 0.1f)) - W * 0.85f, Seg(p, -0.62f, 0.52f, 0.62f, 0.52f, W),
                               Seg(p, -0.2f, 0.72f, 0.2f, 0.72f, W), Seg(p, -0.14f, -0.42f, -0.14f, 0.14f, W * 0.7f), Seg(p, 0.14f, -0.42f, 0.14f, 0.14f, W * 0.7f));
                case UiIcon.Duplicate:
                    float back = Mathf.Max(Mathf.Abs(Box(p, -0.16f, 0.16f, 0.46f, 0.46f, 0.12f)) - W * 0.85f, -(Box(p, 0.18f, -0.18f, 0.52f, 0.52f, 0.12f)));
                    return Mathf.Min(back, Mathf.Abs(Box(p, 0.18f, -0.18f, 0.46f, 0.46f, 0.12f)) - W * 0.85f);
                case UiIcon.Focus:
                    return Min(Ring(p, 0, 0, 0.52f), Disc(p, 0, 0, 0.14f), Seg(p, 0f, 0.52f, 0f, 0.82f, W), Seg(p, 0f, -0.52f, 0f, -0.82f, W),
                               Seg(p, 0.52f, 0f, 0.82f, 0f, W), Seg(p, -0.52f, 0f, -0.82f, 0f, W));
                case UiIcon.View: return Mathf.Min(Ring(p, -0.14f, 0.14f, 0.45f), Seg(p, 0.2f, -0.2f, 0.66f, -0.66f, W * 1.3f));
                case UiIcon.Tools:
                    float ang = Mathf.Atan2(p.y, p.x);
                    float radius = 0.56f + 0.16f * Mathf.Clamp(Mathf.Cos(ang * 8f) * 4f, -0.5f, 0.5f);
                    return Mathf.Max(p.magnitude - radius, -(p.magnitude - 0.24f));
                case UiIcon.Undo:
                    return Min(Arc(p, 0.06f, -0.12f, 0.46f, -60f, 180f), Seg(p, -0.40f, -0.12f, -0.62f, 0.12f, W), Seg(p, -0.40f, -0.12f, -0.17f, 0.11f, W));
                case UiIcon.Redo: return Distance(UiIcon.Undo, new Vector2(-p.x, p.y));
                case UiIcon.Save:
                    return Min(Mathf.Abs(Box(p, 0f, 0f, 0.66f, 0.66f, 0.12f)) - W * 0.85f,
                               Mathf.Abs(Box(p, 0.02f, 0.40f, 0.30f, 0.22f, 0.03f)) - W * 0.7f,
                               Mathf.Abs(Box(p, 0f, -0.28f, 0.40f, 0.26f, 0.05f)) - W * 0.7f);
                case UiIcon.Film:   // movie camera: two reels, body and lens
                    return Min(Mathf.Abs(Box(p, -0.18f, -0.22f, 0.46f, 0.32f, 0.08f)) - W * 0.85f, Tri(new Vector2(-p.x, p.y + 0.22f), -0.76f, -0.30f, 0.32f),
                               Ring(p, -0.42f, 0.34f, 0.19f), Ring(p, 0.10f, 0.38f, 0.23f));
                case UiIcon.Close: return Mathf.Min(Seg(p, -0.5f, -0.5f, 0.5f, 0.5f, W), Seg(p, -0.5f, 0.5f, 0.5f, -0.5f, W));
                default: return Mathf.Min(Seg(p, 0.25f, 0.55f, -0.3f, 0f, W), Seg(p, -0.3f, 0f, 0.25f, -0.55f, W));
            }
        }
    }
}
