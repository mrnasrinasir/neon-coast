using UnityEngine;

namespace NeonCoast
{
    /// Step 10: landmark discovery. Driving close to a landmark the first time shows a banner and
    /// remembers it (saved in the browser between visits). The map shows found landmarks by name and
    /// the rest as question marks.
    public class LandmarkTracker : MonoBehaviour
    {
        public string[] names;
        public Vector3[] positions;
        public float[] radii;
        public CarController car;

        public static LandmarkTracker Instance { get; private set; }
        public bool[] Found { get; private set; }
        public int FoundCount { get; private set; }
        public int Count => names != null ? names.Length : 0;

        string banner; float bannerTime;
        GUIStyle big, small;
        const string Key = "nc_landmark_";

        void Awake() => Instance = this;

        void Start()
        {
            if (!car) car = FindAnyObjectByType<CarController>();
            Found = new bool[Count];
            for (int i = 0; i < Count; i++) if (PlayerPrefs.GetInt(Key + names[i], 0) == 1) { Found[i] = true; FoundCount++; }
        }

        void Update()
        {
            if (!car || Found == null) return;
            Vector3 p = car.transform.position;
            for (int i = 0; i < Count; i++)
            {
                if (Found[i]) continue;
                Vector3 d = positions[i] - p; d.y = 0f;
                if (d.sqrMagnitude > radii[i] * radii[i]) continue;
                Found[i] = true; FoundCount++;
                PlayerPrefs.SetInt(Key + names[i], 1); PlayerPrefs.Save();
                banner = names[i]; bannerTime = 4.5f;
            }
            if (bannerTime > 0f) bannerTime -= Time.unscaledDeltaTime;
        }

        /// Forgets every discovery (used by a settings reset later).
        public void ResetProgress()
        {
            for (int i = 0; i < Count; i++) { PlayerPrefs.DeleteKey(Key + names[i]); Found[i] = false; }
            FoundCount = 0; PlayerPrefs.Save();
        }

        void OnGUI()
        {
            if (bannerTime <= 0f || MapHud.Open) return;
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                big.normal.textColor = new Color(1f, 0.45f, 0.8f);
                small = new GUIStyle(big) { fontSize = 18 }; small.normal.textColor = new Color(0.4f, 1f, 0.95f);
            }
            float a = Mathf.Clamp01(bannerTime / 0.6f) * Mathf.Clamp01((4.5f - bannerTime) / 0.3f);
            float w = Screen.width, y = Screen.height * 0.22f;
            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.45f * a); GUI.DrawTexture(new Rect(0, y - 8, w, 92), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.Label(new Rect(0, y, w, 26), $"LANDMARK DISCOVERED   {FoundCount}/{Count}", small);
            GUI.Label(new Rect(0, y + 28, w, 48), banner.ToUpperInvariant(), big);
            GUI.color = prev;
        }
    }
}
