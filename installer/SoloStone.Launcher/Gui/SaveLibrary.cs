using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace SoloStone
{
    internal sealed class SaveSlot
    {
        public string Id = "", Name = "";
        public DateTime CreatedUtc, UpdatedUtc;
        public AccountStats Stats;
        public string SavesDir => Path.Combine(SaveLibrary.SlotsDir, Id, "saves");
        public bool HasData => File.Exists(Path.Combine(SavesDir, "profiles.xml")) || Directory.Exists(Path.Combine(SavesDir, "profiles"));
    }

    // Launcher-managed save library. The game always reads <LocalAppData>\SoloStone\saves; switching silently swaps that folder's
    // content with the archived copy of another slot (the current slot is snapshotted first, so nothing is lost).
    internal static class SaveLibrary
    {
        static readonly List<SaveSlot> slots = new List<SaveSlot>();
        static string activeId = "";
        static bool loaded;

        public static IList<SaveSlot> Slots { get { EnsureLoaded(); return slots; } }
        public static string ActiveId { get { EnsureLoaded(); return activeId; } }
        public static string RootDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("SOLOSTONE_LIBRARY_ROOT");
                if (!string.IsNullOrEmpty(env)) return env;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SoloStone", "save-library");
            }
        }
        public static string SlotsDir => Path.Combine(RootDir, "slots");
        static string IndexFile => Path.Combine(RootDir, "index.json");
        public static string LiveDir
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("SOLOSTONE_SAVES_ROOT");
                if (!string.IsNullOrEmpty(env)) return env;
                return WindowsHost.SaveRoot;
            }
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            slots.Clear();
            activeId = "";
            try { Directory.CreateDirectory(SlotsDir); } catch { }
            if (File.Exists(IndexFile))
            {
                try
                {
                    var map = SimpleJson.Parse(File.ReadAllText(IndexFile, Encoding.UTF8)) as Dictionary<string, object>;
                    if (map != null)
                    {
                        activeId = SimpleJson.Str(map, "active");
                        var list = map.ContainsKey("slots") ? map["slots"] as List<object> : null;
                        if (list != null)
                            foreach (var o in list)
                            {
                                var m = o as Dictionary<string, object>;
                                if (m == null) continue;
                                var s = new SaveSlot { Id = SimpleJson.Str(m, "id"), Name = SimpleJson.Str(m, "name") };
                                if (s.Id.Length == 0) continue;
                                DateTime dt;
                                if (DateTime.TryParse(SimpleJson.Str(m, "created"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) s.CreatedUtc = dt;
                                if (DateTime.TryParse(SimpleJson.Str(m, "updated"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt)) s.UpdatedUtc = dt;
                                if (s.Name.Length == 0) s.Name = s.Id;
                                slots.Add(s);
                            }
                    }
                }
                catch { }
            }
            // First run (or a save that appeared outside the library): adopt the live save as the first slot.
            if (slots.Count == 0 && HasLiveSave())
            {
                try
                {
                    string id = "slot-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    string name = LiveSlotName();
                    var s = new SaveSlot { Id = id, Name = name, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow };
                    CopyDir(LiveDir, s.SavesDir);
                    slots.Add(s); activeId = id;
                    SaveIndex();
                }
                catch { }
            }
            if (activeId.Length == 0 && slots.Count > 0) activeId = slots[0].Id;
        }

        public static void Reload()
        {
            loaded = false; EnsureLoaded();
        }

        static bool HasLiveSave() => Directory.Exists(LiveDir) && (File.Exists(Path.Combine(LiveDir, "profiles.xml")) || Directory.Exists(Path.Combine(LiveDir, "profiles")));

        static string LiveSlotName()
        {
            try
            {
                string cat = Path.Combine(LiveDir, "profiles.xml");
                if (File.Exists(cat))
                {
                    var doc = new System.Xml.XmlDocument { XmlResolver = null };
                    using (var fs = new FileStream(cat, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) doc.Load(fs);
                    string sel = doc.DocumentElement != null && doc.DocumentElement.SelectSingleNode("SelectedId") != null ? doc.DocumentElement.SelectSingleNode("SelectedId").InnerText.Trim() : "";
                    foreach (System.Xml.XmlNode n in doc.SelectNodes("//ProfileSlot"))
                        if (n.SelectSingleNode("Id") != null && n.SelectSingleNode("Id").InnerText.Trim() == sel && n.SelectSingleNode("Name") != null) return n.SelectSingleNode("Name").InnerText.Trim();
                }
            }
            catch { }
            return Loc.IsChinese ? "我的存档" : "My save";
        }

        static void SaveIndex()
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                var sb = new StringBuilder();
                sb.Append("{\n  \"version\": 1,\n  \"active\": \"").Append(Esc(activeId)).Append("\",\n  \"slots\": [\n");
                for (int i = 0; i < slots.Count; i++)
                {
                    var s = slots[i];
                    sb.Append("    { \"id\": \"").Append(Esc(s.Id)).Append("\", \"name\": \"").Append(Esc(s.Name)).Append("\", \"created\": \"").Append(s.CreatedUtc.ToString("o", CultureInfo.InvariantCulture)).Append("\", \"updated\": \"").Append(s.UpdatedUtc.ToString("o", CultureInfo.InvariantCulture)).Append("\" }");
                    sb.Append(i < slots.Count - 1 ? ",\n" : "\n");
                }
                sb.Append("  ]\n}\n");
                File.WriteAllText(IndexFile + ".tmp", sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(IndexFile)) File.Delete(IndexFile);
                File.Move(IndexFile + ".tmp", IndexFile);
            }
            catch { }
        }
        static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

        public static SaveSlot Find(string id) { EnsureLoaded(); return slots.Find(s => s.Id == id); }

        // Mirrors the live save folder into the active slot so the library always holds the newest state.
        public static bool SnapshotActive()
        {
            EnsureLoaded();
            var a = Find(activeId);
            if (a == null) return false;
            if (!HasLiveSave()) return false;
            try
            {
                string dst = a.SavesDir;
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                CopyDir(LiveDir, dst);
                a.UpdatedUtc = DateTime.UtcNow;
                SaveIndex();
                return true;
            }
            catch { return false; }
        }

        public static void RefreshStats(SaveSlot s)
        {
            if (s == null) return;
            if (!s.HasData) { s.Stats = new AccountStats { Error = Loc.T("Empty slot · a new profile is created when the game starts") }; return; }
            s.Stats = AccountStats.Load(s.SavesDir);
        }

        public static string NextName(string prefix)
        {
            EnsureLoaded();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in slots) used.Add(s.Name);
            for (int i = slots.Count + 1; i < 999; i++) { string n = prefix + " " + i; if (!used.Contains(n)) return n; }
            return prefix + " " + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        public static SaveSlot NewBlank(string name)
        {
            EnsureLoaded();
            SnapshotActive();
            var s = new SaveSlot { Id = "slot-" + Guid.NewGuid().ToString("N").Substring(0, 8), Name = string.IsNullOrWhiteSpace(name) ? NextName(Loc.IsChinese ? "新存档" : "New save") : name.Trim(), CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow };
            Directory.CreateDirectory(Path.Combine(SlotsDir, s.Id, "saves"));
            slots.Add(s); SaveIndex();
            return s;
        }

        public static SaveSlot DuplicateActive(string name)
        {
            EnsureLoaded();
            SnapshotActive();
            var a = Find(activeId);
            var s = new SaveSlot { Id = "slot-" + Guid.NewGuid().ToString("N").Substring(0, 8), Name = string.IsNullOrWhiteSpace(name) ? NextName(Loc.T("Copy of {0}").Replace("{0}", a != null ? a.Name : "")) : name.Trim(), CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow };
            if (a != null && Directory.Exists(a.SavesDir)) CopyDir(a.SavesDir, s.SavesDir); else Directory.CreateDirectory(s.SavesDir);
            slots.Add(s); SaveIndex();
            return s;
        }

        public static void Rename(SaveSlot s, string name)
        {
            if (s == null || string.IsNullOrWhiteSpace(name)) return;
            s.Name = name.Trim(); s.UpdatedUtc = DateTime.UtcNow; SaveIndex();
        }

        public static bool GameRunning()
        {
            try
            {
                int self = Process.GetCurrentProcess().Id;
                foreach (var name in new[] { "Hearthstone", "HearthstoneOffline", "SoloStone" })
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        try { if (p.Id != self) return true; } catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
            }
            catch { }
            return false;
        }

        // Switches the game's live save folder to the chosen slot. Returns "" on success or a localised error.
        public static string SwitchTo(string targetId)
        {
            EnsureLoaded();
            var target = Find(targetId);
            if (target == null) return Loc.T("Save slot not found.");
            if (targetId == activeId) return "";
            if (GameRunning()) return Loc.T("Quit the game first, then switch saves.");
            var current = Find(activeId);
            // 1. snapshot the live save into the current slot
            if (current != null && HasLiveSave() && !SnapshotActive()) return Loc.T("Could not archive the current save. Nothing was changed.");
            string oldTmp = Path.Combine(RootDir, "swap-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                Directory.CreateDirectory(LiveDir);
                bool movedOld = false;
                if (Directory.Exists(LiveDir)) { Directory.Move(LiveDir, oldTmp); movedOld = true; }
                try
                {
                    Directory.CreateDirectory(LiveDir);
                    if (target.HasData) CopyDir(target.SavesDir, LiveDir);
                }
                catch
                {
                    // roll the live folder back exactly as it was
                    try { if (Directory.Exists(LiveDir)) Directory.Delete(LiveDir, true); } catch { }
                    if (movedOld && Directory.Exists(oldTmp)) { try { Directory.Move(oldTmp, LiveDir); } catch { } }
                    return Loc.T("Switching saves failed. Your previous save is untouched.");
                }
                if (movedOld && Directory.Exists(oldTmp)) { try { Directory.Delete(oldTmp, true); } catch { } }
                activeId = targetId;
                target.UpdatedUtc = DateTime.UtcNow;
                SaveIndex();
                return "";
            }
            catch (Exception)
            {
                try { if (!Directory.Exists(LiveDir) && Directory.Exists(oldTmp)) Directory.Move(oldTmp, LiveDir); } catch { }
                return Loc.T("Switching saves failed. Your previous save is untouched.");
            }
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var dir in Directory.GetDirectories(src))
            {
                var attr = File.GetAttributes(dir);
                if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                CopyDir(dir, Path.Combine(dst, Path.GetFileName(dir)));
            }
            foreach (var file in Directory.GetFiles(src)) File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
        }
    }
}