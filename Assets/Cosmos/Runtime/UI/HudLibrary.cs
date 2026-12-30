using System;
using System.Collections.Generic;
using Cosmos.Procedural;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.UI;

namespace Cosmos.Runtime
{
    // Object library (grid of rendered icons) and the spawn page.
    public sealed partial class Hud
    {
        RectTransform libraryPage, spawnPage, tileGrid;
        readonly List<Button> categoryButtons = new List<Button>();
        readonly List<int> categoryIds = new List<int>();
        int category = -1;
        string filter = "";
        ObjectTemplate spawnTemplate;
        CelestialBody spawnBody, spawnParent;
        SpawnOrbit spawnOrbit;
        bool radiusEdited;
        readonly System.Random spawnRandom = new System.Random();

        void BuildLibrary()
        {
            libraryPage = Ui.New("Grid Page", library);
            Ui.Stretch(libraryPage);
            spawnPage = Ui.New("Spawn Page", library);
            Ui.Stretch(spawnPage);

            InputField search = Ui.Field(libraryPage, "", "Search objects…", s => { filter = s; RebuildTiles(); });
            Ui.Anchor((RectTransform)search.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(14, -68), new Vector2(-14, -12));

            RectTransform tabs = Ui.Row(libraryPage, 4f, -1f, TextAnchor.MiddleCenter, true);
            Ui.Anchor(tabs, new Vector2(0, 1), new Vector2(1, 1), new Vector2(10, -122), new Vector2(-10, -76));
            string[] names = { "All", "Planets", "Stars", "Moons", "Small Bodies", "Other" };
            for (int i = 0; i < names.Length; i++)
            {
                int id = i - 1;
                if (id >= 0 && !Array.Exists(ObjectTemplates.All, t => (int)t.Category == id)) continue;
                Button b = Ui.TextButton(tabs, names[i], Theme.Card, () => SetCategory(id), 16, 42f);
                categoryButtons.Add(b);
                categoryIds.Add(id);
            }

            RectTransform area = Ui.New("Area", libraryPage);
            Ui.Anchor(area, Vector2.zero, Vector2.one, new Vector2(8, 78), new Vector2(-8, -128));
            RectTransform content = Ui.Scroll(area, 0f, 4);
            tileGrid = Ui.New("Grid", content);
            GridLayoutGroup g = tileGrid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(112f, 132f);
            g.spacing = new Vector2(7f, 7f);
            g.childAlignment = TextAnchor.UpperCenter;

            Button custom = Ui.TextButton(libraryPage, "+  Custom planet", Theme.Card, () => ShowSpawn(ObjectTemplates.Find("custom")), 21, 56f);
            Ui.Anchor((RectTransform)custom.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(14, 12), new Vector2(-14, 68));
            SetCategory(-1);
        }

        void SetCategory(int id)
        {
            category = id;
            for (int i = 0; i < categoryButtons.Count; i++) Ui.Tint(categoryButtons[i], categoryIds[i] == id);
            if (libraryOpen) ShowLibraryGrid();
        }

        void ShowLibraryGrid()
        {
            spawnPage.gameObject.SetActive(false);
            libraryPage.gameObject.SetActive(true);
            RebuildTiles();
        }

