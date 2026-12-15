using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCoast.EditorTools
{
    /// Step 6 art pass: an original art deco building kit in the teal / coral / sunset palette,
    /// neon signage, and three original 1980s-inspired car bodies (one per handling preset).
    /// Everything is built from primitives and extruded profiles: no external models or textures.
    public static partial class PrototypeSceneBuilder
    {
        // ---------- buildings ----------

        /// Building root at c, rotated by yaw. Local axes: x across (depth dp), z along the street (width w).
        /// The street-facing front is at local x = front * dp / 2.
        static void MakeBuilding(Transform parent, Mats m, Vector3 c, float yaw, float w, float dp, float h, string zone, int front)
        {
            var b = new GameObject("Building").transform; b.SetParent(parent, false);
            b.localPosition = c; b.localRotation = Quaternion.Euler(0, yaw, 0);
            bool tower = zone == "downtown" && h > 38;
            if (!tower && rng.NextDouble() < 0.85 && KitBuilding(b, m, w, dp, zone, front, out float kitTop, out float kitH))
            {
                KitSigns(b, m, w, dp, kitH, kitTop, zone, front);
                return;
            }
            float top = tower ? TowerBuilding(b, m, w, dp, h, front) : DecoBuilding(b, m, w, dp, h, zone, front);
            NeonSigns(b, m, w, dp, h, top, zone, front, tower);
        }

        /// Low-rise art deco / streamline block. Returns the roof height.
        static float DecoBuilding(Transform b, Mats m, float w, float dp, float h, string zone, int front)
        {
            var body = Pick(m.deco);
            var accent = Pick(m.trim);
            float fx = front * dp / 2f;
            Cube("Body", b, new Vector3(0, h / 2, 0), new Vector3(dp, h, w), body, true);

            // ground-floor shopfront glass and a palette awning over it
            Cube("Shopfront", b, new Vector3(fx + front * 0.06f, 1.7f, 0), new Vector3(0.12f, 2.6f, w * 0.86f), m.storefront, false);
            Cube("Awning", b, new Vector3(fx + front * 1.1f, 3.3f, 0), new Vector3(2.2f, 0.16f, w * 0.8f), Pick(m.awning), false);

            // facade rhythm: horizontal "eyebrow" ledges (streamline) or vertical fins (classic deco)
            if (rng.NextDouble() < 0.55)
            {
                int n = Mathf.Clamp(Mathf.FloorToInt((h - 5f) / 3.6f), 0, 3);
                for (int i = 1; i <= n; i++)
                {
                    float y = 4.2f + i * (h - 5f) / (n + 1);
                    Cube("Ledge", b, new Vector3(fx + front * 0.3f, y, 0), new Vector3(0.6f, 0.14f, w * 0.92f), accent, false);
                }
            }
            else
            {
                foreach (float z in new[] { -0.3f, 0f, 0.3f })
                    Cube("Fin", b, new Vector3(fx + front * 0.2f, (h + 4f) / 2f, z * w), new Vector3(0.4f, h - 4f, 0.5f), accent, false);
            }

            // rounded streamline corner on one front edge
            if (rng.NextDouble() < 0.35)
            {
                float r = Mathf.Min(dp, w) * 0.16f;
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                Cyl("Corner", b, new Vector3(fx - front * r * 0.7f, h / 2f, side * (w / 2f - r * 0.7f)), new Vector3(r * 2f, h / 2f, r * 2f), body);
                Cyl("CornerCap", b, new Vector3(fx - front * r * 0.7f, h + 0.2f, side * (w / 2f - r * 0.7f)), new Vector3(r * 2.3f, 0.2f, r * 2.3f), accent);
            }

            // cornice and stepped crown
            Cube("Cornice", b, new Vector3(0, h + 0.25f, 0), new Vector3(dp + 0.5f, 0.5f, w + 0.5f), m.trim[0], false);
            float roof = h + 0.5f;
            if (rng.NextDouble() < 0.6)
            {
                float ch = R(3, 7);
                Cube("Crown", b, new Vector3(0, roof + ch / 2, 0), new Vector3(dp * 0.55f, ch, w * 0.45f), body, false);
                Cube("CrownFin", b, new Vector3(fx + front * 0.4f, (h + ch) / 2, 0), new Vector3(0.8f, h + ch, 1.4f), accent, false);
                roof += ch;
            }
            else if (rng.NextDouble() < 0.5)
                Cube("RoofUnit", b, new Vector3(-front * dp * 0.2f, roof + 0.8f, w * R(-0.2f, 0.2f)), new Vector3(3f, 1.6f, 2.2f), m.metal, false);
            return roof;
        }

        /// Downtown glass tower on a stone podium, with setbacks. Returns the roof height.
        static float TowerBuilding(Transform b, Mats m, float w, float dp, float h, int front)
        {
            var glass = Pick(m.tower);
            float podium = 8f;
            Cube("Podium", b, new Vector3(0, podium / 2, 0), new Vector3(dp, podium, w), m.stone, true);
            Cube("Shopfront", b, new Vector3(front * (dp / 2 + 0.06f), 2.2f, 0), new Vector3(0.12f, 3.6f, w * 0.9f), m.storefront, false);
            Cube("PodiumCornice", b, new Vector3(0, podium + 0.2f, 0), new Vector3(dp + 0.6f, 0.4f, w + 0.6f), m.trim[0], false);

            float sw = w * 0.86f, sd = dp * 0.86f;
            Cube("Shaft", b, new Vector3(0, (podium + h) / 2, 0), new Vector3(sd, h - podium, sw), glass, true);
            Cube("Band", b, new Vector3(0, h + 0.3f, 0), new Vector3(sd + 0.4f, 0.6f, sw + 0.4f), m.metal, false);
            float top = h + 0.6f;

            // setbacks on the taller towers
            int steps = h > 100f ? 2 : h > 65f ? 1 : 0;
            for (int i = 0; i < steps; i++)
            {
                sw *= 0.72f; sd *= 0.72f;
                float sh = R(8, 16);
                Cube("Setback", b, new Vector3(0, top + sh / 2, 0), new Vector3(sd, sh, sw), glass, false);
                Cube("SetbackBand", b, new Vector3(0, top + sh + 0.25f, 0), new Vector3(sd + 0.3f, 0.5f, sw + 0.3f), m.metal, false);
                top += sh + 0.5f;
            }
            if (h > 90f && rng.NextDouble() < 0.5)
            {
                float mast = R(10, 22);
                Cube("Mast", b, new Vector3(0, top + mast / 2, 0), new Vector3(0.5f, mast, 0.5f), m.metal, false);
                top += mast;
            }
            return top;
        }

        /// Neon: strongest in the neon district, accents on the oceanfront, rare downtown.
        static void NeonSigns(Transform b, Mats m, float w, float dp, float h, float top, string zone, int front, bool tower)
        {
            double chance = zone == "neon" ? 1.0 : zone == "ocean" ? 0.55 : 0.15;
            if (rng.NextDouble() >= chance) return;
            var n1 = Pick(m.neon); var n2 = Pick(m.neon);
            float fx = front * (dp / 2 + 0.18f);
            if (tower)
            {
                // crown halo only
                Cube("NeonCrown", b, new Vector3(fx * 0.86f, h - 0.6f, 0), new Vector3(0.25f, 0.25f, w * 0.86f), n1, false);
                return;
            }
            Cube("NeonBand", b, new Vector3(fx, 3.75f, 0), new Vector3(0.22f, 0.22f, w * 0.8f), n1, false);
            Cube("NeonTop", b, new Vector3(fx, h - 0.6f, 0), new Vector3(0.22f, 0.22f, w * 0.94f), n2, false);
            if (zone != "neon") return;

            // facade outline: two vertical tubes up the front corners
            foreach (float s in new[] { -1f, 1f })
                Cube("NeonEdge", b, new Vector3(fx, (h + 4f) / 2f, s * w * 0.47f), new Vector3(0.22f, h - 4f, 0.22f), n2, false);

            // blade sign sticking out over the pavement
            float bh = Mathf.Min(8f, h * 0.45f);
            var blade = new GameObject("BladeSign").transform; blade.SetParent(b, false);
            blade.localPosition = new Vector3(fx + front * 1.3f, h * 0.55f, -w * 0.28f);
            Cube("Panel", blade, Vector3.zero, new Vector3(2.0f, bh, 0.3f), m.billboard, false);
            Frame(blade, 2.0f, bh, 0.36f, n1);
            for (int i = 0; i < 3; i++)
                Cube("Letter", blade, new Vector3(0, (i - 1) * bh * 0.28f, 0), new Vector3(1.0f, bh * 0.16f, 0.4f), n2, false);

            // rooftop billboard on about half of them
            if (rng.NextDouble() < 0.5)
            {
                var bb = new GameObject("RoofBillboard").transform; bb.SetParent(b, false);
                bb.localPosition = new Vector3(front * dp * 0.25f, top + 3.2f, 0);
                bb.localRotation = Quaternion.Euler(0, 90, 0);
                float bw = Mathf.Min(w * 0.8f, 14f);
                foreach (float s in new[] { -0.35f, 0.35f })
                    Cube("Leg", bb, new Vector3(s * bw, -1.7f, 0.4f), new Vector3(0.3f, 3.4f, 0.3f), m.metal, false);
                Cube("Panel", bb, Vector3.zero, new Vector3(bw, 3.2f, 0.25f), m.billboard, false);
                Frame(bb, bw, 3.2f, 0.32f, n1);
                Cube("Stripe", bb, new Vector3(0, 0.45f, 0), new Vector3(bw * 0.7f, 0.35f, 0.32f), n2, false);
                Cube("Stripe", bb, new Vector3(-bw * 0.1f, -0.45f, 0), new Vector3(bw * 0.5f, 0.35f, 0.32f), n1, false);
            }
        }

        /// Four thin neon tubes around a w x h panel in the local XY plane.
        static void Frame(Transform t, float w, float h, float depth, Material mat)
        {
            const float k = 0.16f;
            Cube("Tube", t, new Vector3(0, h / 2, 0), new Vector3(w + k, k, depth), mat, false);
            Cube("Tube", t, new Vector3(0, -h / 2, 0), new Vector3(w + k, k, depth), mat, false);
            Cube("Tube", t, new Vector3(w / 2, 0, 0), new Vector3(k, h, depth), mat, false);
            Cube("Tube", t, new Vector3(-w / 2, 0, 0), new Vector3(k, h, depth), mat, false);
        }

        /// Replaces a scaled cube's 0..1 face UVs with UVs in metres, so textures keep their real size.
        static GameObject WorldUV(GameObject cube)
        {
            var mf = cube.GetComponent<MeshFilter>();
            var src = mf.sharedMesh;
            Vector3 sc = cube.transform.localScale;
            var v = src.vertices; var n = src.normals;
            var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = Vector3.Scale(v[i], sc), a = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                uv[i] = a.y >= a.x && a.y >= a.z ? new Vector2(p.x, p.z) : a.x >= a.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
            }
            var m = new Mesh { name = cube.name + " (world UV)", vertices = v, normals = n, uv = uv, triangles = src.triangles };
            m.RecalculateBounds(); m.RecalculateTangents();
            mf.sharedMesh = m;
            return cube;
        }

        static GameObject Cyl(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        // ---------- cars ----------

        /// Builds the three bodies under `body` (only the selected one is active at runtime).
        /// Order matches CarController.carPresets: coupe, convertible, saloon.
        static GameObject[] BuildCarBodies(Mats m, Transform body, List<Renderer> brakes)
        {
            return BuildCarBodies(m, body, brakes, null);
        }

        static GameObject[] BuildCarBodies(Mats m, Transform body, List<Renderer> brakes, List<Renderer> reverse)
        {
            // Blender-modelled bodies (Tools/Blender/make_cars.py) replace the primitive ones when present.
            var models = new[] { "Coupe", "Convertible", "Saloon" };
            var names = new[] { "Body - Sports coupe", "Body - Convertible GT", "Body - Performance saloon" };
            bool all = true;
            foreach (var n in models) all &= LoadModel(n) != null;
            if (all && reverse != null)
            {
                var result = new List<GameObject>();
                for (int i = 0; i < models.Length; i++)
                {
                    var v = Variant(body, names[i]);
                    var inst = PlaceModel(LoadModel(models[i]), v, Vector3.forward, Vector3.up, "Marker_Front", 4.4f);
                    RemapMaterials(inst, m, m.paint);
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name.StartsWith("TailLight")) brakes.Add(r);
                        else if (r.name.StartsWith("ReverseLight")) reverse.Add(r);
                    }
                    Flatten(inst, "CarModel_" + models[i], t => t.name.StartsWith("TailLight") || t.name.StartsWith("ReverseLight"));
                    result.Add(v.gameObject);
                }
                return result.ToArray();
            }

            var list = new List<GameObject>();

            // 1. Teal wedge sports coupe: low nose, sharp wedge, fastback glass, side stripe.
            {
                var v = Variant(body, "Body - Sports coupe");
                var shell = new[] { new Vector2(-2.2f, 0.32f), new Vector2(-2.25f, 0.78f), new Vector2(-1.0f, 1.18f), new Vector2(0.15f, 1.2f),
                                    new Vector2(0.85f, 0.9f), new Vector2(2.15f, 0.66f), new Vector2(2.25f, 0.42f), new Vector2(2.1f, 0.3f) };
                var cabin = new[] { new Vector2(-1.02f, 0.95f), new Vector2(-0.98f, 1.215f), new Vector2(0.17f, 1.225f), new Vector2(0.88f, 0.905f),
                                    new Vector2(0.6f, 0.88f), new Vector2(-0.9f, 0.9f) };
                MeshObject("Shell", Extrude("CarShellCoupe", shell, 0.9f), m.paint, v);
                MeshObject("Glass", Extrude("CarGlassCoupe", cabin, 0.93f), m.glass, v);
                Cube("Stripe", v, new Vector3(0, 0.6f, -0.1f), new Vector3(1.82f, 0.06f, 3.9f), m.white, false);
                for (int i = 0; i < 3; i++)   // rear window louvres
                    Cube("Louvre", v, new Vector3(0, 0.92f + i * 0.09f, -1.85f + i * 0.28f), new Vector3(1.5f, 0.03f, 0.1f), m.darkTrim, false);
                Lights(m, v, brakes, 2.25f, 0.64f, 0.55f, 0.6f);
                list.Add(v.gameObject);
            }

            // 2. Coral convertible grand tourer: long bonnet, open cockpit, raked windscreen.
            {
                var v = Variant(body, "Body - Convertible GT");
                var shell = new[] { new Vector2(-2.3f, 0.32f), new Vector2(-2.35f, 0.82f), new Vector2(-0.3f, 0.9f), new Vector2(0.55f, 0.92f),
                                    new Vector2(2.2f, 0.7f), new Vector2(2.3f, 0.45f), new Vector2(2.15f, 0.3f) };
                var screen = new[] { new Vector2(0.45f, 0.9f), new Vector2(0.17f, 1.24f), new Vector2(0.24f, 1.25f), new Vector2(0.56f, 0.93f) };
                MeshObject("Shell", Extrude("CarShellConvertible", shell, 0.91f), m.paint, v);
                MeshObject("Windscreen", Extrude("CarScreenConvertible", screen, 0.82f), m.glass, v);
                Cube("CockpitTub", v, new Vector3(0, 0.915f, -0.35f), new Vector3(1.5f, 0.03f, 1.3f), m.interior, false);
                foreach (int sx in new[] { -1, 1 })
                {
                    Cube("SeatBack", v, new Vector3(sx * 0.4f, 1.12f, -0.75f), new Vector3(0.5f, 0.45f, 0.12f), m.interior, false);
                    Cube("Headrest", v, new Vector3(sx * 0.4f, 1.42f, -0.78f), new Vector3(0.28f, 0.16f, 0.1f), m.interior, false);
                }
                Cube("Chrome", v, new Vector3(0, 0.66f, 0), new Vector3(1.84f, 0.04f, 4.4f), m.rim, false);
                Lights(m, v, brakes, 2.33f, 0.66f, 0.5f, 0.62f);
                list.Add(v.gameObject);
            }

            // 3. White performance saloon: three-box shape, upright glasshouse, rear wing.
            {
                var v = Variant(body, "Body - Performance saloon");
                var shell = new[] { new Vector2(-2.3f, 0.32f), new Vector2(-2.32f, 0.86f), new Vector2(-1.5f, 0.92f), new Vector2(1.0f, 0.92f),
                                    new Vector2(2.2f, 0.8f), new Vector2(2.28f, 0.45f), new Vector2(2.15f, 0.3f) };
                var house = new[] { new Vector2(-1.5f, 0.9f), new Vector2(-0.95f, 1.36f), new Vector2(0.35f, 1.38f), new Vector2(1.0f, 0.9f) };
                MeshObject("Shell", Extrude("CarShellSaloon", shell, 0.9f), m.paint, v);
                MeshObject("Glass", Extrude("CarGlassSaloon", house, 0.86f), m.glass, v);
                Cube("Roof", v, new Vector3(0, 1.39f, -0.3f), new Vector3(1.7f, 0.05f, 1.25f), m.paint, false);
                Cube("BPillar", v, new Vector3(0, 1.14f, -0.28f), new Vector3(1.74f, 0.48f, 0.12f), m.paint, false);
                Cube("Grille", v, new Vector3(0, 0.62f, 2.26f), new Vector3(0.8f, 0.14f, 0.05f), m.darkTrim, false);
                Cube("Wing", v, new Vector3(0, 1.12f, -2.05f), new Vector3(1.7f, 0.05f, 0.34f), m.darkTrim, false);
                foreach (int sx in new[] { -1, 1 })
                    Cube("WingStrut", v, new Vector3(sx * 0.6f, 1.0f, -2.05f), new Vector3(0.06f, 0.2f, 0.16f), m.darkTrim, false);
                Lights(m, v, brakes, 2.31f, 0.74f, 0.6f, 0.68f);
                list.Add(v.gameObject);
            }
            return list.ToArray();
        }

        // ---------- imported models ----------
        const string ModelDir = Root + "/Models/Cars/";

        static GameObject LoadModel(string name)
        {
            string p = ModelDir + name + ".fbx";
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp == null) return null;
            if (!imp.isReadable || imp.importAnimation || imp.importCameras || imp.importLights)
            {
                imp.isReadable = true; imp.importAnimation = false; imp.importCameras = false; imp.importLights = false;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(p);
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r) return r; }
            return null;
        }

        /// Instantiates a model under `parent` and turns it so its marker empties point along wantFwd / wantUp
        /// (whatever axis conversion the FBX import applied). Rescales if the length is far from `length`.
        static GameObject PlaceModel(GameObject asset, Transform parent, Vector3 wantFwd, Vector3 wantUp, string fwdMarker, float length)
        {
            var go = (GameObject)Object.Instantiate(asset);
            go.name = asset.name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            var f = FindDeep(go.transform, fwdMarker); var u = FindDeep(go.transform, "Marker_Up");
            if (f && u)
            {
                Vector3 o = parent.InverseTransformPoint(go.transform.position);
                Vector3 du = (parent.InverseTransformPoint(u.position) - o).normalized;
                Vector3 df = Vector3.ProjectOnPlane(parent.InverseTransformPoint(f.position) - o, du).normalized;
                var fix = Quaternion.LookRotation(wantFwd, wantUp) * Quaternion.Inverse(Quaternion.LookRotation(df, du));
                go.transform.localRotation = fix * go.transform.localRotation;
                Object.DestroyImmediate(f.gameObject); Object.DestroyImmediate(u.gameObject);
            }
            // size check against the expected length along wantFwd
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0 && length > 0f)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var r in rs)
                {
                    var b = r.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var c = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                        float d = Vector3.Dot(parent.InverseTransformPoint(c), wantFwd);
                        lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d);
                    }
                }
                float len = hi - lo;
                if (len > 0.01f && (len < length * 0.7f || len > length * 1.4f))
                    go.transform.localScale *= length / len;
            }
            return go;
        }

        /// Swaps the imported materials for the game's own, by Blender material name.
        static void RemapMaterials(GameObject go, Mats m, Material paint)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] ? mats[i].name : "";
                    mats[i] = n.StartsWith("Paint") ? paint : n.StartsWith("Glass") ? m.glass : n.StartsWith("Chrome") ? m.rim
                        : n.StartsWith("Rim") ? m.rim : n.StartsWith("Tyre") ? m.tyre : n.StartsWith("Head") ? m.head
                        : n.StartsWith("Tail") ? m.brakeOff : n.StartsWith("Reverse") ? m.white : n.StartsWith("Interior") ? m.interior
                        : m.darkTrim; // Trim, Grille and anything unknown
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        /// Merges all renderers under `root` (except kept ones) into one mesh with a submesh per material,
        /// so a car costs a handful of draw calls instead of dozens.
        // ---------- Blender city kit (Tools/Blender/make_city.py) ----------
        const string KitDir = Root + "/Models/City/";

        class KitPiece { public Mesh mesh; public string[] slots; public Bounds bounds; }
        static readonly Dictionary<string, KitPiece> kitCache = new Dictionary<string, KitPiece>();

        /// Loads a kit model once, turned so its front faces `fwd` (+X for buildings and signs, +Z for lamps),
        /// flattened into one mesh with a submesh per Blender material slot. Null when the file is missing.
        static KitPiece Kit(string relPath, Vector3 fwd)
        {
            string key = relPath + fwd;
            if (kitCache.TryGetValue(key, out var hit)) return hit;
            string p = KitDir + relPath + ".fbx";
            KitPiece piece = null;
            var imp = AssetImporter.GetAtPath(p) as ModelImporter;
            if (imp != null)
            {
                if (!imp.isReadable || imp.importAnimation || imp.importCameras || imp.importLights)
                {
                    imp.isReadable = true; imp.importAnimation = false; imp.importCameras = false; imp.importLights = false;
                    imp.SaveAndReimport();
                }
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var holder = new GameObject("kit temp");
                // flatten relative to the identity holder so the marker alignment and import scale are baked in
                PlaceModel(asset, holder.transform, fwd, Vector3.up, "Marker_Front", 0f);
                var mesh = FlattenToMesh(holder, "Kit_" + relPath.Replace('/', '_') + (fwd == Vector3.forward ? "_Z" : ""), t => false, out var slotMats);
                if (mesh != null)
                {
                    var slots = new string[slotMats.Length];
                    for (int i = 0; i < slots.Length; i++) slots[i] = slotMats[i] ? slotMats[i].name.Split(' ')[0].Split('.')[0] : "";
                    Debug.Log($"[NeonCoast] kit {relPath}: slots {string.Join(",", slots)}");
                    piece = new KitPiece { mesh = mesh, slots = slots, bounds = mesh.bounds };
                }
                Object.DestroyImmediate(holder);
            }
            kitCache[key] = piece;
            return piece;
        }

        static GameObject PlaceKit(KitPiece k, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale,
                                   System.Func<string, Material> map, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = k.mesh;
            var mats = new Material[k.slots.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = map(k.slots[i]);
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            if (collider) { var bc = go.AddComponent<BoxCollider>(); bc.center = k.bounds.center; bc.size = k.bounds.size; }
            return go;
        }

        /// Default slot -> game material mapping; per-building colours are passed in.
        static readonly string[] SlotKeys = { "WindowLit", "WindowDark", "NeonB", "Neon", "Awning", "Accent", "Wall", "Trim", "Glass", "Metal", "Roof", "Board", "Trunk", "Frond" };

        static Material KitMat(Mats m, string slot, Material wall, Material accent, Material neonA, Material neonB, Material awning)
        {
            // tolerate importer naming such as "Sign_BAR-Neon" or "NeonB (Instance)"
            string s = slot ?? "";
            foreach (var key in SlotKeys)
                if (s.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0) { s = key; break; }
            switch (s)
            {
                case "Wall": return wall;
                case "Trim": return m.trim[0];
                case "Accent": return accent;
                case "Awning": return awning;
                case "Neon": return neonA;
                case "NeonB": return neonB;
                case "WindowLit": return m.windowLit;
                case "WindowDark": return m.windowDark;
                case "Glass": return m.storefront;
                case "Metal": return m.metal;
                case "Roof": return m.stone;
                case "Board": return m.billboard;
                case "Trunk": return m.trunk;
                case "Frond": return m.frond;
                default: return m.darkTrim;
            }
        }

        static readonly string[] OceanKit = { "Buildings/StreamlineHotel", "Buildings/StreamlineHotel", "Buildings/Motel", "Buildings/Ziggurat" };
        static readonly string[] NeonKit = { "Buildings/StreamlineHotel", "Buildings/Ziggurat", "Buildings/Ziggurat", "Buildings/Motel" };
        static readonly string[] DowntownKit = { "Buildings/Ziggurat", "Buildings/DecoTower", "Buildings/DecoTower" };

        /// A Blender-modelled building fitted to the lot (dp deep along local x, w wide along local z).
        static bool KitBuilding(Transform b, Mats m, float w, float dp, string zone, int front, out float top, out float height)
        {
            top = height = 0f;
            var list = zone == "ocean" ? OceanKit : zone == "neon" ? NeonKit : DowntownKit;
            var k = Kit(Pick(list), Vector3.right);
            if (k == null) return false;
            Vector3 size = k.bounds.size;              // x = depth, z = width
            float sx = dp / size.x, sz = w / size.z;
            if (Mathf.Max(sx, sz) / Mathf.Min(sx, sz) > 1.7f) return false;   // would look stretched
            float sy = Mathf.Clamp(Mathf.Sqrt(sx * sz), 0.6f, 1.6f);
            var accent = m.trim[1 + rng.Next(m.trim.Length - 1)];
            var wall = Pick(m.wall); var nA = Pick(m.neon); var nB = Pick(m.neon); var aw = Pick(m.awning);
            var rot = front == 1 ? Quaternion.identity : Quaternion.Euler(0, 180, 0);
            var pos = new Vector3(-k.bounds.center.x * sx * front, 0f, -k.bounds.center.z * sz * front);
            PlaceKit(k, b, "Kit building", pos, rot, new Vector3(sx, sy, sz), slot => KitMat(m, slot, wall, accent, nA, nB, aw), true);
            height = k.bounds.max.y * sy;
            top = height;
            return true;
        }

        static readonly string[] OceanWords = { "HOTEL", "MOTEL", "CORAL", "SEABREEZE", "PALM_COURT", "SUNSET", "SURF_SHOP", "CAFE" };
        static readonly string[] NeonWords = { "DANCE", "CLUB", "BAR", "ARCADE", "VIDEO", "RADIO", "LOUNGE", "DINER", "HOTEL" };
        static readonly string[] BladeWords = { "HOTEL", "CORAL", "DANCE", "CLUB", "BAR", "CAFE" };

        /// Neon word signs from the kit: over the shopfront, a blade sign at the corner, sometimes on the roof.
        static void KitSigns(Transform b, Mats m, float w, float dp, float h, float top, string zone, int front)
        {
            double chance = zone == "neon" ? 1.0 : zone == "ocean" ? 0.95 : 0.55;
            if (rng.NextDouble() >= chance) return;
            var words = zone == "neon" ? NeonWords : OceanWords;
            var rot = front == 1 ? Quaternion.identity : Quaternion.Euler(0, 180, 0);
            float fx = front * (dp / 2f + 0.25f);
            Material nA = Pick(m.neon), nB = Pick(m.neon);
            System.Func<string, Material> map = slot => KitMat(m, slot, m.billboard, m.trim[0], nA, nB, m.awning[0]);

            var sign = Kit("Signs/Sign_" + Pick(words), Vector3.right);
            if (sign != null)
            {
                float sw = sign.bounds.size.z;
                float sc = Mathf.Clamp(Mathf.Min(w * 0.55f, 9f) / Mathf.Max(0.1f, sw), 0.3f, 3f);   // never a giant sign
                bool roof = zone != "downtown" && rng.NextDouble() < 0.3;
                var pos = roof ? new Vector3(front * dp * 0.15f, top + 0.3f, 0f) : new Vector3(fx, 4.8f, R(-0.15f, 0.15f) * w);
                PlaceKit(sign, b, "Neon sign", pos, rot, Vector3.one * (roof ? sc * 1.5f : sc), map, false);
            }
            if (zone == "neon" || rng.NextDouble() < 0.65)
            {
                var blade = Kit("Signs/SignV_" + Pick(BladeWords), Vector3.forward);   // faces along the street
                if (blade != null)
                {
                    float sc = Mathf.Clamp((h * 0.45f) / Mathf.Max(0.1f, blade.bounds.size.y), 0.6f, 1.6f);
                    var pos = new Vector3(fx + front * 1.1f, Mathf.Min(h * 0.35f, 9f), (rng.NextDouble() < 0.5 ? -1 : 1) * w * 0.38f);
                    PlaceKit(blade, b, "Blade sign", pos, Quaternion.identity, Vector3.one * sc, map, false);
                }
            }
        }

        static void Flatten(GameObject root, string assetName, System.Func<Transform, bool> keep)
        {
            var mesh = FlattenToMesh(root, assetName, keep, out var mats);
            if (mesh == null) return;
            var go = new GameObject("Merged");
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        }

        /// Merges all renderers under `root` (except kept ones) into one mesh asset with a submesh per
        /// material, removing the merged renderers. Returns null when there is nothing to merge.
        static Mesh FlattenToMesh(GameObject root, string assetName, System.Func<Transform, bool> keep, out Material[] materials)
        {
            materials = null;
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var order = new List<Material>();
            var merged = new List<MeshRenderer>();
            var toLocal = root.transform.worldToLocalMatrix;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (keep(mr.transform)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                var mesh = mf.sharedMesh; var mats = mr.sharedMaterials;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var mat = mats[Mathf.Min(sm, mats.Length - 1)];
                    if (!groups.TryGetValue(mat, out var list)) { list = new List<CombineInstance>(); groups[mat] = list; order.Add(mat); }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sm, transform = toLocal * mr.transform.localToWorldMatrix });
                }
                merged.Add(mr);
            }
            if (order.Count == 0) return null;
            var parts = new List<CombineInstance>();
            foreach (var mat in order)
            {
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(groups[mat].ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            }
            var final = new Mesh { name = assetName, indexFormat = IndexFormat.UInt32 };
            final.CombineMeshes(parts.ToArray(), false, false);
            final.RecalculateBounds();
            string p = $"{Gen}/Meshes/{assetName}.asset";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(final, p);
            foreach (var mr in merged)
            {
                var mf = mr.GetComponent<MeshFilter>();
                Object.DestroyImmediate(mr); if (mf) Object.DestroyImmediate(mf);
            }
            materials = order.ToArray();
            return final;
        }

        /// A wheel visual for CarController: the visual's local Y is the axle (the controller spins it).
        static Transform ModelWheel(Mats m, Transform pivot, int index)
        {
            var asset = LoadModel("Wheel");
            if (asset == null) return null;
            var visual = new GameObject("Wheel").transform; visual.SetParent(pivot, false);
            visual.localRotation = Quaternion.Euler(0, 0, 90);
            var inst = PlaceModel(asset, visual, Vector3.up, Vector3.forward, "Marker_Axle", 0.29f);
            RemapMaterials(inst, m, m.paint);
            Flatten(inst, "CarModel_Wheel" + index, t => false);
            return visual;
        }

        /// Inactive, flattened body + wheels for each model, for the traffic system to copy at runtime.
        static GameObject[] TrafficTemplates(Mats m, Transform parent)
        {
            var list = new List<GameObject>();
            foreach (var n in new[] { "Coupe", "Convertible", "Saloon" })
            {
                var asset = LoadModel(n); var wheel = LoadModel("Wheel");
                if (asset == null || wheel == null) return new GameObject[0];
                var root = new GameObject("Traffic template " + n);
                root.transform.SetParent(parent, false);
                var inst = PlaceModel(asset, root.transform, Vector3.forward, Vector3.up, "Marker_Front", 4.4f);
                RemapMaterials(inst, m, m.paint);
                int k = 0;
                foreach (var w in new[] { new Vector3(-0.82f, 0.33f, 1.35f), new Vector3(0.82f, 0.33f, 1.35f), new Vector3(-0.82f, 0.33f, -1.35f), new Vector3(0.82f, 0.33f, -1.35f) })
                {
                    var holder = new GameObject("Wheel" + k++).transform; holder.SetParent(root.transform, false);
                    holder.localPosition = w; holder.localRotation = Quaternion.Euler(0, 0, 90);
                    var wi = PlaceModel(wheel, holder, Vector3.up, Vector3.forward, "Marker_Axle", 0.29f);
                    RemapMaterials(wi, m, m.paint);
                }
                Flatten(root, "TrafficModel_" + n, t => false);
                root.SetActive(false);
                list.Add(root);
            }
            return list.ToArray();
        }

        static Transform Variant(Transform body, string name)
        {
            var v = new GameObject(name).transform; v.SetParent(body, false);
            return v;
        }

        /// Bumpers, sills, tail lights (added to the brake light list) and headlights for one body.
        static void Lights(Mats m, Transform v, List<Renderer> brakes, float halfLength, float tailY, float headY, float tailX)
        {
            Cube("BumperRear", v, new Vector3(0, 0.4f, -halfLength - 0.02f), new Vector3(1.86f, 0.18f, 0.12f), m.darkTrim, false);
            Cube("BumperFront", v, new Vector3(0, 0.38f, halfLength + 0.02f), new Vector3(1.86f, 0.16f, 0.12f), m.darkTrim, false);
            Cube("Sill", v, new Vector3(0, 0.36f, 0), new Vector3(1.84f, 0.1f, 3.4f), m.darkTrim, false);
            foreach (int sx in new[] { -1, 1 })
            {
                brakes.Add(Cube("TailLight", v, new Vector3(sx * tailX, tailY, -halfLength), new Vector3(0.6f, 0.13f, 0.06f), m.brakeOff, false).GetComponent<Renderer>());
                Cube("Headlight", v, new Vector3(sx * 0.62f, headY, halfLength - 0.01f), new Vector3(0.38f, 0.1f, 0.05f), m.head, false);
            }
        }
    }
}
