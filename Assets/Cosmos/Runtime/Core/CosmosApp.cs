using System;
using System.Collections;
using System.IO;
using Cosmos.Procedural;
using Cosmos.Simulation;
using Cosmos.Simulation.Persistence;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Cosmos.Runtime
{
    /// <summary>Entry point. Boots itself in any scene, owns the camera, sky and the switch between menu and simulation.</summary>
    public sealed class CosmosApp : MonoBehaviour
    {
        public static CosmosApp Instance { get; private set; }

        public TextureService Textures { get; private set; }
        public SkyView Sky { get; private set; }
        public SpaceCamera SpaceCam { get; private set; }
        public QualityProfile Quality { get; private set; }
        public Session Session { get; private set; }
        public Hud Hud { get; private set; }
        public MainMenu Menu { get; private set; }
        public SaveStore Saves { get; private set; }
        public SaveLibraryPanel Library { get; private set; }

        public const float AutosaveSeconds = 60f;
        public const int ThumbnailWidth = 320, ThumbnailHeight = 180;
        float autosaveTimer;
        bool capturing;

        MenuStage menuStage;
        Camera sceneCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            new GameObject("Cosmos Sandbox").AddComponent<CosmosApp>();
        }

        void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SetupCamera();
            SetupEventSystem();
            Saves = new SaveStore(Path.Combine(Application.persistentDataPath, "saves"));
            Textures = new TextureService();
            ApplySettings();
            Sky = new SkyView(Textures, Quality);
            ShowMenu();
        }

        void SetupCamera()
        {
            foreach (Camera c in Camera.allCameras) c.enabled = false;
            GameObject go = new GameObject("Cosmos Camera");
            go.transform.SetParent(transform, false);
            go.tag = "MainCamera";
            sceneCamera = go.AddComponent<Camera>();
            sceneCamera.clearFlags = CameraClearFlags.SolidColor;
            sceneCamera.backgroundColor = Color.black;
            sceneCamera.fieldOfView = 50f;
            sceneCamera.allowHDR = true;
            sceneCamera.allowMSAA = true;
            SpaceCam = new SpaceCamera(sceneCamera);
        }

        void SetupEventSystem()
        {
            if (EventSystem.current != null) return;
            GameObject es = new GameObject("EventSystem");
            es.transform.SetParent(transform, false);
            es.AddComponent<EventSystem>();
            CosmosInput.Current.AddUiModule(es);
        }

        public void ApplySettings()
        {
            UserSettings s = UserSettings.Current;
            Quality = s.Profile;
            Textures.Workers = Mathf.Min(Quality.Workers, Mathf.Max(1, SystemInfo.processorCount - 1));
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = s.batterySaver ? 30 : (s.frameCap > 0 ? s.frameCap : -1);
            QualitySettings.antiAliasing = s.EffectiveTier >= 1 ? 4 : 0;   // built-in pipeline; URP uses its asset setting
            PostProcessing.FilmLook = s.cinematicGrade && Quality.Bloom && !s.batterySaver;
            if (PostProcessing.Apply != null) PostProcessing.Apply(sceneCamera, s.bloom && Quality.Bloom && !s.batterySaver);
            if (Session != null) Session.ApplySimulationSettings();
            if (Hud != null) Hud.ApplyScale();
            if (Menu != null) Menu.ApplyScale();
            if (Library != null) Library.ApplyScale();
        }

        void Teardown()
        {
            Autosave(null);              // whatever was open is kept in the autosave slot
            CloseLibrary();
            if (Hud != null) { Hud.Dispose(); Hud = null; }
            if (Session != null) { Session.Dispose(); Session = null; }
            if (menuStage != null) { menuStage.Dispose(); menuStage = null; }
            if (Menu != null) { Menu.Dispose(); Menu = null; }
        }

        public void ShowMenu()
        {
            Teardown();
            menuStage = new MenuStage(this);
            Menu = new MainMenu(this);
        }

        public void StartPreset(PresetInfo preset) { Begin(preset.Build(), preset, preset.DefaultSpeed); }

        // ------------------------------------------------------------------ saves

        public bool LoadSave(string id)
        {
            DecodeResult r = Saves.Load(id);
            if (!r.Ok) { Report("Couldn't load: " + r.Error); return false; }
            Open(r.Data, id == SaveStore.AutosaveId ? null : id);
            Session.Toast("Loaded " + r.Data.Name);
            for (int i = 0; i < r.Warnings.Count && i < 2; i++) Session.Toast(r.Warnings[i]);
            return true;
        }

        /// <summary>Opens saved data as the current simulation; "Save" will write to <paramref name="saveId"/>.</summary>
        public void Open(SaveData d, string saveId)
        {
            UserSettings s = UserSettings.Current;
            s.physicsAccuracy = d.PhysicsAccuracy;
            s.collisions = d.Collisions;
            s.maxBodies = d.MaxBodies;
            s.Save();
            SimulationWorld world = new SimulationWorld();
            d.World.ApplyTo(world);
            Begin(world, PresetLibrary.Find(d.PresetId), d.Speed, false);
            Session.SaveId = saveId;
            Session.Baseline = d;
            Session.RestoreView(d);
        }

        /// <summary>Saves over the current slot (or a new one). The picture is taken at the end of this frame without the UI.</summary>
        public void Save(string name, bool asNew, Action<bool> done = null)
        {
            if (Session == null || capturing) return;
            if (Session.World.Bodies.Count == 0) { Report("Add something before saving."); if (done != null) done(false); return; }
            Session target = Session;
            string id = asNew || target.SaveId == null ? Saves.NewId() : target.SaveId;
            string title = Saves.UniqueName(name, id);
            StartCoroutine(CaptureThumbnail(png =>
            {
                if (Session != target) return;
                SaveData data = target.ToSaveData(title);
                SaveData existing = Saves.Exists(id) ? Saves.Load(id).Data : null;
                if (existing != null) data.CreatedUtc = existing.CreatedUtc;
                data.World.Name = title;
                string error;
                bool ok = Saves.Write(id, data, png, out error);
                if (ok)
                {
                    target.SaveId = id;
                    target.World.Name = title;
                    if (target.Baseline != null) target.Baseline = data;
                    Report("Saved " + title);
                }
                else Report("Save failed: " + error);
                if (done != null) done(ok);
            }));
        }

        public void QuickSave()
        {
            if (Session != null) Save(Session.World.Name, false, ok => { if (Library != null) Library.Refresh(); });
        }

        /// <summary>Writes the autosave slot if something changed. Safe to call at any time.</summary>
        public bool Autosave(byte[] thumbnail)
        {
            autosaveTimer = 0f;
            if (Session == null || Saves == null || !Session.NeedsAutosave) return false;
            SaveData d = Session.ToSaveData(Session.World.Name);
            // the first autosave of a simulation drops the previous one's picture
            byte[] picture = thumbnail ?? (Session.HasAutosaved ? null : new byte[0]);
            string error;
            if (!Saves.Write(SaveStore.AutosaveId, d, picture, out error)) { Debug.LogWarning("Cosmos: autosave failed. " + error); return false; }
            Session.MarkAutosaved();
            return true;
        }

        IEnumerator CaptureThumbnail(Action<byte[]> done)
        {
            capturing = true;
            Hud hud = Hud;
            SaveLibraryPanel library = Library;
            if (hud != null) hud.SetVisible(false);
            if (library != null) library.SetVisible(false);
            yield return new WaitForEndOfFrame();
            byte[] png = null;
            try { png = ReadThumbnail(); }
            catch (Exception e) { Debug.LogWarning("Cosmos: couldn't capture a save picture. " + e.Message); }
            if (hud != null && hud == Hud && Session != null && Session.Cinematic == null) hud.SetVisible(true);
            if (library != null && library == Library) library.SetVisible(true);
            capturing = false;
            done(png);
        }

        static byte[] ReadThumbnail()
        {
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            Color32[] px = shot.GetPixels32();
            int w = shot.width, h = shot.height;
            byte[] rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h && i < px.Length; i++)
            {
                rgba[i * 4] = px[i].r; rgba[i * 4 + 1] = px[i].g; rgba[i * 4 + 2] = px[i].b; rgba[i * 4 + 3] = 255;
            }
            Destroy(shot);
            Texture2D small = new Texture2D(ThumbnailWidth, ThumbnailHeight, TextureFormat.RGBA32, false);
            small.SetPixelData(ImageResize.Cover(rgba, w, h, ThumbnailWidth, ThumbnailHeight), 0);
            small.Apply();
            byte[] png = small.EncodeToPNG();
            Destroy(small);
            return png;
        }

        public void OpenLibrary()
        {
            if (Library != null) return;
            if (Session != null)
            {
                if (Session.Cinematic != null) Session.ToggleCinematic();
                Session.Held = true;
                if (Hud != null) Hud.ClosePopup();
            }
            Library = new SaveLibraryPanel(this);
        }

        public void CloseLibrary()
        {
            if (Library == null) return;
            Library.Dispose();
            Library = null;
            if (Session != null && (Hud == null || !Hud.MenuOpen)) Session.Held = false;
            if (Session == null && Menu != null) Menu.Refresh();   // "Continue" may have appeared or gone
        }

        /// <summary>Back to the main menu, keeping the open simulation (with a picture) in the autosave slot.</summary>
        public void LeaveToMenu()
        {
            if (Session != null && Session.NeedsAutosave && !capturing)
                StartCoroutine(CaptureThumbnail(png => { Autosave(png); ShowMenu(); }));
            else ShowMenu();
        }

        void Report(string message)
        {
            if (Session != null) Session.Toast(message);
            if (Library != null) Library.Status(message);
        }

        public void StartEmpty()
        {
            Begin(PresetLibrary.CreateEmpty(), null, 1e5);
            Hud.OpenLibrary(TemplateCategory.Stars);
            Session.Toast("Empty universe: start by adding a star.");
        }

        void Begin(SimulationWorld world, PresetInfo preset, double speed, bool fresh = true)
        {
            Teardown();
            Session = new Session(this, world, preset);
            Session.Speed = speed;
            Hud = new Hud(this, Session);
            if (fresh && preset != null && preset.FocusName.Length > 0)
            {
                for (int i = 0; i < world.Bodies.Count; i++)
                    if (world.Bodies[i].Name == preset.FocusName) { Session.Select(world.Bodies[i].Id); break; }
            }
        }

        public void Quit()
        {
            UserSettings.Current.Save();
            Application.Quit();
        }

        void OnApplicationPause(bool paused) { if (paused) Autosave(null); }   // Android may kill a paused app
        void OnApplicationQuit() { Autosave(null); }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Textures.Update();
            if (Library != null)
            {
                Library.Tick();
                if (Session == null && CosmosInput.Current.KeyDown(CosmosKey.Escape)) CloseLibrary();   // sessions handle Esc
            }
            if (Session != null)
            {
                Session.Update(dt);
                if (Hud != null) Hud.Tick(dt);
                autosaveTimer += dt;
                if (autosaveTimer >= AutosaveSeconds && !capturing) Autosave(null);
            }
            else if (menuStage != null)
            {
                menuStage.Update(dt);
                if (Menu != null) Menu.Tick();
            }
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Session != null)
            {
                Session.LateUpdate(dt);
                if (Hud != null) Hud.LateTick();
            }
            else if (menuStage != null) menuStage.LateUpdate(dt);
        }
    }

    /// <summary>Living main-menu backdrop: the real Sun, Earth and Moon, camera framed for a sunlit crescent with flare.</summary>
    sealed class MenuStage : IDisposable
    {
        readonly CosmosApp app;
        readonly SimulationWorld world;
        readonly BodyViews views;
        readonly float baseYaw, basePitch;
        float t;

        public MenuStage(CosmosApp app)
        {
            this.app = app;
            world = PresetLibrary.Find("earthmoon").Build();
            views = new BodyViews(app.Textures, app.Quality);
            CelestialBody sun = world.Bodies[0];
            CelestialBody earth = world.Bodies[1];
            views.Sync(world);
            app.SpaceCam.JumpFollow(earth, earth.Radius * 3.3);
            app.SpaceCam.AimYawDegrees = -16f;
            app.SpaceCam.AimPitchDegrees = 0f;

            // Look ~24 degrees away from the Sun, so it glares just beside the planet's limb.
            Vector3 toSun = ViewFrame.Axis((sun.Position - earth.Position).Normalized);
            Vector3 right = Vector3.Cross(Vector3.up, toSun).normalized;
            Vector3 up = Vector3.Cross(toSun, right);
            float a = 25f * Mathf.Deg2Rad;
            Vector3 look = (toSun * Mathf.Cos(a) + (right * 0.94f - up * 0.34f) * Mathf.Sin(a)).normalized;
            Vector3 offset = -look;
            baseYaw = Mathf.Atan2(offset.z, offset.x);
            basePitch = Mathf.Asin(Mathf.Clamp(offset.y, -1f, 1f));
            app.SpaceCam.SnapAngles(baseYaw, basePitch);
        }

        public void Update(float dt)
        {
            t += dt;
            if (!UserSettings.Current.reducedMotion)
                app.SpaceCam.SetAngles(baseYaw + Mathf.Sin(t * 0.06f) * 0.07f, basePitch + Mathf.Sin(t * 0.045f) * 0.025f);
        }

        public void LateUpdate(float dt)
        {
            ViewFrame f = app.SpaceCam.Tick(world, dt);
            double visualSeconds = UserSettings.Current.reducedMotion ? 0.0 : 240.0 * dt;   // Earth turns once per ~6 min
            views.Update(world, f, app.SpaceCam.Camera, visualSeconds, dt, true, false);
            app.Sky.Follow(f.CameraPosition);
        }

        public void Dispose()
        {
            views.Dispose();
            app.SpaceCam.AimYawDegrees = 0f;
        }
    }
}
