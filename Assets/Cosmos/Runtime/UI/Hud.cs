using System;
using System.Collections.Generic;
using Cosmos.Simulation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>In-game interface: toolbar, library, inspector, time and action bar, popups, labels, toasts.</summary>
    public sealed partial class Hud
    {
        readonly CosmosApp app;
        readonly Session session;
        readonly Canvas canvas;
        readonly RectTransform safe, labelLayer, topBar, bottomBar, timeBlock, actionBlock, library, inspector, popup, toastColumn;
        readonly Button menuButton;
        readonly Image selectionRing, pauseIcon, undoIcon, redoIcon;
        readonly RectTransform historyBox;
        readonly Text speedText, timeText, stepText, stepSub, stats, placementText;
        readonly List<RectTransform> blockers = new List<RectTransform>();
        readonly List<Text> labels = new List<Text>();
        readonly List<Toast> toasts = new List<Toast>();
        GameObject pauseMenu;
        SettingsPanel settings;
        string popupName = "";
        float fps = 60f, limitedTimer, refreshTimer;
        Vector2Int lastScreen;
        Rect lastSafe;
        bool libraryOpen, inspectorOpen;

        sealed class Toast { public GameObject Go; public CanvasGroup Group; public float Age; }

        public bool MenuOpen { get { return pauseMenu != null; } }

        public bool IsTyping
        {
            get
            {
                GameObject s = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                InputField f = s != null ? s.GetComponent<InputField>() : null;
                return f != null && f.isFocused;
            }
        }

        public Hud(CosmosApp app, Session session)
        {
            this.app = app;
            this.session = session;
            canvas = Ui.Canvas("Cosmos HUD", 10);
            safe = Ui.New("Safe Area", canvas.transform);
            Ui.FitSafeArea(safe);

            labelLayer = Ui.New("Labels", safe);
            Ui.Stretch(labelLayer);
            selectionRing = Ui.Icon(labelLayer, UiIcon.Focus, new Color(0.62f, 0.58f, 1f, 0.85f));
            selectionRing.enabled = false;

            menuButton = Ui.IconButton(safe, UiIcon.Menu, "", TogglePauseMenu, 76f, 76f);
            Ui.Pin((RectTransform)menuButton.transform, new Vector2(0, 1), new Vector2(18f, -18f), new Vector2(76f, 76f));
            blockers.Add((RectTransform)menuButton.transform);

            topBar = Ui.Box("Toolbar", safe, Theme.Panel).rectTransform;
            bool compactToolbar = Application.isMobilePlatform;
            float toolWidth = compactToolbar ? 60f : 82f;
            float toolbarWidth = compactToolbar ? 460f : 600f;
            Ui.Pin(topBar, new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(toolbarWidth, 82f));
            HorizontalLayoutGroup th = Row(topBar);
            th.spacing = 2f;
            Ui.IconButton(topBar, UiIcon.Globe, compactToolbar ? "" : "Frame", session.FrameAll, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Sun, compactToolbar ? "" : "Lighting", ToggleBright, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Cloud, compactToolbar ? "" : "Atmosphere", ToggleAtmospheres, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Camera, compactToolbar ? "" : "Capture", session.Screenshot, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Film, compactToolbar ? "" : "Cinematic", session.ToggleCinematic, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Save, compactToolbar ? "" : "Library", app.OpenLibrary, toolWidth, 70f);
            Ui.IconButton(topBar, UiIcon.Layers, compactToolbar ? "" : "Layers", () => TogglePopup("layers"), toolWidth, 70f);
            blockers.Add(topBar);

            historyBox = Ui.Box("History", safe, Theme.Panel).rectTransform;
            Row(historyBox).spacing = 4f;
            undoIcon = Ui.IconButton(historyBox, UiIcon.Undo, "", session.Undo, 70f, 68f).transform.GetChild(0).GetComponent<Image>();
            redoIcon = Ui.IconButton(historyBox, UiIcon.Redo, "", session.Redo, 70f, 68f).transform.GetChild(0).GetComponent<Image>();
            blockers.Add(historyBox);

            stats = Ui.Label(safe, "", 19, Theme.Muted, TextAnchor.LowerRight);
            placementText = Ui.Label(safe, "", 26, Theme.Warning, TextAnchor.MiddleCenter, FontStyle.Bold);
            Ui.Pin(placementText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(900f, 80f));

            // ---- bottom bar ----
            Image bar = Ui.Box("Bottom Bar", safe, Theme.Panel, false);
            bottomBar = bar.rectTransform;
            blockers.Add(bottomBar);
            timeBlock = Ui.Row(bottomBar, 10f, -1f, TextAnchor.MiddleCenter);
            actionBlock = Ui.Row(bottomBar, 6f, -1f, TextAnchor.MiddleCenter);

            Button pause = Ui.Button(timeBlock, "Pause", Theme.Raised, session.TogglePause);
            ((Image)pause.targetGraphic).sprite = Ui.Circle;
            Ui.Size(pause, 92f, 92f);
            pauseIcon = Ui.Icon(pause.transform, UiIcon.Pause, Theme.Text);
            Ui.Pin(pauseIcon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));

            Button step = Ui.Button(timeBlock, "Accuracy", Theme.Card, () => TogglePopup("accuracy"));
            Ui.Size(step, 200f, 88f);
            stepText = ChipText(step, 24, Theme.Text, 0.45f, 1f);
            stepSub = ChipText(step, 18, Theme.Muted, 0f, 0.48f);

            Ui.IconButton(timeBlock, UiIcon.Slower, "", () => session.StepSpeed(-1), 72f, 88f);
            Button speed = Ui.Button(timeBlock, "Speed", Theme.Card, () => TogglePopup("speed"));
            Ui.Size(speed, 300f, 88f);
            speedText = ChipText(speed, 27, Theme.Text, 0.45f, 1f);
            timeText = ChipText(speed, 18, Theme.Muted, 0f, 0.48f);
            Ui.IconButton(timeBlock, UiIcon.Faster, "", () => session.StepSpeed(1), 72f, 88f);

            Ui.IconButton(actionBlock, UiIcon.Add, "Add", ToggleLibrary);
            Ui.IconButton(actionBlock, UiIcon.Edit, "Edit", ToggleInspector);
            Ui.IconButton(actionBlock, UiIcon.Delete, "Delete", DeleteSelected);
            Ui.IconButton(actionBlock, UiIcon.Duplicate, "Duplicate", session.DuplicateSelected);
            Ui.IconButton(actionBlock, UiIcon.Focus, "Focus", session.FocusSelected);
            Ui.IconButton(actionBlock, UiIcon.View, "View", () => TogglePopup("view"));
            Ui.IconButton(actionBlock, UiIcon.Tools, "Tools", () => TogglePopup("tools"));

            library = Ui.Box("Library", safe, Theme.Panel).rectTransform;
            inspector = Ui.Box("Inspector", safe, Theme.Panel).rectTransform;
            library.gameObject.SetActive(false);
            inspector.gameObject.SetActive(false);
            blockers.Add(library);
            blockers.Add(inspector);
            BuildLibrary();

            popup = Ui.Box("Popup", safe, Theme.Card).rectTransform;
            popup.gameObject.SetActive(false);
            blockers.Add(popup);

            toastColumn = Ui.Column(safe, 8f);
            VerticalLayoutGroup tg = toastColumn.GetComponent<VerticalLayoutGroup>();
            tg.childAlignment = TextAnchor.LowerCenter;

            session.SelectionChanged += OnSelectionChanged;
            session.Toasted += ShowToast;
            session.WorldRestored += OnWorldRestored;
            Layout();
        }

        static HorizontalLayoutGroup Row(RectTransform box)
        {
            HorizontalLayoutGroup g = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.childAlignment = TextAnchor.MiddleCenter;
            g.childControlWidth = g.childControlHeight = true;
            g.childForceExpandWidth = g.childForceExpandHeight = false;
            return g;
        }

        public void SetVisible(bool visible) { canvas.enabled = visible; }

        void OnWorldRestored()
        {
            ClosePopup();
            SetInspector(inspectorOpen && session.Selected != null);
        }

        static Text ChipText(Button b, int size, Color color, float yMin, float yMax)
        {
            Text t = Ui.Label(b.transform, "", size, color, TextAnchor.MiddleCenter);
            Ui.Anchor(t.rectTransform, new Vector2(0f, yMin), new Vector2(1f, yMax), new Vector2(6f, 2f), new Vector2(-6f, -2f));
            return t;
        }

        public void ApplyScale() { Ui.ApplyScale(canvas); lastScreen = Vector2Int.zero; }

        /// <summary>Landscape: side panels left and right. Portrait: the bar wraps to two rows and panels become bottom sheets.</summary>
        void Layout()
        {
            Ui.ApplyScale(canvas);
            Ui.FitSafeArea(safe);
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            lastSafe = Screen.safeArea;
            bool portrait = Screen.height > Screen.width;
            float barH = portrait ? 226f : 120f;
            // undo/redo sits beside the menu button, or under it in portrait where the toolbar needs the room
            Ui.Pin(historyBox, new Vector2(0, 1), portrait ? new Vector2(18f, -102f) : new Vector2(102f, -18f), new Vector2(152f, 76f));
            Ui.Anchor(bottomBar, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, barH));
            if (portrait)
            {
                Ui.Anchor(timeBlock, new Vector2(0, 0.5f), new Vector2(1, 1), Vector2.zero, Vector2.zero);
                Ui.Anchor(actionBlock, new Vector2(0, 0), new Vector2(1, 0.5f), Vector2.zero, Vector2.zero);
                Ui.Anchor(library, new Vector2(0, 0), new Vector2(1, 0.62f), new Vector2(8, barH + 8), new Vector2(-8, 0));
                Ui.Anchor(inspector, new Vector2(0, 0), new Vector2(1, 0.62f), new Vector2(8, barH + 8), new Vector2(-8, 0));
            }
            else
            {
                Ui.Anchor(timeBlock, new Vector2(0, 0), new Vector2(0, 1), new Vector2(14, 0), new Vector2(820, 0));
                Ui.Anchor(actionBlock, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-790, 0), new Vector2(-10, 0));
                Ui.Anchor(library, new Vector2(0, 0), new Vector2(0, 1), new Vector2(16, barH + 14), new Vector2(456, -110));
                Ui.Anchor(inspector, new Vector2(1, 0), new Vector2(1, 1), new Vector2(-446, barH + 14), new Vector2(-16, -18));
            }
            Ui.Pin(stats.rectTransform, new Vector2(1, 0), new Vector2(portrait ? -12f : -460f, barH + 8f), new Vector2(560f, 30f));
            Ui.Anchor(toastColumn, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-360, barH + 44), new Vector2(360, barH + 360));
            popup.anchorMin = popup.anchorMax = new Vector2(0.5f, 0f);
            popup.pivot = new Vector2(0.5f, 0f);
            popup.anchoredPosition = new Vector2(0f, barH + 10f);
        }

        // ------------------------------------------------------------------ actions

        void ToggleBright() { UserSettings s = UserSettings.Current; s.brightMode = !s.brightMode; s.Save(); ShowToast(s.brightMode ? "Bright mode: night sides visible" : "Realistic lighting"); }
        void ToggleAtmospheres() { UserSettings s = UserSettings.Current; s.showAtmospheres = !s.showAtmospheres; s.Save(); ShowToast(s.showAtmospheres ? "Atmospheres on" : "Atmospheres off"); }

        void DeleteSelected()
        {
            if (session.Selected == null) { ShowToast("Select an object to delete."); return; }
            if (popupName == "delete") { ClosePopup(); session.Delete(session.SelectedId); return; }
            OpenPopup("delete");
        }

        public void ToggleLibrary() { SetLibrary(!libraryOpen); }

        public void OpenLibrary(TemplateCategory category)
        {
            SetCategory((int)category);
            SetLibrary(true);
        }

        void SetLibrary(bool open)
        {
            libraryOpen = open;
            library.gameObject.SetActive(open);
            if (open && Screen.height > Screen.width) SetInspector(false);
            if (open) ShowLibraryGrid();
        }

        void ToggleInspector()
        {
            if (session.Selected == null) { ShowToast("Tap an object first."); return; }
            SetInspector(!inspectorOpen);
        }

        void SetInspector(bool open)
        {
            inspectorOpen = open && session.Selected != null;
            inspector.gameObject.SetActive(inspectorOpen);
            if (inspectorOpen)
            {
                if (Screen.height > Screen.width) { libraryOpen = false; library.gameObject.SetActive(false); }
                BuildInspector();
            }
        }

        void OnSelectionChanged() { ClosePopup(); SetInspector(session.Selected != null); }

        public void TogglePauseMenu()
        {
            if (pauseMenu != null) { ClosePauseMenu(); return; }
            ClosePopup();
            Image dim = Ui.Box("Pause Menu", safe, new Color(0, 0, 0, 0.65f), false);
            Ui.Stretch(dim.rectTransform, -200f);
            pauseMenu = dim.gameObject;
            Image card = Ui.Box("Card", dim.transform, Theme.Panel);
            Ui.Pin(card.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, Application.isMobilePlatform ? 610f : 680f));
            RectTransform col = Ui.Column(card.transform, 14f, 30);
            Ui.Stretch(col);
            Ui.Size(Ui.Label(col, session.World.Name, 34, Theme.Text, TextAnchor.MiddleCenter, FontStyle.Bold), -1f, 70f);
            Ui.TextButton(col, "Resume", Theme.Accent, ClosePauseMenu);
            Ui.TextButton(col, "Save / load", Theme.Card, app.OpenLibrary);
            Ui.TextButton(col, "Settings", Theme.Card, OpenSettings);
            Ui.TextButton(col, "Restart simulation", Theme.Card, session.Restart);
            Ui.TextButton(col, "Main menu", Theme.Card, app.LeaveToMenu);
            if (!Application.isMobilePlatform) Ui.TextButton(col, "Quit", Theme.Card, app.Quit);
            Text help = Ui.Label(col, "Space pause · +/- speed · F focus · Tab overview · WASD fly · Q/E next · Del remove · C cinematic · Ctrl+Z/Y undo/redo · Ctrl+S save · Ctrl+O saves · F12 screenshot", 17, Theme.Muted, TextAnchor.MiddleCenter);
            Ui.Size(help, -1f, 84f);
            session.Held = true;
        }

        void ClosePauseMenu()
        {
            if (pauseMenu == null) return;
            if (settings != null) { settings.Dispose(); settings = null; }
            Object.Destroy(pauseMenu);
            pauseMenu = null;
            session.Held = app.Library != null;
        }

        void OpenSettings()
        {
            if (pauseMenu == null) TogglePauseMenu();
            if (settings != null) return;
            settings = new SettingsPanel(app, pauseMenu.transform, () => { settings.Dispose(); settings = null; });
        }

        // ------------------------------------------------------------------ popups

        public void ClosePopup() { popupName = ""; popup.gameObject.SetActive(false); }

        void TogglePopup(string name) { if (popupName == name) ClosePopup(); else OpenPopup(name); }

        void OpenPopup(string name)
        {
            popupName = name;
            popup.gameObject.SetActive(true);
            Ui.Clear(popup);
            VerticalLayoutGroup g = popup.GetComponent<VerticalLayoutGroup>();
            if (g == null)
            {
                g = popup.gameObject.AddComponent<VerticalLayoutGroup>();
                g.padding = new RectOffset(14, 14, 14, 14); g.spacing = 8f;
                g.childControlWidth = g.childControlHeight = true; g.childForceExpandWidth = true; g.childForceExpandHeight = false;
                popup.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            popup.sizeDelta = new Vector2(440f, popup.sizeDelta.y);
            popup.SetAsLastSibling();
            UserSettings s = UserSettings.Current;
            if (name == "speed")
            {
                Header("Simulation speed");
                for (int r = 0; r < Session.Speeds.Length; r += 3)
                {
                    RectTransform row = Ui.Row(popup, 8f, 56f, TextAnchor.MiddleCenter, true);
                    for (int i = r; i < r + 3 && i < Session.Speeds.Length; i++)
                    {
                        double v = Session.Speeds[i];
                        Button b = Ui.TextButton(row, "×" + SpeedName(v), Theme.Raised, () => { session.SetSpeed(v); session.Paused = false; ClosePopup(); }, 22, 56f);
                        Ui.Size(b, 128f, 56f);
                    }
                }
                Text custom = Ui.Label(popup, "Custom: ×" + SpeedName(session.Speed), 20, Theme.Muted);
                Ui.Size(custom, -1f, 30f);
                float t = (float)((Math.Log10(session.Speed) + 2.0) / 10.0);
                Ui.Slider(popup, t, x =>
                {
                    session.SetSpeed(Math.Pow(10.0, -2.0 + 10.0 * x));
                    custom.text = "Custom: ×" + SpeedName(session.Speed);
                });
            }
            else if (name == "accuracy")
            {
                Header("Physics accuracy (smaller steps)");
                string[] names = { "Fast", "Balanced", "Accurate", "Precise" };
                for (int i = 0; i < 4; i++)
                {
                    int k = i;
                    Ui.TextButton(popup, names[i], s.physicsAccuracy == i ? Theme.Accent : Theme.Raised, () =>
                    {
                        if (s.physicsAccuracy != k) session.RecordSettings("Change physics accuracy");
                        s.physicsAccuracy = k; s.Save(); session.ApplySimulationSettings(); ClosePopup();
                    });
                }
            }
            else if (name == "view")
            {
                Header("Camera");
                Ui.TextButton(popup, "Overview (frame all)", Theme.Raised, () => { session.FrameAll(); ClosePopup(); });
                Ui.TextButton(popup, "Top view", Theme.Raised, () => { session.TopView(); ClosePopup(); });
                Ui.TextButton(popup, "Edge-on view", Theme.Raised, () => { session.SideView(); ClosePopup(); });
                Ui.TextButton(popup, "Reset camera", Theme.Raised, () => { session.ResetView(); ClosePopup(); });
            }
            else if (name == "tools")
            {
                Header(session.Selected != null ? "Tools for " + session.Selected.Name : "Tools");
                Ui.TextButton(popup, "Circularize orbit", Theme.Raised, () => { session.Circularize(); ClosePopup(); });
                Ui.TextButton(popup, "Reverse direction", Theme.Raised, () => { session.ReverseOrbit(); ClosePopup(); });
                Ui.TextButton(popup, "Stop (let it fall)", Theme.Raised, () => { session.StopBody(); ClosePopup(); });
                Ui.TextButton(popup, "Restart simulation", Theme.Raised, () => { ClosePopup(); session.Restart(); });
                Ui.TextButton(popup, "Settings", Theme.Raised, () => { ClosePopup(); OpenSettings(); });
            }
            else if (name == "layers")
            {
                Header("Layers");
                Ui.TextButton(popup, "Orbit paths: " + (s.showOrbits ? "on" : "off"), s.showOrbits ? Theme.Accent : Theme.Raised, () => { s.showOrbits = !s.showOrbits; s.Save(); OpenPopup("layers"); });
                Ui.TextButton(popup, "Names: " + (s.showLabels ? "on" : "off"), s.showLabels ? Theme.Accent : Theme.Raised, () => { s.showLabels = !s.showLabels; s.Save(); OpenPopup("layers"); });
            }
            else if (name == "delete")
            {
                Header("Delete " + (session.Selected != null ? session.Selected.Name : "") + "?");
                Ui.TextButton(popup, "Delete", Theme.Danger, DeleteSelected);
                Ui.TextButton(popup, "Cancel", Theme.Raised, ClosePopup);
            }
        }

        void Header(string text) { Ui.Size(Ui.Label(popup, text, 21, Theme.Muted, TextAnchor.MiddleCenter), -1f, 34f); }

        static string SpeedName(double v)
        {
            if (v >= 1e6) return Format.Num(v / 1e6).TrimEnd('0').TrimEnd('.') + "M";
            if (v >= 1e3) return Format.Num(v / 1e3).TrimEnd('0').TrimEnd('.') + "k";
            string s = v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return s;
        }

        // ------------------------------------------------------------------ toasts

        public void ShowToast(string message)
        {
            Image bg = Ui.Box("Toast", toastColumn, Theme.Card);
            CanvasGroup group = bg.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            Text t = Ui.Label(bg.transform, message, 21, Theme.Text, TextAnchor.MiddleCenter);
            Ui.Stretch(t.rectTransform, 12f);
            Ui.Size(bg, -1f, message.Length > 60 ? 80f : 54f);
            toasts.Add(new Toast { Go = bg.gameObject, Group = group });
            while (toasts.Count > 3) { Object.Destroy(toasts[0].Go); toasts.RemoveAt(0); }
        }

        // ------------------------------------------------------------------ hit testing

        public bool IsOverUi(Vector2 screen)
        {
            if (pauseMenu != null || app.Library != null) return true;
            for (int i = 0; i < blockers.Count; i++)
                if (blockers[i] != null && blockers[i].gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(blockers[i], screen, null))
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ per frame

        public void Tick(float dt)
        {
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height || lastSafe != Screen.safeArea) Layout();

            IInputBackend input = CosmosInput.Current;
            if (popupName.Length > 0 && input.PrimaryDown && !IsOverUi(input.PointerPosition)) ClosePopup();

            fps = Mathf.Lerp(fps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f), 0.05f);
            if (session.World.LastAdvanceLimited) limitedTimer = 1.5f; else limitedTimer = Mathf.Max(0f, limitedTimer - dt);

            bool stopped = session.Paused || session.Held;
            speedText.text = stopped ? "Paused" : Format.Rate(session.Speed);
            undoIcon.color = session.History.UndoCount > 0 ? Theme.Text : new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, 0.3f);
            redoIcon.color = session.History.RedoCount > 0 ? Theme.Text : new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, 0.3f);
            timeText.text = "T+ " + Format.Duration(session.World.SimTime) + " · ×" + SpeedName(session.Speed);
            pauseIcon.sprite = UiIcons.Get(stopped ? UiIcon.Play : UiIcon.Pause);
            string[] acc = { "Fast", "Balanced", "Accurate", "Precise" };
            stepText.text = acc[UserSettings.Current.physicsAccuracy];
            stepSub.text = session.World.LastSubsteps > 0 ? "step " + Format.Duration(session.World.LastAdvancedSeconds / session.World.LastSubsteps) : "physics";

            stats.text = (limitedTimer > 0f ? "<color=#FFB859>Physics-limited: running below set speed</color>  ·  " : "") +
                         Mathf.RoundToInt(fps) + " fps · " + session.World.Bodies.Count + " bodies" + (app.Textures.PendingCount > 0 ? " · generating…" : "");

            placementText.text = session.Placing
                ? "Tap in space to place the object (" + session.PlacementReadout(input.PointerPosition) + ")\nEsc or Add to cancel"
                : "";

            for (int i = toasts.Count - 1; i >= 0; i--)
            {
                Toast t = toasts[i];
                t.Age += dt;
                t.Group.alpha = Mathf.Clamp01(6f - t.Age);
                if (t.Age > 6f) { Object.Destroy(t.Go); toasts.RemoveAt(i); }
            }

            refreshTimer += dt;
            if (refreshTimer > 0.2f && inspectorOpen) { RefreshInspector(); refreshTimer = 0f; }
        }

        public void LateTick()
        {
            bool showLabels = UserSettings.Current.showLabels;
            int used = 0;
            List<Vector2> placed = new List<Vector2>();
            List<CelestialBody> bodies = new List<CelestialBody>(session.World.Bodies);
            bodies.Sort((a, b) => b.Mass.CompareTo(a.Mass));
            float scale = Mathf.Max(canvas.scaleFactor, 0.01f);
            for (int i = 0; i < bodies.Count && showLabels && used < 60; i++)
            {
                BodyView v = session.Views.Get(bodies[i].Id);
                if (v == null || !v.OnScreen || v.PixelRadius > Screen.height * 0.3f) continue;
                Vector2 at = v.ScreenPos + new Vector2(0f, v.PixelRadius + 16f * scale);
                bool crowded = false;
                for (int k = 0; k < placed.Count; k++) if ((placed[k] - at).magnitude < 34f * scale) { crowded = true; break; }
                if (crowded && bodies[i].Id != session.SelectedId) continue;
                placed.Add(at);
                Text t = Label(used++);
                t.text = bodies[i].Name;
                t.color = bodies[i].Id == session.SelectedId ? new Color(0.75f, 0.72f, 1f) : new Color(0.82f, 0.85f, 0.92f, 0.8f);
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, at, null, out local);
                t.rectTransform.localPosition = local;
            }
            for (int i = used; i < labels.Count; i++) labels[i].enabled = false;

            BodyView sel = session.Selected != null ? session.Views.Get(session.SelectedId) : null;
            selectionRing.enabled = sel != null && sel.OnScreen && sel.PixelRadius < Screen.height * 0.22f;
            if (selectionRing.enabled)
            {
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, sel.ScreenPos, null, out local);
                selectionRing.rectTransform.localPosition = local;
                float size = Mathf.Max(sel.PixelRadius * 2.9f, 52f * scale) / scale;
                selectionRing.rectTransform.sizeDelta = new Vector2(size, size);
            }
        }

        Text Label(int index)
        {
            while (labels.Count <= index)
            {
                Text t = Ui.Label(labelLayer, "", 19, Theme.Text, TextAnchor.LowerCenter);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.rectTransform.sizeDelta = new Vector2(260f, 28f);
                Shadow sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.9f);
                labels.Add(t);
            }
            labels[index].enabled = true;
            return labels[index];
        }

        public void Dispose()
        {
            session.SelectionChanged -= OnSelectionChanged;
            session.Toasted -= ShowToast;
            session.WorldRestored -= OnWorldRestored;
            if (settings != null) settings.Dispose();
            Object.Destroy(canvas.gameObject);
        }
    }
}
