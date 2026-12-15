using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// Step 9: navigation. A north-up minimap in the corner, a full-screen map (M key or the Map
    /// button) with district names, and a waypoint: click or tap the map to set it, again near it to
    /// clear it. The waypoint shows as a glowing beacon in the world, on both maps, and as a
    /// distance and direction readout. The map image is drawn once at start from the baked roads.
    public class MapHud : MonoBehaviour
    {
        public CarController car;
        public TrafficSystem roads;          // source of the loop centre line and grid streets
        public float roadHalfWidth = 8f;
        public Vector3[] highway;            // the Coast Highway centre line (open)

        public static bool Open { get; private set; }

        int texW = 512, texH = 512;
        Texture2D tex, white;
        Rect world;                          // world x/z bounds covered by the map texture
        bool hasWaypoint;
        Vector3 waypoint;
        Transform beacon;
        GUIStyle label, title, small, goldLabel;
        Rect fullRect;

        static readonly (string name, Vector2 pos)[] Districts =
        {
            ("OCEANFRONT", new Vector2(40f, -150f)),
            ("NEON DISTRICT", new Vector2(300f, 450f)),
            ("DOWNTOWN", new Vector2(380f, -150f)),
            ("COAST HIGHWAY", new Vector2(260f, 1750f)),
            ("PALM COUNTRY", new Vector2(980f, -700f)),
        };

        static readonly Color Land = new Color(0.16f, 0.12f, 0.24f), Sea = new Color(0.06f, 0.2f, 0.27f),
                              Road = new Color(0.95f, 0.85f, 0.95f), Street = new Color(0.62f, 0.55f, 0.72f),
                              Pink = new Color(1f, 0.3f, 0.75f), Teal = new Color(0.3f, 1f, 0.95f),
                              Sand = new Color(0.85f, 0.7f, 0.55f), Highway = new Color(1f, 0.72f, 0.45f),
                              Gold = new Color(1f, 0.85f, 0.3f), Grey = new Color(0.6f, 0.6f, 0.7f);

        void Start()
        {
            if (!car) car = FindAnyObjectByType<CarController>();
            if (!roads) roads = FindAnyObjectByType<TrafficSystem>();
            white = Texture2D.whiteTexture;
            BuildTexture();
            BuildBeacon();
        }

        // ---------- map image ----------
        void BuildTexture()
        {
            var path = roads ? roads.path : null;
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
            void Grow(Vector3[] pts) { if (pts != null) foreach (var p in pts) { lo = Vector2.Min(lo, new Vector2(p.x, p.z)); hi = Vector2.Max(hi, new Vector2(p.x, p.z)); } }
            Grow(path); Grow(highway);
            if (lo.x > hi.x) { lo = new Vector2(-100f, -900f); hi = new Vector2(700f, 900f); }
            lo -= new Vector2(220f, 150f); hi += new Vector2(150f, 150f);   // room for the beach and sea on the west
            world = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            texW = 512; texH = Mathf.Clamp(Mathf.RoundToInt(512f * world.height / world.width), 256, 2048);

            tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[texW * texH];
            // land east of the beach, sand strip, sea to the west (matches the scene layout)
            for (int x = 0; x < texW; x++)
            {
                float wx = ToWorld(x, 0).x;
                Color col = wx > -12f ? Land : wx > -62f ? Sand : Sea;
                for (int y = 0; y < texH; y++) px[y * texW + x] = col;
            }

            float mpp = world.width / texW;   // metres per pixel
            if (roads && roads.gridX != null)
            {
                for (int i = 0; i < roads.gridX.Length; i++)
                    Line(px, new Vector2(roads.gridX[i], roads.gridXMin[i] - 12f), new Vector2(roads.gridX[i], roads.gridXMax[i] + 12f), roads.gridXWidth[i] * 0.5f / mpp + 0.5f, Street);
                for (int j = 0; j < roads.gridZ.Length; j++)
                    Line(px, new Vector2(roads.gridZMin[j] - 12f, roads.gridZ[j]), new Vector2(roads.gridZMax[j] + 12f, roads.gridZ[j]), roads.gridZWidth[j] * 0.5f / mpp + 0.5f, Street);
            }
            if (highway != null)
                for (int i = 0; i + 1 < highway.Length; i++)
                    Line(px, new Vector2(highway[i].x, highway[i].z), new Vector2(highway[i + 1].x, highway[i + 1].z), roadHalfWidth / mpp + 1f, Highway);
            if (path != null)
                for (int i = 0; i < path.Length; i++)
                {
                    var a = path[i]; var b = path[(i + 1) % path.Length];
                    Line(px, new Vector2(a.x, a.z), new Vector2(b.x, b.z), roadHalfWidth / mpp + 1f, Road);
                }
            tex.SetPixels(px); tex.Apply(false, true);
        }

        Vector2 ToWorld(float x, float y) => new Vector2(world.xMin + (x + 0.5f) / texW * world.width, world.yMin + (y + 0.5f) / texH * world.height);
        Vector2 ToTex(Vector2 w) => new Vector2((w.x - world.xMin) / world.width * texW, (w.y - world.yMin) / world.height * texH);

        void Line(Color[] px, Vector2 wa, Vector2 wb, float radius, Color col)
        {
            Vector2 a = ToTex(wa), b = ToTex(wb);
            int x0 = Mathf.Max(0, (int)(Mathf.Min(a.x, b.x) - radius - 1)), x1 = Mathf.Min(texW - 1, (int)(Mathf.Max(a.x, b.x) + radius + 1));
            int y0 = Mathf.Max(0, (int)(Mathf.Min(a.y, b.y) - radius - 1)), y1 = Mathf.Min(texH - 1, (int)(Mathf.Max(a.y, b.y) + radius + 1));
            Vector2 ab = b - a; float len2 = Mathf.Max(1e-4f, ab.sqrMagnitude);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                    float d = (a + ab * t - p).magnitude;
                    if (d <= radius) px[y * texW + x] = col;
                    else if (d <= radius + 1f) px[y * texW + x] = Color.Lerp(col, px[y * texW + x], d - radius);
                }
        }

        // ---------- waypoint beacon ----------
        void BuildBeacon()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Waypoint beacon";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(1.2f, 60f, 1.2f);
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh)
            {
                var m = new Material(sh);
                m.SetColor("_BaseColor", Pink * 2.2f);
                go.GetComponent<Renderer>().sharedMaterial = m;
            }
            go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beacon = go.transform;
            go.SetActive(false);
        }

        void SetWaypoint(Vector2 w)
        {
            if (hasWaypoint && (new Vector2(waypoint.x, waypoint.z) - w).magnitude < world.width * 0.03f) { ClearWaypoint(); return; }
            hasWaypoint = true;
            waypoint = new Vector3(w.x, 0f, w.y);
            beacon.position = waypoint + Vector3.up * 60f;
            beacon.gameObject.SetActive(true);
        }

        void ClearWaypoint() { hasWaypoint = false; if (beacon) beacon.gameObject.SetActive(false); }

        // ---------- input ----------
        void Update()
        {
            if (DriveInput.Pressed(Key.M, g => g.dpad.up)) Toggle();
            if (Open && DriveInput.Pressed(Key.Escape)) Toggle();

            if (Open)
            {
                Vector2? tap = null;
                var mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame && !TouchControls.Active) tap = mouse.position.ReadValue();
                var ts = Touchscreen.current;
                if (ts != null)
                    foreach (var t in ts.touches)
                        if (t.press.wasPressedThisFrame) { tap = t.position.ReadValue(); break; }
                if (tap.HasValue)
                {
                    Vector2 g = new Vector2(tap.Value.x, Screen.height - tap.Value.y);   // GUI coordinates
                    if (fullRect.Contains(g) && !TouchControls.OnTopRow(g))
                    {
                        float u = (g.x - fullRect.x) / fullRect.width, v = 1f - (g.y - fullRect.y) / fullRect.height;
                        SetWaypoint(new Vector2(world.xMin + u * world.width, world.yMin + v * world.height));
                    }
                }
            }

            if (hasWaypoint && car)
            {
                Vector3 d = waypoint - car.transform.position; d.y = 0f;
                if (d.magnitude < 15f) ClearWaypoint();   // arrived
            }
        }

        void Toggle()
        {
            Open = !Open;
            Time.timeScale = Open ? 0f : 1f;    // the map pauses the drive
        }

        void OnDisable() { if (Open) { Open = false; Time.timeScale = 1f; } }

        // ---------- drawing ----------
        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            label.normal.textColor = Teal;
            title = new GUIStyle(label) { fontSize = 22 }; title.normal.textColor = Color.white;
            goldLabel = new GUIStyle(label) { fontSize = 15 }; goldLabel.normal.textColor = Gold;
            small = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (!tex || !car) return;
            Styles();
            float w = Screen.width, h = Screen.height, s = Mathf.Min(w, h);
            Vector3 cp = car.transform.position;
            float heading = car.transform.eulerAngles.y;

            if (Open)
            {
                float aspect = world.width / world.height;
                float fh = Mathf.Min(h * 0.82f, w * 0.94f / aspect), fw = fh * aspect;
                fullRect = new Rect((w - fw) * 0.5f, (h - fh) * 0.5f + h * 0.03f, fw, fh);
                GUI.color = new Color(0f, 0f, 0f, 0.7f); GUI.DrawTexture(new Rect(0, 0, w, h), white); GUI.color = Color.white;
                GUI.DrawTexture(fullRect, tex);
                foreach (var dname in Districts) GUI.Label(Centered(MapFull(fullRect, dname.pos), 240, 30), dname.name, label);
                var lt = LandmarkTracker.Instance;
                if (lt && lt.Found != null)
                {
                    for (int i = 0; i < lt.Count; i++)
                    {
                        Vector2 lp = MapFull(fullRect, new Vector2(lt.positions[i].x, lt.positions[i].z));
                        bool f = lt.Found[i];
                        Marker(lp, s * 0.018f, f ? Gold : Grey);
                        GUI.Label(Centered(lp + new Vector2(0f, s * 0.03f), 260, 26), f ? lt.names[i] : "?", f ? goldLabel : label);
                    }
                    GUI.Label(new Rect(0f, fullRect.yMax + 4f, w, 30), $"Landmarks found  {lt.FoundCount} / {lt.Count}", title);
                }
                if (hasWaypoint) Marker(MapFull(fullRect, new Vector2(waypoint.x, waypoint.z)), s * 0.03f, Pink);
                Arrow(MapFull(fullRect, new Vector2(cp.x, cp.z)), heading, s * 0.03f, Teal);
                GUI.Label(new Rect(0f, fullRect.y - 34, w, 30),
                    hasWaypoint ? "Tap the map to move the waypoint, tap it again to clear.  M or Map to close" : "Tap the map to set a waypoint.  M or Map to close", title);
                return;
            }

            // minimap: north-up window of ~360 m around the car, top-left under the title box
            float mm = Mathf.Clamp(s * 0.28f, 150f, 300f);
            float top = TouchControls.Active ? Mathf.Max(8f, h * 0.02f) + Mathf.Max(44f, s * 0.08f) + 10f : 84f;
            var r = new Rect(12f, top, mm, mm);
            float su = 380f / world.width, sv = 380f / world.height;   // fraction of the texture shown
            Vector2 c = new Vector2((cp.x - world.xMin) / world.width, (cp.z - world.yMin) / world.height);
            var uv = new Rect(c.x - su / 2f, c.y - sv / 2f, su, sv);
            GUI.color = new Color(1f, 1f, 1f, 0.9f);
            GUI.DrawTextureWithTexCoords(r, tex, uv);
            GUI.color = Color.white;
            Frame(r, 2f, Pink);
            if (hasWaypoint)
            {
                Vector2 wp = MapPoint(r, uv, new Vector2(waypoint.x, waypoint.z));
                // keep the marker on the rim when the waypoint is off the minimap
                Vector2 ctr = r.center, off = wp - ctr; float lim = mm * 0.5f - 8f;
                float k = Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y)) / lim;
                if (k > 1f) wp = ctr + off / k;
                Marker(wp, 7f, Pink);
                Vector3 d = waypoint - cp; d.y = 0f;
                GUI.Box(new Rect(r.x, r.yMax + 4f, mm, 26f), $"Waypoint  {Distance(d.magnitude)}", small);
            }
            var lm = LandmarkTracker.Instance;
            if (lm && lm.Found != null)
                for (int i = 0; i < lm.Count; i++)
                {
                    Vector2 lp = MapPoint(r, uv, new Vector2(lm.positions[i].x, lm.positions[i].z));
                    if (r.Contains(lp)) Marker(lp, 6f, lm.Found[i] ? Gold : Grey);
                }
            Arrow(r.center, heading, 9f, Teal);
        }

        static string Distance(float m) => m < 1000f ? $"{m:0} m" : $"{m / 1000f:0.0} km";

        Vector2 MapFull(Rect r, Vector2 w)
            => new Vector2(r.x + (w.x - world.xMin) / world.width * r.width, r.yMax - (w.y - world.yMin) / world.height * r.height);

        Vector2 MapPoint(Rect r, Rect uv, Vector2 w)
        {
            float u = ((w.x - world.xMin) / world.width - uv.x) / uv.width, v = ((w.y - world.yMin) / world.height - uv.y) / uv.height;
            return new Vector2(r.x + u * r.width, r.yMax - v * r.height);
        }

        static Rect Centered(Vector2 p, float w, float h) => new Rect(p.x - w / 2f, p.y - h / 2f, w, h);

        void Frame(Rect r, float t, Color col)
        {
            GUI.color = col;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), white); GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), white);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), white); GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), white);
            GUI.color = Color.white;
        }

        void Marker(Vector2 p, float size, Color col)
        {
            GUI.color = Color.white; GUI.DrawTexture(Centered(p, size * 1.5f, size * 1.5f), white);
            GUI.color = col; GUI.DrawTexture(Centered(p, size, size), white);
            GUI.color = Color.white;
        }

        /// Car marker: a small square body with a nose block, rotated to the heading (north up).
        void Arrow(Vector2 p, float headingDeg, float size, Color col)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(headingDeg, p);
            GUI.color = Color.black; GUI.DrawTexture(Centered(p, size * 1.3f, size * 1.8f), white);
            GUI.color = col; GUI.DrawTexture(Centered(p, size, size * 1.5f), white);
            GUI.color = Color.white; GUI.DrawTexture(Centered(p + new Vector2(0f, -size * 0.55f), size * 0.5f, size * 0.4f), white);
            GUI.matrix = m;
            GUI.color = Color.white;
        }
    }
}
