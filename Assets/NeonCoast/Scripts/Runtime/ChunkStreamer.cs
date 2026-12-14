using UnityEngine;

namespace NeonCoast
{
    /// Switches city chunks on and off by distance from the camera so the whole map can be
    /// driven without loading screens while only nearby blocks cost draw calls.
    /// The radius follows the quality preset. (Downloading chunks on demand comes with the art pass.)
    public class ChunkStreamer : MonoBehaviour
    {
        public Transform[] chunks;
        public Transform target;
        public float radius = 700f;
        public float chunkSize = 200f;

        public int ActiveCount { get; private set; }
        float timer;

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f || target == null || chunks == null) return;
            timer = 0.25f;
            Vector3 p = target.position;
            float reach = radius + chunkSize * 0.71f; // chunk centre to corner
            int active = 0;
            foreach (var c in chunks)
            {
                if (!c) continue;
                Vector3 d = c.position - p; d.y = 0f;
                bool on = d.sqrMagnitude < reach * reach;
                if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
                if (on) active++;
            }
            ActiveCount = active;
        }
    }
}
