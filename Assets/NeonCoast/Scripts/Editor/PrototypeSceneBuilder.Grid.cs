using System.Collections.Generic;
using UnityEngine;

namespace NeonCoast.EditorTools
{
    /// Step 5 world blockout: a street grid inside the coastal loop that forms the three MVP
    /// districts (oceanfront strip, neon district to the north, downtown to the south-east),
    /// with pavement blocks, buildings, palms and street lights, grouped into streaming chunks.
    public static partial class PrototypeSceneBuilder
    {
        // Street centre lines. The loop road (with its pavement) closes the grid at x = 0 and x = 600.
        static readonly float[] StreetX = { 150f, 300f, 450f };
        static readonly float[] StreetXWidth = { 12f, 12f, 20f };   // x = 450 is the downtown avenue
        static readonly float[] StreetZ = { -600f, -450f, -300f, -150f, 0f, 150f, 300f, 450f, 600f };
        static readonly float[] StreetZWidth = { 12f, 12f, 12f, 12f, 14f, 12f, 14f, 12f, 12f };
        const float LoopClear = 12.2f;    // loop road half width + its pavement
        const float Pavement = 4f;        // pavement band around each block before buildings
        const float ChunkSize = 200f;
        static readonly Vector3 CarParkCentre = new Vector3(525f, 0f, -225f);

        static readonly List<Transform> chunkRoots = new List<Transform>();
        static Transform gridRoot;

        /// True where a grid street meets the loop, so loop-side props don't block the entrance.
        static bool NearGridStreet(Vector3 p)
        {
            for (int j = 0; j < StreetZ.Length; j++)
                if (Mathf.Abs(p.z - StreetZ[j]) < StreetZWidth[j] * 0.5f + 2.5f && (p.x < 30f || p.x > 570f)) return true;
            for (int i = 0; i < StreetX.Length; i++)
                if (Mathf.Abs(p.x - StreetX[i]) < StreetXWidth[i] * 0.5f + 2.5f && Mathf.Abs(p.z) > 650f) return true;
            return false;
        }

