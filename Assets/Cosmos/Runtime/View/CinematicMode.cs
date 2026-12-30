using System;
using System.Collections.Generic;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    public struct CameraState
    {
        public Vec3d Focus;
        public double Distance;
        public float Yaw, Pitch, AimYaw, AimPitch;
        public int FollowId;
    }

    /// <summary>
    /// Trailer-style showcase: letterbox bars, planned shots with slow drift and dolly, fades and title captions.
    /// Nothing is added to the undo history; the camera and time speed are put back on exit.
    /// </summary>
    public sealed class CinematicMode : IDisposable
    {
        public const double SlowMotion = 3600.0;      // at most one hour per second while filming

        readonly Session session;
        readonly Canvas canvas;
        readonly Image topBar, bottomBar, fade;
        readonly Text title, subtitle, hint;
        List<int> subjects;
        int index;
        float time;
        CinematicShot shot;

        public readonly CameraState Before;
        public readonly double SpeedBefore;
        public float Age { get; private set; }
        public CinematicShot Shot { get { return shot; } }

        public CinematicMode(Session s)
        {
            session = s;
            SpaceCamera cam = s.Cam;
            Before = new CameraState
            {
                Focus = cam.Focus, Distance = cam.TargetDistance, Yaw = cam.TargetYaw, Pitch = cam.TargetPitch,
                AimYaw = cam.AimYawDegrees, AimPitch = cam.AimPitchDegrees, FollowId = cam.FollowId
            };
            SpeedBefore = s.Speed;
            if (s.Speed > SlowMotion) s.Speed = SlowMotion;      // direct assignment: not an undo step

            canvas = Ui.Canvas("Cosmos Cinematic", 5);
            fade = Ui.Box("Fade", canvas.transform, Color.black, false);
            fade.raycastTarget = false;
            Ui.Stretch(fade.rectTransform);
            topBar = Ui.Box("Letterbox Top", canvas.transform, Color.black, false);
            bottomBar = Ui.Box("Letterbox Bottom", canvas.transform, Color.black, false);
            title = Ui.Label(canvas.transform, "", 44, Theme.Text, TextAnchor.LowerLeft, FontStyle.Bold);
            subtitle = Ui.Label(canvas.transform, "", 22, Theme.Muted, TextAnchor.LowerLeft);
            hint = Ui.Label(canvas.transform, "Tap or press Esc to exit", 20, Theme.Muted, TextAnchor.UpperRight);
            Cut(0);
            Layout();
        }

        public void Update(float dt)
        {
            Age += dt;
            time += dt;
            SimulationWorld w = session.World;
            if (w.Bodies.Count == 0) return;
            if (time >= shot.Seconds || w.Get(shot.BodyId) == null) Cut(index + 1);

            float k = Mathf.Clamp01(time / shot.Seconds);
            bool portrait = Screen.height > Screen.width;
            SpaceCamera cam = session.Cam;
            cam.TargetDistance = shot.Distance * (portrait ? 1.7 : 1.0) * (1.0 + (shot.Dolly - 1.0) * Mathf.SmoothStep(0f, 1f, k));
            cam.SetAngles(shot.Yaw + shot.YawRate * time, shot.Pitch + shot.PitchDrift * k);
            cam.AimYawDegrees = portrait ? 0f : shot.AimYawDegrees;
            cam.AimPitchDegrees = portrait ? -3f : 0f;

            fade.color = new Color(0f, 0f, 0f, CinematicPlanner.FadeAlpha(time, shot.Seconds));
            float words = Mathf.Clamp01((time - 1f) / 0.8f) * Mathf.Clamp01((shot.Seconds - 1f - time) / 0.6f);
            title.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, words);
            subtitle.color = new Color(0.78f, 0.81f, 0.9f, words);
            hint.color = new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, Mathf.Clamp01(3.5f - Age));
            Layout();
        }

        void Layout()
        {
            float aspect = (float)Screen.width / Mathf.Max(Screen.height, 1);
            float bar = Mathf.Clamp((1f - aspect / 2.39f) * 0.5f, 0.04f, 0.12f) * Mathf.SmoothStep(0f, 1f, Age / 1.2f);
            Ui.Anchor(topBar.rectTransform, new Vector2(0, 1f - bar), Vector2.one, Vector2.zero, Vector2.zero);
            Ui.Anchor(bottomBar.rectTransform, Vector2.zero, new Vector2(1, bar), Vector2.zero, Vector2.zero);
            Ui.Anchor(title.rectTransform, new Vector2(0, bar), new Vector2(1, bar), new Vector2(64, 46), new Vector2(-64, 110));
            Ui.Anchor(subtitle.rectTransform, new Vector2(0, bar), new Vector2(1, bar), new Vector2(66, 14), new Vector2(-64, 46));
            Ui.Anchor(hint.rectTransform, new Vector2(0, 1f - bar), new Vector2(1, 1f - bar), new Vector2(0, -60), new Vector2(-30, -14));
        }

        void Cut(int i)
        {
            subjects = CinematicPlanner.Subjects(session.World, session.SelectedId);
            if (subjects.Count == 0) return;
            index = i;
            shot = CinematicPlanner.Shot(session.World, subjects[i % subjects.Count], i);
            time = 0f;
            CelestialBody b = session.World.Get(shot.BodyId);
            if (b == null) return;
            session.Cam.JumpFollow(b, shot.Distance);
            session.Cam.SnapAngles(shot.Yaw, shot.Pitch);
            title.text = b.Name.ToUpperInvariant();
            subtitle.text = Describe(b);
        }

        string Describe(CelestialBody b)
        {
            string kind = b.IsStar ? BodyFactory.KindName(b) + " · " + Format.Temperature(b.Temperature) : BodyFactory.KindName(b);
            CelestialBody p = session.ParentOf(b);
            return p != null ? kind + " · " + Format.Distance((b.Position - p.Position).Magnitude) + " from " + p.Name : kind;
        }

        public void Dispose()
        {
            SpaceCamera cam = session.Cam;
            cam.AimYawDegrees = Before.AimYaw;
            cam.AimPitchDegrees = Before.AimPitch;
            cam.Restore(Before.Focus, Before.Distance, Before.Yaw, Before.Pitch, session.World.Get(Before.FollowId) != null ? Before.FollowId : -1);
            session.Speed = SpeedBefore;
            Object.Destroy(canvas.gameObject);
        }
    }
}
