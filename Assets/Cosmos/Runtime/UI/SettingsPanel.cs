using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>Settings shared by the main menu and the pause menu. Every change applies and saves immediately.</summary>
    public sealed class SettingsPanel : IDisposable
    {
        readonly CosmosApp app;
        readonly GameObject root;
        readonly RectTransform col;

        public SettingsPanel(CosmosApp app, Transform parent, Action close)
        {
            this.app = app;
            Image card = Ui.Box("Settings", parent, Theme.Panel);
            root = card.gameObject;
            bool portrait = Screen.height > Screen.width;
            Ui.Pin(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(portrait ? 1000f : 820f, portrait ? 1400f : 940f));
            RectTransform area = Ui.New("Area", card.transform);
            Ui.Anchor(area, Vector2.zero, Vector2.one, new Vector2(12, 92), new Vector2(-12, -12));
            col = Ui.Scroll(area, 8f, 16);
            Button done = Ui.TextButton(card.transform, "Done", Theme.Accent, () => close(), 24, 62f);
            Ui.Anchor((RectTransform)done.transform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(24, 16), new Vector2(-24, 78));
            Build();
        }

        void Build()
        {
            Ui.Clear(col);
            UserSettings s = UserSettings.Current;
            Section("Graphics");
            Choice("Quality", new[] { "Auto", "Low", "Medium", "High", "Ultra" }, s.qualityTier + 1, i => s.qualityTier = i - 1);
            int[] caps = { 30, 60, 120, 0 };
            Choice("Frame limit", new[] { "30", "60", "120", "Max" }, Array.IndexOf(caps, s.frameCap), i => s.frameCap = caps[i]);
            Choice("Bloom (URP)", new[] { "Off", "On" }, s.bloom ? 1 : 0, i => s.bloom = i == 1);
            Choice("Film grade: vignette, grain, warm contrast (URP)", new[] { "Off", "On" }, s.cinematicGrade ? 1 : 0, i => s.cinematicGrade = i == 1);
            Choice("Battery saver", new[] { "Off", "On" }, s.batterySaver ? 1 : 0, i => s.batterySaver = i == 1);
            Section("Simulation");
            Choice("Physics accuracy", new[] { "Fast", "Balanced", "Accurate", "Precise" }, s.physicsAccuracy, i =>
            {
                if (i != s.physicsAccuracy) Undoable("Change physics accuracy");
                s.physicsAccuracy = i;
            });
            Choice("Collisions", new[] { "Off", "On" }, s.collisions ? 1 : 0, i =>
            {
                if ((i == 1) != s.collisions) Undoable("Toggle collisions");
                s.collisions = i == 1;
            });
            int[] limits = { 50, 200, 500 };
            Choice("Maximum bodies", new[] { "50", "200", "500" }, Array.IndexOf(limits, s.maxBodies), i => s.maxBodies = limits[i]);
            Section("Camera and accessibility");
            float[] sens = { 0.5f, 1f, 1.6f, 2.4f };
            Choice("Camera sensitivity", new[] { "Low", "Normal", "High", "Very high" }, Array.IndexOf(sens, s.cameraSensitivity), i => s.cameraSensitivity = sens[i]);
            float[] sizes = { 0.85f, 1f, 1.2f, 1.4f };
            Choice("Interface size", new[] { "Small", "Normal", "Large", "Extra large" }, Array.IndexOf(sizes, s.uiScale), i => s.uiScale = sizes[i]);
            Choice("Reduced motion", new[] { "Off", "On" }, s.reducedMotion ? 1 : 0, i => s.reducedMotion = i == 1);
            Ui.Size(Ui.Label(col, "Quality changes apply to newly loaded simulations.", 17, Theme.Muted, TextAnchor.MiddleCenter), -1f, 40f);
        }

        /// <summary>Simulation settings changed during a session can be undone.</summary>
        void Undoable(string what) { if (app.Session != null) app.Session.RecordSettings(what); }

        void Section(string title) { Ui.Size(Ui.Label(col, title, 27, Theme.Text, TextAnchor.LowerLeft, FontStyle.Bold), -1f, 52f); }

        void Choice(string title, string[] options, int current, Action<int> pick)
        {
            Ui.Size(Ui.Label(col, title, 20, Theme.Muted), -1f, 30f);
            RectTransform row = Ui.Row(col, 8f, 54f, TextAnchor.MiddleLeft, true);
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                Ui.TextButton(row, options[i], i == current ? Theme.Accent : Theme.Raised, () =>
                {
                    pick(k);
                    UserSettings.Current.Save();
                    app.ApplySettings();
                    Build();
                }, 20, 54f);
            }
        }

        public void Dispose() { Object.Destroy(root); }
    }
}
