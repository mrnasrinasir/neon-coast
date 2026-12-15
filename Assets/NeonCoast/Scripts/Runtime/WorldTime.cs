using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonCoast
{
    /// Day / sunset / night blending and dry / rain weather for the prototype.
    /// T (or gamepad left shoulder) cycles time; R (or right shoulder) toggles rain.
    public class WorldTime : MonoBehaviour
    {
        [System.Serializable]
        public struct TimeKey
        {
            public string name;
            public Color skyTint, ground, ambientSky, ambientEquator, ambientGround, fog, sun;
            public float skyExposure, sunIntensity, sunElevation, sunAzimuth, neon, windows, lamps, bloom;
        }

        public TimeKey[] keys =
        {
            new TimeKey { name = "Day", skyTint = new Color(0.5f,0.55f,0.6f), ground = new Color(0.55f,0.5f,0.45f),
                ambientSky = new Color(0.62f,0.75f,0.95f), ambientEquator = new Color(0.75f,0.75f,0.72f), ambientGround = new Color(0.45f,0.4f,0.33f),
                fog = new Color(0.74f,0.84f,0.92f), sun = new Color(1f,0.95f,0.85f),
                skyExposure = 1.3f, sunIntensity = 1.6f, sunElevation = 50f, sunAzimuth = 160f, neon = 0.8f, windows = 0f, lamps = 0f, bloom = 0.45f },
            new TimeKey { name = "Sunset", skyTint = new Color(0.55f,0.45f,0.6f), ground = new Color(0.6f,0.42f,0.38f),
                ambientSky = new Color(0.55f,0.5f,0.75f), ambientEquator = new Color(0.95f,0.6f,0.45f), ambientGround = new Color(0.3f,0.22f,0.25f),
                fog = new Color(0.9f,0.62f,0.5f), sun = new Color(1f,0.6f,0.32f),
                skyExposure = 1.1f, sunIntensity = 1.3f, sunElevation = 4f, sunAzimuth = 120f, neon = 1.3f, windows = 0.5f, lamps = 0.5f, bloom = 0.95f },
            new TimeKey { name = "Night", skyTint = new Color(0.25f,0.2f,0.45f), ground = new Color(0.08f,0.06f,0.12f),
                ambientSky = new Color(0.3f,0.3f,0.55f), ambientEquator = new Color(0.4f,0.26f,0.46f), ambientGround = new Color(0.12f,0.1f,0.16f),
                fog = new Color(0.2f,0.13f,0.32f), sun = new Color(0.55f,0.62f,1f),
                skyExposure = 0.3f, sunIntensity = 0.45f, sunElevation = 40f, sunAzimuth = 60f, neon = 1.8f, windows = 2f, lamps = 1.6f, bloom = 1.2f },
        };

        [Header("Scene references (set by the scene builder)")]
        public Light sun;
        public Material skybox;
        public Material[] roadMaterials;
        public Material[] neonMaterials;
        public Material[] windowMaterials;
        public Material lampMaterial;
        public Volume volume;
        public ParticleSystem rain;
        public ReflectionProbe probe;
        public Transform follow;
        public Material headlightMaterial;     // glowing lens on the car, brighter when the lights are on
        public Material tailLightMaterial;     // tail lamps (player when not braking, and all traffic)
        public Vector3[] lampPositions;

        [Header("State")]
        public float phase = 1f;      // 0 day, 1 sunset, 2 night (blended)
        public int targetPhase = 1;
        public bool wet;
        public float wetness;

        public string PhaseName => keys[targetPhase].name;
        public int ProbeMode { get; set; } = 1; // 0 sky only, 1 on change, 2 continuous (set by QualityPresets)
        public bool LampLightsEnabled { get; set; } = true;
        /// How mirror-like fully wet roads get. Set per quality preset: Low only reflects the sky,
        /// so it stays lower to avoid flat-looking chrome roads.
        public float WetSmoothness { get; set; } = 0.86f;

        readonly List<Light> lampPool = new List<Light>();
        readonly Dictionary<Material, Color> baseEmission = new Dictionary<Material, Color>();
        readonly Dictionary<Material, (Color col, float smooth)> roadBase = new Dictionary<Material, (Color, float)>();
        Bloom bloom;
        float lastPhase = -1f, lastWet = -1f, probeTimer, lampTimer;

        void Start()
        {
            foreach (var m in neonMaterials) Remember(m);
            foreach (var m in roadMaterials)
                if (m && !roadBase.ContainsKey(m)) roadBase[m] = (m.GetColor("_BaseColor"), m.GetFloat("_Smoothness"));
            foreach (var m in windowMaterials) Remember(m);
            Remember(lampMaterial);
            Remember(headlightMaterial);
            Remember(tailLightMaterial);
            if (volume && volume.profile) volume.profile.TryGet(out bloom);
            for (int i = 0; i < 8; i++)
            {
                var go = new GameObject("LampLight" + i);
                go.transform.SetParent(transform);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.range = 42f;   // wide warm pools under the lamps
                l.color = new Color(1f, 0.72f, 0.45f);
                l.shadows = LightShadows.None;
                lampPool.Add(l);
            }
            RenderSettings.sun = sun;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Apply(true);
        }

        void OnDestroy()
        {
            // materials are shared assets: put them back so Play mode doesn't leave the roads wet
            foreach (var kv in roadBase) { kv.Key.SetColor("_BaseColor", kv.Value.col); kv.Key.SetFloat("_Smoothness", kv.Value.smooth); }
        }

        void Remember(Material m)
        {
            if (m && !baseEmission.ContainsKey(m)) baseEmission[m] = m.GetColor(GlowProp(m));
        }

        void Update()
        {
            if (DriveInput.Pressed(UnityEngine.InputSystem.Key.T, g => g.leftShoulder)) targetPhase = (targetPhase + 1) % keys.Length;
            if (DriveInput.Pressed(UnityEngine.InputSystem.Key.R, g => g.rightShoulder)) wet = !wet;

            float dt = Time.deltaTime;
            phase = Mathf.MoveTowards(phase, targetPhase, dt * 0.6f); // night back to day passes through sunset
            wetness = Mathf.MoveTowards(wetness, wet ? 1f : 0f, dt * 0.5f);
            Apply(false);
        }

        TimeKey Sample(float p)
        {
            p = Mathf.Clamp(p, 0f, 2f);
            int i = Mathf.Min(1, Mathf.FloorToInt(p));
            float t = p - i;
            var a = keys[i]; var b = keys[i + 1];
            return new TimeKey
            {
                skyTint = Color.Lerp(a.skyTint, b.skyTint, t), ground = Color.Lerp(a.ground, b.ground, t),
                ambientSky = Color.Lerp(a.ambientSky, b.ambientSky, t), ambientEquator = Color.Lerp(a.ambientEquator, b.ambientEquator, t),
                ambientGround = Color.Lerp(a.ambientGround, b.ambientGround, t), fog = Color.Lerp(a.fog, b.fog, t), sun = Color.Lerp(a.sun, b.sun, t),
                skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t), sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),
                sunElevation = Mathf.Lerp(a.sunElevation, b.sunElevation, t), sunAzimuth = Mathf.LerpAngle(a.sunAzimuth, b.sunAzimuth, t),
                neon = Mathf.Lerp(a.neon, b.neon, t), windows = Mathf.Lerp(a.windows, b.windows, t), lamps = Mathf.Lerp(a.lamps, b.lamps, t),
                bloom = Mathf.Lerp(a.bloom, b.bloom, t),
            };
        }

        void Apply(bool force)
        {
            float p = phase;
            var k = Sample(p);
            float w = wetness;
            Color grey = new Color(0.45f, 0.47f, 0.52f);

            if (sun)
            {
                sun.transform.rotation = Quaternion.Euler(k.sunElevation, k.sunAzimuth, 0f);
                sun.color = k.sun;
                sun.intensity = k.sunIntensity * Mathf.Lerp(1f, 0.45f, w);
            }
            if (skybox)
            {
                skybox.SetColor("_SkyTint", Color.Lerp(k.skyTint, grey, w * 0.6f));
                skybox.SetColor("_GroundColor", k.ground);
                skybox.SetFloat("_Exposure", k.skyExposure * Mathf.Lerp(1f, 0.6f, w));
                skybox.SetFloat("_AtmosphereThickness", Mathf.Lerp(1f, 1.6f, w));
                if (skybox.HasProperty("_Tint"))
                {
                    // photo sky (a sunset): cooler and brighter by day, deep blue at night, grey in rain. 0.5 = unchanged.
                    Color neutral = new Color(0.5f, 0.5f, 0.5f);
                    Color tint = p < 1f ? Color.Lerp(new Color(0.4f, 0.48f, 0.6f), neutral, p)
                                        : Color.Lerp(neutral, new Color(0.3f, 0.32f, 0.6f), p - 1f);
                    skybox.SetColor("_Tint", Color.Lerp(tint, new Color(0.42f, 0.43f, 0.46f), w * 0.7f));
                }
            }
            RenderSettings.ambientSkyColor = Color.Lerp(k.ambientSky, k.ambientSky * 0.7f, w);
            RenderSettings.ambientEquatorColor = k.ambientEquator;
            RenderSettings.ambientGroundColor = k.ambientGround;
            RenderSettings.fogColor = Color.Lerp(k.fog, k.fog * 0.6f + grey * 0.4f, w);
            RenderSettings.fogDensity = 0.0016f + w * 0.0025f;

            // wet surfaces: darker (water fills the texture) and much smoother (reflections)
            foreach (var m in roadMaterials)
            {
                if (!m || !roadBase.TryGetValue(m, out var rb)) continue;
                m.SetFloat("_Smoothness", Mathf.Lerp(rb.smooth, WetSmoothness, w));
                m.SetColor("_BaseColor", Color.Lerp(rb.col, new Color(rb.col.r * 0.62f, rb.col.g * 0.62f, rb.col.b * 0.62f, rb.col.a), w));
            }
            foreach (var m in neonMaterials) SetEmission(m, k.neon);
            foreach (var m in windowMaterials) SetEmission(m, k.windows);
            SetEmission(lampMaterial, Mathf.Max(0.05f, k.lamps * 3f));
            if (bloom) bloom.intensity.value = k.bloom + w * 0.2f;

            if (rain)
            {
                var em = rain.emission;
                em.rateOverTime = 6000f * w;
                if (w > 0.01f && !rain.isPlaying) rain.Play();
                if (w <= 0.01f && rain.isPlaying) rain.Stop();
            }

            UpdateLamps(k.lamps);
            UpdateCarLights(k.lamps > 0.05f || w > 0.5f);
            UpdateProbe(force || Mathf.Abs(p - lastPhase) > 0.05f || Mathf.Abs(w - lastWet) > 0.1f);
            if (force || Mathf.Abs(p - lastPhase) > 0.05f) { DynamicGI.UpdateEnvironment(); }
            if (Mathf.Abs(p - lastPhase) > 0.05f || force) lastPhase = p;
            if (Mathf.Abs(w - lastWet) > 0.1f || force) lastWet = w;
        }

        /// Unlit glow materials are driven through their base colour, lit ones through emission.
        static string GlowProp(Material m) => m.shader && m.shader.name.EndsWith("Unlit") ? "_BaseColor" : "_EmissionColor";

        void SetEmission(Material m, float k)
        {
            if (m && baseEmission.TryGetValue(m, out var c))
            {
                var v = c * k;
                if (GlowProp(m) == "_BaseColor") v = Color.Lerp(c * 0.5f, v, 0.85f);   // unlit neon never goes fully dark
                v.a = 1f;
                m.SetColor(GlowProp(m), v);
            }
        }

        void UpdateLamps(float k)
        {
            lampTimer -= Time.deltaTime;
            if (lampTimer > 0f || follow == null || lampPositions == null) return;
            lampTimer = 0.2f;
            Vector3 c = follow.position;
            // pick the 8 nearest lamps (simple partial selection; ~200 lamps)
            var nearest = new List<(float d, Vector3 p)>(lampPositions.Length);
            foreach (var lp in lampPositions) nearest.Add(((lp - c).sqrMagnitude, lp));
            nearest.Sort((a, b) => a.d.CompareTo(b.d));
            for (int i = 0; i < lampPool.Count; i++)
            {
                var l = lampPool[i];
                bool on = LampLightsEnabled && k > 0.05f && i < nearest.Count;
                l.enabled = on;
                if (on) { l.transform.position = nearest[i].p + Vector3.down * 0.4f; l.intensity = k * 20f; }
            }
        }

        Light[] carLights;
        bool carLightsOn, carLightsSet;

        /// Car headlights switch on from sunset, at night and in heavy rain.
        void UpdateCarLights(bool on)
        {
            if (carLightsSet && on == carLightsOn) return;
            carLightsSet = true; carLightsOn = on;
            if (carLights == null && follow) carLights = follow.GetComponentsInChildren<Light>(true);
            if (carLights != null)
                foreach (var l in carLights) if (l) l.enabled = on;
            SetEmission(headlightMaterial, on ? 4f : 0.6f);
            SetEmission(tailLightMaterial, on ? 2.2f : 1f);
        }

        void UpdateProbe(bool changed)
        {
            if (!probe) return;
            if (follow) probe.transform.position = follow.position + Vector3.up;
            if (ProbeMode == 0) { probe.enabled = false; return; }
            probe.enabled = true;
            probeTimer -= Time.deltaTime;
            bool due = ProbeMode == 2 ? probeTimer <= 0f : changed;
            if (due) { probe.RenderProbe(); probeTimer = 0.25f; }
        }
    }
}
