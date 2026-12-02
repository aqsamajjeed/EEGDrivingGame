using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Makes the scene look more natural: warm sunlight with soft shadows, distance haze,
/// and film-like colour grading (ACES tonemapping, slight bloom, contrast, vignette).
/// Works with the Universal Render Pipeline (URP). Created automatically by HighwayLevelBuilder.
/// </summary>
public static class RealisticLook
{
    public static void Apply(Camera cam, Light sun, bool fog)
    {
        // ---- sunlight
        if (sun != null)
        {
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(38f, -40f, 0f);
        }

        // ---- sky light + haze
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.ambientIntensity = 1.05f;
        if (fog)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0011f;
            RenderSettings.fogColor = new Color(0.70f, 0.77f, 0.85f);
        }

        // ---- camera: post-processing + anti-aliasing (smooth edges)
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
            }
        }

        // ---- colour grading (a runtime Global Volume, so you don't need the one you deleted)
        var go = new GameObject("RealisticLook Volume");
        var volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile = profile;

        var tonemap = profile.Add<Tonemapping>(true);
        tonemap.mode.Override(TonemappingMode.ACES);

        var colour = profile.Add<ColorAdjustments>(true);
        colour.postExposure.Override(0.35f);
        colour.contrast.Override(10f);
        colour.saturation.Override(6f);

        var white = profile.Add<WhiteBalance>(true);
        white.temperature.Override(5f);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.35f);
        bloom.threshold.Override(1.1f);

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.2f);
        vignette.smoothness.Override(0.4f);
    }
}
