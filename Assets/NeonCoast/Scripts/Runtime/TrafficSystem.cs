using System.Collections.Generic;
using UnityEngine;

namespace NeonCoast
{
    /// Step 8 (first slice): ambient traffic and pedestrians on the coastal loop road.
    /// Cars drive in two lanes each way (right-hand traffic), keep their distance, brake for the
    /// player, and are recycled out of sight around the player. Pedestrians walk both pavements.
    /// Everything moves kinematically along the baked road centre line: cheap enough for phones.
    public partial class TrafficSystem : MonoBehaviour
    {
        [Header("Baked by the scene builder")]
        public Vector3[] path;                  // closed loop road centre line, roughly even spacing
        public Transform player;
        public Material[] paints, clothes;
        public Material glass, tyre, head, tail, trim, skin;
        public float roadHalfWidth = 8f, walkWidth = 4f;
        public GameObject[] carTemplates;       // modelled cars (inactive); primitives are used when empty
        public GameObject[] pedTemplates;       // Blender people: Body, LegL, LegR, ArmL, ArmR children
        public Material pedPalette;             // their shared material; each person gets a copy with its own palette
        public Material templatePaint;          // the paint slot in the templates, swapped per car

        [Header("Density")]
        public int maxCars = 28, maxPeds = 44;
        public int activeCars = 20, activePeds = 30;
        public float despawnRadius = 420f;

        static readonly float[] LaneOffsets = { 2f, 6f };   // metres right of the centre line
        const float CarLength = 4.4f;

        class Agent
        {
            public Transform t;
            public float s, speed, cruise, offset, phase;
            public int dir;     // +1 along the path order, -1 against it
            public bool car, grid;
            public int axis, line, decided = -1, turnDir;   // grid streets only
            public float turnAt;
            public Rigidbody rb;
            public float crashT;                             // seconds since a crash, 0 = driving
            public float knock, recover, dodge;              // pedestrian reactions
            public Vector3 knockPos, knockVel, knockDir, recoverFrom, dodgeDir, dodgeOff;
            public Quaternion recoverRot;                    // crashed car: pose it drives back from
            public bool parked;
            public Transform legL, legR, armL, armR;         // pedestrian limbs (Blender models only)                              // grid car with nowhere to spawn yet
        }

        readonly List<Agent> cars = new List<Agent>(), peds = new List<Agent>();
        float[] cum;
        float length;
        float playerS;
        System.Random rng = new System.Random(8);

        float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        void Start()
        {
            if (path == null || path.Length < 4) { enabled = false; return; }
            cum = new float[path.Length + 1];
            for (int i = 1; i <= path.Length; i++) cum[i] = cum[i - 1] + Vector3.Distance(path[i - 1], path[i % path.Length]);
            length = cum[path.Length];
            playerS = NearestS(player ? player.position : path[0]);

            for (int i = 0; i < maxCars; i++) cars.Add(MakeCar(i));
            for (int i = 0; i < maxPeds; i++) peds.Add(MakePed(i));
            foreach (var a in cars) Respawn(a, true);
            foreach (var a in peds) Respawn(a, true);
            StartGrid();
            SetDensity(activeCars, activePeds);
        }

        /// Called by QualityPresets.
        public void SetDensity(int carsOn, int pedsOn)
        {
            activeCars = Mathf.Clamp(carsOn, 0, maxCars); activePeds = Mathf.Clamp(pedsOn, 0, maxPeds);
            for (int i = 0; i < cars.Count; i++) cars[i].t.gameObject.SetActive(i < activeCars);
            for (int i = 0; i < peds.Count; i++) peds[i].t.gameObject.SetActive(i < activePeds);
            SetGridDensity(Mathf.RoundToInt(carsOn * 0.7f), Mathf.RoundToInt(pedsOn * 0.6f));
        }

        // ---------- path helpers ----------
        float Wrap(float s) { s %= length; return s < 0 ? s + length : s; }

        void Sample(float s, out Vector3 pos, out Vector3 tangent)
        {
            s = Wrap(s);
            int lo = 0, hi = path.Length;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (cum[mid] <= s) lo = mid; else hi = mid; }
            Vector3 a = path[lo], b = path[(lo + 1) % path.Length];
            float seg = cum[lo + 1] - cum[lo];
            pos = Vector3.Lerp(a, b, seg > 0f ? (s - cum[lo]) / seg : 0f);
            tangent = (b - a).normalized;
        }

