using System;
using Cosmos.Simulation;
using UnityEngine;

namespace Cosmos.Runtime
{
    /// <summary>Orbit camera around a focus point in simulation space, with logarithmic zoom from metres to light-years.</summary>
    public sealed class SpaceCamera
    {
        public const float ViewDistance = 10f;

        public readonly Camera Camera;
        public Vec3d Focus { get; private set; }
        public int FollowId { get; private set; }
        public double Distance { get; private set; }
        public double TargetDistance;
        public float Yaw = -1.2f, Pitch = 0.45f;
        public float TargetYaw = -1.2f, TargetPitch = 0.45f;
        public float AimYawDegrees, AimPitchDegrees;      // used by the main menu to frame the planet off-centre
        public double MaxDistance = 2e15;
        double minDistance = 1e3;

        Vec3d offset;       // transition offset that decays while following a body
        Vec3d freeTarget;

        public SpaceCamera(Camera camera)
        {
            Camera = camera;
            FollowId = -1;
            Distance = TargetDistance = 5e11;
        }

        public void Jump(Vec3d focus, double distance)
        {
            FollowId = -1;
            Focus = focus;
            freeTarget = focus;
            Distance = TargetDistance = distance;
        }

        public void JumpFollow(CelestialBody b, double distance)
        {
            FollowId = b.Id;
            offset = Vec3d.Zero;
            Focus = b.Position;
            Distance = TargetDistance = distance;
        }

        /// <summary>Puts the camera exactly where it was (loading a save, leaving cinematic mode).</summary>
        public void Restore(Vec3d focus, double distance, float yaw, float pitch, int followId)
        {
            FollowId = followId;
            offset = Vec3d.Zero;
            Focus = focus;
            freeTarget = focus;
            Distance = TargetDistance = distance;
            SnapAngles(yaw, pitch);
        }

        public void Follow(CelestialBody b, double distance)
        {
            offset = Focus - b.Position;
            FollowId = b.Id;
            TargetDistance = distance;
        }

        public void FlyTo(Vec3d point, double distance)
        {
            FollowId = -1;
            freeTarget = point;
            TargetDistance = distance;
        }

        public void Unfollow()
        {
            if (FollowId < 0) return;
            FollowId = -1;
            freeTarget = Focus;
        }

        public void SetAngles(float yaw, float pitch)
        {
            TargetYaw = yaw;
            TargetPitch = Mathf.Clamp(pitch, -1.55f, 1.55f);
        }

        public void SnapAngles(float yaw, float pitch) { SetAngles(yaw, pitch); Yaw = TargetYaw; Pitch = TargetPitch; }

        public void Rotate(Vector2 pixels, float sensitivity)
        {
            float k = 4.0f / Mathf.Max(Screen.height, 200) * sensitivity;
            TargetYaw -= pixels.x * k;
            TargetPitch = Mathf.Clamp(TargetPitch - pixels.y * k, -1.55f, 1.55f);
        }

        public void Zoom(double factor)
        {
            TargetDistance = Math.Max(minDistance, Math.Min(MaxDistance, TargetDistance * factor));
        }

        public void Pan(Vector2 pixels)
        {
            Unfollow();
            double metresPerPixel = Distance * 2.0 * Math.Tan(Camera.fieldOfView * 0.5 * Math.PI / 180.0) / Math.Max(Screen.height, 1);
            Vector3 d = -(Camera.transform.right * pixels.x + Camera.transform.up * pixels.y);
            freeTarget = freeTarget + new Vec3d(d.x, d.z, d.y) * metresPerPixel;
            Focus = freeTarget;
        }

        /// <summary>Keyboard flight: x = right, y = up, z = forward.</summary>
        public void Move(Vector3 local, float dt)
        {
            if (local.sqrMagnitude < 1e-6f) return;
            Unfollow();
            Transform t = Camera.transform;
            Vector3 w = t.right * local.x + t.up * local.y + t.forward * local.z;
            freeTarget = freeTarget + new Vec3d(w.x, w.z, w.y) * (Distance * 0.8 * dt);
        }

        public ViewFrame Tick(SimulationWorld world, float dt)
        {
            CelestialBody follow = FollowId >= 0 ? world.Get(FollowId) : null;
            if (FollowId >= 0 && follow == null) Unfollow();
            if (follow != null)
            {
                offset = offset * Math.Exp(-dt * 9.0);
                Focus = follow.Position + offset;
                freeTarget = Focus;
                minDistance = follow.Radius * (follow.Kind == BodyKind.BlackHole ? 9.0 : 1.25);
            }
            else
            {
                Focus = Focus + (freeTarget - Focus) * (1.0 - Math.Exp(-dt * 8.0));
                minDistance = 1e3;
            }
            TargetDistance = Math.Max(minDistance, Math.Min(MaxDistance, TargetDistance));
            double ld = Math.Log(Math.Max(Distance, 1.0)), lt = Math.Log(Math.Max(TargetDistance, 1.0));
            Distance = Math.Exp(ld + (lt - ld) * (1.0 - Math.Exp(-dt * 5.0)));
            float s = 1f - Mathf.Exp(-dt * 14f);
            Yaw += (TargetYaw - Yaw) * s;
            Pitch += (TargetPitch - Pitch) * s;

            float cp = Mathf.Cos(Pitch);
            Vector3 pos = new Vector3(cp * Mathf.Cos(Yaw), Mathf.Sin(Pitch), cp * Mathf.Sin(Yaw)) * ViewDistance;
            Transform tr = Camera.transform;
            tr.position = pos;
            tr.rotation = Quaternion.LookRotation(-pos.normalized, Vector3.up) * Quaternion.Euler(AimPitchDegrees, AimYawDegrees, 0f);

            return new ViewFrame
            {
                Origin = Focus,
                MetersPerUnit = Distance / ViewDistance,
                CameraPosition = pos,
                CameraForward = tr.forward,
                TanHalfFov = Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad),
                ScreenHeight = Screen.height
            };
        }
    }
}
