using UnityEngine;

namespace NeonCoast
{
    /// Cheap sea: the ocean's swell texture drifts towards the shore, foam lines roll in and break
    /// at the sand's edge, and a thin wash slides up the beach and back. A few transform and colour
    /// changes a frame; no extra geometry, shaders or physics.
    public class OceanWaves : MonoBehaviour
    {
        public Renderer ocean;                 // the sea surface (swell texture on _BaseMap)
        public Transform[] bands;              // foam lines over the water (flat quads, x = width, y = length)
        public Transform wash;                 // thin sheet of water on the sand
        public float shoreX = -62f;            // where sand meets sea
        public float startX = -90f;            // where foam lines appear
        public float period = 9f;              // seconds for one line to roll in
        public float foamAlpha = 0.8f, washAlpha = 0.45f;

        Material oceanMat, washMat;
        Material[] bandMats;

        void Start()
        {
            if (ocean) oceanMat = ocean.material;           // own instance, leaves the asset alone
            bandMats = new Material[bands != null ? bands.Length : 0];
            for (int i = 0; i < bandMats.Length; i++) if (bands[i]) bandMats[i] = bands[i].GetComponent<Renderer>().material;
            if (wash) washMat = wash.GetComponent<Renderer>().material;
        }

        void Update()
        {
            float t = Time.time;
            if (oceanMat) oceanMat.SetTextureOffset("_BaseMap", new Vector2(-t * 0.01f, Mathf.Sin(t * 0.07f) * 0.03f));

            int n = bandMats.Length;
            float lastArrival = 1f;
            for (int i = 0; i < n; i++)
            {
                if (!bands[i]) continue;
                float p = Mathf.Repeat(t / period + i / (float)n, 1f);
                float e = 1f - (1f - p) * (1f - p);                     // rolls in fast, slows near the shore
                var pos = bands[i].position;
                pos.x = Mathf.Lerp(startX, shoreX + 1.5f, e);
                bands[i].position = pos;
                bands[i].localScale = new Vector3(Mathf.Lerp(0.8f, 5f, p * p), bands[i].localScale.y, 1f);
                float a = Mathf.Clamp01(p * 4f) * (1f - Mathf.SmoothStep(0.7f, 1f, p));
                SetAlpha(bandMats[i], a * foamAlpha);
                lastArrival = Mathf.Min(lastArrival, 1f - p);
            }

            if (wash && washMat)
            {
                // one surge up the sand per foam line
                float q = Mathf.Repeat(t / (period / Mathf.Max(1, n)) + 0.15f, 1f);
                float reach = 5.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(q * 1.25f));
                var pos = wash.position; pos.x = shoreX + reach * 0.5f; wash.position = pos;
                wash.localScale = new Vector3(Mathf.Max(0.05f, reach), wash.localScale.y, 1f);
                SetAlpha(washMat, washAlpha * (1f - q));
            }
        }

        static void SetAlpha(Material m, float a)
        {
            if (!m) return;
            var c = m.GetColor("_BaseColor"); c.a = a; m.SetColor("_BaseColor", c);
        }
    }
}
