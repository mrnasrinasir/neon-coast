using System.Collections.Generic;
using UnityEngine;

namespace NeonCoast.EditorTools
{
    /// Texture pass: gives plain scaled cubes that use photo-textured materials (grass, pavement, pier
    /// wood) UVs in metres, so the CC0 textures keep their real-world size instead of stretching.
    public static partial class PrototypeSceneBuilder
    {
        static void ApplyWorldUVs(Mats m)
        {
            var wanted = new HashSet<Material> { m.ground, m.slab, m.pier };
            wanted.Remove(null);
            int n = 0;
            foreach (var mr in staticRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled || !wanted.Contains(mr.sharedMaterial)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                // only Unity's built-in cube; meshes already converted are named "... (world UV)"
                if (!mf || !mf.sharedMesh || mf.sharedMesh.name != "Cube") continue;
                WorldUV(mr.gameObject);
                n++;
            }
            Debug.Log("Neon Coast: world UVs on " + n + " textured cubes.");
        }
    }
}
