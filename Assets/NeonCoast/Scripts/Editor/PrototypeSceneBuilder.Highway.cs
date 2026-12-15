using System.Collections.Generic;
using UnityEngine;

namespace NeonCoast.EditorTools
{
    /// The Coast Highway: a long scenic road out of the city. It leaves the loop at the north end of
    /// the x = 300 avenue, follows the beach north to a headland (about 7 km of new road), swings inland through palm
    /// country and low hills, and comes back into the city at the south end of the same avenue.
    /// Scenery is deliberately sparse (palms, lamps, roadside motels and diners, billboards, rocks,
    /// distant hills) so it stays light on phones.
    public static partial class PrototypeSceneBuilder
    {
        const float HwyW = 16f;          // same lanes as the loop
        static readonly Vector2[] HighwayPoints =
        {
            new Vector2(300, 862), new Vector2(300, 1000), new Vector2(230, 1160), new Vector2(60, 1300), new Vector2(35, 1650), new Vector2(60, 2000), new Vector2(200, 2250), new Vector2(480, 2330), new Vector2(760, 2180), new Vector2(930, 1800), new Vector2(980, 1100), new Vector2(960, 300), new Vector2(1000, -500), new Vector2(960, -1150), new Vector2(820, -1550), new Vector2(580, -1700), new Vector2(380, -1550), new Vector2(305, -1200), new Vector2(300, -1000), new Vector2(300, -862),
        };

        static Sample[] hwy;

        public static Vector3[] HighwayPath()
        {
            var p = new Vector3[hwy.Length];
            for (int i = 0; i < hwy.Length; i++) p[i] = hwy[i].p;
            return p;
        }