        void RebuildTiles()
        {
            Ui.Clear(tileGrid);
            foreach (ObjectTemplate t in ObjectTemplates.All)
            {
                if (t.Id == "custom" || (category >= 0 && (int)t.Category != category)) continue;
                if (filter.Length > 0 && t.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                ObjectTemplate tpl = t;
                Button b = Ui.Button(tileGrid, t.Name, Theme.Card, () => ShowSpawn(tpl));
                RawImage pic = Ui.Picture(b.transform, 96f);
                Ui.Pin(pic.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(96f, 96f));
                Text name = Ui.Label(b.transform, t.Name, 15, Theme.Muted, TextAnchor.LowerCenter);
                Ui.Anchor(name.rectTransform, Vector2.zero, Vector2.one, new Vector2(2, 3), new Vector2(-2, -2));
                RequestThumbnail(tpl.Create(), "tpl:" + tpl.Id, pic);
            }
        }

        void RequestThumbnail(CelestialBody b, string key, RawImage target)
        {
            string artworkKey = ArtworkKey(b);
            if (!string.IsNullOrEmpty(artworkKey))
            {
                Texture2D artwork = Resources.Load<Texture2D>("PlanetTextures/" + artworkKey);
                if (artwork != null) { Ui.Show(target, artwork); return; }
            }
            if (b.Kind == BodyKind.BlackHole)
            {
                app.Textures.BlackHoleThumbnail(tex => { if (target != null) Ui.Show(target, tex); });
                return;
            }
            V3 atmo = new V3(b.AtmosphereColor.r, b.AtmosphereColor.g, b.AtmosphereColor.b);
            app.Textures.Thumbnail(key, () =>
            {
                SurfaceRequest r = BodyViews.Request(b, 192);
                r.NightLights = false;
                return r;
            }, atmo, b.IsStar ? 0.0 : b.AtmosphereGlow, b.IsStar, tex => { if (target != null) Ui.Show(target, tex); });
        }

        static string ArtworkKey(CelestialBody b)
        {
            if (!string.IsNullOrEmpty(b.TextureKey)) return b.TextureKey;
            string n = (b.Name ?? "").ToLowerInvariant();
            if (n.Contains("earth")) return "earth";
            if (n.Contains("mercury") || n.Contains("rocky")) return "mercury";
            if (n.Contains("venus")) return "venus";
            if (n.Contains("mars") || n.Contains("desert")) return "mars";
            if (n.Contains("jupiter") || n.Contains("gas giant")) return "jupiter";
            if (n.Contains("saturn")) return "saturn";
            if (n.Contains("uranus")) return "uranus";
            if (n.Contains("neptune") || n.Contains("ice giant")) return "neptune";
            if (n.Contains("ceres")) return "ceres";
            if (n.Contains("eris")) return "eris";
            if (n.Contains("haumea")) return "haumea";
            if (n.Contains("makemake")) return "makemake";
            if (n.Contains("gonggong")) return "gonggong";
            if (n.Contains("quaoar")) return "quaoar";
            if (n.Contains("sedna")) return "sedna";
            if (n.Contains("orcus")) return "orcus";
            if (n.Contains("pluto") || n.Contains("dwarf")) return "pluto";
            if (n.Contains("sun") || b.IsStar) return "sun";
            return null;
        }

        void ShowSpawn(ObjectTemplate t)
        {
            spawnTemplate = t;
            spawnBody = t.Create();
            radiusEdited = false;
            spawnParent = SpawnPlanner.DefaultParent(session.World, session.Selected);
            ResetOrbit();
            libraryPage.gameObject.SetActive(false);
            spawnPage.gameObject.SetActive(true);
            BuildSpawnPage();
        }

        void ResetOrbit()
        {
            spawnOrbit = new SpawnOrbit();
            if (spawnParent != null) spawnOrbit.Distance = SpawnPlanner.DefaultDistance(spawnTemplate, spawnBody, spawnParent, session.World);
        }

        void CycleParent(int direction)
        {
            List<CelestialBody> sorted = new List<CelestialBody>(session.World.Bodies);
            if (sorted.Count == 0) return;
            sorted.Sort((a, b) => b.Mass.CompareTo(a.Mass));
            int i = sorted.IndexOf(spawnParent);
            spawnParent = sorted[(Mathf.Max(i, 0) + direction + sorted.Count) % sorted.Count];
            ResetOrbit();
            BuildSpawnPage();
        }

        void BuildSpawnPage()
        {
            Ui.Clear(spawnPage);
            RectTransform area = Ui.New("Area", spawnPage);
            Ui.Stretch(area, 4f);
            RectTransform col = Ui.Scroll(area, 8f, 10);

            RectTransform head = Ui.Row(col, 8f, 60f);
            Ui.IconButton(head, UiIcon.Back, "", ShowLibraryGrid, 60f, 56f);
            Ui.Size(Ui.Label(head, spawnTemplate.Name, 27, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold), 310f, 56f);

            RectTransform picRow = Ui.Row(col, 0f, 150f, TextAnchor.MiddleCenter);
            RawImage pic = Ui.Picture(picRow, 150f);
            RequestThumbnail(spawnBody, "tpl:" + spawnTemplate.Id + ":" + spawnBody.Class, pic);
            Ui.Size(Ui.Label(col, spawnTemplate.Blurb, 18, Theme.Muted, TextAnchor.MiddleCenter), -1f, 48f);

            if (spawnTemplate.AllowClassChoice)
                ClassButtons(col, spawnBody.Class, c =>
                {
                    spawnBody.Class = c;
                    BodyFactory.ApplyClassLook(spawnBody);
                    spawnBody.Radius = BodyFactory.DefaultRadiusFor(c, spawnBody.Mass);
                    BuildSpawnPage();
                });

            double m0 = spawnTemplate.Create().Mass;
            double minMass = m0 * 0.01, maxMass = m0 * 100.0;
            if (spawnBody.IsStar) { minMass = 0.08 * PhysicalConstants.SolarMass; maxMass = 60.0 * PhysicalConstants.SolarMass; }
            EditRow(col, "Mass", () => spawnBody.Mass, v =>
            {
                spawnBody.Mass = v;
                if (spawnBody.IsStar) BodyFactory.ApplyMainSequence(spawnBody);
                else if (spawnBody.Kind == BodyKind.BlackHole) spawnBody.Radius = BodyFactory.SchwarzschildRadius(v);
                else if (!radiusEdited) spawnBody.Radius = spawnBody.Kind == BodyKind.Asteroid
                    ? Math.Pow(3.0 * v / (4.0 * Math.PI * 2400.0), 1.0 / 3.0)
                    : BodyFactory.DefaultRadiusFor(spawnBody.Class, v);
            }, minMass, maxMass, true, Format.Mass, false, null);
            if (!spawnBody.IsStar && spawnBody.Kind != BodyKind.BlackHole)
            {
                double r0 = spawnBody.Radius;
                EditRow(col, "Radius", () => spawnBody.Radius, v => { spawnBody.Radius = v; radiusEdited = true; }, r0 * 0.2, r0 * 5.0, true, Format.Radius, false, null);
            }

            if (spawnParent != null && session.World.Get(spawnParent.Id) != null)
            {
                RectTransform pr = Ui.Row(col, 6f, 52f, TextAnchor.MiddleCenter);
                Ui.IconButton(pr, UiIcon.Slower, "", () => CycleParent(-1), 56f, 48f);
                Ui.Size(Ui.Label(pr, "Orbit around " + spawnParent.Name, 19, Theme.Text, TextAnchor.MiddleCenter), 280f, 48f);
                Ui.IconButton(pr, UiIcon.Faster, "", () => CycleParent(1), 56f, 48f);

                double min = SpawnPlanner.MinimumDistance(spawnBody, spawnParent);
                double d0 = Math.Max(spawnOrbit.Distance, min);
                EditRow(col, "Distance", () => spawnOrbit.Distance, v => spawnOrbit.Distance = v, Math.Max(min, d0 * 0.02), Math.Max(d0 * 50.0, min * 10.0), true, Format.Distance, false, null);
                EditRow(col, "Eccentricity", () => spawnOrbit.Eccentricity, v => spawnOrbit.Eccentricity = v, 0.0, 0.9, false, v => v.ToString("0.00"), false, null);
                EditRow(col, "Inclination", () => spawnOrbit.InclinationDeg, v => spawnOrbit.InclinationDeg = v, 0.0, 180.0, false, v => v.ToString("0") + "°", false, null);
                if (spawnParent.Kind != BodyKind.Star)
                {
                    double hill = SpawnPlanner.HillLimit(session.World, spawnParent);
                    if (!double.IsInfinity(hill))
                        Ui.Size(Ui.Label(col, "Stable roughly within " + Format.Distance(hill * 0.4) + " (Hill sphere " + Format.Distance(hill) + ")", 16, Theme.Muted, TextAnchor.MiddleCenter), -1f, 44f);
                }
                Ui.TextButton(col, "Add to orbit", Theme.Accent, () => Spawn(true));
                Ui.TextButton(col, "Place by tap", Theme.Raised, () =>
                {
                    session.BeginPlacement(spawnBody, spawnParent, spawnOrbit.Eccentricity, spawnOrbit.InclinationDeg);
                    SetLibrary(false);
                });
            }
            else
            {
                Ui.Size(Ui.Label(col, "The first object is placed at the centre of the view.", 18, Theme.Muted, TextAnchor.MiddleCenter), -1f, 44f);
                Ui.TextButton(col, "Add", Theme.Accent, () => Spawn(false));
            }
        }

        void Spawn(bool orbit)
        {
            CelestialBody body = spawnBody;
            if (orbit && spawnParent != null && session.World.Get(spawnParent.Id) != null)
            {
                SpawnPlanner.Randomize(spawnOrbit, spawnRandom);
                SpawnPlanner.PlaceInOrbit(body, spawnParent, spawnOrbit);
            }
            else
            {
                body.Position = session.Cam.Focus;
                body.Velocity = Vec3d.Zero;
            }
            if (session.Add(body) != null && libraryOpen) ShowLibraryGrid();
        }

        void ClassButtons(Transform parent, PlanetClass current, Action<PlanetClass> pick)
        {
            RectTransform grid = Ui.New("Classes", parent);
            GridLayoutGroup g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(188f, 44f);
            g.spacing = new Vector2(8f, 8f);
            g.childAlignment = TextAnchor.UpperCenter;
            foreach (PlanetClass c in (PlanetClass[])Enum.GetValues(typeof(PlanetClass)))
            {
                PlanetClass k = c;
                string label = BodyFactory.ClassName(c).Replace(" planet", "").Replace(" world", "");
                Ui.TextButton(grid, label, c == current ? Theme.Accent : Theme.Raised, () => pick(k), 18, 44f);
            }
        }

        /// <summary>Card with a title, live value and slider (log or linear). Optional half/double quick buttons.</summary>
        void EditRow(Transform parent, string title, Func<double> get, Action<double> set, double min, double max, bool log,
                     Func<double, string> format, bool quick, List<Action> live)
        {
            Image card = Ui.Box(title, parent, Theme.Card);
            VerticalLayoutGroup g = card.gameObject.AddComponent<VerticalLayoutGroup>();
            g.padding = new RectOffset(12, 12, 6, 4);
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;

            RectTransform head = Ui.Row(card.transform, 6f, 38f);
            Ui.Size(Ui.Label(head, title, 19, Theme.Muted), 130f, 38f);
            Text value = Ui.Label(head, format(get()), 20, Theme.Text, TextAnchor.MiddleRight);
            Ui.Size(value, quick ? 150f : 246f, 38f);

            if (log && min <= 0.0) log = false;
            double lo = log ? Math.Log(min) : min, hi = log ? Math.Log(max) : max;
            Func<float> to01 = () =>
            {
                double v = get();
                double x = log ? Math.Log(Math.Max(v, min)) : v;
                return (float)((x - lo) / Math.Max(hi - lo, 1e-12));
            };
            Slider slider = Ui.Slider(card.transform, to01(), t =>
            {
                double v = lo + (hi - lo) * t;
                if (log) v = Math.Exp(v);
                set(v);
                value.text = format(get());
            });
            DragFlag drag = slider.GetComponent<DragFlag>();
            if (quick)
            {
                Ui.Size(Ui.TextButton(head, "½×", Theme.Raised, () => { session.History.Break(); set(get() * 0.5); value.text = format(get()); slider.SetValueWithoutNotify(to01()); }, 18, 36f), 46f, 36f);
                Ui.Size(Ui.TextButton(head, "2×", Theme.Raised, () => { session.History.Break(); set(get() * 2.0); value.text = format(get()); slider.SetValueWithoutNotify(to01()); }, 18, 36f), 46f, 36f);
            }
            if (live != null)
                live.Add(() =>
                {
                    value.text = format(get());
                    if (!drag.Held) slider.SetValueWithoutNotify(to01());
                });
        }

        void InfoRow(Transform parent, string title, Func<string> value, List<Action> live)
        {
            RectTransform row = Ui.Row(parent, 8f, 36f);
            Ui.Size(Ui.Label(row, title, 19, Theme.Muted), 160f, 36f);
            Text v = Ui.Label(row, value(), 20, Theme.Text, TextAnchor.MiddleRight);
            Ui.Size(v, 222f, 36f);
            if (live != null) live.Add(() => v.text = value());
        }
    }
}
