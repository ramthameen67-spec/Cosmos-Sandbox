using System;
using System.Collections.Generic;
using System.IO;
using Cosmos.Simulation.Persistence;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Cosmos.Runtime
{
    /// <summary>
    /// The simulation library: save the open simulation, browse saves with pictures, load, rename, duplicate and delete
    /// them, or start a new one. Uses its own canvas above both the HUD and the main menu.
    /// </summary>
    public sealed class SaveLibraryPanel : IDisposable
    {
        readonly CosmosApp app;
        readonly Canvas canvas;
        readonly RectTransform safe, card, list;
        readonly InputField nameField;
        readonly Text status;
        readonly List<Texture2D> pictures = new List<Texture2D>();
        Vector2Int lastScreen;
        string renaming, confirming;
        bool disposed;

        public SaveLibraryPanel(CosmosApp app)
        {
            this.app = app;
            canvas = Ui.Canvas("Cosmos Library", 30);
            Image dim = Ui.Box("Dim", canvas.transform, new Color(0f, 0f, 0f, 0.8f), false);
            Ui.Stretch(dim.rectTransform);
            safe = Ui.New("Safe Area", canvas.transform);
            Ui.FitSafeArea(safe);
            card = Ui.Box("Library Card", safe, Theme.Panel).rectTransform;

            Text title = Ui.Label(card, "Simulation Library", 36, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
            Ui.Anchor(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -90), new Vector2(-110, -16));
            Button close = Ui.IconButton(card, UiIcon.Close, "", app.CloseLibrary, 64f, 64f);
            Ui.Pin((RectTransform)close.transform, new Vector2(1, 1), new Vector2(-18f, -18f), new Vector2(64f, 64f));

            float top = 100f;
            if (app.Session != null)
            {
                RectTransform row = Ui.Row(card, 10f, -1f);
                Ui.Anchor(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -top - 60), new Vector2(-30, -top));
                nameField = Ui.Field(row, app.Session.World.Name, "Simulation name", null, 58f);
                nameField.characterLimit = SaveStore.MaxNameLength;
                Ui.Size(nameField, 260f, 58f).flexibleWidth = 1f;
                Ui.Size(Ui.TextButton(row, "Save", Theme.Accent, () => SaveNow(false)), 140f, 58f);
                Ui.Size(Ui.TextButton(row, "Save as new", Theme.Raised, () => SaveNow(true)), 200f, 58f);
                top += 72f;
            }
            status = Ui.Label(card, "", 20, Theme.Warning, TextAnchor.MiddleLeft);
            Ui.Anchor(status.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(30, -top - 32), new Vector2(-30, -top));

            RectTransform area = Ui.New("List Area", card);
            Ui.Anchor(area, Vector2.zero, Vector2.one, new Vector2(18, 96), new Vector2(-18, -top - 38));
            list = Ui.Scroll(area, 10f, 8);

            Button fresh = Ui.TextButton(card, "New empty simulation", Theme.Card, () => { app.CloseLibrary(); app.StartEmpty(); });
            Ui.Anchor((RectTransform)fresh.transform, Vector2.zero, new Vector2(1, 0), new Vector2(30, 20), new Vector2(-30, 80));

            Layout();
            Refresh();
        }

        void Layout()
        {
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            Ui.ApplyScale(canvas);
            Ui.FitSafeArea(safe);
            bool portrait = Screen.height > Screen.width;
            Ui.Anchor(card, new Vector2(portrait ? 0.02f : 0.12f, 0.03f), new Vector2(portrait ? 0.98f : 0.88f, 0.97f), Vector2.zero, Vector2.zero);
        }

        public void Tick()
        {
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height) Layout();
        }

        public void ApplyScale() { Layout(); }
        public void SetVisible(bool visible) { canvas.enabled = visible; }
        public void Status(string message) { if (!disposed) status.text = message; }

        void SaveNow(bool asNew)
        {
            if (app.Session == null) return;
            Status("Saving…");
            app.Save(nameField.text, asNew, ok =>
            {
                if (disposed || !ok) return;
                nameField.text = app.Session.World.Name;
                Refresh();
            });
        }

        public void Refresh()
        {
            if (disposed) return;
            Ui.Clear(list);
            ReleasePictures();
            List<SaveInfo> saves;
            try { saves = app.Saves.List(); }
            catch (Exception e) { Status("Couldn't read the save folder: " + e.Message); return; }
            if (saves.Count == 0)
            {
                Ui.Size(Ui.Label(list, "No saved simulations yet. Build something, then press Save.", 22, Theme.Muted, TextAnchor.MiddleCenter), -1f, 140f);
                return;
            }
            for (int i = 0; i < saves.Count; i++) SaveCard(saves[i]);
        }

        void SaveCard(SaveInfo s)
        {
            string id = s.Id;
            // picture and details on top, buttons sharing a full-width row below: fits narrow phones at any interface size
            bool portrait = Screen.height > Screen.width;
            float pictureWidth = portrait ? 208f : 256f, pictureHeight = pictureWidth * 9f / 16f;
            Image box = Ui.Box("Save " + id, list, Theme.Card);
            Ui.Size(box, -1f, pictureHeight + 52f + 34f);
            VerticalLayoutGroup v = box.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(12, 12, 12, 12);
            v.spacing = 10f;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            RectTransform top = Ui.Row(box.transform, 16f, pictureHeight);
            Image frame = Ui.Box("Frame", top, new Color(0.02f, 0.022f, 0.035f, 1f));
            Ui.Size(frame, pictureWidth, pictureHeight);
            Texture2D picture = LoadPicture(s.ThumbnailPath);
            if (picture != null)
            {
                RawImage raw = Ui.Picture(frame.transform, 0f);
                Ui.Stretch(raw.rectTransform, 2f);
                Ui.Show(raw, picture);
            }
            else Ui.Stretch(Ui.Label(frame.transform, "No picture", 19, Theme.Muted, TextAnchor.MiddleCenter).rectTransform);

            RectTransform col = Ui.Column(top, 4f);
            Ui.Size(col, -1f, pictureHeight).flexibleWidth = 1f;
            if (renaming == id)
            {
                RectTransform edit = Ui.Row(col, 8f, 52f);
                InputField field = Ui.Field(edit, s.Name, "New name", null, 52f);
                field.characterLimit = SaveStore.MaxNameLength;
                Ui.Size(field, 140f, 52f).flexibleWidth = 1f;
                Ui.Size(Ui.TextButton(edit, "OK", Theme.Accent, () => Rename(id, field.text), 20, 52f), 72f, 52f);
                Ui.Size(Ui.TextButton(edit, "Cancel", Theme.Raised, () => { renaming = null; Refresh(); }, 20, 52f), 100f, 52f);
            }
            else Ui.Size(Ui.Label(col, (s.IsAutosave ? "Autosave · " : "") + s.Name, 26, Theme.Text, TextAnchor.MiddleLeft, FontStyle.Bold), -1f, 40f);

            string meta = !s.CanLoad ? s.Error
                : s.BodyCount + (s.BodyCount == 1 ? " object · T+ " : " objects · T+ ") + Format.Duration(s.SimTime) + " · " +
                  s.ModifiedUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm") + (s.Damaged ? " · damaged: backup available" : "");
            Ui.Size(Ui.Label(col, meta, 18, s.Damaged ? Theme.Warning : Theme.Muted), -1f, 52f);

            RectTransform buttons = Ui.Row(box.transform, 8f, 52f, TextAnchor.MiddleLeft, true);
            if (s.CanLoad)
            {
                Ui.TextButton(buttons, s.Damaged ? "Load backup" : "Load", Theme.Accent, () => app.LoadSave(id), 20, 52f);
                if (!s.IsAutosave) Ui.TextButton(buttons, "Rename", Theme.Raised, () => { renaming = id; confirming = null; Refresh(); }, 20, 52f);
                Ui.TextButton(buttons, s.IsAutosave ? "Keep a copy" : "Duplicate", Theme.Raised, () => Duplicate(id), 20, 52f);
            }
            Ui.TextButton(buttons, confirming == id ? "Confirm delete" : "Delete", confirming == id ? Theme.Danger : Theme.Raised, () => Delete(id), 20, 52f);
        }

        void Rename(string id, string name)
        {
            string error;
            bool open = app.Session != null && app.Session.SaveId == id;
            if (app.Saves.Rename(id, name, out error))
            {
                renaming = null;
                if (open)
                {
                    app.Session.World.Name = app.Saves.Inspect(id).Name;
                    if (nameField != null) nameField.text = app.Session.World.Name;
                }
                Status("Renamed.");
            }
            else Status("Couldn't rename: " + error);
            Refresh();
        }

        void Duplicate(string id)
        {
            string error;
            Status(app.Saves.Duplicate(id, out error) != null ? "Copied." : "Couldn't copy: " + error);
            confirming = null;
            Refresh();
        }

        void Delete(string id)
        {
            if (confirming != id) { confirming = id; renaming = null; Refresh(); return; }
            confirming = null;
            string error;
            if (app.Saves.Delete(id, out error))
            {
                if (app.Session != null && app.Session.SaveId == id) app.Session.SaveId = null;
                Status("Deleted.");
            }
            else Status("Couldn't delete: " + error);
            Refresh();
        }

        Texture2D LoadPicture(string path)
        {
            if (path == null) return null;
            try
            {
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!t.LoadImage(File.ReadAllBytes(path))) { Object.Destroy(t); return null; }
                t.wrapMode = TextureWrapMode.Clamp;
                pictures.Add(t);
                return t;
            }
            catch (Exception e) { Debug.LogWarning("Cosmos: couldn't read a save picture. " + e.Message); return null; }
        }

        void ReleasePictures()
        {
            for (int i = 0; i < pictures.Count; i++) Object.Destroy(pictures[i]);
            pictures.Clear();
        }

        public void Dispose()
        {
            disposed = true;
            ReleasePictures();
            Object.Destroy(canvas.gameObject);
        }
    }
}
