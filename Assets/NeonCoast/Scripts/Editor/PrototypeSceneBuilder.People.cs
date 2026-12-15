using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCoast.EditorTools
{
    /// Pedestrian models from Tools/Blender/make_people.py (Models/People/Person*.fbx).
    /// Each person is baked into five meshes (Body, LegL, LegR, ArmL, ArmR) so the traffic system can
    /// swing the limbs for a walk cycle. Every vertex gets a UV into a tiny 8x1 palette by its Blender
    /// material slot (Skin, Shirt, Pants, Hair, Shoes), so one material per person colours the whole
    /// body: five draw calls a person, with clothes and skin varied at runtime by swapping the palette.
    public static partial class PrototypeSceneBuilder
    {
        const string PeopleDir = Root + "/Models/People/";
        static readonly string[] PedSlots = { "Skin", "Shirt", "Pants", "Hair", "Shoes" };
        static readonly string[] PedLimbs = { "LegL", "LegR", "ArmL", "ArmR" };

        static GameObject[] PedTemplates(Mats m, Transform parent, out Material baseMat)
        {
            baseMat = null;
            var list = new List<GameObject>();
            foreach (var n in new[] { "PersonA", "PersonB", "PersonC" })
            {
                string p = PeopleDir + n + ".fbx";
                var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                if (imp == null) continue;
                if (!imp.isReadable || imp.importAnimation || imp.importCameras || imp.importLights)
                {
                    imp.isReadable = true; imp.importAnimation = false; imp.importCameras = false; imp.importLights = false;
                    imp.SaveAndReimport();
                }
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (asset == null) continue;
                if (baseMat == null)
                {
                    baseMat = new Material(m.skin) { name = "PedPalette" };
                    baseMat.SetColor("_BaseColor", Color.white);
                    if (baseMat.HasProperty("_Smoothness")) baseMat.SetFloat("_Smoothness", 0.25f);
                    string mp = $"{Gen}/Materials/PedPalette.mat";
                    AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(baseMat, mp);
                }

                var temp = new GameObject("ped temp");
                var inst = PlaceModel(asset, temp.transform, Vector3.forward, Vector3.up, "Marker_Front", 0f);
                // Stand the person up from their own anatomy (hips -> head is up, head -> nose is forward)
                // rather than trusting the import axes: the marker fix alone left them lying down.
                StandUp(inst.transform);
                // import scale sanity check: a person is about 1.7 m tall
                var bb = PedBounds(inst.transform);
                float h = bb.size.y;
                if (h > 0.01f && (h < 1.2f || h > 2.3f)) { inst.transform.localScale *= 1.72f / h; bb = PedBounds(inst.transform); }
                // feet on the ground, centred on the origin
                inst.transform.position -= new Vector3(bb.center.x, bb.min.y, bb.center.z);
                Debug.Log($"[NeonCoast] ped {n}: height {PedBounds(inst.transform).size.y:F2} m");

                var tpl = new GameObject("Ped template " + n);
                tpl.transform.SetParent(parent, false);
                var limbSrc = new Transform[PedLimbs.Length];
                for (int i = 0; i < PedLimbs.Length; i++) limbSrc[i] = FindDeep(inst.transform, PedLimbs[i]);

                // body: every renderer that is not under a limb
                var bodyRs = new List<MeshRenderer>();
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    bool underLimb = false;
                    foreach (var l in limbSrc) if (l && mr.transform.IsChildOf(l)) underLimb = true;
                    if (!underLimb) bodyRs.Add(mr);
                }
                AddPedPart(tpl.transform, "Body", Vector3.zero, bodyRs, baseMat, $"Ped_{n}_Body", true);
                for (int i = 0; i < PedLimbs.Length; i++)
                {
                    if (!limbSrc[i]) continue;
                    Vector3 pivot = temp.transform.InverseTransformPoint(limbSrc[i].position);
                    AddPedPart(tpl.transform, PedLimbs[i], pivot, new List<MeshRenderer>(limbSrc[i].GetComponentsInChildren<MeshRenderer>(true)),
                               baseMat, $"Ped_{n}_{PedLimbs[i]}", false);
                }
                Object.DestroyImmediate(temp);
                tpl.SetActive(false);
                list.Add(tpl);
            }
            return list.ToArray();
        }

        static Bounds PedBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds();
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static Vector3 PartCentre(Transform root, string name)
        {
            var t = FindDeep(root, name);
            var r = t ? t.GetComponent<Renderer>() : null;
            return r ? r.bounds.center : new Vector3(float.NaN, 0f, 0f);
        }

        static void StandUp(Transform inst)
        {
            Vector3 head = PartCentre(inst, "Head"), hips = PartCentre(inst, "Hips"), nose = PartCentre(inst, "Nose");
            if (float.IsNaN(head.x) || float.IsNaN(hips.x)) { Debug.LogWarning("[NeonCoast] ped model: no Head/Hips, orientation unchecked"); return; }
            Vector3 up = (head - hips).normalized;
            Vector3 fwd = float.IsNaN(nose.x) ? Vector3.zero : Vector3.ProjectOnPlane(nose - head, up);
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.ProjectOnPlane(Mathf.Abs(up.z) < 0.9f ? Vector3.forward : Vector3.right, up);
            var fix = Quaternion.LookRotation(Vector3.forward, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(fwd.normalized, up));
            inst.SetPositionAndRotation(fix * inst.position, fix * inst.rotation);
        }

        /// Bakes `renderers` into one palette-UV mesh on a child of `tpl` placed at `pivot` (model space).
        static void AddPedPart(Transform tpl, string name, Vector3 pivot, List<MeshRenderer> renderers, Material mat, string assetName, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(tpl, false);
            go.transform.localPosition = pivot;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            // the temp holder is at the origin with identity rotation, so world space == model space
            var toPart = Matrix4x4.Translate(-pivot);
            foreach (var mr in renderers)
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                var mesh = mf.sharedMesh; var mats = mr.sharedMaterials;
                var mv = mesh.vertices; var mn = mesh.normals;
                var xf = toPart * mr.transform.localToWorldMatrix;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var smat = mats[Mathf.Min(sm, mats.Length - 1)];
                    string sn = smat ? smat.name : "";
                    int slot = 1;
                    for (int k = 0; k < PedSlots.Length; k++) if (sn.StartsWith(PedSlots[k])) slot = k;
                    var uv = new Vector2((slot + 0.5f) / 8f, 0.5f);
                    var map = new Dictionary<int, int>();
                    foreach (int idx in mesh.GetTriangles(sm))
                    {
                        if (!map.TryGetValue(idx, out int ni))
                        {
                            ni = verts.Count; map[idx] = ni;
                            verts.Add(xf.MultiplyPoint3x4(mv[idx]));
                            norms.Add(mn.Length > idx ? xf.MultiplyVector(mn[idx]).normalized : Vector3.up);
                            uvs.Add(uv);
                        }
                        tris.Add(ni);
                    }
                }
            }
            if (verts.Count == 0) return;
            var final = new Mesh { name = assetName };
            if (verts.Count > 65000) final.indexFormat = IndexFormat.UInt32;
            final.SetVertices(verts); final.SetNormals(norms); final.SetUVs(0, uvs); final.SetTriangles(tris, 0);
            final.RecalculateBounds();
            string p = $"{Gen}/Meshes/{assetName}.asset";
            AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(final, p);
            go.AddComponent<MeshFilter>().sharedMesh = final;
            var rend = go.AddComponent<MeshRenderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }
}