        float NearestS(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < path.Length; i++) { float d = (path[i] - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return cum[best];
        }

        // ---------- update ----------
        void Update()
        {
            if (cum == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 pp = player ? player.position : Vector3.zero;
            // track the player's place along the loop cheaply: search near the last value
            playerS = NearestNear(pp, playerS);
            TrackPlayer(pp, dt);
            DetectCrashes();

            for (int i = 0; i < activeCars; i++) UpdateCar(cars[i], dt, pp);
            for (int i = 0; i < activePeds; i++) UpdatePed(peds[i], dt, pp);
            UpdateGrid(dt, pp);
        }

        float NearestNear(Vector3 p, float s0)
        {
            float best = s0, bd = float.MaxValue;
            for (float o = -60f; o <= 60f; o += 3f)
            {
                Sample(s0 + o, out var q, out _);
                float d = (q - p).sqrMagnitude;
                if (d < bd) { bd = d; best = Wrap(s0 + o); }
            }
            if (bd > 80f * 80f) best = NearestS(p); // left the road or reset: full search
            return best;
        }

        void UpdateCar(Agent a, float dt, Vector3 pp)
        {
            if (CrashedUpdate(a, dt, pp)) return;
            // gap to the next car ahead in the same lane
            float gap = 999f;
            for (int i = 0; i < activeCars; i++)
            {
                var o = cars[i];
                if (o == a || o.crashT > 0f || o.dir != a.dir || o.offset != a.offset) continue;
                float g = Wrap((o.s - a.s) * a.dir);
                if (g < gap) gap = g;
            }
            gap -= CarLength;

            Sample(a.s, out var c, out var tan);
            Vector3 fwd = tan * a.dir, right = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 pos = c + new Vector3(tan.z, 0f, -tan.x) * a.offset;

            // brake for the player car when it is in or near our lane ahead
            Vector3 d = pp - pos;
            float along = Vector3.Dot(d, fwd), lateral = Mathf.Abs(Vector3.Dot(d, right));
            if (along > 0f && along < 30f && lateral < 2.6f) gap = Mathf.Min(gap, along - CarLength);
            gap = CrashedGap(pos, fwd, gap);
            gap = LoopSignalGap(a, gap);

            float want = Mathf.Min(a.cruise, Mathf.Max(0f, (gap - 5f) * 0.9f));
            float rate = want < a.speed ? 9f : 2.5f;
            a.speed = Mathf.MoveTowards(a.speed, want, rate * dt);
            a.s = Wrap(a.s + a.speed * dt * a.dir);

            Sample(a.s, out c, out tan);
            fwd = tan * a.dir;
            pos = c + new Vector3(tan.z, 0f, -tan.x) * a.offset;
            a.t.SetPositionAndRotation(pos, Quaternion.Slerp(a.t.rotation, Quaternion.LookRotation(fwd), 1f - Mathf.Exp(-dt * 10f)));

            if ((pos - pp).sqrMagnitude > despawnRadius * despawnRadius) Respawn(a, false);
        }

        void UpdatePed(Agent a, float dt, Vector3 pp)
        {
            if (PedKnocked(a, dt, pp)) return;
            a.s = Wrap(a.s + a.speed * dt * a.dir);
            Sample(a.s, out var c, out var tan);
            Vector3 side = new Vector3(tan.z, 0f, -tan.x);
            Vector3 pos = PedAdjust(a, c + side * a.offset + Vector3.up * 0.12f, dt, pp);
            a.phase += dt * a.speed * 4f;
            pos.y += Mathf.Abs(Mathf.Sin(a.phase)) * (a.legL ? 0.025f : 0.05f);
            a.t.SetPositionAndRotation(pos, Quaternion.LookRotation(tan * a.dir));
            Swing(a, 1f);
            if ((pos - pp).sqrMagnitude > despawnRadius * despawnRadius) Respawn(a, false);
        }

        /// Puts an agent somewhere along the loop near the player. On the first spawn anywhere in
        /// range; afterwards only out of sight range (150 to 350 m along the road).
        void Respawn(Agent a, bool initial)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                float off = initial ? Rand(-350f, 350f) : Rand(150f, 350f) * (rng.NextDouble() < 0.5 ? -1f : 1f);
                float s = Wrap(playerS + off);
                if (a.car)
                {
                    a.dir = rng.NextDouble() < 0.5 ? 1 : -1;
                    a.offset = LaneOffsets[rng.Next(LaneOffsets.Length)] * a.dir;
                    bool clear = true;
                    foreach (var o in cars)
                        if (o != a && o.dir == a.dir && o.offset == a.offset && Mathf.Abs(Wrap(o.s - s + length / 2f) - length / 2f) < 18f) { clear = false; break; }
                    if (!clear) continue;
                    a.cruise = Rand(10f, 16f); a.speed = a.cruise * 0.8f;
                }
                else
                {
                    a.dir = rng.NextDouble() < 0.5 ? 1 : -1;
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    a.offset = side * (roadHalfWidth + Rand(0.7f, walkWidth - 0.7f));
                    a.speed = Rand(1.1f, 1.7f);
                }
                Sample(s, out var c, out var tan);
                Vector3 at = c + new Vector3(tan.z, 0f, -tan.x) * a.offset;
                if (player && (at - player.position).sqrMagnitude < 30f * 30f) continue; // never on top of the player
                a.s = s;
                a.t.SetPositionAndRotation(c + new Vector3(tan.z, 0f, -tan.x) * a.offset, Quaternion.LookRotation(tan * a.dir));
                return;
            }
        }

