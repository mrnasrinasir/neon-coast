using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCoast.EditorTools
{
    /// Waves: a generated swell texture on the ocean, rolling foam lines, a wash on the sand and a
    /// darker wet-sand strip along the waterline. Animated at runtime by OceanWaves.
    public static partial class PrototypeSceneBuilder
    {
        const float ShoreX = -62f, BeachLen = 6400f;

        static void BuildSea(Mats m, GameObject ocean)
        {
            // swell: soft crest lines parallel to the shore, multiplied over the ocean colour
            var swell = GenTexture("OceanSwell", 256, 256, false, (u, v) =>
            {
                float w = Mathf.Sin(2f * Mathf.PI * (u * 4f + 0.12f * Mathf.Sin(2f * Mathf.PI * v * 2f) + 0.05f * Mathf.Sin(2f * Mathf.PI * (v * 5f + u * 3f))));
                float crest = Mathf.Pow(Mathf.Max(0f, w), 5f);
                float n = Mathf.PerlinNoise(u * 12f, v * 12f);
                float g = 0.8f + 0.2f * crest + 0.06f * (n - 0.5f);
                return new Color(g, g, g, 1f);
            });
            var mr = ocean.GetComponent<Renderer>();
            var mat = mr.sharedMaterial;
            if (swell && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", swell);
                mat.SetTextureScale("_BaseMap", new Vector2(6000f / 110f, 10000f / 110f));
                mat.SetColor("_BaseColor", mat.GetColor("_BaseColor") * 1.18f);
                EditorUtility.SetDirty(mat);
            }

            // foam: white with a ragged, broken edge
            var foam = GenTexture("SeaFoam", 64, 256, true, (u, v) =>
            {
                float across = Mathf.Sin(Mathf.PI * u);
                float n = Mathf.PerlinNoise(u * 6f, v * 40f) * 0.7f + Mathf.PerlinNoise(u * 20f + 3f, v * 140f) * 0.3f;
                float a = Mathf.Clamp01((across * 1.3f - 0.25f) * (0.4f + n));
                return new Color(1f, 1f, 1f, a);
            });

            var sea = new GameObject("Sea").transform; sea.SetParent(staticRoot, false);
            var bandMat = TransparentLit("SeaFoam", foam, new Vector2(1f, BeachLen / 30f), new Color(0.95f, 0.97f, 1f, 0.8f));
            var washMat = TransparentLit("SeaWash", foam, new Vector2(1f, BeachLen / 45f), new Color(0.75f, 0.9f, 0.95f, 0.45f));
            var bands = new Transform[3];
            for (int i = 0; i < bands.Length; i++)
                bands[i] = FlatQuad("Foam line", sea, new Vector3(-80f, -0.15f, 0f), new Vector2(2f, BeachLen), bandMat).transform;
            var wash = FlatQuad("Wash", sea, new Vector3(ShoreX + 2f, 0.085f, 0f), new Vector2(4f, BeachLen), washMat).transform;
            // wet sand: a darker band along the waterline (static)
            var wet = new Material(m.sand) { name = "WetSand" };
            wet.SetColor("_BaseColor", m.sand.GetColor("_BaseColor") * 0.72f);
            if (wet.HasProperty("_Smoothness")) wet.SetFloat("_Smoothness", 0.7f);
            AssetDatabase.DeleteAsset($"{Gen}/Materials/WetSand.mat"); AssetDatabase.CreateAsset(wet, $"{Gen}/Materials/WetSand.mat");
            FlatQuad("Wet sand", sea, new Vector3(ShoreX + 3.5f, 0.07f, 0f), new Vector2(7f, BeachLen), wet).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // the animated pieces must not be static-batched: keep them outside staticRoot
            var mover = new GameObject("Ocean waves");
            var waves = mover.AddComponent<OceanWaves>();
            foreach (var b in bands) b.SetParent(mover.transform, true);
            wash.SetParent(mover.transform, true);
            waves.ocean = mr; waves.bands = bands; waves.wash = wash; waves.shoreX = ShoreX;
        }

        static GameObject FlatQuad(string name, Transform parent, Vector3 pos, Vector2 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // face up; local x = world x, local y = world z
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go;
        }

        static Material TransparentLit(string name, Texture tex, Vector2 tiling, Color c)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f); mat.SetFloat("_Smoothness", 0.6f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetTexture("_BaseMap", tex); mat.SetTextureScale("_BaseMap", tiling);
            mat.SetColor("_BaseColor", c);
            string p = $"{Gen}/Materials/{name}.mat";
            AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(mat, p);
            return mat;
        }

        /// Writes a generated, tileable texture as a PNG under Generated/Textures and imports it.
        static Texture2D GenTexture(string name, int w, int h, bool alpha, System.Func<float, float, Color> f)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((float)x / w, (float)y / h);
            tex.SetPixels(px); tex.Apply();
            string p = $"{Gen}/Textures/{name}.png";
            File.WriteAllBytes(p, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(p) is TextureImporter imp)
            {
                imp.wrapMode = TextureWrapMode.Repeat; imp.alphaIsTransparency = alpha; imp.mipmapEnabled = true;
                imp.maxTextureSize = 256; imp.sRGBTexture = true;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
    }
}
