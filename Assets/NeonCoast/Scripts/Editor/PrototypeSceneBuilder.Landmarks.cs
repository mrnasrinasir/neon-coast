using UnityEngine;
using UnityEditor;

namespace NeonCoast.EditorTools
{
    /// Step 10: landmarks to discover. The pier wheel and car park already exist; this adds four
    /// original ones out on the Coast Highway and bakes the list for LandmarkTracker.
    public static partial class PrototypeSceneBuilder
    {
        static readonly (string name, Vector3 pos, float radius)[] LandmarkList =
        {
            ("Pier Wheel", new Vector3(-50, 0, 700), 80f),
            ("Coral Car Park", new Vector3(525, 0, -225), 60f),
            ("Neon Coast Arch", new Vector3(300, 0, 950), 45f),
            ("Headland Lighthouse", new Vector3(-30, 0, 2230), 130f),
            ("Sunset Drive-In", new Vector3(1110, 0, 650), 150f),
            ("Palm Country Water Tower", new Vector3(1080, 0, -1300), 110f),
        };

        static Material Paint(string name, string hex)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", ColorFromHex(hex)); mat.SetFloat("_Smoothness", 0.3f);
            AssetDatabase.CreateAsset(mat, $"{Gen}/Materials/{name}.mat");
            return mat;
        }

        static void SignOn(Mats m, Transform parent, string word, Vector3 pos, float width, Material a, Material b)
        {
            var sign = Kit("Signs/Sign_" + word, Vector3.forward);
            if (sign == null) return;
            float sc = Mathf.Clamp(width / Mathf.Max(0.1f, sign.bounds.size.x), 0.3f, 4f);
            PlaceKit(sign, parent, "Neon sign " + word, pos, Quaternion.identity, Vector3.one * sc,
                     slot => KitMat(m, slot, m.billboard, m.trim[0], a, b, m.awning[0]), false);
        }

        /// Builds the new landmarks; call before the grid and highway so their scenery keeps clear.
        static void BuildMoreLandmarks(Mats m)
        {
            var root = new GameObject("Landmarks").transform; root.SetParent(staticRoot, false);
            var red = Paint("LighthouseRed", "#e2574c");
            var coral = Paint("WaterTowerCoral", "#f08a76");
            var screen = Paint("DriveInScreen", "#f4efe6");

            // Neon Coast Arch: a welcome gateway over the highway's north exit
            {
                var t = new GameObject("Landmark: Neon Coast arch").transform; t.SetParent(root, false);
                t.localPosition = new Vector3(300, 0, 950);
                occupied.Add((t.position, 16f));
                foreach (int s in new[] { -1, 1 })
                {
                    Cube("Pylon", t, new Vector3(s * 11.5f, 5f, 0), new Vector3(1.6f, 10f, 1.6f), m.trim[1], true);
                    Cube("PylonCap", t, new Vector3(s * 11.5f, 10.4f, 0), new Vector3(2.2f, 0.8f, 2.2f), m.trim[0], false);
                }
                Cube("Beam", t, new Vector3(0, 10.4f, 0), new Vector3(24.6f, 1.2f, 1.2f), m.trim[0], false);
                SignOn(m, t, "NEON_COAST", new Vector3(0, 11f, 0.7f), 18f, m.neon[1], m.neon[0]);
                var back = new GameObject("back").transform; back.SetParent(t, false); back.localRotation = Quaternion.Euler(0, 180, 0);
                SignOn(m, back, "NEON_COAST", new Vector3(0, 11f, 0.7f), 18f, m.neon[0], m.neon[1]);
            }

            // Headland Lighthouse: striped tower with a glowing lantern and a slow sweeping lamp
            {
                var t = new GameObject("Landmark: lighthouse").transform; t.SetParent(root, false);
                t.localPosition = new Vector3(-30, 0, 2230);
                occupied.Add((t.position, 14f));
                Cyl("Base", t, new Vector3(0, 1f, 0), new Vector3(12f, 1f, 12f), m.stone);
                for (int i = 0; i < 6; i++)
                    Cyl("Band", t, new Vector3(0, 3f + i * 4f + 2f, 0), new Vector3(6.4f - i * 0.4f, 2f, 6.4f - i * 0.4f), i % 2 == 0 ? m.white : red);
                Cyl("Gallery", t, new Vector3(0, 27.4f, 0), new Vector3(5.6f, 0.3f, 5.6f), m.metal);
                Cyl("Lantern", t, new Vector3(0, 29.4f, 0), new Vector3(3f, 1.8f, 3f), m.lamp);
                Cyl("Cap", t, new Vector3(0, 31.6f, 0), new Vector3(3.6f, 0.5f, 3.6f), red);
                var col = t.gameObject.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, 15, 0); col.radius = 3.4f; col.height = 30f;
                var sweep = new GameObject("Sweep").transform; sweep.SetParent(t, false); sweep.localPosition = new Vector3(0, 29.4f, 0);
                var beam = new GameObject("Beam light").AddComponent<Light>(); beam.transform.SetParent(sweep, false);
                beam.type = LightType.Spot; beam.range = 120f; beam.spotAngle = 18f; beam.intensity = 40f; beam.color = new Color(1f, 0.9f, 0.7f);
                beam.transform.localRotation = Quaternion.Euler(8f, 0, 0); beam.shadows = LightShadows.None;
                sweep.gameObject.AddComponent<Spin>().degreesPerSecond = new Vector3(0, 30f, 0);
                sweep.SetParent(null, true);   // keep the moving part out of static batching
                lamps.Add(t.position + Vector3.up * 3f);
            }