        // ---------- visuals (built at runtime from primitives) ----------
        Agent MakeCar(int i)
        {
            if (carTemplates != null && carTemplates.Length > 0)
            {
                var tpl = carTemplates[rng.Next(carTemplates.Length)];
                var go = Instantiate(tpl, transform);
                go.name = "Traffic car " + i; go.SetActive(true);
                var paintMat = paints != null && paints.Length > 0 ? paints[rng.Next(paints.Length)] : null;
                if (paintMat)
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials;
                        for (int k = 0; k < mats.Length; k++) if (mats[k] == templatePaint) mats[k] = paintMat;
                        r.sharedMaterials = mats;
                    }
                var trb = go.AddComponent<Rigidbody>(); trb.isKinematic = true;
                var tcol = go.AddComponent<BoxCollider>(); tcol.center = new Vector3(0, 0.75f, 0); tcol.size = new Vector3(1.8f, 1.1f, 4.4f);
                return new Agent { t = go.transform, car = true, rb = trb };
            }
            var root = new GameObject("Traffic car " + i).transform; root.SetParent(transform, false);
            bool van = rng.NextDouble() < 0.18;
            float len = van ? 4.8f : CarLength, h = van ? 1.9f : 1.35f;
            var paint = paints != null && paints.Length > 0 ? paints[rng.Next(paints.Length)] : null;
            var rb = root.gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            var col = root.gameObject.AddComponent<BoxCollider>(); col.center = new Vector3(0, h / 2 + 0.15f, 0); col.size = new Vector3(1.8f, h, len);
            Part(root, new Vector3(0, 0.62f, 0), new Vector3(1.8f, 0.6f, len), paint);
            if (van) Part(root, new Vector3(0, 1.4f, -0.3f), new Vector3(1.76f, 1.0f, len - 1.2f), paint);
            else Part(root, new Vector3(0, 1.15f, -0.25f), new Vector3(1.6f, 0.5f, 2.2f), glass);
            if (!van) Part(root, new Vector3(0, 1.41f, -0.3f), new Vector3(1.56f, 0.04f, 1.9f), paint);
            Part(root, new Vector3(0, 0.38f, 0), new Vector3(1.84f, 0.16f, len + 0.06f), trim);
            foreach (int sx in new[] { -1, 1 })
            {
                Part(root, new Vector3(sx * 0.6f, 0.68f, len / 2 + 0.01f), new Vector3(0.34f, 0.12f, 0.04f), head);
                Part(root, new Vector3(sx * 0.6f, 0.72f, -len / 2 - 0.01f), new Vector3(0.4f, 0.12f, 0.04f), tail);
                foreach (float z in new[] { len * 0.32f, -len * 0.32f })
                {
                    var w = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Destroy(w.GetComponent<Collider>());
                    w.transform.SetParent(root, false);
                    w.transform.localPosition = new Vector3(sx * 0.82f, 0.33f, z);
                    w.transform.localRotation = Quaternion.Euler(0, 0, 90);
                    w.transform.localScale = new Vector3(0.64f, 0.11f, 0.64f);
                    if (tyre) w.GetComponent<Renderer>().sharedMaterial = tyre;
                }
            }
            return new Agent { t = root, car = true, rb = rb };
        }

        static readonly Color[] SkinTones = { new Color(0.96f, 0.8f, 0.68f), new Color(0.87f, 0.67f, 0.5f), new Color(0.72f, 0.52f, 0.38f),
                                              new Color(0.55f, 0.37f, 0.25f), new Color(0.38f, 0.25f, 0.17f) };
        static readonly Color[] PantsTones = { new Color(0.16f, 0.2f, 0.32f), new Color(0.85f, 0.82f, 0.74f), new Color(0.22f, 0.22f, 0.24f),
                                               new Color(0.35f, 0.45f, 0.6f), new Color(0.95f, 0.95f, 0.95f), new Color(0.55f, 0.42f, 0.3f) };
        static readonly Color[] HairTones = { new Color(0.08f, 0.06f, 0.05f), new Color(0.25f, 0.15f, 0.08f), new Color(0.75f, 0.6f, 0.35f),
                                              new Color(0.45f, 0.25f, 0.12f), new Color(0.6f, 0.6f, 0.6f) };

        Color Pick(Color[] c) => c[rng.Next(c.Length)];

        Agent MakePed(int i)
        {
            if (pedTemplates != null && pedTemplates.Length > 0 && pedPalette)
            {
                var go = Instantiate(pedTemplates[rng.Next(pedTemplates.Length)], transform);
                go.name = "Pedestrian " + i; go.SetActive(true);
                go.transform.localScale = Vector3.one * Rand(0.92f, 1.07f);
                // palette slots: 0 skin, 1 shirt, 2 pants, 3 hair, 4 shoes
                var tex = new Texture2D(8, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var shirt = clothes != null && clothes.Length > 0 && clothes[rng.Next(clothes.Length)] is Material cm && cm.HasProperty("_BaseColor")
                    ? cm.GetColor("_BaseColor") : Color.white;
                var px = new Color[8];
                px[0] = Pick(SkinTones); px[1] = shirt; px[2] = Pick(PantsTones); px[3] = Pick(HairTones);
                px[4] = rng.NextDouble() < 0.6 ? new Color(0.92f, 0.92f, 0.9f) : new Color(0.15f, 0.13f, 0.12f);
                for (int k = 5; k < 8; k++) px[k] = shirt;
                tex.SetPixels(px); tex.Apply(false, true);
                var mat = new Material(pedPalette);
                mat.SetTexture("_BaseMap", tex);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = mat;
                var a = new Agent { t = go.transform, car = false, phase = Rand(0f, 6f) };
                a.legL = go.transform.Find("LegL"); a.legR = go.transform.Find("LegR");
                a.armL = go.transform.Find("ArmL"); a.armR = go.transform.Find("ArmR");
                return a;
            }
            var root = new GameObject("Pedestrian " + i).transform; root.SetParent(transform, false);
            float hgt = Rand(0.92f, 1.08f);
            var cloth = clothes != null && clothes.Length > 0 ? clothes[rng.Next(clothes.Length)] : null;
            var body = Part(root, new Vector3(0, 0.95f * hgt, 0), new Vector3(0.42f, 0.62f * hgt, 0.28f), cloth, PrimitiveType.Capsule);
            Part(root, new Vector3(0, 1.72f * hgt, 0), new Vector3(0.22f, 0.24f, 0.22f), skin, PrimitiveType.Sphere);
            Part(root, new Vector3(0.11f, 0.38f * hgt, 0), new Vector3(0.13f, 0.38f * hgt, 0.13f), trim, PrimitiveType.Capsule);
            Part(root, new Vector3(-0.11f, 0.38f * hgt, 0), new Vector3(0.13f, 0.38f * hgt, 0.13f), trim, PrimitiveType.Capsule);
            return new Agent { t = root, car = false, phase = Rand(0f, 6f) };
        }

        /// Walk cycle: legs swing from the hip, arms swing opposite. `amount` 0 stands still.
        static void Swing(Agent a, float amount)
        {
            if (!a.legL) return;
            float s = Mathf.Sin(a.phase) * amount;
            a.legL.localRotation = Quaternion.Euler(s * 26f, 0f, 0f);
            a.legR.localRotation = Quaternion.Euler(-s * 26f, 0f, 0f);
            if (a.armL) a.armL.localRotation = Quaternion.Euler(-s * 20f, 0f, 3f);
            if (a.armR) a.armR.localRotation = Quaternion.Euler(s * 20f, 0f, -3f);
        }

        static GameObject Part(Transform parent, Vector3 pos, Vector3 scale, Material mat, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            if (mat) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
