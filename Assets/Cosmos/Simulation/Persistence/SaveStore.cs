using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Cosmos.Simulation.Persistence
{
    public sealed class SaveInfo
    {
        public string Id;
        public string Name = "";
        public DateTime ModifiedUtc;
        public int BodyCount;
        public double SimTime;
        public bool Damaged;            // the main file can't be read
        public bool Recoverable;        // ...but the backup copy can
        public string Error = "";
        public string ThumbnailPath;    // null if there is none
        public bool IsAutosave { get { return Id == SaveStore.AutosaveId; } }
        public bool CanLoad { get { return !Damaged || Recoverable; } }
    }

    /// <summary>
    /// Save files in one folder. Writes go to a temporary file that is read back and verified before it replaces the old
    /// one, and the previous good version is kept as a ".bak" that is used automatically if the main file is damaged.
    /// Ids are generated here (never from user text), so a name can never escape the folder.
    /// </summary>
    public sealed class SaveStore
    {
        public const string AutosaveId = "autosave";
        public const string Extension = ".cosmos";
        const string Backup = ".cosmos.bak";
        const string Temp = ".cosmos.tmp";
        const string Thumb = ".png";
        const string Quarantine = ".damaged";
        public const int MaxNameLength = 48;

        public readonly string Folder;

        public SaveStore(string folder) { Folder = folder; }

        public static bool IsValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            for (int i = 0; i < id.Length; i++)
                if (!(char.IsLetterOrDigit(id[i]) || id[i] == '-' || id[i] == '_')) return false;
            return true;
        }

        string PathFor(string id, string suffix)
        {
            if (!IsValidId(id)) throw new ArgumentException("Invalid save id.");
            return Path.Combine(Folder, id + suffix);
        }

        public string NewId() { return "sim-" + DateTime.UtcNow.Ticks.ToString("x") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6); }

        public bool Exists(string id) { return IsValidId(id) && (File.Exists(PathFor(id, Extension)) || File.Exists(PathFor(id, Backup))); }

        public static string CleanName(string name)
        {
            StringBuilder sb = new StringBuilder();
            if (name != null)
                foreach (char c in name) sb.Append(char.IsControl(c) ? ' ' : c);
            string s = sb.ToString().Trim();
            if (s.Length > MaxNameLength) s = s.Substring(0, MaxNameLength).TrimEnd();
            return s.Length == 0 ? "Simulation" : s;
        }

        /// <summary>A name no other save uses ("Name", "Name 2", "Name 3", ...).</summary>
        public string UniqueName(string desired, string ignoreId = null)
        {
            string name = CleanName(desired);
            HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SaveInfo s in List()) if (s.Id != ignoreId && !s.IsAutosave) taken.Add(s.Name);
            if (!taken.Contains(name)) return name;
            for (int n = 2; n < 10000; n++) if (!taken.Contains(name + " " + n)) return name + " " + n;
            return name;
        }

        // ------------------------------------------------------------------ listing and loading

        public List<SaveInfo> List()
        {
            List<SaveInfo> list = new List<SaveInfo>();
            if (!Directory.Exists(Folder)) return list;
            HashSet<string> ids = new HashSet<string>();
            foreach (string file in Directory.GetFiles(Folder))
            {
                string f = Path.GetFileName(file);
                string id = f.EndsWith(Extension, StringComparison.Ordinal) ? f.Substring(0, f.Length - Extension.Length)
                          : f.EndsWith(Backup, StringComparison.Ordinal) ? f.Substring(0, f.Length - Backup.Length) : null;
                if (id != null && IsValidId(id)) ids.Add(id);
            }
            foreach (string id in ids) list.Add(Inspect(id));
            list.Sort((a, b) => a.IsAutosave != b.IsAutosave ? (a.IsAutosave ? -1 : 1) : b.ModifiedUtc.CompareTo(a.ModifiedUtc));
            return list;
        }

        public SaveInfo Inspect(string id)
        {
            SaveInfo info = new SaveInfo { Id = id };
            DecodeResult main = Read(PathFor(id, Extension));
            DecodeResult use = main;
            if (!main.Ok)
            {
                info.Damaged = true;
                info.Error = main.Error;
                DecodeResult backup = Read(PathFor(id, Backup));
                if (backup.Ok) { use = backup; info.Recoverable = true; }
            }
            if (use.Ok)
            {
                info.Name = use.Data.Name;
                info.ModifiedUtc = use.Data.ModifiedUtc;
                info.BodyCount = use.Data.World.Bodies.Count;
                info.SimTime = use.Data.World.SimTime;
            }
            else info.Name = "Damaged save";
            string thumb = PathFor(id, Thumb);
            info.ThumbnailPath = File.Exists(thumb) ? thumb : null;
            return info;
        }

        static DecodeResult Read(string path)
        {
            try
            {
                if (!File.Exists(path)) return new DecodeResult { Error = "The save file is missing." };
                if (new FileInfo(path).Length > 32 * 1024 * 1024) return new DecodeResult { Error = "The file is too large to be a save." };
                return SaveCodec.Decode(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e) { return new DecodeResult { Error = "Could not read the file: " + e.Message }; }
        }

        /// <summary>Loads a save, falling back to the backup copy when the main file is damaged.</summary>
        public DecodeResult Load(string id)
        {
            if (!IsValidId(id)) return new DecodeResult { Error = "Invalid save id." };
            DecodeResult main = Read(PathFor(id, Extension));
            if (main.Ok) return main;
            DecodeResult backup = Read(PathFor(id, Backup));
            if (!backup.Ok) return main;
            backup.Warnings.Add("The newest copy was damaged, so the backup was loaded.");
            return backup;
        }

        // ------------------------------------------------------------------ writing

        /// <param name="thumbnail">PNG bytes; null keeps the existing picture, empty removes it.</param>
        public bool Write(string id, SaveData data, byte[] thumbnail, out string error, bool touch = true)
        {
            error = "";
            try
            {
                if (!IsValidId(id)) { error = "Invalid save id."; return false; }
                if (touch) data.ModifiedUtc = DateTime.UtcNow;
                string text = SaveCodec.Encode(data);
                Directory.CreateDirectory(Folder);
                string main = PathFor(id, Extension), temp = PathFor(id, Temp);
                using (FileStream fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                DecodeResult check = Read(temp);
                if (!check.Ok) { error = "Save verification failed: " + check.Error; File.Delete(temp); return false; }
                if (File.Exists(main))
                {
                    if (Read(main).Ok) File.Copy(main, PathFor(id, Backup), true);
                    else File.Copy(main, PathFor(id, Quarantine), true);   // keep a damaged file for inspection
                    File.Delete(main);
                }
                File.Move(temp, main);
                if (thumbnail != null)
                {
                    string pic = PathFor(id, Thumb);
                    if (thumbnail.Length == 0) { if (File.Exists(pic)) File.Delete(pic); }
                    else File.WriteAllBytes(pic, thumbnail);
                }
                return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }

        public bool Rename(string id, string newName, out string error)
        {
            DecodeResult r = Load(id);
            if (!r.Ok) { error = r.Error; return false; }
            r.Data.Name = UniqueName(newName, id);
            return Write(id, r.Data, null, out error, false);
        }

        /// <summary>Copies a save (and its picture) to a new slot. Returns the new id, or null on failure.</summary>
        public string Duplicate(string id, out string error)
        {
            DecodeResult r = Load(id);
            if (!r.Ok) { error = r.Error; return null; }
            string copyId = NewId();
            SaveData d = r.Data;
            d.Name = UniqueName((id == AutosaveId ? "Recovered " : "") + d.Name + (id == AutosaveId ? "" : " copy"));
            d.CreatedUtc = DateTime.UtcNow;
            string pic = PathFor(id, Thumb);
            byte[] thumb = File.Exists(pic) ? File.ReadAllBytes(pic) : null;
            return Write(copyId, d, thumb, out error) ? copyId : null;
        }

        public bool Delete(string id, out string error)
        {
            error = "";
            try
            {
                foreach (string suffix in new[] { Extension, Backup, Temp, Thumb, Quarantine })
                {
                    string p = PathFor(id, suffix);
                    if (File.Exists(p)) File.Delete(p);
                }
                return true;
            }
            catch (Exception e) { error = e.Message; return false; }
        }
    }
}