        static bool InsideLoop(Vector3 p)
        {
            bool inside = false;
            for (int i = 0, j = Samples - 1; i < Samples; j = i++)
            {
                Vector3 a = road[i].p, b = road[j].p;
                if ((a.z > p.z) != (b.z > p.z) && p.x < (b.x - a.x) * (p.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            }
            return inside;
        }

        /// z where the loop crosses x (north or south side).
        static float LoopZAt(float x, bool north)
        {
            float best = north ? float.MinValue : float.MaxValue;
            foreach (var s in road)
                if (Mathf.Abs(s.p.x - x) < 4f) best = north ? Mathf.Max(best, s.p.z) : Mathf.Min(best, s.p.z);
            return best;
        }

        static GameObject Quad(string name, Transform parent, Vector3 a, Vector3 b, float width, float y, Material mat, float vScale = 16f)
        {
            Vector3 d = (b - a); d.y = 0; float len = d.magnitude; d /= len;
            Vector3 r = new Vector3(d.z, 0, -d.x) * (width * 0.5f);
            var m = new Mesh();
            m.vertices = new[] { a - r + Vector3.up * y, a + r + Vector3.up * y, b - r + Vector3.up * y, b + r + Vector3.up * y };
            float v = vScale > 0 ? len / vScale : 1f;
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, v), new Vector2(1, v) };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static void BuildGrid(Mats m)
        {
            gridRoot = new GameObject("Street grid").transform; gridRoot.SetParent(staticRoot, false);
            var streets = new GameObject("Streets").transform; streets.SetParent(gridRoot, false);
            var blocks = new GameObject("Blocks").transform; blocks.SetParent(gridRoot, false);

            // ---- north-south streets, split at every crossing ----
            for (int i = 0; i < StreetX.Length; i++)
            {
                float x = StreetX[i], w = StreetXWidth[i];
                float zs = LoopZAt(x, false), zn = LoopZAt(x, true);
                var stops = new List<float> { zs };
                stops.AddRange(StreetZ);
                stops.Add(zn);
                for (int k = 0; k < stops.Count - 1; k++)
                {
                    float z0 = stops[k] + (k == 0 ? 0f : StreetZWidth[k - 1] * 0.5f);
                    float z1 = stops[k + 1] - (k + 1 == stops.Count - 1 ? 0f : StreetZWidth[k] * 0.5f);
                    Quad("Street", streets, new Vector3(x, 0, z0), new Vector3(x, 0, z1), w, 0.035f, m.road);
                }
                // junctions where it meets the loop (cover the loop pavement)
                Quad("Junction", streets, new Vector3(x, 0, zs - 1f), new Vector3(x, 0, zs + LoopClear + 1f), w, 0.125f, m.junction, 0f);
                Quad("Junction", streets, new Vector3(x, 0, zn - LoopClear - 1f), new Vector3(x, 0, zn + 1f), w, 0.125f, m.junction, 0f);
            }
            // ---- east-west streets ----
            var xs = new List<float> { 0f }; xs.AddRange(StreetX); xs.Add(600f);
            for (int j = 0; j < StreetZ.Length; j++)
            {
                float z = StreetZ[j], w = StreetZWidth[j];
                for (int k = 0; k < xs.Count - 1; k++)
                {
                    float x0 = xs[k] + (k == 0 ? 0f : StreetXWidth[k - 1] * 0.5f);
                    float x1 = xs[k + 1] - (k + 1 == xs.Count - 1 ? 0f : StreetXWidth[k] * 0.5f);
                    Quad("Street", streets, new Vector3(x0, 0, z), new Vector3(x1, 0, z), w, 0.04f, m.road);
                }
                Quad("Junction", streets, new Vector3(-1f, 0, z), new Vector3(LoopClear + 1f, 0, z), w, 0.125f, m.junction, 0f);
                Quad("Junction", streets, new Vector3(600f - LoopClear - 1f, 0, z), new Vector3(601f, 0, z), w, 0.125f, m.junction, 0f);
            }
            // ---- crossings ----
            for (int i = 0; i < StreetX.Length; i++)
                for (int j = 0; j < StreetZ.Length; j++)
                {
                    float size = Mathf.Max(StreetXWidth[i], StreetZWidth[j]);
                    Quad("Crossing", streets, new Vector3(StreetX[i], 0, StreetZ[j] - size * 0.5f), new Vector3(StreetX[i], 0, StreetZ[j] + size * 0.5f), size, 0.045f, m.junction, 0f);
                }

            // ---- blocks ----
            var xLines = new List<(float c, float half)> { (0f, LoopClear) };
            for (int i = 0; i < StreetX.Length; i++) xLines.Add((StreetX[i], StreetXWidth[i] * 0.5f));
            xLines.Add((600f, LoopClear));
            var zLines = new List<(float c, float half)> { (-900f, 0f) };
            for (int j = 0; j < StreetZ.Length; j++) zLines.Add((StreetZ[j], StreetZWidth[j] * 0.5f));
            zLines.Add((900f, 0f));

            for (int i = 0; i < xLines.Count - 1; i++)
                for (int j = 0; j < zLines.Count - 1; j++)
                {
                    float x0 = xLines[i].c + xLines[i].half, x1 = xLines[i + 1].c - xLines[i + 1].half;
                    float z0 = zLines[j].c + zLines[j].half, z1 = zLines[j + 1].c - zLines[j + 1].half;
                    // outer rows end at the curved loop: trim until the edge is clear of it
                    if (j == 0) z0 = TrimToLoop(x0, x1, z0, +5f);
                    if (j == zLines.Count - 2) z1 = TrimToLoop(x0, x1, z1, -5f);
                    if (x1 - x0 < 30f || z1 - z0 < 30f) continue;
                    BuildBlock(m, blocks, new Rect(x0, z0, x1 - x0, z1 - z0));
                }
        }

        /// Step 8: grid street extents for TrafficSystem, plus a signal post at every crossing.
        static void BakeGridTraffic(Mats m, TrafficSystem traffic)
        {
            int nx = StreetX.Length, nz = StreetZ.Length;
            traffic.gridX = (float[])StreetX.Clone(); traffic.gridXWidth = (float[])StreetXWidth.Clone();
            traffic.gridXMin = new float[nx]; traffic.gridXMax = new float[nx];
            for (int i = 0; i < nx; i++) { traffic.gridXMin[i] = LoopZAt(StreetX[i], false) + LoopClear; traffic.gridXMax[i] = LoopZAt(StreetX[i], true) - LoopClear; }
            traffic.gridZ = (float[])StreetZ.Clone(); traffic.gridZWidth = (float[])StreetZWidth.Clone();
            traffic.gridZMin = new float[nz]; traffic.gridZMax = new float[nz];
            for (int j = 0; j < nz; j++) { traffic.gridZMin[j] = LoopClear; traffic.gridZMax[j] = 600f - LoopClear; }
            traffic.signalRed = m.sigRed; traffic.signalAmber = m.sigAmber; traffic.signalGreen = m.sigGreen;

            var root = new GameObject("Traffic signals").transform; root.SetParent(gridRoot ? gridRoot : staticRoot, false);
            var ns = new List<Renderer>(); var ew = new List<Renderer>();
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float hx = StreetXWidth[i] * 0.5f, hz = StreetZWidth[j] * 0.5f;
                    // two poles on opposite corners, each with two mast arms reaching over the far-side lanes:
                    // the NE pole faces northbound and eastbound traffic, the SW pole southbound and westbound
                    foreach (int c in new[] { 1, -1 })
                    {
                        var basePos = new Vector3(StreetX[i] + c * (hx + 0.9f), 0f, StreetZ[j] + c * (hz + 0.9f));
                        var post = SignalPole(root, m, basePos);
                        // over the lane heading +c along z (north for c = 1): x = street + c * lane
                        SignalArm(post, m, new Vector3(StreetX[i] + c * 2.6f, 0f, basePos.z), new Vector3(0f, 0f, -c), ns);
                        // over the lane heading +c along x (east for c = 1): z = street - c * lane
                        SignalArm(post, m, new Vector3(basePos.x, 0f, StreetZ[j] - c * 2.6f), new Vector3(-c, 0f, 0f), ew);
                    }
                }

            // loop junctions: where each grid street meets the loop, loop traffic gets its own signals.
            // Loop traffic there moves across the street's axis, so it shares the other axis's phase.
            var loopPos = new List<Vector3>(); var loopAxis = new List<int>(); var loopHalf = new List<float>();
            for (int i = 0; i < nx; i++)
                foreach (bool north in new[] { true, false })
                { loopPos.Add(new Vector3(StreetX[i], 0f, LoopZAt(StreetX[i], north))); loopAxis.Add(1); loopHalf.Add(Mathf.Approximately(StreetX[i], 300f) ? HwyW * 0.5f + 0.5f : StreetXWidth[i] * 0.5f); }   // x = 300 also carries the highway
            for (int j = 0; j < nz; j++)
                foreach (float lx in new[] { LoopXAt(StreetZ[j], false), LoopXAt(StreetZ[j], true) })
                { loopPos.Add(new Vector3(lx, 0f, StreetZ[j])); loopAxis.Add(0); loopHalf.Add(StreetZWidth[j] * 0.5f); }
            for (int k = 0; k < loopPos.Count; k++)
            {
                int si = NearestSample(loopPos[k]);
                Vector3 c = road[si].p, t = road[si].t, n = road[si].n;
                foreach (int d in new[] { 1, -1 })
                {
                    Vector3 fwd = t * d, right = n * d;
                    // far side of the junction, right of the traffic it controls, arm over the two lanes
                    var basePos = c + fwd * (loopHalf[k] + 1.5f) + right * (RoadW * 0.5f + 0.9f);
                    var post = SignalPole(root, m, basePos);
                    SignalArm(post, m, c + fwd * (loopHalf[k] + 1.5f) + right * 4f, -fwd, loopAxis[k] == 1 ? ew : ns);
                }
            }
            traffic.loopSignalPos = loopPos.ToArray(); traffic.loopSignalAxis = loopAxis.ToArray(); traffic.loopSignalHalf = loopHalf.ToArray();
            traffic.signalOff = m.sigOff;
            traffic.signalNS = ns.ToArray(); traffic.signalEW = ew.ToArray();
        }

