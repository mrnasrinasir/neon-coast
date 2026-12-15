using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// On-screen speedometer, controls and performance readout for step 2 measurements.
    /// F1 hides the HUD. The Report button shows a text block to copy into the test log.
    public class PerfHud : MonoBehaviour
    {
        public CarController car;
        public CameraRig rig;
        public WorldTime world;
        public QualityPresets quality;

        const int Window = 1200; // frames kept for averages (~20 s at 60 fps)
        readonly float[] frames = new float[Window];
        int count, head;
        float fps, avgMs, worstMs, lowFps, refresh;
        bool visible = true, showReport;
        string report = "";
        GUIStyle box, big, small;
        string lastPreset;

        void Update()
        {
            if (DriveInput.Pressed(Key.F1)) visible = !visible;
            if (quality && quality.Name != lastPreset) { lastPreset = quality.Name; count = 0; head = 0; } // restart stats per preset

            // skip paused time (map open) and hitches from a hidden tab or loading: they are not render cost
            float ms = Time.unscaledDeltaTime * 1000f;
            if (Time.timeScale > 0f && ms < 1000f)
            {
                frames[head] = ms;
                head = (head + 1) % Window;
                count = Mathf.Min(count + 1, Window);
            }

            refresh -= Time.unscaledDeltaTime;
            if (refresh <= 0f && count > 10)
            {
                refresh = 0.5f;
                float sum = 0f; worstMs = 0f;
                var sorted = new float[count];
                for (int i = 0; i < count; i++) { sorted[i] = frames[i]; sum += frames[i]; worstMs = Mathf.Max(worstMs, frames[i]); }
                avgMs = sum / count;
                fps = 1000f / avgMs;
                System.Array.Sort(sorted);
                int idx = Mathf.Clamp(Mathf.CeilToInt(count * 0.99f) - 1, 0, count - 1);
                lowFps = 1000f / sorted[idx]; // "1% low": fps of the 99th-percentile frame time
            }
        }

        string District()
        {
            var p = car.transform.position;
            // Must match PrototypeSceneBuilder.Zone().
            if (p.x < 120f && p.z < 650f) return "Oceanfront";
            if (p.z > 250f) return "Neon district";
            return "Downtown";
        }

        void Styles()
        {
            if (box != null) return;
            box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 14, padding = new RectOffset(10, 10, 8, 8) };
            box.normal.textColor = Color.white;
            big = new GUIStyle(GUI.skin.label) { fontSize = 40, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            big.normal.textColor = Color.white;
            small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.UpperLeft };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        }

        void OnGUI()
        {
            if (!visible || car == null) return;
            Styles();
            float w = Screen.width, h = Screen.height;

            GUI.Box(new Rect(12, 12, 300, 64), $"NEON COAST  prototype\n{District()}", box);

            string perf = $"{fps:0} fps   1% low {lowFps:0}\n{avgMs:0.0} ms avg   worst {worstMs:0.0} ms\n" +
                          $"Preset {quality?.Name}   {Screen.width}x{Screen.height}\n{SystemInfo.graphicsDeviceType}   chunks {(quality && quality.streamer ? quality.streamer.ActiveCount : 0)}";
            GUI.Box(new Rect(w - 292, 12, 280, 92), perf, box);
            if (GUI.Button(new Rect(w - 292, 110, 280, 28), showReport ? "Hide report" : "Report for test log"))
            {
                showReport = !showReport;
                report = BuildReport();
            }
            if (showReport) GUI.TextArea(new Rect(w - 432, 144, 420, 200), report);

            float kmh = Mathf.Abs(car.Speed) * 3.6f;
            string aids = (car.TractionActive ? "  TCS" : "") + (car.StabilityActive ? "  ESC" : "");
            var speedPos = TouchControls.Active ? new Rect(w * 0.5f - 120, h - 150, 240, 50) : new Rect(w - 260, h - 110, 240, 50);
            GUI.Label(speedPos, $"{kmh:0} km/h", big);
            // Big gear indicator left of the speed: D1..D6 or a red R, plus the reverse hint.
            var gearStyle = new GUIStyle(big) { alignment = TextAnchor.LowerLeft };
            gearStyle.normal.textColor = car.Reversing ? new Color(1f, 0.35f, 0.35f) : Color.white;
            GUI.Label(new Rect(speedPos.x - 70, speedPos.y, 80, 50), car.Reversing ? "R" : "D" + car.Gear, gearStyle);
            if (car.Stopped && !car.Reversing && car.ReverseCharge > 0f)
                GUI.Label(new Rect(speedPos.x - 70, speedPos.y - 26, 320, 24), $"Keep holding brake to reverse  {new string('|', Mathf.CeilToInt(car.ReverseCharge * 10))}", small);
            else if (car.Reversing)
                GUI.Label(new Rect(speedPos.x - 70, speedPos.y - 26, 320, 24), "Reversing: press gas to stop and drive forward", small);
            GUI.Label(new Rect(speedPos.x, speedPos.y + 52, 240, 40), $"{kmh * 0.621f:0} mph   {car.Rpm:0} rpm{aids}\n{car.Current.name}", new GUIStyle(small) { alignment = TextAnchor.UpperRight });

            string state = $"Camera {rig?.ModeName}   Time {world?.PhaseName}   {(world && world.wet ? "Rain" : "Dry")}   Assists {(car.assists ? "On" : "Off")}";
            string help = "W/S or triggers: drive, brake (hold to reverse)   A/D or stick: steer   Space or A: handbrake\n" +
                          "C/Y camera   V cam reset   M/D-pad up map   T/LB time   R/RB rain   G/X assists   Q/Select quality   1-3/Tab car   Enter reset   F1 hide";
            if (TouchControls.Active) GUI.Box(new Rect(w * 0.5f - 230, h - 40, 460, 30), state, box);
            else GUI.Box(new Rect(12, h - 92, 640, 80), state + "\n" + help, box);
        }

        string BuildReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Neon Coast prototype step 1 report");
            sb.AppendLine($"Time (UTC): {System.DateTime.UtcNow:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"Platform: {Application.platform}   Unity {Application.unityVersion}");
            sb.AppendLine($"Graphics API: {SystemInfo.graphicsDeviceType}   GPU: {SystemInfo.graphicsDeviceName}");
            sb.AppendLine($"OS: {SystemInfo.operatingSystem}   CPU: {SystemInfo.processorType}   RAM: {SystemInfo.systemMemorySize} MB");
            sb.AppendLine($"Resolution: {Screen.width}x{Screen.height}   Preset: {quality?.Name}");
            sb.AppendLine($"Scene: {world?.PhaseName}, {(world && world.wet ? "rain" : "dry")}, camera {rig?.ModeName}");
            sb.AppendLine($"Frames sampled: {count}   Avg {fps:0.0} fps ({avgMs:0.00} ms)   1% low {lowFps:0.0} fps   Worst {worstMs:0.0} ms");
            return sb.ToString();
        }
    }
}
