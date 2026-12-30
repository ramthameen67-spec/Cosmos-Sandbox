using System;
using Cosmos.Simulation;
using Cosmos.Simulation.Persistence;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>Main menu over the living Earth backdrop. Only buttons that work are shown.</summary>
    public sealed class MainMenu : IDisposable
    {
        readonly CosmosApp app;
        readonly Canvas canvas;
        readonly RectTransform safe;
        SettingsPanel settings;
        bool portrait;

        public MainMenu(CosmosApp app)
        {
            this.app = app;
            canvas = Ui.Canvas("Cosmos Main Menu", 20);
            safe = Ui.New("Safe Area", canvas.transform);
            Ui.FitSafeArea(safe);
            ShowHome();
        }

        public void ApplyScale() { Ui.ApplyScale(canvas); }
        public void Refresh() { ShowHome(); }

        public void Tick()
        {
            if (portrait == Screen.height > Screen.width) return;
            ApplyScale();
            Ui.FitSafeArea(safe);
            ShowHome();
        }

        void Clear()
        {
            if (settings != null) { settings.Dispose(); settings = null; }
            Ui.Clear(safe);
        }

        RectTransform LeftColumn(float width)
        {
            portrait = Screen.height > Screen.width;
            RectTransform col = Ui.Column(safe, 12f);
            Vector2 a = portrait ? new Vector2(0.5f, 0f) : new Vector2(0f, 0.5f);
            col.anchorMin = col.anchorMax = col.pivot = a;
            col.anchoredPosition = portrait ? new Vector2(0f, 90f) : new Vector2(120f, -10f);
            col.sizeDelta = new Vector2(width, 0f);
            col.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return col;
        }

        static void Glow(Text t)
        {
            Outline o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.35f, 0.45f, 1f, 0.35f);
            o.effectDistance = new Vector2(3f, -3f);
        }

        void ShowHome()
        {
            Clear();
            RectTransform col = LeftColumn(520f);
            Text a = Ui.Label(col, "COSMOS", 104, Theme.Text, TextAnchor.LowerCenter, FontStyle.Bold);
            Ui.Size(a, -1f, 110f); Glow(a);
            Text b = Ui.Label(col, "SANDBOX", 88, Theme.Text, TextAnchor.UpperCenter, FontStyle.Bold);
            Ui.Size(b, -1f, 96f); Glow(b);
            Ui.Size(Ui.Label(col, "Y O U R   U N I V E R S E .   Y O U R   R U L E S .", 20, new Color(0.75f, 0.8f, 0.95f), TextAnchor.MiddleCenter), -1f, 46f);
            Ui.Size(Ui.New("Space", col), -1f, 22f);
            Ui.TextButton(col, "PLAY", Theme.Accent, () => app.StartPreset(PresetLibrary.Find("solar")), 30, 76f);
            SaveInfo auto = app.Saves.Exists(SaveStore.AutosaveId) ? app.Saves.Inspect(SaveStore.AutosaveId) : null;
            if (auto != null && auto.CanLoad) Ui.TextButton(col, "CONTINUE", Theme.Raised, () => app.LoadSave(SaveStore.AutosaveId), 24, 64f);
            Ui.TextButton(col, "SIMULATION LIBRARY", Theme.Panel, app.OpenLibrary, 24, 64f);
            Ui.TextButton(col, "NEW SIMULATION", Theme.Panel, app.StartEmpty, 24, 64f);
            Ui.TextButton(col, "EXPLORE PRESETS", Theme.Panel, () => ShowPresets(0), 24, 64f);
            Ui.TextButton(col, "SETTINGS", Theme.Panel, ShowSettings, 24, 64f);
            Ui.TextButton(col, "CREDITS", Theme.Panel, ShowCredits, 24, 64f);
            if (!Application.isMobilePlatform) Ui.TextButton(col, "QUIT", Theme.Panel, app.Quit, 24, 64f);
            Text version = Ui.Label(safe, "Expanded Solar System · v0.3", 18, Theme.Muted, TextAnchor.LowerRight);
            Ui.Pin(version.rectTransform, new Vector2(1, 0), new Vector2(-18f, 14f), new Vector2(400f, 28f));
        }

        Image Window(string title, Vector2 size)
        {
            Clear();
            portrait = Screen.height > Screen.width;
            if (portrait) size.x = Mathf.Min(size.x, 1040f);
            Image card = Ui.Box(title, safe, Theme.Panel);
            Ui.Pin(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            Text t = Ui.Label(card.transform, title, 34, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Anchor(t.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -80), new Vector2(0, -10));
            Button back = Ui.IconButton(card.transform, UiIcon.Back, "", ShowHome, 64f, 64f);
            Ui.Pin((RectTransform)back.transform, new Vector2(0, 1), new Vector2(14f, -12f), new Vector2(64f, 64f));
            return card;
        }

        void ShowPresets(int selected)
        {
            Image card = Window("Explore presets", new Vector2(1280f, 860f));
            bool narrow = portrait;
            RectTransform listArea = Ui.New("List", card.transform);
            if (narrow) Ui.Anchor(listArea, new Vector2(0, 0.45f), new Vector2(1, 1), new Vector2(16, 0), new Vector2(-16, -90));
            else Ui.Anchor(listArea, new Vector2(0, 0), new Vector2(0.42f, 1), new Vector2(16, 16), new Vector2(-6, -90));
            RectTransform list = Ui.Scroll(listArea, 8f, 4);
            for (int i = 0; i < PresetLibrary.All.Length; i++)
            {
                int k = i;
                Ui.TextButton(list, PresetLibrary.All[i].Title, i == selected ? Theme.Accent : Theme.Card, () => ShowPresets(k), 21, 62f);
            }
            PresetInfo p = PresetLibrary.All[selected];
            RectTransform detail = Ui.Column(card.transform, 16f, 20);
            if (narrow) Ui.Anchor(detail, new Vector2(0, 0), new Vector2(1, 0.45f), new Vector2(16, 16), new Vector2(-16, -8));
            else Ui.Anchor(detail, new Vector2(0.42f, 0), new Vector2(1, 1), new Vector2(10, 16), new Vector2(-16, -90));
            Ui.Size(Ui.Label(detail, p.Title, 32, Theme.Text, TextAnchor.UpperLeft, FontStyle.Bold), -1f, 48f);
            Ui.Size(Ui.Label(detail, p.Summary, 23, Theme.Text, TextAnchor.UpperLeft), -1f, 90f);
            Ui.Size(Ui.Label(detail, "Try this: " + p.TryThis, 21, Theme.Muted, TextAnchor.UpperLeft), -1f, 150f);
            Ui.TextButton(detail, "Launch", Theme.Accent, () => app.StartPreset(p), 28, 72f);
        }

        void ShowSettings()
        {
            Clear();
            settings = new SettingsPanel(app, safe, ShowHome);
        }

        void ShowCredits()
        {
            Image card = Window("Credits", new Vector2(900f, 640f));
            Text t = Ui.Label(card.transform,
                "COSMOS SANDBOX\n\nOriginal code, shaders, icons and procedural art.\n\n" +
                "Physics data: IAU nominal constants and JPL approximate J2000 orbital elements.\n\n" +
                "Planet surfaces are generated procedurally; if you add real maps to Resources/PlanetTextures, credit their authors here.",
                24, Theme.Text, TextAnchor.UpperCenter);
            Ui.Anchor(t.rectTransform, Vector2.zero, Vector2.one, new Vector2(60, 40), new Vector2(-60, -110));
        }

        public void Dispose()
        {
            if (settings != null) settings.Dispose();
            Object.Destroy(canvas.gameObject);
        }
    }
}