        static float LoopXAt(float z, bool east)
        {
            float best = east ? float.MinValue : float.MaxValue;
            foreach (var sm in road)
                if (Mathf.Abs(sm.p.z - z) < 4f && Mathf.Abs(sm.p.z) < 700f) best = east ? Mathf.Max(best, sm.p.x) : Mathf.Min(best, sm.p.x);
            return best;
        }

        static int NearestSample(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < Samples; i++) { float d = (road[i].p - p).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return best;
        }

        /// A 6.4 m signal pole with a base, at `pos` (world, on the ground).
        static Transform SignalPole(Transform root, Mats m, Vector3 pos)
        {
            var post = new GameObject("Signal pole").transform; post.SetParent(root, false);
            post.position = pos;
            Cube("Pole", post, new Vector3(0, 3.2f, 0), new Vector3(0.22f, 6.4f, 0.22f), m.pole, true);
            Cube("Base", post, new Vector3(0, 0.25f, 0), new Vector3(0.45f, 0.5f, 0.45f), m.pole, false);
            return post;
        }

        /// A horizontal mast arm from the pole top to above `over` (world), with a three-light head there
        /// facing `face` (towards the traffic it controls). Adds the head's red, amber and green lenses to `lenses`.
        static void SignalArm(Transform post, Mats m, Vector3 over, Vector3 face, List<Renderer> lenses)
        {
            Vector3 top = post.position + Vector3.up * 6.1f;
            Vector3 end = new Vector3(over.x, top.y, over.z);
            Vector3 d = end - top; float len = d.magnitude;
            if (len > 0.5f)
            {
                var arm = Cube("Mast arm", post, post.InverseTransformPoint((top + end) * 0.5f), new Vector3(0.14f, 0.14f, len), m.pole, false);
                arm.transform.rotation = Quaternion.LookRotation(d / len);
            }
            var head = new GameObject("Signal head").transform; head.SetParent(post, false);
            head.position = end + Vector3.down * 0.85f;
            head.rotation = Quaternion.LookRotation(face);
            Cube("Hanger", head, new Vector3(0, 0.7f, 0), new Vector3(0.06f, 0.3f, 0.06f), m.pole, false);
            Cube("Housing", head, Vector3.zero, new Vector3(0.42f, 1.15f, 0.3f), m.darkTrim, false);
            Cube("Backplate", head, new Vector3(0, 0, -0.17f), new Vector3(0.72f, 1.42f, 0.03f), m.darkTrim, false);
            float[] ys = { 0.36f, 0f, -0.36f };
            foreach (float y in ys)
            {
                lenses.Add(Cube("Lens", head, new Vector3(0, y, 0.16f), new Vector3(0.25f, 0.25f, 0.03f), m.sigOff, false).GetComponent<Renderer>());
                Cube("Visor", head, new Vector3(0, y + 0.15f, 0.26f), new Vector3(0.3f, 0.03f, 0.2f), m.darkTrim, false);
            }
        }

