using System.Collections.Generic;
using UnityEngine;

namespace NeonCoast
{
    /// Crashes: a traffic car hit by the player (or by another crashed car) switches from scripted
    /// driving to physics, gets shunted and spins, can knock into other cars and pedestrians, and
    /// rests for a while before it is quietly recycled out of sight. Other traffic stops behind it.
    public partial class TrafficSystem
    {
        const float CrashRadius = 4.8f, CrashMinSpeed = 3f, RestTime = 8f;
        readonly List<Agent> crashed = new List<Agent>();

        /// Something moving that can hit traffic and people: the player, or a crashed car.
        bool HitBy(Vector3 p, float radius, Agent self, out Vector3 vel) => HitBy(p, radius, self, out vel, out _);

        bool HitBy(Vector3 p, float radius, Agent self, out Vector3 vel, out Vector3 at)
        {
            vel = Vector3.zero; at = p;
            Vector3 pp = player ? player.position : new Vector3(0f, -999f, 0f);
            Vector3 d = p - pp; d.y = 0f;
            if (d.sqrMagnitude < radius * radius && playerVel.magnitude > CrashMinSpeed) { vel = playerVel; at = pp; return true; }
            foreach (var o in crashed)
            {
                if (o == self || !o.rb) continue;
                Vector3 v = o.rb.linearVelocity; v.y = 0f;
                d = p - o.t.position; d.y = 0f;
                if (d.sqrMagnitude < radius * radius && v.magnitude > CrashMinSpeed) { vel = v; at = o.t.position; return true; }
            }
            return false;
        }

        void DetectCrashes()
        {
            for (int i = 0; i < activeCars; i++) TryCrash(cars[i]);
            for (int i = 0; i < activeGridCars; i++) TryCrash(gridCars[i]);
        }

        void TryCrash(Agent a)
        {
            if (a.crashT > 0f || !a.rb) return;
            if (!HitBy(a.t.position, CrashRadius, a, out var hitVel, out var hitAt)) return;
            // only actual contact: the other car's centre inside our footprint plus its half size
            Vector3 local = a.t.InverseTransformPoint(hitAt);
            if (Mathf.Abs(local.x) > 2.1f || Mathf.Abs(local.z) > 4.6f) return;
            Vector3 own = a.t.forward * a.speed;
            if ((hitVel - own).magnitude < CrashMinSpeed) return;   // a gentle nudge, not a crash
            a.crashT = 0.001f;
            crashed.Add(a);
            var rb = a.rb;
            rb.isKinematic = false;
            rb.mass = 1100f; rb.linearDamping = 0.25f; rb.angularDamping = 0.8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.linearVelocity = own + (hitVel - own) * 0.65f;
            rb.angularVelocity = Vector3.up * Rand(-2.5f, 2.5f);
            a.speed = 0f;
        }

        /// Runs instead of normal driving while the car is crashed. Returns true while crashed.
        bool CrashedUpdate(Agent a, float dt, Vector3 pp)
        {
            if (a.crashT <= 0f) return false;
            a.crashT += dt;
            bool resting = a.rb && a.rb.linearVelocity.sqrMagnitude < 0.25f;
            float dist = (a.t.position - pp).magnitude;
            if ((a.crashT > RestTime && resting && dist > 60f) || dist > despawnRadius || a.t.position.y < -20f)
            {
                Uncrash(a);
                if (a.grid) RespawnGrid(a, false); else Respawn(a, false);
            }
            return true;
        }

        void Uncrash(Agent a)
        {
            crashed.Remove(a);
            a.crashT = 0f;
            if (!a.rb) return;
            a.rb.linearVelocity = Vector3.zero; a.rb.angularVelocity = Vector3.zero;
            a.rb.isKinematic = true;
            a.rb.interpolation = RigidbodyInterpolation.None;
        }

        /// Shortens `gap` when a crashed car sits in the lane ahead.
        float CrashedGap(Vector3 pos, Vector3 fwd, float gap)
        {
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            foreach (var o in crashed)
            {
                Vector3 d = o.t.position - pos;
                float along = Vector3.Dot(d, fwd), lateral = Mathf.Abs(Vector3.Dot(d, right));
                if (along > 0f && along < 35f && lateral < 2.8f) gap = Mathf.Min(gap, along - CarLength);
            }
            return gap;
        }
    }
}