            // Sunset Drive-In: a big screen facing a lot of speaker posts, with a neon sign by the road
            {
                var t = new GameObject("Landmark: drive-in").transform; t.SetParent(root, false);
                t.localPosition = new Vector3(1110, 0, 650);
                t.localRotation = Quaternion.Euler(0, 90, 0);   // screen at the east end, facing back west toward the highway
                occupied.Add((t.position, 60f));
                Cube("Lot", t, new Vector3(0, 0.03f, -20), new Vector3(70, 0.06f, 60), m.slab, false);
                Cube("Screen", t, new Vector3(0, 12f, 12), new Vector3(38f, 16f, 0.8f), screen, true);
                Cube("ScreenFrame", t, new Vector3(0, 12f, 12.6f), new Vector3(40f, 18f, 0.4f), m.darkTrim, false);
                foreach (int s in new[] { -1, 1 }) Cube("Leg", t, new Vector3(s * 14f, 2f, 12.4f), new Vector3(1.2f, 4f, 1.2f), m.pole, true);
                for (int r = 0; r < 4; r++)
                    for (int k = -4; k <= 4; k++)
                        Cube("Speaker post", t, new Vector3(k * 6f, 0.6f, -8f - r * 9f), new Vector3(0.15f, 1.2f, 0.15f), m.pole, false);
                Cube("Projector booth", t, new Vector3(0, 2f, -46f), new Vector3(8f, 4f, 6f), m.wall != null && m.wall.Length > 0 ? m.wall[0] : m.white, true);
                var signPost = new GameObject("Sign").transform; signPost.SetParent(t, false); signPost.localPosition = new Vector3(0, 0, -62f);
                signPost.localRotation = Quaternion.Euler(0, 180, 0);
                Cube("Post", signPost, new Vector3(0, 4f, 0), new Vector3(0.5f, 8f, 0.5f), m.pole, true);
                SignOn(m, signPost, "DRIVE_IN", new Vector3(0, 8f, 0.3f), 12f, m.neon[3], m.neon[1]);
                lamps.Add(t.TransformPoint(new Vector3(0, 6f, -20f)));
            }

            // Palm Country Water Tower: coral tank on stilts above the farm road
            {
                var t = new GameObject("Landmark: water tower").transform; t.SetParent(root, false);
                t.localPosition = new Vector3(1080, 0, -1300);
                occupied.Add((t.position, 12f));
                foreach (var o in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                    Cube("Leg", t, new Vector3(o.x * 3.2f, 8f, o.y * 3.2f), new Vector3(0.5f, 16f, 0.5f), m.metal, true);
                Cyl("Tank", t, new Vector3(0, 19f, 0), new Vector3(9f, 3.4f, 9f), coral);
                Cyl("Roof", t, new Vector3(0, 22.8f, 0), new Vector3(9.6f, 0.4f, 9.6f), m.white);
                Cyl("Stripe", t, new Vector3(0, 19f, 0), new Vector3(9.1f, 0.4f, 9.1f), m.trim[1]);
            }
        }

        static void BakeLandmarks(GameObject mgr)
        {
            var lt = mgr.AddComponent<LandmarkTracker>();
            lt.names = new string[LandmarkList.Length]; lt.positions = new Vector3[LandmarkList.Length]; lt.radii = new float[LandmarkList.Length];
            for (int i = 0; i < LandmarkList.Length; i++)
            { lt.names[i] = LandmarkList[i].name; lt.positions[i] = LandmarkList[i].pos; lt.radii[i] = LandmarkList[i].radius; }
        }
    }
}