        static float TrimToLoop(float x0, float x1, float z, float step)
        {
            for (int guard = 0; guard < 80; guard++)
            {
                bool clear = true;
                for (int k = 0; k <= 6 && clear; k++)
                {
                    var p = new Vector3(Mathf.Lerp(x0, x1, k / 6f), 0, z);
                    if (DistToRoad(p) < LoopClear + 0.5f || !InsideLoop(p)) clear = false;
                }
                if (clear) return z;
                z += step;
            }
            return z;
        }

        static void BuildBlock(Mats m, Transform parent, Rect r)
        {
            var centre = new Vector3(r.center.x, 0, r.center.y);
            string zone = Zone(centre);
            var block = new GameObject($"Block {zone}").transform; block.SetParent(parent, false);
            block.position = centre;
            WorldUV(Cube("Pavement", block, new Vector3(0, -0.38f, 0), new Vector3(r.width, 1f, r.height), m.slab, true));

            // street lights and palms around the edge, facing the street
            float perimeterStep = 36f;
            var edges = new[]
            {
                (a: new Vector2(r.xMin, r.yMin), b: new Vector2(r.xMax, r.yMin), outN: new Vector2(0, -1)),
                (a: new Vector2(r.xMax, r.yMin), b: new Vector2(r.xMax, r.yMax), outN: new Vector2(1, 0)),
                (a: new Vector2(r.xMax, r.yMax), b: new Vector2(r.xMin, r.yMax), outN: new Vector2(0, 1)),
                (a: new Vector2(r.xMin, r.yMax), b: new Vector2(r.xMin, r.yMin), outN: new Vector2(-1, 0)),
            };
            int n = 0;
            foreach (var e in edges)
            {
                float len = Vector2.Distance(e.a, e.b);
                for (float d = 10f; d < len - 8f; d += perimeterStep, n++)
                {
                    var p2 = Vector2.Lerp(e.a, e.b, d / len) - e.outN * 1.2f;
                    var p = new Vector3(p2.x, 0.12f, p2.y);
                    if (n % 2 == 0) StreetLight(m, block, p, new Vector3(e.outN.x, 0, e.outN.y));
                    else if (zone != "downtown" || n % 4 == 1) Palm(block, m, p - new Vector3(e.outN.x, 0, e.outN.y) * 0.8f - block.position);
                    // street furniture between them
                    if (d + perimeterStep * 0.5f < len - 8f && rng.NextDouble() < 0.7)
                    {
                        var q2 = Vector2.Lerp(e.a, e.b, (d + perimeterStep * 0.5f) / len) - e.outN * 1.6f;
                        var toRoad = new Vector3(e.outN.x, 0, e.outN.y);
                        string prop = Pick(zone == "downtown" ? new[] { "Bench", "Bin", "Hydrant", "PhoneBooth" } : new[] { "Bench", "Bench", "Bin", "PhoneBooth", "Hydrant" });
                        var kp = Kit("Props/" + prop, Vector3.forward);
                        if (kp != null)
                        {
                            var accent = m.trim[1 + rng.Next(m.trim.Length - 1)];
                            // benches face the pavement (back to the road), booths face the pavement too
                            var facing = Quaternion.LookRotation(prop == "Hydrant" ? toRoad : -toRoad);
                            PlaceKit(kp, block, prop, new Vector3(q2.x, 0.12f, q2.y) - block.position, facing, Vector3.one,
                                     slot => KitMat(m, slot, m.pole, accent, m.neon[0], m.neon[0], m.awning[0]), prop == "PhoneBooth");
                        }
                    }
                }
            }

            // keep the car park block free
            if (r.Contains(new Vector2(CarParkCentre.x, CarParkCentre.z))) return;

            // lots: columns along x, one or two rows along z
            var inner = new Rect(r.x + Pavement, r.y + Pavement, r.width - 2 * Pavement, r.height - 2 * Pavement);
            float lotTarget = zone == "downtown" ? 42f : zone == "neon" ? 30f : 34f;
            int cols = Mathf.Max(1, Mathf.RoundToInt(inner.width / lotTarget));
            int rows = inner.height > 70f ? Mathf.Max(2, Mathf.RoundToInt(inner.height / (lotTarget * 1.3f))) : 1;
            float lw = inner.width / cols, lh = inner.height / rows;
            for (int cx = 0; cx < cols; cx++)
                for (int rz = 0; rz < rows; rz++)
                {
                    // middle lots of a deep block become courtyards
                    bool edgeLot = cx == 0 || cx == cols - 1 || rz == 0 || rz == rows - 1;
                    if (!edgeLot) continue;
                    var lot = new Rect(inner.x + cx * lw, inner.y + rz * lh, lw, lh);
                    float gap = R(1.5f, 4f);
                    float sx = Mathf.Max(8f, lot.width - gap * 2f) * R(0.8f, 1f);
                    float sz = Mathf.Max(8f, lot.height - gap * 2f) * R(0.8f, 1f);
                    var c = new Vector3(lot.center.x, 0, lot.center.y);

                    // face the nearest street edge
                    float dW = c.x - r.xMin, dE = r.xMax - c.x, dS = c.z - r.yMin, dN = r.yMax - c.z;
                    float min = Mathf.Min(Mathf.Min(dW, dE), Mathf.Min(dS, dN));
                    float h = zone == "downtown" ? (R(0f, 1f) < 0.7f ? R(40, 130) : R(14, 30)) : zone == "neon" ? R(12, 34) : R(10, 24);
                    if (min == dW || min == dE)
                        MakeBuilding(block, m, c - block.position, 0f, sz, sx, h, zone, min == dE ? 1 : -1);          // local x = world x
                    else
                        MakeBuilding(block, m, c - block.position, 90f, sx, sz, h, zone, min == dS ? 1 : -1);         // local x = world -z
                }
        }

