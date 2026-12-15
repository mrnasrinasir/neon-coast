using UnityEngine;

namespace NeonCoast
{
    /// Pedestrian reactions to the player's car, kept light and non-graphic for the relaxed tone:
    /// people hop out of the way of a car coming at them, and someone clipped by the car is
    /// knocked over, lies for a moment, then gets back up and walks on.
    public partial class TrafficSystem
    {
        const float KnockTime = 3f, RecoverTime = 0.8f;
        Vector3 playerVel, lastPlayerPos;
        bool havePlayerPos;

        void TrackPlayer(Vector3 pp, float dt)
        {
            if (dt <= 0f) return;
            if (havePlayerPos)
            {
                Vector3 v = (pp - lastPlayerPos) / dt; v.y = 0f;
                if (v.sqrMagnitude > 80f * 80f) v = Vector3.zero;   // a reset or teleport, not real speed
                playerVel = Vector3.Lerp(playerVel, v, 1f - Mathf.Exp(-dt * 12f));
            }
            lastPlayerPos = pp; havePlayerPos = true;
        }

        /// Handles a knocked-over pedestrian. Returns true while they are down (skip normal walking).
        bool PedKnocked(Agent a, float dt, Vector3 pp)
        {
            if (a.knock <= 0f)
            {
                if (!HitBy(a.t.position, 1.8f, null, out var hitVel)) return false;
                float pspeed = hitVel.magnitude;
                a.knock = KnockTime;
                a.knockPos = a.t.position; a.knockPos.y = 0f;
                a.knockDir = (hitVel / pspeed).normalized;
                a.knockVel = a.knockDir * Mathf.Min(pspeed * 0.5f, 8f);
                a.dodgeOff = Vector3.zero;
            }
            a.knock -= dt;
            float t = KnockTime - a.knock;
            a.knockPos += a.knockVel * dt;
            a.knockVel = Vector3.MoveTowards(a.knockVel, Vector3.zero, 14f * dt);
            float lie = t < 0.35f ? t / 0.35f : a.knock < 0.6f ? Mathf.Max(0f, a.knock) / 0.6f : 1f;   // 0 standing, 1 lying
            float hop = t < 0.5f ? Mathf.Sin(t / 0.5f * Mathf.PI) * 0.5f : 0f;
            var rot = Quaternion.LookRotation(a.knockDir) * Quaternion.Euler(-90f * lie, 0f, 0f);
            a.t.SetPositionAndRotation(a.knockPos + Vector3.up * (0.12f + hop + 0.2f * lie), rot);
            if (a.knock <= 0f) { a.recover = RecoverTime; a.recoverFrom = a.knockPos; }
            return true;
        }

        /// After walking position `pos` is known: blends back from a fall and adds a dodge hop.
        Vector3 PedAdjust(Agent a, Vector3 pos, float dt, Vector3 pp)
        {
            if (a.recover > 0f)
            {
                a.recover -= dt;
                Vector3 from = a.recoverFrom; from.y = pos.y;
                pos = Vector3.Lerp(pos, from, Mathf.Clamp01(a.recover / RecoverTime));
            }

            // dodge a car coming straight at us
            Vector3 d = pos - pp; d.y = 0f;
            float dist = d.magnitude, pspeed = playerVel.magnitude;
            if (a.dodge <= 0f && pspeed > 5f && dist < 10f && dist > 0.1f && Vector3.Dot(playerVel, d / dist) > pspeed * 0.8f)
            {
                a.dodge = 0.45f;
                Vector3 side = Vector3.Cross(Vector3.up, playerVel / pspeed);
                if (Vector3.Dot(d, side) < 0f) side = -side;
                a.dodgeDir = side;
            }
            if (a.dodge > 0f)
            {
                a.dodge -= dt;
                a.dodgeOff += a.dodgeDir * 7f * dt;
                pos.y += Mathf.Sin(Mathf.Clamp01(1f - a.dodge / 0.45f) * Mathf.PI) * 0.35f;
            }
            else a.dodgeOff = Vector3.MoveTowards(a.dodgeOff, Vector3.zero, 0.6f * dt);   // drift back to the walk line
            return pos + a.dodgeOff;
        }
    }
}