        /// Samples the open highway spline every ~8 m (call after BuildRoadSamples).
        static void BuildHighwaySamples()
        {
            var ctrl = new List<Vector3>();
            foreach (var v in HighwayPoints) ctrl.Add(new Vector3(v.x, 0, v.y));
            int n = ctrl.Count;
            var pts = new List<Vector3>();
            for (int s = 0; s < n - 1; s++)
                for (int k = 0; k < 40; k++)
                {
                    float t = k / 40f;
                    pts.Add(CatmullRom(ctrl[Mathf.Max(0, s - 1)], ctrl[s], ctrl[s + 1], ctrl[Mathf.Min(n - 1, s + 2)], t));
                }
            pts.Add(ctrl[n - 1]);
            var outp = new List<Sample>();
            float total = 0f, next = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) total += Vector3.Distance(pts[i], pts[i - 1]);
                if (total >= next || i == pts.Count - 1) { outp.Add(new Sample { p = pts[i], d = total }); next = total + 8f; }
            }
            hwy = outp.ToArray();
            for (int i = 0; i < hwy.Length; i++)
            {
                var t = (hwy[Mathf.Min(hwy.Length - 1, i + 1)].p - hwy[Mathf.Max(0, i - 1)].p).normalized;
                hwy[i].t = t; hwy[i].n = new Vector3(t.z, 0, -t.x);
            }
            // keep buildings around the city off the highway corridor
            foreach (var s in hwy)
                if (s.p.z > 700f && s.p.z < 1500f || s.p.z < -700f && s.p.z > -1500f) occupied.Add((s.p, 24f));
        }

        static Mesh HwyRibbon(string name, float o0, float o1, float y, float uvScale = 16f)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i < hwy.Length; i++)
            {
                var s = hwy[i];
                v.Add(s.p + s.n * o0 + Vector3.up * y); v.Add(s.p + s.n * o1 + Vector3.up * y);
                uv.Add(new Vector2(0, s.d / uvScale)); uv.Add(new Vector2(1, s.d / uvScale));
                if (i < hwy.Length - 1) { int k = i * 2; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            return SaveMesh(m, name);
        }

        static bool NearLoop(Vector3 p, float r) => DistToRoad(p) < r;

        static void BuildHighway(Mats m)
        {
            var road = new GameObject("Coast Highway").transform; road.SetParent(staticRoot, false);
            // road surface sits a hair above the loop so the joins at the avenue ends don't flicker
            MeshObject("Highway road", HwyRibbon("HighwayRoad", -HwyW / 2, HwyW / 2, 0.036f), m.road, road);
            MeshObject("Highway shoulder L", HwyRibbon("HighwayShoulderL", -HwyW / 2 - 3f, -HwyW / 2, 0.02f), m.walk, road);
            MeshObject("Highway shoulder R", HwyRibbon("HighwayShoulderR", HwyW / 2, HwyW / 2 + 3f, 0.02f), m.walk, road);
            // where the highway crosses the loop pavement, cover it like the grid junctions do
            foreach (var end in new[] { hwy[0], hwy[hwy.Length - 1] })
            {
                Vector3 dir = end.p.z > 0 ? Vector3.forward : Vector3.back;
                Quad("Junction", road, end.p - dir * 2f, end.p + dir * (LoopClear + 2f), HwyW, 0.125f, m.junction, 0f);
            }

            var scen = new GameObject("Highway").transform; scen.SetParent(staticRoot, false);   // chunked
            string[] roadside = { "Buildings/Motel", "Buildings/StreamlineHotel" };
            string[] words = { "MOTEL", "DINER", "SURF_SHOP", "SUNSET", "RADIO", "SEABREEZE", "CAFE", "PALM_COURT" };
            int lampSide = 1; float nextLamp = 0f, nextPalm = 0f, nextStop = 400f, nextBoard = 250f, nextRock = 0f;
            foreach (var s in hwy)
            {
                if (NearLoop(s.p, 60f)) continue;   // the city end is already dressed
                bool coast = s.p.x < 140f;          // the beach-side stretch

                // lamps every ~70 m, alternating sides
                if (s.d >= nextLamp)
                {
                    nextLamp = s.d + 70f; lampSide = -lampSide;
                    var bp = s.p + s.n * lampSide * (HwyW / 2 + 1.5f);
                    if (bp.x > -10f) StreetLight(m, scen, bp, -s.n * lampSide);
                }
                // palms: dense on the coast, scattered inland
                if (s.d >= nextPalm)
                {
                    nextPalm = s.d + (coast ? R(14f, 22f) : R(30f, 60f));
                    int side = rng.NextDouble() < 0.5 ? -1 : 1;
                    var pp = s.p + s.n * side * (HwyW / 2 + R(5f, 14f));
                    if (pp.x > -8f && Free(pp, 2f)) Palm(scen, m, pp);
                }
                // roadside stops: a motel or diner with a sign, every ~0.7-1.2 km, on the land side
                if (s.d >= nextStop)
                {
                    nextStop = s.d + R(700f, 1200f);
                    int side = coast ? (s.n.x > 0 ? 1 : -1) : (rng.NextDouble() < 0.5 ? -1 : 1);
                    float w = R(28f, 40f), dp = R(18f, 24f);
                    var c = s.p + s.n * side * (HwyW / 2 + 10f + dp / 2f);
                    if (Free(c, 20f) && c.x > 10f)
                    {
                        occupied.Add((c, 20f));
                        float yaw = Mathf.Atan2(s.t.x, s.t.z) * Mathf.Rad2Deg;
                        MakeBuilding(scen, m, c, yaw, w, dp, R(8f, 14f), "ocean", -side);
                    }
                }
                // billboards with neon words on tall posts
                if (s.d >= nextBoard)
                {
                    nextBoard = s.d + R(500f, 900f);
                    int side = coast ? (s.n.x > 0 ? 1 : -1) : (rng.NextDouble() < 0.5 ? -1 : 1);
                    var c = s.p + s.n * side * (HwyW / 2 + 9f);
                    if (Free(c, 6f) && c.x > 0f) { occupied.Add((c, 6f)); Billboard(m, scen, c, -s.n * side, Pick(words)); }
                }
                // rocks on the headland and along the far coast
                if (coast && s.p.z > 1500f && s.d >= nextRock)
                {
                    nextRock = s.d + R(25f, 45f);
                    var c = new Vector3(R(-60f, -20f), 0f, s.p.z + R(-10f, 10f));
                    var rk = Cube("Rock", scen, c + Vector3.up * R(0.5f, 2f), new Vector3(R(4, 10), R(3, 7), R(4, 10)), m.stone, false);
                    rk.transform.localRotation = Quaternion.Euler(R(-15, 15), R(0, 360), R(-15, 15));
                }
            }

            // low hills on the inland horizon (silhouettes for sunsets; no collision)
            var hills = new GameObject("Hills").transform; hills.SetParent(staticRoot, false);
            for (int i = 0; i < 26; i++)
            {
                var c = new Vector3(R(1500f, 2100f), 0f, R(-2800f, 2800f));
                var h = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(h.GetComponent<Collider>());
                h.name = "Hill"; h.transform.SetParent(hills, false);
                h.transform.localPosition = c + Vector3.down * R(30f, 60f);
                h.transform.localScale = new Vector3(R(260f, 520f), R(140f, 260f), R(260f, 520f));
                h.GetComponent<Renderer>().sharedMaterial = m.frond;
            }
        }

        static void Billboard(Mats m, Transform parent, Vector3 pos, Vector3 face, string word)
        {
            var t = new GameObject("Billboard").transform; t.SetParent(parent, false);
            t.position = pos; t.rotation = Quaternion.LookRotation(face);
            Cube("Post", t, new Vector3(-2.5f, 3.5f, 0), new Vector3(0.4f, 7f, 0.4f), m.pole, true);
            Cube("Post", t, new Vector3(2.5f, 3.5f, 0), new Vector3(0.4f, 7f, 0.4f), m.pole, true);
            var sign = Kit("Signs/Sign_" + word, Vector3.forward);
            if (sign != null)
            {
                float sc = Mathf.Clamp(9f / Mathf.Max(0.1f, sign.bounds.size.x), 0.3f, 3f);
                Material a = Pick(m.neon), b = Pick(m.neon);
                PlaceKit(sign, t, "Neon sign", new Vector3(0, 7f, 0.3f), Quaternion.identity, Vector3.one * sc,
                         slot => KitMat(m, slot, m.billboard, m.trim[0], a, b, m.awning[0]), false);
            }
            else Cube("Board", t, new Vector3(0, 8.5f, 0), new Vector3(9f, 3f, 0.3f), m.billboard, false);
        }
    }
}
