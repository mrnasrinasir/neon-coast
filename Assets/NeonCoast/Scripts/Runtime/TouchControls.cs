using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// On-screen controls for phones and tablets. Appears after the first touch.
    /// Left thumb: steer left / right. Right thumb: gas, brake, handbrake.
    /// Top row: the same toggles as the keyboard shortcuts (camera, time, rain, assists, quality, reset).
    [DefaultExecutionOrder(-100)] // read touches before the car, camera and HUD use them
    public class TouchControls : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<TouchControls>() == null) new GameObject("Touch controls").AddComponent<TouchControls>();
        }

        public static bool Active { get; private set; }
        public static float Steer { get; private set; }
        public static float Throttle { get; private set; }
        public static float Brake { get; private set; }
        public static bool Handbrake { get; private set; }
        /// Camera look drag this frame from a finger that started away from the buttons (fraction of screen height).
        public static Vector2 LookDelta { get; private set; }

        readonly HashSet<int> lookTouches = new HashSet<int>();

        static readonly HashSet<Key> tapped = new HashSet<Key>();
        static int tappedFrame = -1;

        /// True on the frame a top-row button standing in for this key was tapped.
        public static bool WasTapped(Key key) => tappedFrame == Time.frameCount && tapped.Contains(key);

        struct Button { public string label; public Key key; public Rect rect; }
        static readonly List<Button> topRow = new List<Button>();
        Rect left, right, gas, brake, hand;
        GUIStyle style, styleOn;
        CarController car;
        readonly bool[] held = new bool[5];

        void Update()
        {
            LookDelta = Vector2.zero;
            var ts = Touchscreen.current;
            if (ts == null) { Active = false; return; }
            if (!Active && ts.primaryTouch.press.isPressed) Active = true;
            if (!Active) return;

            Layout();
            for (int i = 0; i < held.Length; i++) held[i] = false;
            tapped.Clear();
            Vector2 look = Vector2.zero;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed && !t.press.wasReleasedThisFrame) continue;
                Vector2 p = t.position.ReadValue();
                p.y = Screen.height - p.y; // to GUI coordinates (top-left origin)
                if (t.press.isPressed)
                {
                    if (left.Contains(p)) held[0] = true;
                    if (right.Contains(p)) held[1] = true;
                    if (gas.Contains(p)) held[2] = true;
                    if (brake.Contains(p)) held[3] = true;
                    if (hand.Contains(p)) held[4] = true;
                }
                if (t.press.wasPressedThisFrame)
                    foreach (var b in topRow) if (b.rect.Contains(p)) { tapped.Add(b.key); tappedFrame = Time.frameCount; }
                // a finger that lands on empty screen drags the camera around
                int id = t.touchId.ReadValue();
                if (t.press.wasPressedThisFrame && !OnAnyButton(p)) lookTouches.Add(id);
                if (lookTouches.Contains(id))
                {
                    if (t.press.isPressed) look += t.delta.ReadValue() / Mathf.Max(1f, Screen.height);
                    else lookTouches.Remove(id);
                }
            }
            LookDelta = look;
            Steer = (held[1] ? 1f : 0f) - (held[0] ? 1f : 0f);
            Throttle = held[2] ? 1f : 0f;
            Brake = held[3] ? 1f : 0f;
            Handbrake = held[4];
        }

        /// True when a GUI-space point is on one of the top-row buttons (used by the map).
        public static bool OnTopRow(Vector2 p)
        {
            if (!Active) return false;
            foreach (var b in topRow) if (b.rect.Contains(p)) return true;
            return false;
        }

        bool OnAnyButton(Vector2 p)
        {
            if (left.Contains(p) || right.Contains(p) || gas.Contains(p) || brake.Contains(p) || hand.Contains(p)) return true;
            foreach (var b in topRow) if (b.rect.Contains(p)) return true;
            return false;
        }

        void Layout()
        {
            float w = Screen.width, h = Screen.height;
            float s = Mathf.Min(w, h);
            float big = s * 0.24f, mid = s * 0.18f, pad = s * 0.04f;
            left = new Rect(pad, h - pad - big, big, big);
            right = new Rect(pad * 2 + big, h - pad - big, big, big);
            gas = new Rect(w - pad - mid, h - pad - big * 1.3f, mid, big * 1.3f);
            brake = new Rect(w - pad * 2 - mid * 2, h - pad - mid, mid, mid);
            hand = new Rect(w - pad * 2 - mid * 2, h - pad * 2 - mid * 1.6f, mid, mid * 0.6f);

            topRow.Clear();
            string[] labels = { "Car", "Camera", "Cam Reset", "Map", "Time", "Rain", "Assists", "Quality", "Reset" };
            Key[] keys = { Key.Tab, Key.C, Key.V, Key.M, Key.T, Key.R, Key.G, Key.Q, Key.Enter };
            float bw = Mathf.Min(w * 0.1f, 140f), bh = Mathf.Max(44f, s * 0.08f), gap = 6f;
            float total = labels.Length * bw + (labels.Length - 1) * gap;
            float x0 = (w - total) * 0.5f, y0 = Mathf.Max(8f, h * 0.02f);
            for (int i = 0; i < labels.Length; i++)
                topRow.Add(new Button { label = labels[i], key = keys[i], rect = new Rect(x0 + i * (bw + gap), y0, bw, bh) });
        }

        void OnGUI()
        {
            if (!Active) return;
            if (car == null) car = FindAnyObjectByType<CarController>();
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontSize = 22, fontStyle = FontStyle.Bold };
                style.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
                styleOn = new GUIStyle(style);
                styleOn.normal.textColor = new Color(0.4f, 1f, 1f, 1f);
            }
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.55f);
            GUI.Box(left, "◀", held[0] ? styleOn : style);
            GUI.Box(right, "▶", held[1] ? styleOn : style);
            GUI.Box(gas, car != null && car.Reversing ? "GAS\n(stops)" : "GAS", held[2] ? styleOn : style);
            string brakeLabel = car == null ? "BRAKE" : car.Reversing ? "REVERSE" : car.Stopped ? "HOLD FOR\nREVERSE" : "BRAKE";
            GUI.Box(brake, brakeLabel, held[3] ? styleOn : style);
            GUI.Box(hand, "HANDBRAKE", held[4] ? styleOn : style);
            foreach (var b in topRow) GUI.Box(b.rect, b.label, style);
            GUI.color = prev;
        }
    }
}
