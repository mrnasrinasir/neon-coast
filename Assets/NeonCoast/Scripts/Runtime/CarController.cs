using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonCoast
{
    /// Step 4 driving model: a dynamic Rigidbody on four raycast wheels with spring/damper
    /// suspension, anti-roll bars, a slip-angle tyre model with a friction circle, an engine
    /// torque curve with an automatic gearbox, and switchable assists:
    /// traction control, ABS, stability control and speed-sensitive steering.
    /// Tuned to sit between arcade and simulation.
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        const float EngineBrake = 0.3f;         // share of peak torque the engine resists with off-throttle
        const float RollingResistance = 0.015f; // tyre rolling resistance coefficient (typical road car)

        public enum Drive { Rear, Front, All }

        [System.Serializable]
        public class CarSpec
        {
            public string name = "Sports coupe";
            public Color paint = new Color(0.05f, 0.55f, 0.58f);
            [Header("Mass")]
            public float mass = 1250f;              // kg
            public float comHeight = 0.38f;         // m above car origin
            public float comForward = -0.15f;       // m, + = towards the front
            [Header("Engine and gearbox")]
            public float maxTorque = 330f;          // Nm at peak
            public float peakRpm = 4800f, redline = 7200f, idleRpm = 900f;
            public float[] gears = { 3.3f, 2.15f, 1.55f, 1.2f, 0.97f, 0.8f };
            public float finalDrive = 3.7f;
            public Drive drive = Drive.Rear;
            [Range(0f, 1f)] public float rearTorqueShare = 0.6f; // used for All-wheel drive
            [Header("Brakes and steering")]
            public float brakeForce = 15000f;       // N total
            [Range(0f, 1f)] public float frontBrakeBias = 0.62f;
            public float maxSteerDeg = 34f;
            public float steerSpeed = 4f;           // input units per second
            [Header("Tyres and suspension")]
            public float grip = 1.15f;              // friction coefficient
            public float rearGrip = 1f;             // multiplier on rear tyres
            public float spring = 36000f;           // N/m per wheel
            public float damper = 3200f;            // Ns/m per wheel
            public float antiRoll = 9000f;          // N per m of difference
            [Header("Aero")]
            public float dragArea = 0.72f;          // Cd x frontal area, m^2
            public float downforce = 0.25f;         // N per (m/s)^2
        }

        public CarSpec[] carPresets =
        {
            new CarSpec { name = "Sports coupe", paint = new Color(0.05f, 0.55f, 0.58f), mass = 1250f, comForward = -0.15f,
                maxTorque = 330f, peakRpm = 5200f, redline = 7400f, drive = Drive.Rear, grip = 1.18f, rearGrip = 1.0f,
                spring = 40000f, damper = 3400f, antiRoll = 11000f, maxSteerDeg = 38f, steerSpeed = 6f, dragArea = 0.66f },
            new CarSpec { name = "Convertible GT", paint = new Color(0.86f, 0.32f, 0.26f), mass = 1520f, comForward = 0.12f, comHeight = 0.42f,
                maxTorque = 420f, peakRpm = 4000f, redline = 6400f, gears = new[] { 3.1f, 2.0f, 1.42f, 1.1f, 0.88f, 0.72f }, finalDrive = 3.4f,
                drive = Drive.Rear, grip = 1.02f, rearGrip = 0.96f, spring = 30000f, damper = 2900f, antiRoll = 7000f,
                maxSteerDeg = 35f, steerSpeed = 4.8f, brakeForce = 16000f, dragArea = 0.8f },
            new CarSpec { name = "Performance saloon", paint = new Color(0.92f, 0.92f, 0.9f), mass = 1420f, comForward = 0.15f,
                maxTorque = 360f, peakRpm = 4500f, redline = 6900f, drive = Drive.All, rearTorqueShare = 0.6f,
                grip = 1.12f, rearGrip = 1.03f, spring = 38000f, damper = 3300f, antiRoll = 10000f,
                maxSteerDeg = 37f, steerSpeed = 5.4f, brakeForce = 16500f, dragArea = 0.74f },
        };
        public int carIndex;
        public bool assists = true;

        [Header("Wheels")]
        public float wheelRadius = 0.33f;
        public float suspensionTravel = 0.3f;

        [Header("Visual parts (set by the scene builder)")]
        public Transform body;
        public Transform[] frontWheelPivots;
        public Transform[] wheels;              // order: front left, front right, rear left, rear right
        public Renderer[] brakeLights;
        public Renderer[] reverseLightRenderers;   // modelled reverse lamps (step 6 models); generated next to the tail lights if empty
        public Material brakeOn, brakeOff, paintMaterial;
        public GameObject[] bodyVariants;          // one body per preset (step 6); empty in older scenes
        public Light[] headlights;

        // Read by the HUD and camera.
        public float Speed { get; private set; }    // forward speed, m/s
        public float Rpm { get; private set; }
        public int Gear { get; private set; } = 1;  // -1 reverse, 1..n forward
        public bool TractionActive { get; private set; }
        public bool StabilityActive { get; private set; }
        public bool Reversing => reverse;
        /// 0..1 while brake is held at a standstill, counting up to reverse engaging.
        public float ReverseCharge => Mathf.Clamp01(reverseHold / ReverseDelay);
        public bool Stopped { get; private set; }
        public CarSpec Current => carPresets[carIndex];

        struct WheelState
        {
            public Transform pivot, visual;
            public Vector3 restLocal;     // pivot position at full droop + travel/2 (mount point)
            public bool grounded, front, left;
            public float compression, lastCompression, load, spin;
            public RaycastHit hit;
        }

        Rigidbody rb;
        WheelState[] w;
        DriveCommand cmd;
        float steer, shiftTimer, flipTimer, steerAngle;
        bool reverse;
        float reverseHold;
        const float ReverseDelay = 0.5f; // hold brake this long at a standstill to engage reverse
        Renderer[] reverseLights;
        Material reverseOn, reverseOff;
        Vector3 spawnPos;
        Quaternion spawnRot;
        const int groundMask = ~0; // rays start inside the car's own collider, so they never hit it

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.None;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearDamping = 0f;
            rb.angularDamping = 0.3f;
            rb.maxAngularVelocity = 12f;
            Time.fixedDeltaTime = 1f / 100f;

            spawnPos = transform.position + Vector3.up * 0.3f;
            spawnRot = transform.rotation;

            w = new WheelState[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                var pivot = wheels[i].parent;
                w[i].pivot = pivot;
                w[i].visual = wheels[i];
                w[i].restLocal = pivot.localPosition + Vector3.up * (suspensionTravel * 0.5f);
                w[i].front = pivot.localPosition.z > 0f;
                w[i].left = pivot.localPosition.x < 0f;
            }
            EnsureGround();
            CreateReverseLights();
            SelectCar(carIndex);
        }

        /// Scenes generated before step 4 have no ground collider. Add an invisible flat one so
        /// the car has something to stand on (re-running the scene builder adds the real ones).
        void EnsureGround()
        {
            // Ignore the car's own collider: a ray from above would otherwise hit its roof.
            foreach (var hit in Physics.RaycastAll(transform.position + Vector3.up * 2f, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody != rb) return;
            var g = new GameObject("Runtime ground (rebuild scene to replace)");
            var box = g.AddComponent<BoxCollider>();
            box.size = new Vector3(8000f, 1f, 8000f);
            g.transform.position = new Vector3(0f, -0.5f, 0f);
            Debug.LogWarning("Neon Coast: no ground collider found under the car; added a flat runtime ground. Run Neon Coast > Build Prototype Scene to regenerate.");
        }

        void CreateReverseLights()
        {
            if (brakeLights == null || brakeLights.Length == 0 || !brakeOff) return;
            reverseOff = new Material(brakeOff);
            reverseOff.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.55f));
            reverseOff.SetColor("_EmissionColor", Color.black);
            reverseOn = new Material(reverseOff);
            reverseOn.EnableKeyword("_EMISSION");
            reverseOn.SetColor("_EmissionColor", new Color(1f, 0.97f, 0.9f) * 4f);
            if (reverseLightRenderers != null && reverseLightRenderers.Length > 0)
            {
                reverseLights = reverseLightRenderers;
                foreach (var r in reverseLights) if (r) r.sharedMaterial = reverseOff;
                return;
            }
            reverseLights = new Renderer[brakeLights.Length];
            for (int i = 0; i < brakeLights.Length; i++)
            {
                var src = brakeLights[i].transform;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.name = "ReverseLight";
                go.transform.SetParent(src.parent, false);
                go.transform.localPosition = src.localPosition + new Vector3(-Mathf.Sign(src.localPosition.x) * 0.38f, 0f, 0f);
                go.transform.localScale = new Vector3(0.16f, src.localScale.y, src.localScale.z);
                reverseLights[i] = go.GetComponent<Renderer>();
                reverseLights[i].sharedMaterial = reverseOff;
            }
        }

        public void SelectCar(int i)
        {
            carIndex = Mathf.Clamp(i, 0, carPresets.Length - 1);
            var c = Current;
            rb.mass = c.mass;
            rb.centerOfMass = new Vector3(0f, c.comHeight, c.comForward);
            rb.inertiaTensor = new Vector3(c.mass * 1.4f, c.mass * 1.6f, c.mass * 0.45f); // pitch (x), yaw (y), roll (z), kg m^2
            rb.inertiaTensorRotation = Quaternion.identity;
            if (paintMaterial) paintMaterial.SetColor("_BaseColor", c.paint);
            if (bodyVariants != null)
                for (int k = 0; k < bodyVariants.Length; k++)
                    if (bodyVariants[k]) bodyVariants[k].SetActive(k == carIndex);
            Gear = 1; reverse = false;
        }

        public void ResetCar() => ResetAt(spawnPos, spawnRot);

        void ResetAt(Vector3 pos, Quaternion rot)
        {
            rb.position = pos; rb.rotation = rot;
            transform.SetPositionAndRotation(pos, rot);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            Gear = 1; reverse = false;
        }

        void Update()
        {
            cmd = DriveInput.Read();
            if (DriveInput.Pressed(Key.Digit1)) SelectCar(0);
            if (DriveInput.Pressed(Key.Digit2)) SelectCar(1);
            if (DriveInput.Pressed(Key.Digit3)) SelectCar(2);
            if (DriveInput.Pressed(Key.Tab, g => g.dpad.right)) SelectCar((carIndex + 1) % carPresets.Length);
            if (DriveInput.Pressed(Key.G, g => g.buttonWest)) assists = !assists;
            if (DriveInput.Pressed(Key.Enter, g => g.startButton) || DriveInput.Pressed(Key.Backspace)) ResetCar();

            // Fell out of the world: put the car back at the start.
            if (transform.position.y < -20f) ResetCar();

            // Flip recovery: upside down or on its side and slow for 2 s -> set upright where it is.
            if (Vector3.Dot(transform.up, Vector3.up) < 0.35f && rb.linearVelocity.magnitude < 3f) flipTimer += Time.deltaTime;
            else flipTimer = 0f;
            if (flipTimer > 2f)
            {
                flipTimer = 0f;
                var fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                ResetAt(transform.position + Vector3.up * 1.2f, Quaternion.LookRotation(fwd.normalized, Vector3.up));
            }
            UpdateVisuals(Time.deltaTime);
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            var c = Current;
            Vector3 v = rb.linearVelocity;
            float fwdSpeed = Vector3.Dot(v, transform.forward);
            float speed = v.magnitude;
            Speed = fwdSpeed;

            // ---- steering: smoothed, reduced with speed (more strongly with assists) ----
            float steerTarget = cmd.steer;
            // return to centre faster than turning in, so quick left-right changes feel responsive
            float steerRate = Mathf.Abs(steerTarget) < Mathf.Abs(steer) || steerTarget * steer < 0f ? c.steerSpeed * 1.6f : c.steerSpeed;
            steer = Mathf.MoveTowards(steer, steerTarget, steerRate * dt);
            if (assists) steer = Mathf.MoveTowards(steer, steerTarget, steerRate * 0.8f * dt);   // easy mode: quicker, still smooth
            float speedFactor = 1f + Mathf.Abs(fwdSpeed) / (assists ? 40f : 60f); // gentle: keeps plenty of lock at city speeds
            steerAngle = steer * c.maxSteerDeg / speedFactor;

            // ---- gearbox: brake held at a standstill selects reverse ----
            float throttle = cmd.throttle, brake = cmd.brake;
            Stopped = Mathf.Abs(fwdSpeed) < 0.6f;
            if (!reverse && Stopped && brake > 0.1f && throttle < 0.1f) reverseHold += dt; else reverseHold = 0f;
            if (!reverse && reverseHold >= ReverseDelay) { reverse = true; reverseHold = 0f; }
            if (reverse && fwdSpeed > -0.6f && throttle > 0.1f) reverse = false;
            if (reverse) { float t = throttle; throttle = brake; brake = t; }

            float driveRatio;
            if (reverse) { Gear = -1; driveRatio = -3.2f * c.finalDrive; }
            else
            {
                if (Gear < 1) Gear = 1;
                driveRatio = c.gears[Gear - 1] * c.finalDrive;
            }

            // engine speed from road speed (clutch slip below idle)
            float wheelRps = Mathf.Abs(fwdSpeed) / wheelRadius;
            float rpm = wheelRps * Mathf.Abs(driveRatio) * 60f / (2f * Mathf.PI);
            Rpm = Mathf.Clamp(Mathf.Max(rpm, c.idleRpm + throttle * 1800f * Mathf.Clamp01(1f - rpm / 2500f)), c.idleRpm, c.redline);

            if (!reverse)
            {
                shiftTimer -= dt;
                if (shiftTimer <= 0f)
                {
                    if (rpm > c.redline * 0.93f && Gear < c.gears.Length) { Gear++; shiftTimer = 0.25f; }
                    else if (Gear > 1 && rpm < c.peakRpm * 0.55f) { Gear--; shiftTimer = 0.25f; }
                }
            }

            float torqueCurve = TorqueCurve(Rpm, c);
            float engineForce = shiftTimer > 0.1f ? 0f : throttle * c.maxTorque * torqueCurve * driveRatio * 0.85f / wheelRadius;
            if (Rpm >= c.redline - 50f && rpm >= c.redline) engineForce = 0f; // limiter

            // engine braking: off the throttle, the engine drags the driven wheels back.
            // Stronger at high rpm and in low gears, like a real car coasting in gear.
            float coast = Mathf.Clamp01(1f - throttle * 4f);
            if (coast > 0f && shiftTimer <= 0.1f && Mathf.Abs(fwdSpeed) > 0.5f)
            {
                float rpmFrac = Mathf.InverseLerp(c.idleRpm, c.redline, rpm);
                float brakeTorque = c.maxTorque * EngineBrake * (0.35f + 0.65f * rpmFrac);
                engineForce -= Mathf.Sign(fwdSpeed) * coast * brakeTorque * Mathf.Abs(driveRatio) * 0.85f / wheelRadius;
            }

            // ---- suspension ----
            int groundedCount = 0;
            for (int i = 0; i < w.Length; i++)
            {
                Vector3 mount = transform.TransformPoint(w[i].restLocal);
                float rayLen = suspensionTravel + wheelRadius;
                w[i].lastCompression = w[i].compression;
                if (Physics.Raycast(mount, -transform.up, out w[i].hit, rayLen, groundMask, QueryTriggerInteraction.Ignore) && w[i].hit.rigidbody != rb)
                {
                    w[i].grounded = true; groundedCount++;
                    w[i].compression = Mathf.Clamp(rayLen - w[i].hit.distance, 0f, suspensionTravel);
                }
                else { w[i].grounded = false; w[i].compression = 0f; }
            }
            for (int i = 0; i < w.Length; i++)
            {
                if (!w[i].grounded) { w[i].load = 0f; continue; }
                float vel = (w[i].compression - w[i].lastCompression) / dt;
                float f = c.spring * w[i].compression + c.damper * vel;
                // anti-roll bar: compare with the other wheel on the same axle
                int other = i ^ 1;
                f += c.antiRoll * (w[i].compression - w[other].compression);
                f = Mathf.Max(0f, f);
                w[i].load = f;
                rb.AddForceAtPosition(transform.up * f, w[i].hit.point);
            }

            // ---- tyres ----
            TractionActive = false;
            float driveShareFront = c.drive == Drive.Front ? 0.5f : c.drive == Drive.All ? (1f - c.rearTorqueShare) * 0.5f : 0f;
            float driveShareRear = c.drive == Drive.Rear ? 0.5f : c.drive == Drive.All ? c.rearTorqueShare * 0.5f : 0f;
            Quaternion steerRot = Quaternion.AngleAxis(steerAngle, transform.up);

            for (int i = 0; i < w.Length; i++)
            {
                if (!w[i].grounded) continue;
                var h = w[i].hit;
                Vector3 n = h.normal;
                Vector3 wf = Vector3.ProjectOnPlane(w[i].front ? steerRot * transform.forward : transform.forward, n).normalized;
                Vector3 ws = Vector3.Cross(n, wf);
                Vector3 pv = rb.GetPointVelocity(h.point);
                float vLong = Vector3.Dot(pv, wf), vLat = Vector3.Dot(pv, ws);

                float mu = c.grip * (w[i].front ? 1f : c.rearGrip);
                float fz = Mathf.Max(0f, w[i].load);
                float fMax = mu * fz;

                // longitudinal: drive + brakes + rolling resistance
                float fx = engineForce * (w[i].front ? driveShareFront : driveShareRear);
                if (assists && Mathf.Abs(fx) > fMax * 0.75f) { fx = Mathf.Sign(fx) * fMax * 0.75f; TractionActive = true; }

                float brakeShare = (w[i].front ? c.frontBrakeBias : 1f - c.frontBrakeBias) * 0.5f;
                float fb = brake * c.brakeForce * brakeShare;
                bool handbrake = cmd.handbrake && !w[i].front;
                if (handbrake) fb = Mathf.Max(fb, c.brakeForce * 0.35f);
                bool locked = false;
                if (fb > 0f)
                {
                    if (Mathf.Abs(vLong) < 0.4f) fx -= Mathf.Clamp(vLong * c.mass * 0.25f / dt, -fb, fb);      // hold still
                    else
                    {
                        float limit = assists && !handbrake ? fMax * 0.88f : fMax;                              // ABS keeps it below lock
                        if (fb > limit && !(assists && !handbrake)) locked = true;
                        fx -= Mathf.Sign(vLong) * Mathf.Min(fb, limit);
                    }
                }
                fx -= Mathf.Clamp(vLong, -1f, 1f) * fz * RollingResistance;                                    // rolling resistance

                // lateral: slip angle with a saturating curve
                float slip = Mathf.Atan2(vLat, Mathf.Max(Mathf.Abs(vLong), 3f));
                float fy = -fMax * Mathf.Sin(1.55f * Mathf.Atan(9f * slip));
                if (locked || handbrake) fy *= 0.45f;

                // friction circle: longitudinal force uses up lateral grip
                if (Mathf.Abs(fx) > fMax)
                {
                    fx = Mathf.Sign(fx) * fMax * 0.9f;   // wheelspin or lock: sliding friction
                    fy *= 0.35f;
                }
                else
                {
                    float latCap = Mathf.Sqrt(Mathf.Max(0f, fMax * fMax - fx * fx));
                    fy = Mathf.Clamp(fy, -latCap, latCap);
                }

                rb.AddForceAtPosition(wf * fx + ws * fy, h.point + n * 0.12f);
                w[i].spin += vLong / wheelRadius * dt * Mathf.Rad2Deg;
                if (handbrake || locked) w[i].spin -= vLong / wheelRadius * dt * Mathf.Rad2Deg;
            }

            // ---- aero ----
            rb.AddForce(-v * speed * 0.5f * 1.2f * c.dragArea);
            if (groundedCount > 0) rb.AddForce(-transform.up * c.downforce * fwdSpeed * fwdSpeed);

            // ---- easy handling (assists on): steer the yaw rate directly and soak up sideways slides ----
            // The tyre model still runs underneath; this guides the car to where the stick points, so
            // turning is easy and smooth at any speed and spins are rare.
            StabilityActive = false;
            if (assists && groundedCount >= 3 && Mathf.Abs(fwdSpeed) > 0.8f)
            {
                float yaw = Vector3.Dot(rb.angularVelocity, transform.up);
                float wheelbase = 2.6f;
                float lock_ = steer * c.maxSteerDeg * Mathf.Deg2Rad;
                float target = fwdSpeed * Mathf.Tan(lock_) / wheelbase;                       // geometric turn rate
                float maxYaw = c.grip * 9.81f * 1.15f / Mathf.Max(4f, Mathf.Abs(fwdSpeed));  // what the tyres can hold
                target = Mathf.Clamp(target, -maxYaw, maxYaw);
                float err = target - yaw;
                rb.AddTorque(transform.up * err * c.mass * 5f);
                StabilityActive = Mathf.Abs(err) > 0.25f;

                // bleed off sideways velocity so the car goes where it points (keeps a little drift feel)
                Vector3 side = transform.right;
                float vSide = Vector3.Dot(v, side);
                float keep = cmd.handbrake ? 0.85f : 0.2f;
                rb.AddForce(-side * vSide * c.mass * (1f - keep) * 2.5f);
            }

            // airborne: keep the car level-ish so jumps land on wheels
            if (groundedCount == 0)
            {
                Vector3 axis = Vector3.Cross(transform.up, Vector3.up);
                rb.AddTorque(axis * c.mass * 2f - rb.angularVelocity * c.mass * 0.3f);
            }
        }

        static float TorqueCurve(float rpm, CarSpec c)
        {
            if (rpm <= c.peakRpm) return Mathf.Lerp(0.55f, 1f, Mathf.InverseLerp(c.idleRpm, c.peakRpm, rpm));
            return Mathf.Lerp(1f, 0.72f, Mathf.InverseLerp(c.peakRpm, c.redline, rpm));
        }

        void UpdateVisuals(float dt)
        {
            if (body) body.localRotation = Quaternion.identity; // body roll now comes from physics
            if (w != null)
                for (int i = 0; i < w.Length; i++)
                {
                    var p = w[i].pivot;
                    if (!p) continue;
                    float drop = w[i].grounded ? (suspensionTravel - w[i].compression) : suspensionTravel;
                    p.localPosition = w[i].restLocal + Vector3.down * drop;
                    p.localRotation = w[i].front ? Quaternion.Euler(0f, steerAngle, 0f) : Quaternion.identity;
                    if (w[i].visual) w[i].visual.localRotation = Quaternion.Euler(w[i].spin, 0f, 90f);
                }
            bool braking = (cmd.brake > 0.1f && !reverse) || (cmd.throttle > 0.1f && reverse) || cmd.handbrake;
            if (reverseLights != null)
                foreach (var rl in reverseLights) if (rl) rl.sharedMaterial = reverse ? reverseOn : reverseOff;
            if (brakeLights != null && brakeOn && brakeOff)
                foreach (var b in brakeLights) if (b) b.sharedMaterial = braking ? brakeOn : brakeOff;
        }
    }
}
