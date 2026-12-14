using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// Exterior chase camera and interior cockpit camera. C or gamepad Y switches.
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public CarController car;
        public Transform cockpitAnchor;
        public GameObject interiorParts;
        public bool cockpit;

        Camera cam;
        float camYaw;

        public string ModeName => cockpit ? "Interior" : "Chase";

        void Start()
        {
            cam = GetComponent<Camera>();
            camYaw = car.transform.eulerAngles.y;
            transform.position = car.transform.position + Quaternion.Euler(0f, camYaw, 0f) * new Vector3(0f, 2.2f, -6.5f);
            Apply();
        }

        void LateUpdate()
        {
            if (DriveInput.Pressed(Key.C, g => g.buttonNorth)) { cockpit = !cockpit; Apply(); }
            float dt = Time.deltaTime;
            float spd = Mathf.Abs(car.Speed);

            if (cockpit && cockpitAnchor)
            {
                transform.SetPositionAndRotation(cockpitAnchor.position, cockpitAnchor.rotation);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 68f, dt * 3f);
                return;
            }

            camYaw = Mathf.LerpAngle(camYaw, car.transform.eulerAngles.y, 1f - Mathf.Exp(-dt * 4f));
            var yaw = Quaternion.Euler(0f, camYaw, 0f);
            float back = 6.5f + spd * 0.03f;
            Vector3 want = car.transform.position + yaw * new Vector3(0f, 2.2f, -back);
            transform.position = Vector3.Lerp(transform.position, want, 1f - Mathf.Exp(-dt * 8f));
            Vector3 look = car.transform.position + yaw * Vector3.forward * 4f + Vector3.up;
            transform.rotation = Quaternion.LookRotation(look - transform.position);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, Mathf.Min(80f, 60f + spd * 0.25f), dt * 3f);
        }

        void Apply()
        {
            if (interiorParts) interiorParts.SetActive(cockpit);
            cam.nearClipPlane = cockpit ? 0.05f : 0.3f;
        }
    }
}
