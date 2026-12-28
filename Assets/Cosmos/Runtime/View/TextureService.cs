using System;
using System.Collections.Generic;
using System.Threading;
using Cosmos.Procedural;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>Runs procedural generation jobs on worker threads (time-sliced on WebGL) and uploads results on the main thread.</summary>
    public sealed class TextureService
    {
        sealed class Item { public IGenerationJob Job; public Action<IGenerationJob> Done; }

        readonly List<Item> urgent = new List<Item>();
        readonly List<Item> background = new List<Item>();
        readonly List<Item> running = new List<Item>();
        readonly Dictionary<string, Texture2D> thumbnails = new Dictionary<string, Texture2D>();
        readonly Dictionary<string, List<Action<Texture2D>>> waiting = new Dictionary<string, List<Action<Texture2D>>>();
        readonly bool threaded = Application.platform != RuntimePlatform.WebGLPlayer;
        public int Workers = 2;

        public int PendingCount { get { return urgent.Count + background.Count + running.Count; } }

        public void Enqueue(IGenerationJob job, Action<IGenerationJob> done, bool priority)
        {
            Item it = new Item { Job = job, Done = done };
            if (priority) urgent.Add(it); else background.Add(it);
        }

        public void Update()
        {
            int limit = threaded ? Mathf.Max(1, Workers) : 1;
            while (running.Count < limit && urgent.Count + background.Count > 0)
            {
                List<Item> source = urgent.Count > 0 ? urgent : background;
                Item next = source[0];
                source.RemoveAt(0);
                running.Add(next);
                if (threaded)
                {
                    IGenerationJob job = next.Job;
                    ThreadPool.QueueUserWorkItem(_ => job.Run());
                }
            }
            for (int i = running.Count - 1; i >= 0; i--)
            {
                Item it = running[i];
                if (!threaded) it.Job.Step(4.0);
                if (!it.Job.Done) continue;
                running.RemoveAt(i);
                if (!it.Job.Failed && it.Done != null) it.Done(it.Job);
                else if (it.Job.Failed) Debug.LogError("Cosmos: a texture generation job failed.");
            }
        }

        public static Texture2D Upload(byte[] rgba, int width, int height, bool linear, bool mipmaps, TextureWrapMode wrapU, TextureWrapMode wrapV)
        {
            Texture2D t = new Texture2D(width, height, TextureFormat.RGBA32, mipmaps, linear);
            t.wrapModeU = wrapU;
            t.wrapModeV = wrapV;
            t.filterMode = mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear;
            t.anisoLevel = 8;
            t.SetPixelData(rgba, 0);
            t.Apply(mipmaps, true);
            return t;
        }

        /// <summary>Cached ray-traced black-hole icon.</summary>
        public void BlackHoleThumbnail(Action<Texture2D> done)
        {
            const string key = "tpl:blackhole-icon";
            Texture2D cached;
            if (thumbnails.TryGetValue(key, out cached)) { done(cached); return; }
            List<Action<Texture2D>> list;
            if (waiting.TryGetValue(key, out list)) { list.Add(done); return; }
            waiting[key] = new List<Action<Texture2D>> { done };
            Enqueue(new BlackHoleImageJob(160), j =>
            {
                BlackHoleImageJob b = (BlackHoleImageJob)j;
                Texture2D tex = Upload(b.Pixels, b.Size, b.Size, false, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
                thumbnails[key] = tex;
                List<Action<Texture2D>> callbacks = waiting[key];
                waiting.Remove(key);
                for (int i = 0; i < callbacks.Count; i++) callbacks[i](tex);
            }, true);
        }

        /// <summary>Cached software-rendered planet/star icon for the UI.</summary>
        public void Thumbnail(string key, Func<SurfaceRequest> request, V3 atmoColor, double atmo, bool isStar, Action<Texture2D> done)
        {
            Texture2D cached;
            if (thumbnails.TryGetValue(key, out cached)) { done(cached); return; }
            List<Action<Texture2D>> list;
            if (waiting.TryGetValue(key, out list)) { list.Add(done); return; }
            list = new List<Action<Texture2D>> { done };
            waiting[key] = list;
            Enqueue(new SurfaceJob(request()), j =>
            {
                byte[] px = ThumbnailRenderer.Render((SurfaceJob)j, 160, atmoColor, atmo, isStar);
                Texture2D tex = Upload(px, 160, 160, false, true, TextureWrapMode.Clamp, TextureWrapMode.Clamp);
                thumbnails[key] = tex;
                List<Action<Texture2D>> callbacks = waiting[key];
                waiting.Remove(key);
                for (int i = 0; i < callbacks.Count; i++) callbacks[i](tex);
            }, true);
        }
    }
}