        static void StreetLight(Mats m, Transform parent, Vector3 worldPos, Vector3 towardRoad)
        {
            var t = new GameObject("Street light").transform; t.SetParent(parent, true);
            t.position = worldPos;
            t.rotation = Quaternion.LookRotation(towardRoad);
            var kl = Kit("Props/DecoLamp", Vector3.forward);
            if (kl != null)
            {
                PlaceKit(kl, t, "Deco lamp", Vector3.zero, Quaternion.identity, Vector3.one,
                         slot => slot == "WindowLit" ? m.lamp : KitMat(m, slot, m.pole, m.trim[0], m.neon[0], m.neon[0], m.awning[0]), false);
                var bc = t.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 3.5f, 0); bc.size = new Vector3(0.4f, 7f, 0.4f);
                lamps.Add(t.TransformPoint(new Vector3(0, 6.3f, 2.2f)));
                return;
            }
            Cube("Pole", t, new Vector3(0, 3.5f, 0), new Vector3(0.18f, 7f, 0.18f), m.pole, true);
            Cube("Arm", t, new Vector3(0, 7f, 1.2f), new Vector3(0.12f, 0.12f, 2.4f), m.pole, false);
            Cube("Lamp", t, new Vector3(0, 6.85f, 2.3f), new Vector3(0.5f, 0.18f, 0.8f), m.lamp, false);
            lamps.Add(t.TransformPoint(new Vector3(0, 6.7f, 2.3f)));
        }

