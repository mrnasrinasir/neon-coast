using UnityEngine;

namespace NeonCoast
{
    /// Step 8 (second slice): traffic and pedestrians on the inner street grid.
    /// Cars keep to the right-hand lane of the straight grid streets, stop for traffic signals at
    /// every crossing, sometimes turn there, and follow the car ahead. Pedestrians walk the grid
    /// pavements. Like the loop traffic, everything is kinematic and recycled around the player.
    public partial class TrafficSystem
    {
        [Header("Grid streets (baked by the scene builder)")]
        public float[] gridX;                     // north-south streets: x of each
        public float[] gridXWidth, gridXMin, gridXMax;   // their widths and z extent
        public float[] gridZ;                     // east-west streets: z of each
        public float[] gridZWidth, gridZMin, gridZMax;   // their widths and x extent
        public Renderer[] signalNS, signalEW;     // lamp heads facing each direction of travel
        public Material signalRed, signalAmber, signalGreen, signalOff;   // lenses come in red, amber, green triplets
        public Vector3[] loopSignalPos;           // where grid streets meet the loop (signals for loop traffic)
        public int[] loopSignalAxis;              // which phase loop traffic follows there
        public float[] loopSignalHalf;            // half width of the side street (stop line distance)
        float[] loopSignalS;
        public int maxGridCars = 24, maxGridPeds = 30;

        const float GridLane = 2.6f;              // lane centre, metres right of the street centre line
        const float SignalCycle = 24f;            // NS green 0-9, amber 9-11, EW green 12-21, amber 21-23

        readonly System.Collections.Generic.List<Agent> gridCars = new System.Collections.Generic.List<Agent>(),
                                                        gridPeds = new System.Collections.Generic.List<Agent>();
        int activeGridCars, activeGridPeds;
        int lastSignal = -1;

        bool HasGrid => gridX != null && gridX.Length > 0 && gridZ != null && gridZ.Length > 0;

        void StartGrid()
        {
            if (!HasGrid) return;
            for (int i = 0; i < maxGridCars; i++) { var a = MakeCar(100 + i); a.grid = true; gridCars.Add(a); }
            for (int i = 0; i < maxGridPeds; i++) { var a = MakePed(100 + i); a.grid = true; gridPeds.Add(a); }
            foreach (var a in gridCars) RespawnGrid(a, true);
            foreach (var a in gridPeds) RespawnGrid(a, true);
        }

        void SetGridDensity(int carsOn, int pedsOn)
        {
            activeGridCars = Mathf.Clamp(carsOn, 0, gridCars.Count); activeGridPeds = Mathf.Clamp(pedsOn, 0, gridPeds.Count);
            for (int i = 0; i < gridCars.Count; i++) gridCars[i].t.gameObject.SetActive(i < activeGridCars);
            for (int i = 0; i < gridPeds.Count; i++) gridPeds[i].t.gameObject.SetActive(i < activeGridPeds);
        }

        // ---------- signals ----------
        /// 0 = red, 1 = amber, 2 = green for travel along `axis` (0 = north-south, 1 = east-west).
        static int SignalState(int axis)
        {
            float p = Mathf.Repeat(Time.time, SignalCycle);
            if (axis == 1) p = Mathf.Repeat(p - SignalCycle / 2f, SignalCycle);
            return p < 9f ? 2 : p < 11f ? 1 : 0;
        }

        void UpdateSignalLamps()
        {
            int s = SignalState(0) * 3 + SignalState(1);
            if (s == lastSignal) return;
            lastSignal = s;
            SetLamps(signalNS, SignalState(0)); SetLamps(signalEW, SignalState(1));
        }

