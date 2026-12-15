using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NeonCoast.EditorTools
{
    /// Menu: Neon Coast > Build Prototype Scene.
    /// Generates the step 1 test scene (an oceanfront / neon / downtown loop), its materials,
    /// textures and meshes, saves it to Assets/NeonCoast/Scenes/Prototype.unity and adds it
    /// to the build list. Everything is original procedural geometry; re-run any time.
    public static partial class PrototypeSceneBuilder
    {
        const string Root = "Assets/NeonCoast";
        const string Gen = Root + "/Generated";
        const float RoadW = 16f, Walk = 4f;
        const int Samples = 600;

        static System.Random rng;
        static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static T Pick<T>(T[] a) => a[rng.Next(a.Length)];

        static readonly Vector2[] LoopPoints =
        {
            new Vector2(0,-700), new Vector2(0,0), new Vector2(0,700), new Vector2(120,860), new Vector2(460,860),
            new Vector2(600,720), new Vector2(600,0), new Vector2(600,-720), new Vector2(460,-860), new Vector2(120,-860),
        };

        struct Sample { public Vector3 p, t, n; public float d; }
        static Sample[] road;
        static readonly List<(Vector3 c, float r)> occupied = new List<(Vector3, float)>();
        static readonly List<Vector3> lamps = new List<Vector3>();
        static Transform staticRoot;

        [MenuItem("Neon Coast/Build Prototype Scene")]
        public static void Build()
        {
            if (!(GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset))
            {
                EditorUtility.DisplayDialog("Neon Coast", "This project is not using the Universal Render Pipeline. Create the project from the Universal 3D template and try again.", "OK");
                return;
            }
            rng = new System.Random(1986);
            occupied.Clear(); lamps.Clear(); frondMesh = null; kitCache.Clear();
            foreach (var d in new[] { Gen, Gen + "/Materials", Gen + "/Textures", Gen + "/Meshes", Root + "/Scenes" }) Directory.CreateDirectory(d);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            staticRoot = new GameObject("City (static)").transform;

            BuildRoadSamples();
            BuildHighwaySamples();
            var mats = new Mats();
            BuildGroundAndRoad(mats);
            BuildBeach(mats);
            BuildLandmarks(mats);
            BuildMoreLandmarks(mats);
            BuildGrid(mats);
            BuildHighway(mats);
            BuildBuildings(mats);
            BuildPalms(mats);
            BuildStreetLights(mats);
            ApplyWorldUVs(mats);
            Chunkify();
            var car = BuildCar(mats, out var rig);
            BuildLightingAndManagers(mats, car, rig);

            foreach (Transform t in staticRoot.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

            string path = Root + "/Scenes/Prototype.unity";
            EditorSceneManager.SaveScene(scene, path);
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == path);
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("Neon Coast: prototype scene built at " + path + ". Press Play to drive.");
        }

        // ---------- road spline ----------
        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        static void BuildRoadSamples()
        {
            var ctrl = new List<Vector3>();
            foreach (var v in LoopPoints) ctrl.Add(new Vector3(v.x, 0, v.y));
            int n = ctrl.Count, dense = 8000;
            var pts = new List<Vector3>(); var cum = new List<float>();
            float total = 0;
            for (int i = 0; i < dense; i++)
            {
                float u = (float)i / dense * n; int s = Mathf.FloorToInt(u); float t = u - s;
                var p = CatmullRom(ctrl[(s - 1 + n) % n], ctrl[s % n], ctrl[(s + 1) % n], ctrl[(s + 2) % n], t);
                if (pts.Count > 0) total += Vector3.Distance(p, pts[pts.Count - 1]);
                pts.Add(p); cum.Add(total);
            }
            total += Vector3.Distance(pts[0], pts[pts.Count - 1]);
            road = new Sample[Samples];
            int j = 0;
            for (int i = 0; i < Samples; i++)
            {
                float d = total * i / Samples;
                while (j < cum.Count - 1 && cum[j + 1] < d) j++;
                road[i].p = pts[j]; road[i].d = d;
            }
            for (int i = 0; i < Samples; i++)
            {
                var t = (road[(i + 1) % Samples].p - road[(i - 1 + Samples) % Samples].p).normalized;
                road[i].t = t;
                road[i].n = new Vector3(t.z, 0, -t.x); // right-hand side of travel
            }
        }

        static float DistToRoad(Vector3 c)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Samples; i += 2) best = Mathf.Min(best, (road[i].p - c).sqrMagnitude);
            return Mathf.Sqrt(best);
        }

        static bool Free(Vector3 c, float r)
        {
            foreach (var o in occupied) if ((o.c - c).sqrMagnitude < (o.r + r) * (o.r + r)) return false;
            return true;
        }

        // ---------- materials & textures ----------
        class Mats
        {
            public Material junction, slab, road, walk, ground, sand, ocean, trunk, frond, pole, lamp, white, glass, tyre, rim, darkTrim, paint, brakeOn, brakeOff, head, interior, pier, wheelFrame;
            public Material[] deco, tower, neon, trim, awning;
            public Material storefront, billboard, stone, metal, skin, windowLit, windowDark;
            public Material[] wall;
            public Material[] trafficPaint, clothes;
            public Material skybox;
            public Material sigRed, sigAmber, sigGreen, sigOff;

            public Mats()
            {
                var roadTex = Tex("Road", 64, 256, RoadPixel);
                var winA = Tex("WindowsDeco", 128, 256, (x, y) => WindowPixel(x, y, 4, 6, false), true);
                var winAE = Tex("WindowsDecoLit", 128, 256, (x, y) => WindowPixel(x, y, 4, 6, true), true);
                var winB = Tex("WindowsTower", 128, 512, (x, y) => WindowPixel(x, y, 6, 30, false), true);
                var winBE = Tex("WindowsTowerLit", 128, 512, (x, y) => WindowPixel(x, y, 6, 30, true), true);

                road = Lit("Road", Color.white, 0.12f, 0f); road.SetTexture("_BaseMap", roadTex);
                var junctionTex = Tex("Junction", 128, 128, JunctionPixel);
                junction = Lit("Junction", Color.white, 0.12f, 0f); junction.SetTexture("_BaseMap", junctionTex);
                slab = Lit("Pavement", Hex("#cfc3b6"), 0.15f, 0f);
                walk = Lit("Sidewalk", Hex("#d9aaa0"), 0.2f, 0f);
                ground = Lit("Ground", Hex("#8f9483"), 0.1f, 0f);
                sand = Lit("Sand", Hex("#ead2a8"), 0.05f, 0f);
                ocean = Lit("Ocean", Hex("#1c8f9c"), 0.93f, 0.1f);
                trunk = Lit("PalmTrunk", Hex("#7a5a3f"), 0.1f, 0f);
                frond = Lit("PalmFrond", Hex("#3d7a35"), 0.15f, 0f); frond.SetFloat("_Cull", 0f); frond.doubleSidedGI = true;
                pole = Lit("Pole", Hex("#3b3f46"), 0.4f, 0.6f);
                lamp = Glow("LampHead", Hex("#ffc27a") * 1.6f);
                white = Lit("WhitePaint", Hex("#f4f1ea"), 0.4f, 0f);
                glass = Lit("CarGlass", Hex("#0b1218"), 0.95f, 0.3f);
                tyre = Lit("Tyre", Hex("#151515"), 0.15f, 0f);
                rim = Lit("Rim", Hex("#b9bcc2"), 0.75f, 0.9f);
                darkTrim = Lit("Trim", Hex("#1e1f22"), 0.35f, 0.2f);
                paint = Lit("CarPaint", Hex("#0e8c94"), 0.82f, 0.55f);
                brakeOff = Glow("TailLight", Hex("#ff1a1a") * 1.2f);   // unlit: tail lamps always read at night
                brakeOn = Glow("TailLightBrake", Hex("#ff2a2a") * 6f);
                sigRed = Glow("SignalRed", Hex("#ff2a1a") * 3f); sigAmber = Glow("SignalAmber", Hex("#ffb020") * 3f); sigGreen = Glow("SignalGreen", Hex("#2dff9a") * 3f);
                sigOff = Lit("SignalOff", Hex("#1a1a1c"), 0.8f, 0f);
                head = Glow("Headlight", Hex("#fff2d6") * 1.5f);
                interior = Lit("Interior", Hex("#202124"), 0.25f, 0f); interior.SetFloat("_Cull", 0f);
                pier = Lit("Pier", Hex("#9b7b5c"), 0.15f, 0f);
                wheelFrame = Lit("FerrisFrame", Hex("#f2f2f2"), 0.5f, 0.5f); wheelFrame.SetFloat("_Cull", 0f);

                string[] pastel = { "#f6c6d0", "#bfe8e0", "#fde2b8", "#e8d5f5", "#ffffff", "#f7b5a0", "#a8e0ef", "#fff1c9" };
                deco = new Material[pastel.Length];
                for (int i = 0; i < pastel.Length; i++)
                {
                    deco[i] = Lit("Deco" + i, Hex(pastel[i]), 0.25f, 0f, Color.white);
                    deco[i].SetTexture("_BaseMap", winA); deco[i].SetTexture("_EmissionMap", winAE);
                }
                string[] glassy = { "#6fa8c8", "#9cc3d5", "#7a9bb5", "#c9d8de" };
                tower = new Material[glassy.Length];
                for (int i = 0; i < glassy.Length; i++)
                {
                    tower[i] = Lit("Tower" + i, Hex(glassy[i]), 0.8f, 0.5f, Color.white);
                    tower[i].SetTexture("_BaseMap", winB); tower[i].SetTexture("_EmissionMap", winBE);
                }
                string[] neonCols = { "#29f0ff", "#ff3fb4", "#ff6ad5", "#9b5bff", "#4dffb8" };
                neon = new Material[neonCols.Length];
                for (int i = 0; i < neonCols.Length; i++) neon[i] = Glow("Neon" + i, Hex(neonCols[i]));   // unlit: always glows, whatever the lighting

                // art pass palette: teal, coral, sunset yellow and white trims (Notion art guidance)
                string[] trimCols = { "#f4f1ea", "#2aa7a3", "#ff7a66", "#ffc56b" };
                trim = new Material[trimCols.Length];
                for (int i = 0; i < trimCols.Length; i++) trim[i] = Lit("Trim" + i, Hex(trimCols[i]), 0.35f, 0f);
                string[] awningCols = { "#ff7a66", "#2aa7a3", "#f6a6b8", "#ffc56b", "#7fd6cf" };
                awning = new Material[awningCols.Length];
                for (int i = 0; i < awningCols.Length; i++) { awning[i] = Lit("Awning" + i, Hex(awningCols[i]), 0.2f, 0f); awning[i].SetFloat("_Cull", 0f); }
                storefront = Lit("Storefront", Hex("#1b252e"), 0.92f, 0.3f, Hex("#ffd2a0") * 0.5f);
                billboard = Lit("BillboardPanel", Hex("#141019"), 0.4f, 0f);
                stone = Lit("Stone", Hex("#d9cfc1"), 0.2f, 0f);
                metal = Lit("RoofMetal", Hex("#8d949c"), 0.5f, 0.7f);
                string[] wallCols = { "#f6c6d0", "#bfe8e0", "#fde2b8", "#e8d5f5", "#fbf7ef", "#f7b5a0", "#a8e0ef", "#fff1c9", "#d8f0d0" };
                wall = new Material[wallCols.Length];
                for (int i = 0; i < wallCols.Length; i++) wall[i] = Lit("Wall" + i, Hex(wallCols[i]), 0.25f, 0f);
                windowLit = Lit("WindowLit", Hex("#1b252e"), 0.9f, 0.2f, Hex("#ffd39a"));
                windowDark = Lit("WindowDark", Hex("#16202a"), 0.92f, 0.4f);
                string[] carCols = { "#2aa7a3", "#ff7a66", "#f2f0ea", "#1b1c20", "#b9bec6", "#f2c14e", "#7a1f2b", "#22345e", "#5c6b48" };
                trafficPaint = new Material[carCols.Length];
                for (int i = 0; i < carCols.Length; i++) trafficPaint[i] = Lit("TrafficPaint" + i, Hex(carCols[i]), 0.8f, 0.4f);
                string[] clothCols = { "#ff7a66", "#2aa7a3", "#f6a6b8", "#ffffff", "#2b2d42", "#f2c14e", "#7fd6cf", "#9b5bff", "#3d5a80" };
                clothes = new Material[clothCols.Length];
                for (int i = 0; i < clothCols.Length; i++) clothes[i] = Lit("Clothes" + i, Hex(clothCols[i]), 0.2f, 0f);
                skin = Lit("Skin", Hex("#c99a7a"), 0.3f, 0f);

                // photo sky (Poly Haven, CC0) when present, else the procedural sky
                var skyTex = Cc0("Sky_PinkSunrise", TexKind.Sky);
                if (skyTex)
                {
                    skybox = new Material(Shader.Find("Skybox/Panoramic"));
                    skybox.SetTexture("_MainTex", skyTex);
                    skybox.SetFloat("_Mapping", 1f); skybox.SetFloat("_ImageType", 0f);
                    skybox.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
                    skybox.SetFloat("_Exposure", 1.1f); skybox.SetFloat("_Rotation", 0f);
                    skybox.EnableKeyword("_MAPPING_LATITUDE_LONGITUDE_LAYOUT");
                }
                else
                {
                    skybox = new Material(Shader.Find("Skybox/Procedural"));
                    skybox.SetFloat("_SunSize", 0.035f);
                    skybox.SetFloat("_SunSizeConvergence", 6f);
                }
                Save(skybox, "Skybox");

                ApplySurfaceTextures();
            }

            static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

            // ---- CC0 surface textures (ambientCG), see Assets/NeonCoast/Textures/CC0/LICENSE.txt ----
            public enum TexKind { Color, Normal, Detail, Sky }
            const string Cc0Dir = Root + "/Textures/CC0/";

            /// Loads a texture from the CC0 folder and sets its import settings. Null if the file is missing.
            /// maxSize caps the imported size (smaller = less download and GPU memory, e.g. 512 for subtle normal maps).
            public static Texture2D Cc0(string name, TexKind kind, int maxSize = 1024)
            {
                string p = Cc0Dir + name + ".jpg";
                var imp = AssetImporter.GetAtPath(p) as TextureImporter;
                if (imp == null) return null;
                bool dirty = false;
                void Set<T>(T cur, T want, System.Action<T> set) { if (!Equals(cur, want)) { set(want); dirty = true; } }
                Set(imp.textureType, kind == TexKind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default, v => imp.textureType = v);
                Set(imp.sRGBTexture, kind == TexKind.Color || kind == TexKind.Sky, v => imp.sRGBTexture = v);
                Set(imp.mipmapEnabled, kind != TexKind.Sky, v => imp.mipmapEnabled = v);
                Set(imp.wrapMode, kind == TexKind.Sky ? TextureWrapMode.Clamp : TextureWrapMode.Repeat, v => imp.wrapMode = v);
                Set(imp.maxTextureSize, kind == TexKind.Sky ? 2048 : maxSize, v => imp.maxTextureSize = v);
                Set(imp.anisoLevel, kind == TexKind.Sky ? 1 : 8, v => imp.anisoLevel = v);
                if (kind == TexKind.Sky) Set(imp.wrapModeU, TextureWrapMode.Repeat, v => imp.wrapModeU = v);
                if (dirty) imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }

            /// Grain and bumps on top of a material's own texture, tiled `tiles` times across its UVs.
            static void Detail(Material m, Texture2D detail, Texture2D normal, Vector2 tiles, float normalStrength = 1f)
            {
                if (!m || !detail) return;
                m.SetTexture("_DetailAlbedoMap", detail);
                m.SetTextureScale("_DetailAlbedoMap", tiles);
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                if (normal) { m.SetTexture("_DetailNormalMap", normal); m.SetFloat("_DetailNormalMapScale", normalStrength); }
                m.EnableKeyword("_DETAIL_MULX2");
                m.EnableKeyword("_NORMALMAP"); // flat base normal so the detail normal is applied
            }

            static void Surface(Material m, Texture2D color, Texture2D normal, Vector2 tiles, Color tint, float normalStrength = 1f)
            {
                if (!m || !color) return;
                m.SetTexture("_BaseMap", color); m.SetTextureScale("_BaseMap", tiles);
                m.SetColor("_BaseColor", tint);
                if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", normalStrength); m.EnableKeyword("_NORMALMAP"); }
            }

            void ApplySurfaceTextures()
            {
                // see Assets/NeonCoast/Textures/CC0/LICENSE.txt for sources (Poly Haven / ambientCG, CC0)
                var aggC = Cc0("Aggregate_Color", TexKind.Color);
                var aggN = Cc0("Aggregate_Normal", TexKind.Normal);
                var aggD = Cc0("Aggregate_Detail", TexKind.Detail);
                var plaD = Cc0("Plaster_Detail", TexKind.Detail);
                var plaN = Cc0("Plaster_Normal", TexKind.Normal);
                var sandC = Cc0("Sand_Color", TexKind.Color);
                var sandN = Cc0("Sand_Normal", TexKind.Normal);
                var paveC = Cc0("Paving_Color", TexKind.Color);
                var paveN = Cc0("Paving_Normal", TexKind.Normal, 512);
                var grassC = Cc0("Grass_Color", TexKind.Color);
                var grassN = Cc0("Grass_Normal", TexKind.Normal, 512);
                var woodC = Cc0("Wood_Color", TexKind.Color);
                var woodN = Cc0("Wood_Normal", TexKind.Normal);

                // roads keep their painted markings; real asphalt (Poly Haven asphalt_02, a 3 m sample) adds
                // aggregate grain, patches and long cracks. Road UVs are 16 m per unit, so 5 tiles = 3.2 m.
                var asD = Cc0("Asphalt_Detail", TexKind.Detail) ?? aggD;
                var asN = Cc0("Asphalt_Normal", TexKind.Normal) ?? aggN;
                Detail(road, asD, asN, new Vector2(5f, 5f), 1f);
                Detail(junction, asD, asN, new Vector2(3f, 3f), 1f);
                // pavements: concrete slabs (Poly Haven concrete_pavement, 1.8 m sample).
                // Block pavements use world UVs in metres: 0.55 = a texture every 1.8 m.
                if (paveC)
                {
                    Surface(slab, paveC, paveN, new Vector2(0.55f, 0.55f), new Color(1.12f, 1.08f, 1.04f), 0.8f);
                    // sidewalk ribbons: across 0..1 = 4 m, along 1 unit = 16 m; light coral wash for the 80s palette
                    Surface(walk, paveC, paveN, new Vector2(2.2f, 8.9f), Hex("#ffe1d8") * 1.1f, 0.8f);
                }
                else
                {
                    Surface(slab, aggC, aggN, new Vector2(0.33f, 0.33f), new Color(1.15f, 1.1f, 1.05f), 0.7f);
                    Surface(walk, aggC, aggN, new Vector2(1.3f, 5.3f), Hex("#ffd9cf"), 0.7f);
                }
                // beach sand, world-scaled UVs
                Surface(sand, sandC, sandN, new Vector2(0.3f, 0.3f), Color.white, 1f);
                // inland grass (Poly Haven sparse_grass, 2 m sample) on world UVs: a texture every 4 m, greened a little
                Surface(ground, grassC, grassN, new Vector2(0.25f, 0.25f), new Color(0.9f, 1.08f, 0.78f), 0.8f);
                // pier boards and fence posts (Poly Haven weathered_planks, 2 m sample)
                Surface(pier, woodC, woodN, new Vector2(0.5f, 0.5f), new Color(1.05f, 1f, 0.95f), 1f);
                // stucco on the pastel buildings (Poly Haven white_stucco_02); cube faces are 0..1, so tile a few times
                foreach (var d in deco) Detail(d, plaD, plaN, new Vector2(3f, 3f), 0.6f);
                foreach (var wl in wall) Detail(wl, plaD, plaN, new Vector2(6f, 6f), 0.6f);
                foreach (var t in trim) Detail(t, plaD, plaN, new Vector2(4f, 1f), 0.5f);
                Detail(stone, plaD, plaN, new Vector2(3f, 2f), 0.8f);
                foreach (var mat in new[] { road, junction, slab, walk, sand, stone, ground, pier }) EditorUtility.SetDirty(mat);
            }

            static Material Lit(string name, Color baseColor, float smooth, float metal, Color? emission = null)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.SetColor("_BaseColor", baseColor);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metal);
                if (emission.HasValue)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                m.enableInstancing = true;
                Save(m, name);
                return m;
            }

            /// Unlit glow material for neon tubes; WorldTime scales its _BaseColor by time of day.
            static Material Glow(string name, Color c)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Cull", 0f);
                m.enableInstancing = true;
                Save(m, name);
                return m;
            }

            static void Save(Material m, string name)
            {
                string p = $"{Gen}/Materials/{name}.mat";
                AssetDatabase.DeleteAsset(p);
                AssetDatabase.CreateAsset(m, p);
            }

            static Texture2D Tex(string name, int w, int h, System.Func<int, int, Color32> px, bool srgb = true)
            {
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var cols = new Color32[w * h];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) cols[y * w + x] = px(x, y);
                t.SetPixels32(cols); t.Apply();
                string p = $"{Gen}/Textures/{name}.png";
                File.WriteAllBytes(p, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(p);
                var imp = (TextureImporter)AssetImporter.GetAtPath(p);
                imp.wrapMode = TextureWrapMode.Repeat; imp.anisoLevel = 8; imp.sRGBTexture = srgb; imp.mipmapEnabled = true;
                imp.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }

            static Color32 JunctionPixel(int x, int y)
            {
                int n = (int)(Mathf.PerlinNoise(x * 0.9f, y * 0.9f) * 18);
                var c = new Color32((byte)(52 + n), (byte)(52 + n), (byte)(58 + n), 255);
                bool edgeX = x < 14 || x > 113, edgeY = y < 14 || y > 113;
                if (edgeX && !edgeY && (y / 6) % 2 == 0) return new Color32(225, 225, 220, 255); // zebra crossings
                if (edgeY && !edgeX && (x / 6) % 2 == 0) return new Color32(225, 225, 220, 255);
                return c;
            }

            static Color32 RoadPixel(int x, int y)
            {
                int n = (int)(Mathf.PerlinNoise(x * 0.9f, y * 0.9f) * 18);
                var c = new Color32((byte)(52 + n), (byte)(52 + n), (byte)(58 + n), 255);
                Color32 white = new Color32(225, 225, 220, 255), yellow = new Color32(232, 180, 40, 255);
                if (x == 2 || x == 3 || x == 60 || x == 61) return white;             // edge lines
                if (x == 30 || x == 33) return yellow;                                // double centre line
                if ((x == 16 || x == 47) && y < 128) return white;                    // lane dashes
                return c;
            }

            static Color32 WindowPixel(int x, int y, int cols, int rows, bool lit)
            {
                int w = 128, h = rows > 10 ? 512 : 256;
                float cw = (float)w / cols, rh = (float)h / rows;
                int ci = (int)(x / cw), ri = (int)(y / rh);
                float fx = x / cw - ci, fy = y / rh - ri;
                bool window = fx > 0.18f && fx < 0.82f && fy > 0.25f && fy < 0.78f;
                if (!lit) return window ? new Color32(70, 84, 100, 255) : new Color32(255, 255, 255, 255);
                if (!window) return new Color32(0, 0, 0, 255);
                uint hsh = (uint)(ci * 73856093 ^ ri * 19349663 ^ cols * 83492791);
                hsh = hsh * 1103515245u + 12345u;
                float r = (hsh >> 8 & 0xffff) / 65535f;
                if (r < 0.45f) return r < 0.37f ? new Color32(255, 212, 150, 255) : new Color32(160, 230, 255, 255);
                return new Color32(0, 0, 0, 255);
            }
        }

        // ---------- mesh helpers ----------
        static Mesh SaveMesh(Mesh m, string name)
        {
            m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
            string p = $"{Gen}/Meshes/{name}.asset";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(m, p);
            return m;
        }

        static GameObject MeshObject(string name, Mesh mesh, Material mat, Transform parent, bool collider = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        static GameObject Cube(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider, float yaw = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static Mesh Ribbon(string name, float o0, float o1, float y)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float total = 0f;
            for (int i = 0; i <= Samples; i++)
            {
                var s = road[i % Samples];
                if (i > 0) total += Vector3.Distance(road[i % Samples].p, road[i - 1].p);
                v.Add(s.p + s.n * o0 + Vector3.up * y); v.Add(s.p + s.n * o1 + Vector3.up * y);
                uv.Add(new Vector2(0, total / 16f)); uv.Add(new Vector2(1, total / 16f));
                if (i < Samples) { int k = i * 2; tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); }
            }
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            return SaveMesh(m, name);
        }

        // ---------- world ----------
        static void BuildGroundAndRoad(Mats m)
        {
            Cube("Ground", staticRoot, new Vector3(1300 - 12, -0.5f, 0), new Vector3(2600, 1, 6400), m.ground, true);
            MeshObject("Road", Ribbon("Road", -RoadW / 2, RoadW / 2, 0.03f), m.road, staticRoot);
            MeshObject("SidewalkLeft", Ribbon("SidewalkL", -RoadW / 2 - Walk, -RoadW / 2, 0.12f), m.walk, staticRoot);
            MeshObject("SidewalkRight", Ribbon("SidewalkR", RoadW / 2, RoadW / 2 + Walk, 0.12f), m.walk, staticRoot);
        }

        static void BuildBeach(Mats m)
        {
            WorldUV(Cube("Beach", staticRoot, new Vector3(-37, -0.45f, 0), new Vector3(50, 1, 6400), m.sand, true));
            BuildSea(m, Cube("Ocean", staticRoot, new Vector3(-3060, -0.7f, 0), new Vector3(6000, 1, 10000), m.ocean, false));
            // invisible sea wall along the water's edge, open where the pier (z 687..713) leads out to sea
            Cube("SeaWall", staticRoot, new Vector3(-58, 1, (-3200f + 686f) / 2f), new Vector3(2, 4, 686f + 3200f), m.sand, true).GetComponent<Renderer>().enabled = false;
            Cube("SeaWall", staticRoot, new Vector3(-58, 1, (714f + 3200f) / 2f), new Vector3(2, 4, 3200f - 714f), m.sand, true).GetComponent<Renderer>().enabled = false;
            Cube("NorthBound", staticRoot, new Vector3(600, 2, 2600), new Vector3(1400, 6, 2), m.ground, true).GetComponent<Renderer>().enabled = false;
            Cube("SouthBound", staticRoot, new Vector3(600, 2, -2000), new Vector3(1400, 6, 2), m.ground, true).GetComponent<Renderer>().enabled = false;
            Cube("EastBound", staticRoot, new Vector3(1250, 2, 300), new Vector3(2, 6, 4600), m.ground, true).GetComponent<Renderer>().enabled = false;
            // rope-and-post promenade fence
            var fence = new GameObject("Promenade fence").transform; fence.SetParent(staticRoot, false);
            for (float z = -640; z <= 640; z += 6f) Cube("Post", fence, new Vector3(-12.6f, 0.5f, z), new Vector3(0.18f, 1f, 0.18f), m.pier, false);
            Cube("Rope", fence, new Vector3(-12.6f, 0.8f, 0), new Vector3(0.05f, 0.05f, 1280f), m.pier, false);
            // lifeguard towers
            string[] cols = { "#4fc6c0", "#f29aa8", "#f7d27a" };
            int idx = 0;
            for (float z = -560; z <= 560; z += 280f, idx++)
            {
                var t = new GameObject("Lifeguard tower").transform; t.SetParent(staticRoot, false); t.localPosition = new Vector3(-36, 0, z);
                foreach (var o in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                    Cube("Stilt", t, new Vector3(o.x * 1.1f, 1.2f, o.y * 1.1f), new Vector3(0.2f, 2.4f, 0.2f), m.white, false);
                var mat = new Material(m.white); mat.SetColor("_BaseColor", ColorFromHex(cols[idx % cols.Length]));
                AssetDatabase.CreateAsset(mat, $"{Gen}/Materials/Lifeguard{idx}.mat");
                Cube("Cabin", t, new Vector3(0, 3.4f, 0), new Vector3(3f, 2f, 3f), mat, false);
                Cube("Roof", t, new Vector3(0, 4.6f, 0), new Vector3(3.6f, 0.3f, 3.6f), m.white, false);
                Cube("Deck", t, new Vector3(0, 2.4f, 0), new Vector3(3.8f, 0.15f, 3.8f), m.white, false);
            }
        }

        static Color ColorFromHex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        static string Zone(Vector3 p)
        {
            // Oceanfront: the western strip by the beach. Neon district: the north.
            // Downtown: the south-east. Must match PerfHud.District().
            if (p.x < 120f && p.z < 650f) return "ocean";
            if (p.z > 250f) return "neon";
            return "downtown";
        }

        static void BuildBuildings(Mats m)
        {
            var parent = new GameObject("Buildings").transform; parent.SetParent(staticRoot, false);
            foreach (int side in new[] { -1, 1 })
            {
                float next = 0f;
                for (int i = 0; i < Samples; i++)
                {
                    var s = road[i];
                    if (s.d < next) continue;
                    string zone = Zone(s.p);
                    bool tall = zone == "downtown";
                    float w = R(16, 28), dp = R(14, 24), h = tall ? R(40, 140) : zone == "neon" ? R(12, 30) : R(10, 22);
                    float off = RoadW / 2 + Walk + R(2, 5) + dp / 2;
                    Vector3 c = s.p + s.n * side * off;
                    next = s.d + w + R(2, 8);
                    if (c.x < -10f) continue; // ocean side of the oceanfront boulevard stays open
                    if (InsideLoop(c)) continue; // inside the loop is filled by the street grid (BuildGrid)
                    float rad = 0.5f * Mathf.Sqrt(w * w + dp * dp);
                    if (DistToRoad(c) < RoadW / 2 + Walk + rad * 0.6f || !Free(c, rad * 0.5f)) continue;
                    occupied.Add((c, rad * 0.5f));
                    float yaw = Mathf.Atan2(s.t.x, s.t.z) * Mathf.Rad2Deg;
                    // local +x of the building points along s.n; front faces the road at local x = -side
                    MakeBuilding(parent, m, c, yaw, w, dp, h, zone, -side);
                }
            }
        }

        static Mesh frondMesh;
        static Mesh Fronds()
        {
            if (frondMesh) return frondMesh;
            var v = new List<Vector3>(); var tri = new List<int>();
            for (int k = 0; k < 9; k++)
            {
                var rot = Quaternion.Euler(R(-8, 8), k * 40f, 0);
                int b = v.Count;
                for (int s = 0; s <= 5; s++)
                {
                    float x = s * 0.9f, y = -0.07f * x * x + 0.3f * x, wdt = 0.55f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s / 5f * 0.9f + 0.1f));
                    v.Add(rot * new Vector3(x, y, -wdt)); v.Add(rot * new Vector3(x, y, wdt));
                    if (s < 5) { int q = b + s * 2; tri.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 }); }
                }
            }
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(tri, 0);
            frondMesh = SaveMesh(m, "PalmFronds");
            return frondMesh;
        }

        static void Palm(Transform parent, Mats m, Vector3 p)
        {
            var kp = Kit(rng.NextDouble() < 0.35 ? "Props/PalmTall" : "Props/Palm", Vector3.forward);
            if (kp != null)
            {
                float ks = R(0.85f, 1.15f);
                PlaceKit(kp, parent, "Palm", p, Quaternion.Euler(0, R(0, 360), 0), Vector3.one * ks,
                         slot => KitMat(m, slot, m.trunk, m.trunk, m.neon[0], m.neon[0], m.awning[0]), false);
                return;
            }
            float s = R(0.85f, 1.25f);
            var t = new GameObject("Palm").transform; t.SetParent(parent, false);
            t.localPosition = p; t.localRotation = Quaternion.Euler(R(-4, 4), R(0, 360), R(-4, 4)); t.localScale = Vector3.one * s;
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk"; trunk.transform.SetParent(t, false);
            trunk.transform.localPosition = new Vector3(0, 4, 0); trunk.transform.localScale = new Vector3(0.45f, 4f, 0.45f);
            trunk.GetComponent<Renderer>().sharedMaterial = m.trunk;
            MeshObject("Fronds", Fronds(), m.frond, t).transform.localPosition = new Vector3(0, 8, 0);
        }

        static void BuildPalms(Mats m)
        {
            var parent = new GameObject("Palms").transform; parent.SetParent(staticRoot, false);
            for (float z = -640; z <= 640; z += 22f) Palm(parent, m, new Vector3(-15f + R(-1, 1), 0, z + R(-3, 3)));
            for (float z = -620; z <= 620; z += 30f) { var pp = new Vector3(RoadW / 2 + 2f, 0, z); if (!NearGridStreet(pp)) Palm(parent, m, pp); }
            for (int i = 0; i < Samples; i += 9)
            {
                var s = road[i];
                if (Zone(s.p) == "ocean") continue;
                var p = s.p + s.n * (rng.NextDouble() < 0.5 ? -1 : 1) * (RoadW / 2 + 2f);
                if (Free(p, 1f) && !NearGridStreet(p)) Palm(parent, m, p);
            }
        }

        static void BuildStreetLights(Mats m)
        {
            var parent = new GameObject("Street lights").transform; parent.SetParent(staticRoot, false);
            int i = 0;
            for (int k = 0; k < Samples; k += 6, i++)
            {
                var s = road[k];
                int side = i % 2 == 0 ? 1 : -1;
                var basePos = s.p + s.n * side * (RoadW / 2 + 1.2f);
                if (NearGridStreet(basePos)) continue; // keep street entrances clear
                var t = new GameObject("Street light").transform; t.SetParent(parent, false);
                t.localPosition = basePos;
                t.localRotation = Quaternion.LookRotation(-s.n * side);
                Cube("Pole", t, new Vector3(0, 3.5f, 0), new Vector3(0.18f, 7f, 0.18f), m.pole, true);
                Cube("Arm", t, new Vector3(0, 7f, 1.2f), new Vector3(0.12f, 0.12f, 2.4f), m.pole, false);
                Cube("Lamp", t, new Vector3(0, 6.85f, 2.3f), new Vector3(0.5f, 0.18f, 0.8f), m.lamp, false);
                lamps.Add(t.TransformPoint(new Vector3(0, 6.7f, 2.3f)));
            }
        }

        static Mesh Torus(string name, float R0, float r0, int seg, int sides)
        {
            var v = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j * Mathf.PI * 2 / sides;
                    v.Add(new Vector3((R0 + r0 * Mathf.Cos(b)) * Mathf.Cos(a), (R0 + r0 * Mathf.Cos(b)) * Mathf.Sin(a), r0 * Mathf.Sin(b)));
                    if (i < seg && j < sides)
                    {
                        int q = i * (sides + 1) + j, n = q + sides + 1;
                        tri.AddRange(new[] { q, n, q + 1, q + 1, n, n + 1 });
                    }
                }
            }
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(tri, 0);
            return SaveMesh(m, name);
        }

        static void BuildLandmarks(Mats m)
        {
            // Pier with an observation wheel, north end of the oceanfront.
            var pier = new GameObject("Landmark: pier wheel").transform; pier.SetParent(staticRoot, false);
            pier.localPosition = new Vector3(-110, 0, 700);
            Cube("Deck", pier, new Vector3(30, 0.4f, 0), new Vector3(120, 0.6f, 26), m.pier, true);   // drivable
            // ramp up from the beach at the landward end, low rails so cars stay on the deck
            var ramp = Cube("Ramp", pier, new Vector3(94f, 0.22f, 0), new Vector3(8.6f, 0.3f, 22f), m.pier, true);
            ramp.transform.localRotation = Quaternion.Euler(0, 0, -4.6f);   // high end meets the deck
            foreach (int sz in new[] { -1, 1 })
            {
                Cube("Rail", pier, new Vector3(30, 1.2f, sz * 12.8f), new Vector3(120, 0.12f, 0.12f), m.white, false);
                for (float x = -28; x <= 88; x += 6f) Cube("RailPost", pier, new Vector3(x, 0.95f, sz * 12.8f), new Vector3(0.12f, 0.6f, 0.12f), m.white, false);
                Cube("RailCollider", pier, new Vector3(30, 1.5f, sz * 13.1f), new Vector3(120, 2.2f, 0.4f), m.white, true).GetComponent<Renderer>().enabled = false;
            }
            Cube("EndRail", pier, new Vector3(-30f, 1.2f, 0), new Vector3(0.12f, 0.12f, 26f), m.white, false);
            Cube("EndCollider", pier, new Vector3(-30.3f, 1.5f, 0), new Vector3(0.4f, 2.2f, 26f), m.white, true).GetComponent<Renderer>().enabled = false;
            Cube("LegA", pier, new Vector3(0, 11, -2.5f), new Vector3(1.2f, 22, 1.2f), m.wheelFrame, true).transform.localRotation = Quaternion.Euler(10, 0, 0);
            Cube("LegB", pier, new Vector3(0, 11, 2.5f), new Vector3(1.2f, 22, 1.2f), m.wheelFrame, true).transform.localRotation = Quaternion.Euler(-10, 0, 0);
            var wheel = new GameObject("Wheel").transform; wheel.SetParent(pier, false);
            wheel.localPosition = new Vector3(0, 23, 0);
            wheel.localRotation = Quaternion.Euler(0, 90, 0); // faces the boulevard
            MeshObject("Rim", Torus("WheelRim", 18f, 0.35f, 64, 8), m.wheelFrame, wheel);
            MeshObject("NeonRim", Torus("WheelNeon", 18.6f, 0.18f, 64, 6), m.neon[0], wheel);
            for (int k = 0; k < 16; k++)
            {
                float a = k * 22.5f;
                var spoke = Cube("Spoke", wheel, Vector3.zero, new Vector3(0.18f, 36f, 0.18f), m.wheelFrame, false);
                spoke.transform.localRotation = Quaternion.Euler(0, 0, a);
                var pos = Quaternion.Euler(0, 0, a) * new Vector3(0, 18f, 0);
                Cube("Cabin", wheel, pos + Vector3.down * 1.2f, new Vector3(1.8f, 2f, 1.8f), m.neon[k % 2 == 0 ? 1 : 3], false);
            }
            wheel.gameObject.AddComponent<Spin>().degreesPerSecond = new Vector3(0, 0, 3f);
            wheel.SetParent(null, true); // keep the spinning wheel out of static batching

            // Multi-storey car park, downtown side (reference: downtown and coastal connection).
            var park = new GameObject("Landmark: car park").transform; park.SetParent(staticRoot, false);
            var c = CarParkCentre; // its grid block is kept free of buildings
            if (true)
            {
                occupied.Add((c, 40));
                park.localPosition = c;
                var coral = new Material(m.white); coral.SetColor("_BaseColor", ColorFromHex("#f08a76"));
                AssetDatabase.CreateAsset(coral, $"{Gen}/Materials/CarParkCoral.mat");
                for (int l = 0; l < 4; l++)
                {
                    Cube("Slab", park, new Vector3(0, l * 3.6f + 0.25f, 0), new Vector3(40, 0.5f, 60), m.white, l > 0);
                    if (l > 0) Cube("Band", park, new Vector3(-20.3f, l * 3.6f + 0.9f, 0), new Vector3(0.6f, 1.2f, 60), coral, false);
                }
                for (int x = 0; x < 3; x++) for (int z = 0; z < 5; z++)
                    Cube("Column", park, new Vector3(-18 + x * 18, 6, -28 + z * 14), new Vector3(0.8f, 12, 0.8f), m.white, true);
            }
        }

        // ---------- car ----------
        static Mesh Extrude(string name, Vector2[] profile, float halfWidth)
        {
            // profile points are (z forward, y up), ordered clockwise when viewed from +x
            var v = new List<Vector3>(); var tri = new List<int>();
            Vector2 cen = Vector2.zero; foreach (var p in profile) cen += p; cen /= profile.Length;
            void Tri(Vector3 a, Vector3 b, Vector3 c) { int k = v.Count; v.Add(a); v.Add(b); v.Add(c); tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); }
            Vector3 P(Vector2 p, float x) => new Vector3(x, p.y, p.x);
            int n = profile.Length;
            for (int i = 0; i < n; i++)
            {
                var a = profile[i]; var b = profile[(i + 1) % n];
                Tri(P(cen, halfWidth), P(a, halfWidth), P(b, halfWidth));      // right side
                Tri(P(cen, -halfWidth), P(b, -halfWidth), P(a, -halfWidth));   // left side
                Tri(P(a, -halfWidth), P(b, -halfWidth), P(a, halfWidth));      // skin
                Tri(P(a, halfWidth), P(b, -halfWidth), P(b, halfWidth));
            }
            var m = new Mesh(); m.SetVertices(v); m.SetTriangles(tri, 0);
            return SaveMesh(m, name);
        }

        static CarController BuildCar(Mats m, out CameraRig rig)
        {
            var car = new GameObject("Player car");
            car.transform.position = new Vector3(2f, 0f, -300f); // north-bound lane, ocean on the left
            var col = car.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.75f, 0); col.size = new Vector3(1.9f, 1.0f, 4.5f);
            car.AddComponent<Rigidbody>();
            var ctrl = car.AddComponent<CarController>();

            var body = new GameObject("Body").transform; body.SetParent(car.transform, false);
            // Three original 1980s-inspired bodies, one per handling preset (step 6 art pass).
            var brakes = new List<Renderer>(); var reverse = new List<Renderer>();
            var variants = BuildCarBodies(m, body, brakes, reverse);

            var wheels = new List<Transform>(); var pivots = new List<Transform>();
            foreach (var w in new[] { new Vector3(-0.82f, 0.33f, 1.35f), new Vector3(0.82f, 0.33f, 1.35f), new Vector3(-0.82f, 0.33f, -1.35f), new Vector3(0.82f, 0.33f, -1.35f) })
            {
                var pivot = new GameObject("WheelPivot").transform; pivot.SetParent(car.transform, false); pivot.localPosition = w;
                var modelled = ModelWheel(m, pivot, wheels.Count);
                if (modelled) { wheels.Add(modelled); if (w.z > 0) pivots.Add(pivot); continue; }
                var tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(tyre.GetComponent<Collider>());
                tyre.name = "Wheel"; tyre.transform.SetParent(pivot, false);
                tyre.transform.localRotation = Quaternion.Euler(0, 0, 90); tyre.transform.localScale = new Vector3(0.66f, 0.12f, 0.66f);
                tyre.GetComponent<Renderer>().sharedMaterial = m.tyre;
                var hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(hub.GetComponent<Collider>());
                hub.name = "Rim"; hub.transform.SetParent(tyre.transform, false);
                hub.transform.localScale = new Vector3(0.68f, 1.05f, 0.68f);
                hub.GetComponent<Renderer>().sharedMaterial = m.rim;
                wheels.Add(tyre.transform);
                if (w.z > 0) pivots.Add(pivot);
            }

            // interior shown only in cockpit view
            var interior = new GameObject("Interior").transform; interior.SetParent(body, false);
            Cube("Dash", interior, new Vector3(0, 0.78f, 0.78f), new Vector3(1.7f, 0.12f, 0.4f), m.interior, false);   // low dash: clear view of the road
            foreach (int sx in new[] { -1, 1 })
            {
                var pillar = Cube("APillar", interior, new Vector3(sx * 0.82f, 1.05f, 0.5f), new Vector3(0.07f, 0.06f, 0.82f), m.interior, false);
                pillar.transform.localRotation = Quaternion.Euler(24f, 0, 0);
            }
            Cube("RoofLiner", interior, new Vector3(0, 1.19f, -0.4f), new Vector3(1.7f, 0.03f, 1.1f), m.interior, false);
            MeshObject("SteeringWheel", Torus("SteeringWheel", 0.16f, 0.016f, 24, 6), m.interior, interior).transform.localPosition = new Vector3(-0.38f, 0.76f, 0.52f);
            interior.Find("SteeringWheel").localRotation = Quaternion.Euler(-28, 0, 0);   // below the eye line
            var anchor = new GameObject("CockpitCamera").transform; anchor.SetParent(body, false);
            anchor.localPosition = new Vector3(-0.38f, 1.14f, -0.05f); anchor.localRotation = Quaternion.Euler(3, 0, 0);   // eye height

            var lights = new List<Light>();
            var hl = new GameObject("Headlights").AddComponent<Light>();
            hl.transform.SetParent(body, false); hl.transform.localPosition = new Vector3(0, 0.6f, 2.3f); hl.transform.localRotation = Quaternion.Euler(6, 0, 0);
            hl.type = LightType.Spot; hl.spotAngle = 85; hl.innerSpotAngle = 45; hl.range = 120; hl.intensity = 70; hl.color = new Color(1f, 0.95f, 0.85f);
            lights.Add(hl);

            ctrl.body = body; ctrl.wheels = wheels.ToArray(); ctrl.frontWheelPivots = pivots.ToArray();
            ctrl.brakeLights = brakes.ToArray(); ctrl.brakeOn = m.brakeOn; ctrl.brakeOff = m.brakeOff;
            ctrl.paintMaterial = m.paint; ctrl.headlights = lights.ToArray(); ctrl.bodyVariants = variants; ctrl.reverseLightRenderers = reverse.ToArray();

            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); cam.farClipPlane = 3000f; cam.fieldOfView = 60f;
            camGo.AddComponent<AudioListener>();
            var data = cam.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true;
            rig = camGo.AddComponent<CameraRig>();
            rig.car = ctrl; rig.cockpitAnchor = anchor; rig.interiorParts = interior.gameObject;
            return ctrl;
        }

        // ---------- lighting, post-processing, managers ----------
        static void BuildLightingAndManagers(Mats m, CarController car, CameraRig rig)
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.intensity = 1.3f;
            sunGo.transform.rotation = Quaternion.Euler(4, 120, 0); // light travels south-east: sun low over the ocean, north-west

            RenderSettings.skybox = m.skybox;
            RenderSettings.sun = sun;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0016f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;

            string profPath = Gen + "/PostProfile.asset";
            AssetDatabase.DeleteAsset(profPath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profPath);
            // lo-fi evening-cruise grade: soft warm bloom, teal/violet shadows and peach highlights, grain, vignette
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(0.95f); bloom.intensity.Override(0.9f); bloom.scatter.Override(0.78f);
            bloom.tint.Override(new Color(1f, 0.86f, 0.9f));
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.3f); vig.smoothness.Override(0.5f); vig.color.Override(new Color(0.12f, 0.03f, 0.16f));
            var color = profile.Add<ColorAdjustments>(true); color.saturation.Override(14f); color.postExposure.Override(0.15f); color.contrast.Override(6f);
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(10f); wb.tint.Override(6f);
            var split = profile.Add<SplitToning>(true); split.shadows.Override(new Color(0.35f, 0.42f, 0.7f)); split.highlights.Override(new Color(1f, 0.72f, 0.6f)); split.balance.Override(-10f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Thin2); grain.intensity.Override(0.22f); grain.response.Override(0.8f);
            foreach (var comp in profile.components) { comp.name = comp.GetType().Name; AssetDatabase.AddObjectToAsset(comp, profile); }
            EditorUtility.SetDirty(profile);

            var volGo = new GameObject("Post-processing");
            var vol = volGo.AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;

            var probeGo = new GameObject("Reflection probe (follows car)");
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.size = new Vector3(400, 200, 400); probe.resolution = 128; probe.farClipPlane = 600; probe.importance = 1;

            // rain around the camera
            var rainGo = new GameObject("Rain");
            rainGo.transform.SetParent(rig.transform, false); rainGo.transform.localPosition = new Vector3(0, 18, 10);
            var ps = rainGo.AddComponent<ParticleSystem>();
            var main = ps.main; main.startLifetime = 1.2f; main.startSpeed = 0f; main.startSize = 0.03f; main.maxParticles = 8000;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.playOnAwake = false;
            main.startColor = new Color(0.75f, 0.82f, 0.95f, 0.45f);
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(60, 1, 60);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f); vel.y = new ParticleSystem.MinMaxCurve(-28f); vel.z = new ParticleSystem.MinMaxCurve(0f);
            var em = ps.emission; em.rateOverTime = 0;
            var pr = rainGo.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch; pr.velocityScale = 0.04f; pr.lengthScale = 1f;
            var rainMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            rainMat.SetFloat("_Surface", 1f); rainMat.SetFloat("_Blend", 0f);
            rainMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); rainMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); rainMat.SetFloat("_ZWrite", 0f);
            rainMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); rainMat.renderQueue = (int)RenderQueue.Transparent;
            rainMat.SetColor("_BaseColor", new Color(0.8f, 0.85f, 1f, 0.5f));
            AssetDatabase.DeleteAsset($"{Gen}/Materials/Rain.mat");
            AssetDatabase.CreateAsset(rainMat, $"{Gen}/Materials/Rain.mat");
            pr.sharedMaterial = rainMat;

            var mgr = new GameObject("Prototype managers");
            var world = mgr.AddComponent<WorldTime>();
            world.sun = sun; world.skybox = m.skybox; world.roadMaterials = new[] { m.road, m.junction, m.slab, m.walk };
            world.neonMaterials = m.neon; var wins = new List<Material>(m.deco); wins.AddRange(m.tower); wins.Add(m.storefront); wins.Add(m.windowLit); world.windowMaterials = wins.ToArray();
            world.lampMaterial = m.lamp; world.headlightMaterial = m.head; world.tailLightMaterial = m.brakeOff; world.volume = vol; world.rain = ps; world.probe = probe; world.follow = car.transform;
            world.lampPositions = lamps.ToArray();
            var q = mgr.AddComponent<QualityPresets>(); q.sun = sun; q.cam = rig.GetComponent<Camera>(); q.world = world;
            var hud = mgr.AddComponent<PerfHud>(); hud.car = car; hud.rig = rig; hud.world = world; hud.quality = q;
            var streamer = mgr.AddComponent<ChunkStreamer>();
            streamer.chunks = chunkRoots.ToArray(); streamer.target = rig.transform; q.streamer = streamer;

            // step 8: ambient traffic and pedestrians on the loop road
            var traffic = mgr.AddComponent<TrafficSystem>();
            var centre = new Vector3[Samples];
            for (int i = 0; i < Samples; i++) centre[i] = road[i].p;
            traffic.path = centre; traffic.player = car.transform;
            traffic.paints = m.trafficPaint; traffic.clothes = m.clothes; traffic.skin = m.skin;
            traffic.glass = m.glass; traffic.tyre = m.tyre; traffic.head = m.head; traffic.tail = m.brakeOff; traffic.trim = m.darkTrim;
            traffic.roadHalfWidth = RoadW / 2f; traffic.walkWidth = Walk;
            traffic.carTemplates = TrafficTemplates(m, mgr.transform); traffic.templatePaint = m.paint;
            traffic.pedTemplates = PedTemplates(m, mgr.transform, out var pedPalette); traffic.pedPalette = pedPalette;
            BakeGridTraffic(m, traffic);
            // step 10: landmark discovery
            BakeLandmarks(mgr);
            // step 9: minimap, full map and waypoint
            var map = mgr.AddComponent<MapHud>(); map.car = car; map.roads = traffic; map.roadHalfWidth = RoadW / 2f; map.highway = HighwayPath();
            q.traffic = traffic;
        }
    }
}
