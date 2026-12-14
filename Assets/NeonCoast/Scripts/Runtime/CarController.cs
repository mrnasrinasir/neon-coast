using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// Prototype handling model: a kinematic bicycle model on a Rigidbody, tuned to sit
    /// between arcade and simulation. Assists raise grip, limit steering at speed and stop
    /// power oversteer. Step 4 of the plan replaces this with full vehicle physics.
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [System.Serializable]
        public class Tuning
        {
            public string name = "Coupe";
            public Color paint = new Color(0.05f, 0.55f, 0.58f);
            public float accel = 9f;        // m/s^2 at standstill
            public float topSpeed = 62f;    // m/s
            public float brake = 14f;       // m/s^2
            public float reverseTop = 10f;  // m/s
            public float wheelbase = 2.6f;  // m
            public float maxSteerDeg = 32f;
            public float steerRate = 3.5f;  // input units per second
            public float grip = 9f;         // lateral damping per second
            public float drag = 0.0018f;
            public float rolling = 0.05f;
        }

        public Tuning[] cars =
        {
            new Tuning { name = "Sports coupe", paint = new Color(0.05f, 0.55f, 0.58f), accel = 9.5f, topSpeed = 64f, grip = 9f, steerRate = 4f },
            new Tuning { name = "Convertible GT", paint = new Color(0.86f, 0.32f, 0.26f), accel = 7.5f, topSpeed = 58f, grip = 7.5f, steerRate = 3f, maxSteerDeg = 30f },
            new Tuning { name = "Performance saloon", paint = new Color(0.92f, 0.92f, 0.9f), accel = 8.5f, topSpeed = 60f, grip = 10.5f, steerRate = 3.5f, wheelbase = 2.75f },
        };
        public int carIndex;
        public bool assists = true;

        [Header("Visual parts (set by the scene builder)")]
        public Transform body;
        public Transform[] frontWheelPivots;
        public Transform[] wheels;
        public Renderer[] brakeLights;
        public Material brakeOn, brakeOff, paintMaterial;
        public Light[] headlights;

        public float Speed => forwardSpeed;
        public Tuning Current => cars[carIndex];

        Rigidbody rb;
        DriveCommand cmd;
        float steer, yawRate, forwardSpeed, lateral, accel, wheelAngle, steerAngle;
        Vector3 spawnPos;
        Quaternion spawnRot;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.mass = 1300f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            spawnPos = transform.position;
            spawnRot = transform.rotation;
            SelectCar(carIndex);
        }

        public void SelectCar(int i)
        {
            carIndex = Mathf.Clamp(i, 0, cars.Length - 1);
            if (paintMaterial) paintMaterial.SetColor("_BaseColor", Current.paint);
        }

        public void ResetCar()
        {
            rb.position = spawnPos;
            rb.rotation = spawnRot;
            rb.linearVelocity = Vector3.zero;
            yawRate = 0f;
        }

        void Update()
        {
            cmd = DriveInput.Read();
            if (DriveInput.Pressed(Key.Digit1)) SelectCar(0);
            if (DriveInput.Pressed(Key.Digit2)) SelectCar(1);
            if (DriveInput.Pressed(Key.Digit3)) SelectCar(2);
            if (DriveInput.Pressed(Key.G, g => g.buttonWest)) assists = !assists;
            if (DriveInput.Pressed(Key.Enter, g => g.startButton) || DriveInput.Pressed(Key.Backspace)) ResetCar();
            UpdateVisuals(Time.deltaTime);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var t = Current;
            steer = Mathf.MoveTowards(steer, cmd.steer, dt * t.steerRate * (assists ? 1f : 1.4f));

            Vector3 f = transform.forward, r = transform.right;
            Vector3 v = rb.linearVelocity;
            float vf = Vector3.Dot(v, f), vl = Vector3.Dot(v, r);

            float a = 0f;
            if (cmd.throttle > 0f)
            {
                if (vf < -0.5f) a += t.brake * cmd.throttle;
                else a += cmd.throttle * t.accel * Mathf.Max(0f, 1f - Mathf.Max(0f, vf) / t.topSpeed);
            }
            if (cmd.brake > 0f)
            {
                if (vf > 0.5f) a -= cmd.brake * t.brake * (assists ? 1f : 0.9f);
                else a -= cmd.brake * t.accel * 0.6f * Mathf.Max(0f, 1f - Mathf.Max(0f, -vf) / t.reverseTop);
            }
            a -= t.drag * vf * Mathf.Abs(vf) + t.rolling * vf;
            if (cmd.handbrake) a -= Mathf.Sign(vf) * Mathf.Min(Mathf.Abs(vf) / dt, 4f);
            vf += a * dt;

            float spd = Mathf.Abs(vf);
            float limit = t.maxSteerDeg * Mathf.Deg2Rad / (1f + spd / (assists ? 16f : 28f));
            steerAngle = steer * limit;
            float targetYaw = vf / t.wheelbase * Mathf.Tan(steerAngle);
            float response = cmd.handbrake ? 2.5f : (assists ? 10f : 7f);
            yawRate += (targetYaw - yawRate) * Mathf.Min(1f, dt * response);

            float grip = t.grip * (assists ? 1.15f : 1f);
            if (cmd.handbrake) grip = 1.2f;
            else if (!assists && Mathf.Abs(vl) > 3f && cmd.throttle > 0.5f) grip *= 0.55f;
            vl *= Mathf.Exp(-grip * dt);

            rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, yawRate * Mathf.Rad2Deg * dt, 0f));
            rb.linearVelocity = f * vf + r * vl;
            rb.angularVelocity = Vector3.zero;

            forwardSpeed = vf;
            lateral = vl;
            accel = a;
        }

        void OnCollisionEnter(Collision c)
        {
            yawRate *= 0.3f; // stop spinning against walls
        }

        void UpdateVisuals(float dt)
        {
            if (body)
            {
                float roll = Mathf.Clamp(-lateral * 0.6f, -3.5f, 3.5f);
                float pitch = Mathf.Clamp(-accel * 0.25f, -2.5f, 2.5f);
                body.localRotation = Quaternion.Slerp(body.localRotation, Quaternion.Euler(pitch, 0f, roll), 1f - Mathf.Exp(-dt * 6f));
            }
            wheelAngle += forwardSpeed * dt / 0.33f * Mathf.Rad2Deg;
            if (wheels != null)
                foreach (var w in wheels) if (w) w.localRotation = Quaternion.Euler(wheelAngle, 0f, 90f);
            if (frontWheelPivots != null)
                foreach (var p in frontWheelPivots) if (p) p.localRotation = Quaternion.Euler(0f, steerAngle * Mathf.Rad2Deg, 0f);
            bool braking = cmd.brake > 0.1f && forwardSpeed > 0.5f || cmd.handbrake;
            if (brakeLights != null && brakeOn && brakeOff)
                foreach (var b in brakeLights) if (b) b.sharedMaterial = braking ? brakeOn : brakeOff;
        }
    }
}
