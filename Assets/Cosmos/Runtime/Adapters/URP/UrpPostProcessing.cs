using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cosmos.Runtime.Urp
{
    /// <summary>HDR bloom (stars, atmosphere rims, city lights) plus a film grade (vignette, grain, warm contrast) on URP.</summary>
    static class UrpPostProcessing
    {
        static Volume volume;
        static Bloom bloom;
        static Vignette vignette;
        static FilmGrain grain;
        static ColorAdjustments grade;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() { PostProcessing.Apply = Apply; }

        static void Apply(Camera cam, bool bloomOn)
        {
            if (GraphicsSettings.currentRenderPipeline == null || cam == null) return;
            bool film = PostProcessing.FilmLook;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = bloomOn || film;
            cam.allowHDR = true;
            if (volume == null)
            {
                GameObject go = new GameObject("Cosmos Post Processing");
                Object.DontDestroyOnLoad(go);
                volume = go.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 100f;
                VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
                bloom = profile.Add<Bloom>(true);
                bloom.threshold.Override(0.9f);
                bloom.intensity.Override(1.15f);
                bloom.scatter.Override(0.72f);
                vignette = profile.Add<Vignette>(true);
                vignette.intensity.Override(0.3f);
                vignette.smoothness.Override(0.45f);
                grain = profile.Add<FilmGrain>(true);
                grain.type.Override(FilmGrainLookup.Thin1);
                grain.intensity.Override(0.18f);
                grade = profile.Add<ColorAdjustments>(true);
                grade.contrast.Override(10f);
                grade.saturation.Override(8f);
                grade.colorFilter.Override(new Color(1f, 0.965f, 0.93f));
                volume.sharedProfile = profile;
            }
            bloom.active = bloomOn;
            vignette.active = film;
            grain.active = film;
            grade.active = film;
            volume.enabled = bloomOn || film;
        }
    }
}
