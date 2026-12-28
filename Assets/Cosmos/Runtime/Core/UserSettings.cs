using System;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>Optional hook filled in by the URP adapter assembly (bloom). No-op otherwise.</summary>
    public static class PostProcessing
    {
        public static Action<Camera, bool> Apply;   // (camera, bloom on)
        public static bool FilmLook;                // read by the adapter: vignette, grain and colour grade
    }

    public struct QualityProfile
    {
        public string Name;
        public int TextureWidth;
        public int SphereSegments;
        public int StarCount;
        public int SkyWidth;
        public int OrbitSamples;
        public int Workers;
        public bool Bloom;
        public float Detail;
        public double PhysicsMilliseconds;

        public static QualityProfile For(int tier)
        {
            switch (tier)
            {
                case 0: return new QualityProfile { Name = "Low", TextureWidth = 512, SphereSegments = 48, StarCount = 2500, SkyWidth = 1024, OrbitSamples = 96, Workers = 1, Bloom = false, Detail = 0f, PhysicsMilliseconds = 4.0 };
                case 1: return new QualityProfile { Name = "Medium", TextureWidth = 1024, SphereSegments = 64, StarCount = 5000, SkyWidth = 1024, OrbitSamples = 128, Workers = 2, Bloom = true, Detail = 0.6f, PhysicsMilliseconds = 5.0 };
                case 3: return new QualityProfile { Name = "Ultra", TextureWidth = 2048, SphereSegments = 128, StarCount = 12000, SkyWidth = 2048, OrbitSamples = 256, Workers = 3, Bloom = true, Detail = 1f, PhysicsMilliseconds = 10.0 };
                default: return new QualityProfile { Name = "High", TextureWidth = 1024, SphereSegments = 96, StarCount = 9000, SkyWidth = 2048, OrbitSamples = 180, Workers = 3, Bloom = true, Detail = 1f, PhysicsMilliseconds = 8.0 };
            }
        }

        public static int AutoTier()
        {
            if (Application.isMobilePlatform)
                return SystemInfo.systemMemorySize >= 6000 && SystemInfo.processorCount >= 8 ? 1 : 0;
            return SystemInfo.graphicsMemorySize >= 3500 ? 2 : 1;
        }
    }

    /// <summary>Player preferences, saved automatically as JSON in PlayerPrefs.</summary>
    [Serializable]
    public class UserSettings
    {
        public int qualityTier = -1;          // -1 = choose automatically
        public int frameCap = 60;             // 0 = unlimited
        public bool batterySaver = false;
        public bool bloom = true;
        public int physicsAccuracy = 1;       // Cosmos.Simulation.PhysicsQuality
        public bool collisions = true;
        public int maxBodies = 200;
        public float cameraSensitivity = 1f;
        public float uiScale = 1f;
        public bool reducedMotion = false;
        public bool showOrbits = true;
        public bool showLabels = true;
        public bool showAtmospheres = true;
        public bool brightMode = false;
        public bool cinematicGrade = true;    // URP: vignette, film grain and a warm film grade

        const string Key = "cosmos.settings.v1";
        static UserSettings current;

        public static UserSettings Current
        {
            get
            {
                if (current == null)
                {
                    current = new UserSettings();
                    string json = PlayerPrefs.GetString(Key, "");
                    if (!string.IsNullOrEmpty(json))
                    {
                        try { JsonUtility.FromJsonOverwrite(json, current); }
                        catch (Exception e) { Debug.LogWarning("Cosmos: settings were unreadable and have been reset. " + e.Message); current = new UserSettings(); }
                    }
                    current.Sanitize();
                }
                return current;
            }
        }

        void Sanitize()
        {
            qualityTier = Mathf.Clamp(qualityTier, -1, 3);
            cameraSensitivity = Mathf.Clamp(cameraSensitivity, 0.2f, 3f);
            uiScale = Mathf.Clamp(uiScale, 0.75f, 1.5f);
            physicsAccuracy = Mathf.Clamp(physicsAccuracy, 0, 3);
            maxBodies = Mathf.Clamp(maxBodies, 20, 1000);
        }

        public void Save()
        {
            Sanitize();
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public int EffectiveTier
        {
            get
            {
                int t = qualityTier >= 0 ? qualityTier : QualityProfile.AutoTier();
                return batterySaver ? Mathf.Min(t, 0) : t;
            }
        }

        public QualityProfile Profile { get { return QualityProfile.For(EffectiveTier); } }
    }
}
