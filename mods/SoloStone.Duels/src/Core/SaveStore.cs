using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SoloStoneMods.Duels.Core
{
    /// <summary>
    /// Duels-owned run saves. Never touches SoloStone profiles, decks, collection or other mods' files.
    /// current-run.json is written atomically (temp file, flush to disk, File.Replace keeping current-run.json.bak).
    /// A file that fails to parse or validate is renamed *.corrupt-&lt;time&gt; (never deleted) and the backup is tried.
    /// Finished and abandoned runs are appended to history.jsonl.
    /// </summary>
    public sealed class SaveStore
    {
        public readonly string Folder;
        public string CurrentPath { get { return Path.Combine(Folder, "current-run.json"); } }
        public string BackupPath { get { return CurrentPath + ".bak"; } }
        public string HistoryPath { get { return Path.Combine(Folder, "history.jsonl"); } }
        public readonly List<string> Log = new List<string>();


        public SaveStore(string folder)
        {
            Folder = folder;
            Directory.CreateDirectory(folder);
        }

        public void Save(RunState run)
        {
            run.UpdatedUtc = RunState.Now();
            string json = MiniJson.Write(MiniJson.ToTree(run), true);
            string tmp = CurrentPath + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(json);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(CurrentPath)) File.Replace(tmp, CurrentPath, BackupPath, true);
            else File.Move(tmp, CurrentPath);
        }

        /// <summary>Loads the current run or null. validate returns an error text for a state that must not be used.</summary>
        public RunState Load(Func<RunState, string> validate)
        {
            string heldId = null;
            foreach (var path in new[] { CurrentPath, BackupPath })
            {
                if (!File.Exists(path)) continue;
                string error;
                RunState run = null;
                try
                {
                    run = MiniJson.ToObject<RunState>(MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8)));
                    error = run == null ? "empty file" : validate == null ? null : validate(run);   // null: read only, no checks
                }
                catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
                // the backup of a run that is kept aside is an earlier state of it: it goes with the run, it is never loaded instead
                if (heldId != null && run != null && run.RunId == heldId) { HoldRun(path, run, HeldNotice); continue; }
                if (error == null && path == BackupPath && run != null && IsArchived(run.RunId))
                {
                    // A backup left behind by a run that has already finished (0.4 and earlier archived only the current
                    // file): it is NOT a run to continue. Left untouched on disk; simply not loaded.
                    Log.Add("backup save belongs to finished run " + run.RunId + " (in the history); not restored");
                    continue;
                }
                if (error == null)
                {
                    if (path == BackupPath) Log.Add("restored the run from the backup save");
                    return run;
                }
                if (error != null && error.StartsWith(Hold, StringComparison.Ordinal) && run != null)
                {
                    if (path == CurrentPath) heldId = run.RunId;
                    HoldRun(path, run, error.Substring(Hold.Length));
                    continue;
                }
                string quarantine = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                try { File.Move(path, quarantine); } catch (Exception) { }
                Log.Add("save " + Path.GetFileName(path) + " rejected (" + error + "), kept as " + Path.GetFileName(quarantine));
            }
            return null;
        }

        /// <summary>0.31.1: an error text with this start means "the save is fine, something it needs is switched off".</summary>
        public const string Hold = "HOLD:";
        /// <summary>What a run that is kept aside is waiting for (shown to the player); null when none is.</summary>
        public string HeldNotice;

        private void HoldRun(string path, RunState run, string why)
        {
            bool backup = path == BackupPath;
            string target = Path.Combine(Folder, "held-" + run.RunId + (backup ? ".json.bak" : ".json"));
            if (File.Exists(target)) target = Path.Combine(Folder, "held-" + run.RunId + "-" + DateTime.UtcNow.Ticks + (backup ? ".json.bak" : ".json"));
            try { File.Move(path, target); }
            catch (Exception e) { Log.Add("run " + run.RunId + " cannot be continued (" + why + ") and could not be set aside: " + e.Message); return; }
            if (!backup) HeldNotice = why;
            Log.Add("run " + run.RunId + " is kept, not lost: " + why + ". It continues when that is enabled again and no other run is open (" + Path.GetFileName(target) + ").");
        }

        /// <summary>The newest kept run that can be continued now becomes the current run again (its file is moved back). Null when none can.</summary>
        public RunState RestoreHeld(Func<RunState, string> validate)
        {
            if (File.Exists(CurrentPath)) return null;
            foreach (var path in Directory.GetFiles(Folder, "held-*.json").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                RunState run = null;
                try { run = MiniJson.ToObject<RunState>(MiniJson.Parse(File.ReadAllText(path, Encoding.UTF8))); } catch (Exception) { }
                if (run == null || IsArchived(run.RunId)) continue;
                string error = validate == null ? null : validate(run);
                if (error != null) { if (error.StartsWith(Hold, StringComparison.Ordinal) && HeldNotice == null) HeldNotice = error.Substring(Hold.Length); continue; }
                try { File.Move(path, CurrentPath); } catch (Exception e) { Log.Add("kept run " + run.RunId + " could not be restored: " + e.Message); continue; }
                HeldNotice = null;
                Log.Add("kept run " + run.RunId + " continues");
                return run;
            }
            return null;
        }

        /// <summary>Moves a finished run to history and removes it as the current run (files are archived, not deleted).</summary>
        public void Archive(RunState run)
        {
            File.AppendAllText(HistoryPath, MiniJson.Write(MiniJson.ToTree(run), false) + "\n", new UTF8Encoding(false));
            if (File.Exists(CurrentPath))
            {
                string done = Path.Combine(Folder, "finished");
                Directory.CreateDirectory(done);
                string target = Path.Combine(done, run.RunId + ".json");
                if (File.Exists(target)) target = Path.Combine(done, run.RunId + "-" + DateTime.UtcNow.Ticks + ".json");
                File.Move(CurrentPath, target);
            }
            // The backup holds the run as it was BEFORE it ended. Left in place, the next start "restored the run from
            // the backup save" and the finished run came back one match before its end (could be replayed and finish
            // twice). It is archived next to the finished run (moved, not deleted).
            if (File.Exists(BackupPath))
            {
                string done = Path.Combine(Folder, "finished");
                Directory.CreateDirectory(done);
                string target = Path.Combine(done, run.RunId + ".before-end.json.bak");
                if (File.Exists(target)) target = Path.Combine(done, run.RunId + "-" + DateTime.UtcNow.Ticks + ".before-end.json.bak");
                File.Move(BackupPath, target);
            }
        }

        /// <summary>True when a run with this id is already in the history (finished).</summary>
        public bool IsArchived(string runId)
        {
            if (string.IsNullOrEmpty(runId) || !File.Exists(HistoryPath)) return false;
            foreach (var line in File.ReadAllLines(HistoryPath, Encoding.UTF8))
                if (line.IndexOf("\"" + runId + "\"", StringComparison.Ordinal) >= 0 && History().Any(h => h.RunId == runId)) return true;
            return false;
        }

        /// <summary>Finished runs, one per run id (the latest record wins: a restored run that finishes again replaces its
        /// earlier record; the file itself is append-only and never rewritten).</summary>
        public List<RunState> History()
        {
            var list = new List<RunState>();
            if (!File.Exists(HistoryPath)) return list;
            foreach (var line in File.ReadAllLines(HistoryPath, Encoding.UTF8))
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    var run = MiniJson.ToObject<RunState>(MiniJson.Parse(line));
                    if (run == null) continue;
                    list.RemoveAll(r => r.RunId == run.RunId);
                    list.Add(run);
                }
                catch (Exception) { }
            }
            return list;
        }

        public string SequencePath { get { return Path.Combine(Folder, "end-sequence.json"); } }

        /// <summary>End-of-run presentation progress (EndSequence), so a closed game never replays rewards or revives a run.</summary>
        public void SaveSequence(EndSequence sequence)
        {
            string tmp = SequencePath + ".tmp";
            File.WriteAllText(tmp, MiniJson.Write(MiniJson.ToTree(sequence), true), new UTF8Encoding(false));
            if (File.Exists(SequencePath)) File.Replace(tmp, SequencePath, null); else File.Move(tmp, SequencePath);
        }

        public EndSequence LoadSequence()
        {
            if (!File.Exists(SequencePath)) return null;
            try { return MiniJson.ToObject<EndSequence>(MiniJson.Parse(File.ReadAllText(SequencePath, Encoding.UTF8))); }
            catch (Exception) { return null; }
        }
    }
}
