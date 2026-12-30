using System;
using System.Collections.Generic;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Cosmos.Runtime
{
    // Selected-object inspector/editor: Overview, Motion, Surface, Orbit.
    public sealed partial class Hud
    {
        int inspectorTab;
        int inspectorId = -1;
        string inspectorKey = "";
        RawImage inspectorPicture;
        readonly List<Action> liveRows = new List<Action>();

        void BuildInspector()
        {
            CelestialBody b = session.Selected;
            if (b == null) return;
            Ui.Clear(inspector);
            liveRows.Clear();
            inspectorId = b.Id;
            inspectorKey = "";
            bool editableSurface = !b.IsStar && b.Kind != BodyKind.BlackHole;
            if (!editableSurface && inspectorTab == 2) inspectorTab = 0;

            RectTransform head = Ui.New("Header", inspector);
            Ui.Anchor(head, new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -88), new Vector2(-12, -10));
            inspectorPicture = Ui.Picture(head, 72f);
            Ui.Pin(inspectorPicture.rectTransform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(72f, 72f));
            InputField name = Ui.Field(head, b.Name, "Name", s =>
            {
                if (s.Trim().Length == 0 || s.Trim() == b.Name) return;
                session.Record("Rename " + b.Name, "name:" + b.Id);
                b.Name = s.Trim();
                session.MarkDirty();
            });
            Ui.Anchor((RectTransform)name.transform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(82, -28), new Vector2(-68, 28));
            Button close = Ui.IconButton(head, UiIcon.Close, "", () => session.Select(-1), 58f, 58f);
            Ui.Pin((RectTransform)close.transform, new Vector2(1, 0.5f), Vector2.zero, new Vector2(58f, 58f));

            RectTransform tabs = Ui.Row(inspector, 6f, -1f, TextAnchor.MiddleCenter, true);
            Ui.Anchor(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -142), new Vector2(-12, -94));
            string[] names = { "Overview", "Motion", "Composition", "Orbit" };
            for (int i = 0; i < names.Length; i++)
            {
                if (i == 2 && !editableSurface) continue;
                int tab = i;
                Ui.TextButton(tabs, names[i], i == inspectorTab ? Theme.Accent : Theme.Card, () => { inspectorTab = tab; BuildInspector(); }, 18, 44f);
            }

            RectTransform area = Ui.New("Content", inspector);
            Ui.Anchor(area, Vector2.zero, Vector2.one, new Vector2(4, 6), new Vector2(-4, -150));
            RectTransform col = Ui.Scroll(area, 6f, 8);
            if (inspectorTab == 1) MotionTab(col, b);
            else if (inspectorTab == 2) CompositionTab(col, b);
            else if (inspectorTab == 3) OrbitTab(col, b);
            else OverviewTab(col, b);
            RefreshPicture(b);
        }

        /// <summary>Records an undo step before an inspector edit. A key merges slider drags into one step.</summary>
        void Edit(CelestialBody b, string what, string key = null)
        {
            session.Record(what + " of " + b.Name, key == null ? null : key + ":" + b.Id);
        }

        void OverviewTab(RectTransform col, CelestialBody b)
        {
            InfoRow(col, "Type", () => b.IsStar ? BodyFactory.SpectralLetter(b.Temperature) + "-type main-sequence star" : BodyFactory.KindName(b), liveRows);
            double m0 = b.Mass;
            if (b.IsStar)
                EditRow(col, "Mass", () => b.Mass, v => { Edit(b, "Change mass", "mass"); b.Mass = v; BodyFactory.ApplyMainSequence(b); session.MarkDirty(); },
                        0.08 * PhysicalConstants.SolarMass, 60.0 * PhysicalConstants.SolarMass, true, Format.Mass, true, liveRows);
            else if (b.Kind == BodyKind.BlackHole)
                EditRow(col, "Mass", () => b.Mass, v => { Edit(b, "Change mass", "mass"); b.Mass = v; b.Radius = BodyFactory.SchwarzschildRadius(v); }, m0 * 1e-2, m0 * 1e2, true, Format.Mass, true, liveRows);
            else
                EditRow(col, "Mass", () => b.Mass, v => { Edit(b, "Change mass", "mass"); b.Mass = v; }, m0 * 1e-3, m0 * 1e3, true, Format.Mass, true, liveRows);

            if (b.IsStar || b.Kind == BodyKind.BlackHole)
                InfoRow(col, b.IsStar ? "Radius" : "Event horizon", () => Format.Radius(b.Radius), liveRows);
            else
            {
                double r0 = b.Radius;
                EditRow(col, "Radius", () => b.Radius, v => { Edit(b, "Change radius", "radius"); b.Radius = v; }, r0 * 0.1, r0 * 10.0, true, Format.Radius, false, liveRows);
            }
            InfoRow(col, "Density", () => Format.Num(b.Density) + " kg/m³", liveRows);
            if (b.Kind != BodyKind.BlackHole)
            {
                InfoRow(col, "Surface gravity", () => Format.Num(b.SurfaceGravity) + " m/s² (" + Format.Num(b.SurfaceGravity / 9.80665) + " g)", liveRows);
                InfoRow(col, "Escape velocity", () => Format.Speed(b.EscapeVelocity), liveRows);
            }
            if (b.IsStar)
            {
                InfoRow(col, "Temperature", () => Format.Temperature(b.Temperature), liveRows);
                InfoRow(col, "Luminosity", () => Format.Num(b.Luminosity / PhysicalConstants.SolarLuminosity) + " Suns", liveRows);
                InfoRow(col, "Age", () => Format.Num(b.AgeYears / 1e9) + " billion years", liveRows);
                InfoRow(col, "Lifetime (est.)", () => Format.Num(BodyFactory.MainSequenceLifetimeYears(b.Mass / PhysicalConstants.SolarMass) / 1e9) + " billion years", liveRows);
                Note(col, "Star values use main-sequence approximations. Stellar evolution arrives in Phase 3.");
            }
            else if (b.Kind == BodyKind.BlackHole)
                Note(col, "Gravity is Newtonian; the light bending you see uses the Schwarzschild formula. The accretion disk is visual only.");
            else
            {
                InfoRow(col, "Equilibrium temp.", () => Format.Temperature(Climate.EquilibriumTemperature(session.World.Bodies, b)), liveRows);
                Note(col, "Temperature from starlight and albedo only; greenhouse effect arrives with Phase 3 atmospheres.");
            }
        }

        void Note(Transform col, string text) { Ui.Size(Ui.Label(col, text, 16, Theme.Muted, TextAnchor.UpperLeft), -1f, 58f); }

        void MotionTab(RectTransform col, CelestialBody b)
        {
            InfoRow(col, "Speed", () => Format.Speed(b.Velocity.Magnitude), liveRows);
            InfoRow(col, "Orbits", () => { CelestialBody p = session.ParentOf(b); return p != null ? p.Name : "-"; }, liveRows);
            if (session.ParentOf(b) != null)
                EditRow(col, "Speed", () =>
                {
                    CelestialBody p = session.ParentOf(b);
                    if (p == null) return 0.0;
                    double circ = OrbitalMechanics.CircularSpeed(PhysicalConstants.G * (p.Mass + b.Mass), (b.Position - p.Position).Magnitude);
                    return (b.Velocity - p.Velocity).Magnitude / circ;
                }, k => session.SetOrbitSpeed(k, false), 0.0, 1.6, false, v => v.ToString("0.00") + "× circular", false, liveRows);
            RectTransform row = Ui.Row(col, 6f, 52f, TextAnchor.MiddleCenter, true);
            Ui.TextButton(row, "Circularize", Theme.Raised, session.Circularize, 18, 50f);
            Ui.TextButton(row, "Reverse", Theme.Raised, session.ReverseOrbit, 18, 50f);
            Ui.TextButton(row, "Stop", Theme.Raised, session.StopBody, 18, 50f);
            Note(col, "1.00× circular keeps a round orbit; 1.41× escapes. Changes act through real gravity.");
            if (b.Kind == BodyKind.BlackHole) return;
            EditRow(col, "Day length", () => Math.Abs(b.RotationPeriod) / 3600.0,
                    v => { Edit(b, "Change day length", "day"); b.RotationPeriod = (b.RotationPeriod < 0 ? -1.0 : 1.0) * v * 3600.0; }, 1.0, 10000.0, true, v => Format.Duration(v * 3600.0), false, liveRows);
            Ui.TextButton(col, b.RotationPeriod < 0 ? "Spin: retrograde" : "Spin: prograde", Theme.Raised, () => { Edit(b, "Flip spin"); b.RotationPeriod = -b.RotationPeriod; BuildInspector(); }, 19, 48f);
            EditRow(col, "Axial tilt", () => b.AxialTiltDegrees, v => { Edit(b, "Change tilt", "tilt"); b.AxialTiltDegrees = v; }, 0.0, 180.0, false, v => v.ToString("0") + "°", false, liveRows);
        }

        void CompositionTab(RectTransform col, CelestialBody b)
        {
            Ui.Size(Ui.Label(col, "Estimated bulk composition", 21, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold), -1f, 38f);
            string[] materials;
            int[] shares;
            switch (b.Class)
            {
                case PlanetClass.GasGiant:
                    materials = new[] { "Hydrogen", "Helium", "Heavier compounds" };
                    shares = new[] { 89, 10, 1 };
                    break;
                case PlanetClass.IceGiant:
                    materials = new[] { "Water / ammonia / methane ice", "Hydrogen and helium", "Rock / metal" };
                    shares = new[] { 70, 15, 15 };
                    break;
                case PlanetClass.Ocean:
                case PlanetClass.EarthLike:
                    materials = new[] { "Silicate rock", "Iron / metal", "Water and volatiles" };
                    shares = new[] { 35, 30, 35 };
                    break;
                case PlanetClass.Frozen:
                    materials = new[] { "Water ice and volatiles", "Silicate rock", "Metal" };
                    shares = new[] { 65, 25, 10 };
                    break;
                case PlanetClass.Lava:
                case PlanetClass.Volcanic:
                    materials = new[] { "Silicate rock / melt", "Iron / metal", "Volatiles" };
                    shares = new[] { 70, 25, 5 };
                    break;
                default:
                    materials = new[] { "Silicate rock", "Iron / metal", "Volatiles" };
                    shares = new[] { 65, 30, 5 };
                    break;
            }
            for (int i = 0; i < materials.Length; i++)
                InfoRow(col, materials[i], () => shares[i].ToString() + "%", null);
            Note(col, "Illustrative class-based estimates, not measured samples. Change the world type below to explore different surface presets.");
            SurfaceTab(col, b);
        }

        void SurfaceTab(RectTransform col, CelestialBody b)
        {
            InfoRow(col, "Class", () => BodyFactory.ClassName(b.Class), liveRows);
            ClassButtons(col, b.Class, c =>
            {
                Edit(b, "Change class");
                b.Class = c;
                BodyFactory.ApplyClassLook(b);
                b.TextureKey = "";
                session.MarkDirty();
                BuildInspector();
            });
            RectTransform row = Ui.Row(col, 6f, 52f, TextAnchor.MiddleCenter, true);
            Ui.TextButton(row, "Next style", Theme.Raised, () => { Edit(b, "Change style"); b.AppearanceVariant = (b.AppearanceVariant + 1) % 6; b.TextureKey = ""; session.MarkDirty(); }, 18, 50f);
            Ui.TextButton(row, "New surface", Theme.Raised, () => { Edit(b, "New surface"); b.AppearanceSeed = BodyFactory.NextSeed(); b.TextureKey = ""; session.MarkDirty(); }, 18, 50f);
            EditRow(col, "Albedo", () => b.Albedo, v => { Edit(b, "Change albedo", "albedo"); b.Albedo = v; }, 0.0, 0.95, false, v => v.ToString("0.00"), false, liveRows);
            EditRow(col, "Atmosphere", () => b.AtmosphereGlow, v => { Edit(b, "Change atmosphere", "atmosphere"); b.AtmosphereGlow = (float)v; }, 0.0, 1.0, false, v => (v * 100.0).ToString("0") + "% (visual)", false, liveRows);
            EditRow(col, "Clouds", () => b.CloudOpacity, v => { Edit(b, "Change clouds", "clouds"); b.CloudOpacity = (float)v; }, 0.0, 1.0, false, v => (v * 100.0).ToString("0") + "% (visual)", false, liveRows);
            if (b.Class == PlanetClass.EarthLike || b.Class == PlanetClass.Ocean || b.Class == PlanetClass.SuperEarth)
                Ui.TextButton(col, b.NightLights > 0f ? "City lights: on" : "City lights: off", Theme.Raised, () => { Edit(b, "Toggle city lights"); b.NightLights = b.NightLights > 0f ? 0f : 1f; session.MarkDirty(); BuildInspector(); }, 19, 48f);
            Ui.TextButton(col, b.RingOuter > 0f ? "Rings: on" : "Rings: off", Theme.Raised, () =>
            {
                Edit(b, "Toggle rings");
                if (b.RingOuter > 0f) { b.RingInner = 0f; b.RingOuter = 0f; }
                else { b.RingInner = 1.25f; b.RingOuter = 2.27f; b.RingOpacity = 0.9f; }
                session.MarkDirty();
                BuildInspector();
            }, 19, 48f);
        }

        void OrbitTab(RectTransform col, CelestialBody b)
        {
            Func<CelestialBody> parent = () => session.ParentOf(b);
            Func<OrbitalElements> el = () =>
            {
                CelestialBody p = parent();
                return p == null ? new OrbitalElements() : OrbitalMechanics.FromState(b.Position - p.Position, b.Velocity - p.Velocity, PhysicalConstants.G * (p.Mass + b.Mass));
            };
            Func<Func<OrbitalElements, string>, string> show = f => parent() == null ? "-" : f(el());
            if (parent() == null) Note(col, "This is the most massive object here: others orbit it.");
            InfoRow(col, "Parent", () => parent() != null ? parent().Name : "-", liveRows);
            if (parent() != null)
            {
                double r0 = (b.Position - parent().Position).Magnitude;
                EditRow(col, "Move orbit", () => { CelestialBody p = parent(); return p == null ? r0 : (b.Position - p.Position).Magnitude; },
                        session.SetOrbitDistance, r0 * 0.1, r0 * 10.0, true, Format.Distance, false, liveRows);
            }
            InfoRow(col, "Semi-major axis", () => show(o => o.IsBound ? Format.Distance(o.SemiMajorAxis) : "unbound"), liveRows);
            InfoRow(col, "Eccentricity", () => show(o => o.Eccentricity.ToString("0.0000")), liveRows);
            InfoRow(col, "Inclination", () => show(o => (o.Inclination * PhysicalConstants.RadToDeg).ToString("0.00") + "°"), liveRows);
            InfoRow(col, "Period", () => show(o => Format.Duration(o.Period)), liveRows);
            InfoRow(col, "Periapsis", () => show(o => Format.Distance(o.Periapsis)), liveRows);
            InfoRow(col, "Apoapsis", () => show(o => o.IsBound ? Format.Distance(o.Apoapsis) : "-"), liveRows);
            InfoRow(col, "Distance now", () => parent() != null ? Format.Distance((b.Position - parent().Position).Magnitude) : "-", liveRows);
            InfoRow(col, "Orbital speed", () => parent() != null ? Format.Speed((b.Velocity - parent().Velocity).Magnitude) : "-", liveRows);
            InfoRow(col, "Status", () => show(o => o.IsBound ? "Bound orbit" : "Escaping"), liveRows);
            InfoRow(col, "Hill sphere", () => parent() != null ? Format.Distance(OrbitalMechanics.HillRadius((b.Position - parent().Position).Magnitude, b.Mass, parent().Mass)) : "-", liveRows);
            Note(col, "Predicted two-body orbit; other bodies perturb it over time.");
        }

        void RefreshPicture(CelestialBody b)
        {
            string key = "body:" + BodyViews.AppearanceKey(b);
            if (key == inspectorKey) return;
            inspectorKey = key;

            // The supplied PNGs are rendered sphere illustrations, not equirectangular
            // albedo maps. Use them for UI previews only; the in-world body remains a
            // true 3D sphere with dynamic lighting, atmosphere, eclipse and ring shading.
            string artworkKey = Hud.ArtworkKey(b);
            Texture2D artwork = string.IsNullOrEmpty(artworkKey)
                ? null
                : Resources.Load<Texture2D>("PlanetTextures/" + artworkKey);
            if (artwork != null)
            {
                Ui.Show(inspectorPicture, artwork);
                return;
            }
            RequestThumbnail(b.Clone(), key, inspectorPicture);
        }

        void RefreshInspector()
        {
            CelestialBody b = session.Selected;
            if (b == null) { SetInspector(false); return; }
            if (b.Id != inspectorId) { BuildInspector(); return; }
            for (int i = 0; i < liveRows.Count; i++) liveRows[i]();
            RefreshPicture(b);
        }
    }
}