        void SetLamps(Renderer[] lamps, int state)
        {
            if (lamps == null) return;
            var on = state == 2 ? signalGreen : state == 1 ? signalAmber : signalRed;
            for (int i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i]) continue;
                // three-light heads: lens i % 3 is red (0), amber (1), green (2); only the current one is lit
                lamps[i].sharedMaterial = !signalOff ? on : (i % 3 == state ? on : signalOff);
            }
        }

        /// Loop traffic stops at red (and amber, if there is room) where grid streets join the loop.
        float LoopSignalGap(Agent a, float gap)
        {
            if (loopSignalS == null)
            {
                if (loopSignalPos == null || loopSignalAxis == null || loopSignalHalf == null) return gap;
                loopSignalS = new float[loopSignalPos.Length];
                for (int k = 0; k < loopSignalPos.Length; k++) loopSignalS[k] = NearestS(loopSignalPos[k]);
            }
            for (int k = 0; k < loopSignalS.Length; k++)
            {
                float toLine = Wrap((loopSignalS[k] - a.s) * a.dir) - (loopSignalHalf[k] + 4f);
                if (toLine < -0.5f || toLine > 40f) continue;
                int sig = SignalState(loopSignalAxis[k]);
                if (sig == 0 || (sig == 1 && toLine > 6f)) gap = Mathf.Min(gap, toLine + 5f);
            }
            return gap;
        }

        // ---------- geometry helpers ----------
        // axis 0: along a north-south street (line = gridX index, t = z); axis 1: along an east-west street (t = x)
        float LineCoord(int axis, int line) => axis == 0 ? gridX[line] : gridZ[line];
        float[] Cross(int axis) => axis == 0 ? gridZ : gridX;
        float[] CrossWidth(int axis) => axis == 0 ? gridZWidth : gridXWidth;
        float TMin(int axis, int line) => axis == 0 ? gridXMin[line] : gridZMin[line];
        float TMax(int axis, int line) => axis == 0 ? gridXMax[line] : gridZMax[line];

        Vector3 GridPos(Agent a)
        {
            float c = LineCoord(a.axis, a.line);
            return a.axis == 0 ? new Vector3(c + a.offset * a.dir, 0f, a.s) : new Vector3(a.s, 0f, c - a.offset * a.dir);
        }

        Vector3 GridFwd(Agent a) => a.axis == 0 ? new Vector3(0f, 0f, a.dir) : new Vector3(a.dir, 0f, 0f);

        /// Index of the next crossing ahead of `t`, or -1.
        int NextCrossing(int axis, float t, int dir, float margin)
        {
            var cross = Cross(axis); int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < cross.Length; i++)
            {
                float d = (cross[i] - t) * dir;
                if (d > margin && d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ---------- update ----------
        void UpdateGrid(float dt, Vector3 pp)
        {
            if (!HasGrid) return;
            UpdateSignalLamps();
            for (int i = 0; i < activeGridCars; i++) UpdateGridCar(gridCars[i], dt, pp);
            for (int i = 0; i < activeGridPeds; i++) UpdateGridPed(gridPeds[i], dt, pp);
        }

        void UpdateGridCar(Agent a, float dt, Vector3 pp)
        {
            if (a.parked) { if (Time.frameCount % 30 == a.line % 30) RespawnGrid(a, false); return; }
            if (CrashedUpdate(a, dt, pp)) return;
            // car ahead in the same lane
            float gap = 999f;
            for (int i = 0; i < activeGridCars; i++)
            {
                var o = gridCars[i];
                if (o == a || o.crashT > 0f || o.axis != a.axis || o.line != a.line || o.dir != a.dir) continue;
                float g = (o.s - a.s) * a.dir;
                if (g > 0f && g < gap) gap = g;
            }
            gap -= CarLength;

            Vector3 pos = GridPos(a), fwd = GridFwd(a), right = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 d = pp - pos;
            float along = Vector3.Dot(d, fwd), lateral = Mathf.Abs(Vector3.Dot(d, right));
            if (along > 0f && along < 30f && lateral < 2.6f) gap = Mathf.Min(gap, along - CarLength);
            gap = CrashedGap(pos, fwd, gap);

            // signal at the next crossing: stop at the line unless already too close to stop (amber run)
            int j = NextCrossing(a.axis, a.s, a.dir, -(GridLane + 1.5f));
            float want = a.cruise;
            if (j >= 0)
            {
                float stopLine = Cross(a.axis)[j] - a.dir * (CrossWidth(a.axis)[j] * 0.5f + 1.5f);
                float toLine = (stopLine - a.s) * a.dir;
                int sig = SignalState(a.axis);
                if (toLine > -0.5f && toLine < 40f && (sig == 0 || (sig == 1 && toLine > 6f))) gap = Mathf.Min(gap, toLine + 5f);   // red: always stop at the line; amber: only if there is room

                // decide once per crossing whether to turn, and where the new lane crosses ours
                if (a.decided != j)
                {
                    a.decided = j; a.turnDir = 0;
                    if (rng.NextDouble() < 0.3)
                    {
                        int nd = rng.NextDouble() < 0.5 ? 1 : -1;
                        int nAxis = 1 - a.axis;
                        float here = LineCoord(a.axis, a.line) + (a.axis == 0 ? a.offset * a.dir : -a.offset * a.dir);
                        float room = nd > 0 ? TMax(nAxis, j) - here : here - TMin(nAxis, j);
                        if (room > 40f)
                        {
                            a.turnDir = nd;
                            a.turnAt = nAxis == 1 ? Cross(a.axis)[j] - GridLane * nd : Cross(a.axis)[j] + GridLane * nd;
                        }
                    }
                }
                if (a.turnDir != 0)
                {
                    float toTurn = (a.turnAt - a.s) * a.dir;
                    if (toTurn < 18f) want = Mathf.Min(want, 6f);
                    if (toTurn <= 0f)
                    {
                        int nAxis = 1 - a.axis;
                        float nt = a.axis == 0 ? pos.x : pos.z;
                        a.axis = nAxis; a.line = j; a.dir = a.turnDir; a.s = nt; a.turnDir = 0; a.decided = -1;
                        pos = GridPos(a); fwd = GridFwd(a);
                    }
                }
            }

            want = Mathf.Min(want, Mathf.Max(0f, (gap - 5f) * 0.9f));
            float rate = want < a.speed ? 9f : 2.5f;
            a.speed = Mathf.MoveTowards(a.speed, want, rate * dt);
            a.s += a.speed * dt * a.dir;

            pos = GridPos(a);
            a.t.SetPositionAndRotation(pos, Quaternion.Slerp(a.t.rotation, Quaternion.LookRotation(fwd), 1f - Mathf.Exp(-dt * 6f)));

            bool atEnd = a.dir > 0 ? a.s > TMax(a.axis, a.line) - 6f : a.s < TMin(a.axis, a.line) + 6f;
            if (atEnd || (pos - pp).sqrMagnitude > 320f * 320f) RespawnGrid(a, false);
        }

        void UpdateGridPed(Agent a, float dt, Vector3 pp)
        {
            if (a.parked) { if (Time.frameCount % 30 == 7) RespawnGrid(a, false); return; }
            if (PedKnocked(a, dt, pp)) return;
            a.s += a.speed * dt * a.dir;
            if (a.dir > 0 ? a.s > TMax(a.axis, a.line) - 2f : a.s < TMin(a.axis, a.line) + 2f) { a.dir = -a.dir; a.offset = -a.offset; }   // turn back at the loop
            Vector3 pos = PedAdjust(a, GridPos(a) + Vector3.up * 0.12f, dt, pp);
            a.phase += dt * a.speed * 4f;
            pos.y += Mathf.Abs(Mathf.Sin(a.phase)) * (a.legL ? 0.025f : 0.05f);
            a.t.SetPositionAndRotation(pos, Quaternion.LookRotation(GridFwd(a)));
            Swing(a, 1f);
            if ((pos - pp).sqrMagnitude > 300f * 300f) RespawnGrid(a, false);
        }

        /// Places an agent on a random grid street near the player (out of sight after the first spawn).
        void RespawnGrid(Agent a, bool initial)
        {
            Vector3 pp = player ? player.position : Vector3.zero;
            for (int tries = 0; tries < 16; tries++)
            {
                int axis = rng.NextDouble() < 0.5 ? 0 : 1;
                int line = rng.Next(axis == 0 ? gridX.Length : gridZ.Length);
                float lo = TMin(axis, line) + 10f, hi = TMax(axis, line) - 10f;
                if (hi <= lo) continue;
                // aim near the player along this street
                float centre = axis == 0 ? pp.z : pp.x;
                float s = Mathf.Clamp(centre + Rand(-260f, 260f), lo, hi);
                a.axis = axis; a.line = line; a.s = s; a.dir = rng.NextDouble() < 0.5 ? 1 : -1;
                a.decided = -1; a.turnDir = 0;
                if (a.car) { a.offset = GridLane; a.cruise = Rand(8f, 13f); a.speed = a.cruise * 0.7f; }
                else
                {
                    float half = (axis == 0 ? gridXWidth[line] : gridZWidth[line]) * 0.5f;
                    a.offset = (rng.NextDouble() < 0.5 ? -1f : 1f) * (half + Rand(0.8f, 3f));
                    a.speed = Rand(1.1f, 1.7f);
                }
                Vector3 at = GridPos(a);
                float dist = (at - pp).magnitude;
                if (dist < (initial ? 30f : 120f) || dist > 300f) continue;
                if (a.car)
                {
                    bool clear = true;
                    foreach (var o in gridCars)
                        if (o != a && o.axis == a.axis && o.line == a.line && o.dir == a.dir && Mathf.Abs(o.s - a.s) < 15f) { clear = false; break; }
                    if (!clear) continue;
                    // not on a crossing
                    bool onCrossing = false;
                    var cross = Cross(axis);
                    for (int k = 0; k < cross.Length; k++) if (Mathf.Abs(cross[k] - s) < CrossWidth(axis)[k]) onCrossing = true;
                    if (onCrossing) continue;
                }
                a.parked = false;
                a.t.SetPositionAndRotation(at + (a.car ? Vector3.zero : Vector3.up * 0.12f), Quaternion.LookRotation(GridFwd(a)));
                return;
            }
            // nowhere suitable this frame: park it far away and try again later
            // (it used to keep updating from a placeholder lane, which flashed cars at the grid edge)
            a.t.position = new Vector3(0f, -100f, 0f);
            a.axis = 0; a.line = 0; a.s = TMin(0, 0); a.dir = -1;
            a.parked = true;
        }
    }
}
