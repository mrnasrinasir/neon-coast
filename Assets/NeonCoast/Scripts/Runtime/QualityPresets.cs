using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonCoast
{
    /// Low / Medium / High presets for the browser test. Q (or gamepad Select) cycles.
    /// Changes are made on the active URP asset at runtime and restored on exit,
    /// so playing in the Editor does not permanently edit project settings.
    public class QualityPresets : MonoBehaviour
    {
        public static readonly string[] Names = { "Low", "Medium", "High" };
        public int level = 1;
        public Light sun;
        public Camera cam;
        public WorldTime world;
        public ChunkStreamer streamer;
        public TrafficSystem traffic;

        UniversalRenderPipelineAsset urp;
        float origScale, origShadowDist;
        int origMsaa;

        public string Name => Names[level];

        void Start()
        {
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp) { origScale = urp.renderScale; origShadowDist = urp.shadowDistance; origMsaa = urp.msaaSampleCount; }
            Apply();
        }

        void Update()
        {
            if (DriveInput.Pressed(Key.Q, g => g.selectButton)) { level = (level + 1) % Names.Length; Apply(); }
        }

        public void Apply()
        {
            if (urp)
            {
                urp.renderScale = level == 0 ? 0.75f : 1f;
                urp.shadowDistance = level == 0 ? 0f : level == 1 ? 80f : 160f;
                urp.msaaSampleCount = level == 2 ? 4 : 1;
            }
            if (sun) sun.shadows = level == 0 ? LightShadows.None : LightShadows.Soft;
            if (cam)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = level > 0;
                data.antialiasing = level == 1 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
            }
            if (traffic) traffic.SetDensity(level == 0 ? 10 : level == 1 ? 20 : 28, level == 0 ? 16 : level == 1 ? 30 : 44);
            if (streamer) streamer.radius = level == 0 ? 450f : level == 1 ? 700f : 1000f;
            if (world)
            {
                world.ProbeMode = level; // 0 sky only, 1 refresh on change, 2 refresh continuously near the car
                world.LampLightsEnabled = level > 0;
                world.WetSmoothness = level == 0 ? 0.7f : level == 1 ? 0.84f : 0.9f; // wet-road reflections per preset
            }
        }

        void OnDestroy()
        {
            if (urp) { urp.renderScale = origScale; urp.shadowDistance = origShadowDist; urp.msaaSampleCount = origMsaa; }
        }
    }
}
