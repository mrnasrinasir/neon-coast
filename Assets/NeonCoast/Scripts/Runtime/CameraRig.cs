using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// Close chase (default), far chase and interior cockpit cameras. C, gamepad Y or the Camera button cycles them.
    /// Look around: drag with the mouse (either button), the gamepad right stick, or a finger on
    /// empty screen. After a moment without input the view eases back behind the car.
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public CarController car;
        public Transform cockpitAnchor;
        public GameObject interiorParts;
        public bool cockpit;
        public bool far;          // far chase instead of the close third-person view

        Camera cam;
        float camYaw;
        float lookYaw, lookPitch, idle = 99f;   // orbit offset from the default view, seconds since last look input
        const float ReturnDelay = 1.2f;

        public string ModeName => cockpit ? "Interior" : far ? "Far" : "Close";

        void Start()
        {
            cam = GetComponent<Camera>();
            camYaw = car.transform.eulerAngles.y;
            transform.position = car.transform.position + Quaternion.Euler(0f, camYaw, 0f) * new Vector3(0f, 2.2f, -6.5f);
            Apply();
        }

        void LateUpdate()
        {
            if (DriveInput.Pressed(Key.C, g => g.buttonNorth)) { if (cockpit) { cockpit = false; far = false; } else if (far) cockpit = true; else far = true; Apply(); }
            float dt = Time.deltaTime;
            float spd = Mathf.Abs(car.Speed);
            ReadLook(dt);

            if (cockpit && cockpitAnchor)
            {
                lookYaw = Mathf.Clamp(lookYaw, -110f, 110f); lookPitch = Mathf.Clamp(lookPitch, -25f, 30f);
                transform.SetPositionAndRotation(cockpitAnchor.position, cockpitAnchor.rotation * Quaternion.Euler(lookPitch, lookYaw, 0f));
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 68f, dt * 3f);
                return;
            }

            camYaw = Mathf.LerpAngle(camYaw, car.transform.eulerAngles.y, 1f - Mathf.Exp(-dt * 2.6f));   // lazy cruise swing
            lookPitch = Mathf.Clamp(lookPitch, -12f, 55f);
            var yaw = Quaternion.Euler(0f, camYaw, 0f);
            var orbit = Quaternion.Euler(0f, camYaw + lookYaw, 0f) * Quaternion.Euler(lookPitch, 0f, 0f);
            float back = (far ? 7f : 4.4f) + spd * (far ? 0.04f : 0.025f);
            float rise = far ? 1.1f : 0.55f;
            Vector3 pivot = car.transform.position + Vector3.up * 1.1f;
            Vector3 want = pivot + orbit * new Vector3(0f, rise, -back);
            if (want.y < car.transform.position.y + 0.4f) want.y = car.transform.position.y + 0.4f; // stay above the road
            // follow tightly while orbiting so the drag feels direct, softly while chasing
            float follow = idle < ReturnDelay ? 20f : 5f;
            transform.position = Vector3.Lerp(transform.position, want, 1f - Mathf.Exp(-dt * follow));
            float lead = Mathf.Lerp(4f, 0f, Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(0f, lookYaw)) / 60f));
            Vector3 look = pivot + yaw * Vector3.forward * lead;
            transform.rotation = Quaternion.LookRotation(look - transform.position);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Min(76f, 58f + spd * 0.2f), dt * 1.5f);
        }

        void ReadLook(float dt)
        {
            Vector2 d = Vector2.zero;   // degrees this frame
            var mouse = Mouse.current;
            if (mouse != null && (mouse.rightButton.isPressed || mouse.leftButton.isPressed) && !TouchControls.Active)
                d += mouse.delta.ReadValue() * 0.25f;
            var pad = Gamepad.current;
            if (pad != null)
            {
                Vector2 st = pad.rightStick.ReadValue();
                if (st.sqrMagnitude > 0.04f) d += new Vector2(st.x, -st.y) * 160f * dt;
            }
            d += TouchControls.LookDelta * 220f;

            if (d.sqrMagnitude > 0.0001f)
            {
                lookYaw = Mathf.DeltaAngle(0f, lookYaw + d.x);
                lookPitch -= d.y;
                idle = 0f;
                return;
            }
            idle += dt;
            if (idle > ReturnDelay)
            {
                // ease back behind the car (faster when driving)
                float k = 1f - Mathf.Exp(-dt * (Mathf.Abs(car.Speed) > 2f ? 3f : 1.2f));
                lookYaw = Mathf.LerpAngle(lookYaw, 0f, k);
                lookPitch = Mathf.Lerp(lookPitch, 0f, k);
            }
        }

        void Apply()
        {
            if (interiorParts) interiorParts.SetActive(cockpit);
            cam.nearClipPlane = cockpit ? 0.05f : 0.3f;
        }
    }
}