        /// Groups the movable city pieces into ChunkSize x ChunkSize tiles that ChunkStreamer
        /// switches on and off around the camera. Ground, sea, beach and the loop road stay always on.
        static void Chunkify()
        {
            chunkRoots.Clear();
            var chunks = new Dictionary<Vector2Int, Transform>();
            var chunkParent = new GameObject("Chunks").transform; chunkParent.SetParent(staticRoot, false);
            var movable = new List<Transform>();
            foreach (var name in new[] { "Buildings", "Palms", "Street lights", "Highway" })
            {
                var c = staticRoot.Find(name);
                if (c) foreach (Transform t in c) movable.Add(t);
            }
            var grid = staticRoot.Find("Street grid");
            if (grid)
                foreach (Transform group in grid)
                    foreach (Transform t in group) movable.Add(t);

            foreach (var t in movable)
            {
                var r = t.GetComponentInChildren<Renderer>();
                Vector3 p = r ? r.bounds.center : t.position;
                var key = new Vector2Int(Mathf.FloorToInt(p.x / ChunkSize), Mathf.FloorToInt(p.z / ChunkSize));
                if (!chunks.TryGetValue(key, out var root))
                {
                    root = new GameObject($"Chunk {key.x},{key.y}").transform;
                    root.SetParent(chunkParent, false);
                    root.position = new Vector3((key.x + 0.5f) * ChunkSize, 0, (key.y + 0.5f) * ChunkSize);
                    chunks[key] = root; chunkRoots.Add(root);
                }
                t.SetParent(root, true);
            }
        }
    }
}
