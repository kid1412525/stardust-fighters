// Persistent data: one JSON file (JsonUtility) in Application.persistentDataPath.
// Robust to missing / corrupt / out-of-range data. With -autotest on the command line the real save is never read or written.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Star
{
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public Settings settings = new Settings();
        public int unlocked = 1;                     // missions selectable on the title (1..5)
        public int[] best = new int[Tables.Missions];
        public List<string> picks = new List<string>();
        public bool tutorialDone, modesTold, rewardDue;
        public int victories, defeats;
    }

    public sealed class Save : ISave
    {
        public const string FileName = "stardust_save.json";
        public const string TestFileName = "stardust_save_autotest.json";

        SaveData data = new SaveData();
        readonly bool testMode;
        string path;

        public SaveData Data => data;
        public Settings Settings => data.settings;
        public bool TestMode => testMode;
        /// <summary>Nothing was saved yet: the first start on this computer.</summary>
        public bool Fresh { get; private set; }

        public Save()
        {
            testMode = HasArg("-autotest");
            try { path = Path.Combine(Application.persistentDataPath, testMode ? TestFileName : FileName); }
            catch (Exception) { path = null; }
            Load();
        }

        static bool HasArg(string k)
        {
            try
            {
                string[] a = Environment.GetCommandLineArgs();
                for (int i = 0; i < a.Length; i++) if (string.Equals(a[i], k, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception) { }
            return false;
        }

        public void Load()
        {
            SaveData loaded = null;
            if (!testMode && !string.IsNullOrEmpty(path))
            {
                string json = null;
                try
                {
                    for (int k = 0; json == null && File.Exists(path); k++)
                    {
                        try { json = File.ReadAllText(path); }
                        catch (IOException) when (k < 6) { System.Threading.Thread.Sleep(50); }        // a virus scanner or a backup has it open
                    }
                    if (json != null) { }
                    else if (File.Exists(path + ".tmp")) json = File.ReadAllText(path + ".tmp");      // the game was ended in the middle of writing
                    loaded = Whole(json);
                    if (loaded == null)
                    {
                        // cut off or empty (the power went while it was written): the one before it, or the new one that was not yet in place
                        if (!string.IsNullOrEmpty(json)) try { File.WriteAllText(path + ".corrupt", json); } catch (Exception) { }
                        foreach (string other in new[] { path + ".bak", path + ".tmp" })
                        {
                            if (!File.Exists(other)) continue;
                            try { loaded = Whole(File.ReadAllText(other)); } catch (Exception) { }
                            if (loaded != null) { Debug.LogWarning("[Star] save data restored from " + Path.GetExtension(other)); break; }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[Star] save data unreadable, starting fresh: " + ex.Message);
                    loaded = null;
                    try
                    {
                        if (json == null) File.Copy(path, path + ".old", true);                       // never seen: keep it before it is written over
                        else if (json.Length > 0) File.WriteAllText(path + ".corrupt", json);
                    }
                    catch (Exception) { if (json == null) path = null; }                                // not even that: this time nothing is saved
                }
            }
            Fresh = loaded == null;
            data = loaded ?? new SaveData();
            Sanitize();
        }

        static SaveData Whole(string json)
        {
            if (string.IsNullOrEmpty(json) || json.TrimEnd().Length < 2 || json.TrimEnd()[json.TrimEnd().Length - 1] != '}') return null;
            try { return JsonUtility.FromJson<SaveData>(json); } catch (Exception) { return null; }
        }

        void Sanitize()
        {
            if (data.settings == null) data.settings = new Settings();
            Settings s = data.settings;
            if (s.rev < 2)
            {
                // written by version 1.0: what it did not know yet begins as the game was meant to be, whatever the reader made of the gaps
                s.rev = 2; s.bridgeView = true; s.firstPerson = false; s.frameCap = 60; s.sightSize = 0; s.sightColor = 0; s.manualAim = false;
            }
            s.sightSize = Mathf.Clamp(s.sightSize, 0, 2); s.sightColor = Mathf.Clamp(s.sightColor, 0, 4);
            s.master = Vol(s.master, 0.8f);
            s.music = Vol(s.music, 0.7f);
            s.sfx = Vol(s.sfx, 0.9f);
            s.quality = Mathf.Clamp(s.quality, 0, 2);
            if (s.frameCap != 0 && s.frameCap != 120) s.frameCap = 60;
            if (float.IsNaN(s.sensitivity) || float.IsInfinity(s.sensitivity)) s.sensitivity = 1f;
            s.sensitivity = Mathf.Clamp(s.sensitivity, 0.4f, 2f);

            data.unlocked = Mathf.Clamp(data.unlocked, 1, Tables.Missions);
            if (data.best == null || data.best.Length != Tables.Missions)
            {
                int[] b = new int[Tables.Missions];
                if (data.best != null) for (int i = 0; i < b.Length && i < data.best.Length; i++) b[i] = data.best[i];
                data.best = b;
            }
            for (int i = 0; i < data.best.Length; i++) data.best[i] = Mathf.Clamp(data.best[i], 0, 99999999);
            if (data.picks == null) data.picks = new List<string>();
            for (int i = data.picks.Count - 1; i >= 0; i--)
            {
                string id = data.picks[i];
                int idx = id != null ? Upgrades.IndexOf(id) : -1;
                if (idx < 0) { data.picks.RemoveAt(i); continue; }
                // drop stacks beyond the card's max
                int seen = 0;
                for (int j = 0; j <= i; j++) if (data.picks[j] == id) seen++;
                if (seen > Upgrades.All[idx].max) data.picks.RemoveAt(i);
            }
            data.victories = Mathf.Max(0, data.victories);
            data.defeats = Mathf.Max(0, data.defeats);
        }

        static float Vol(float v, float def)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return def;
            return Mathf.Clamp01(v);
        }

        public int Best(int mission) { return mission >= 0 && mission < data.best.Length ? data.best[mission] : 0; }

        /// <summary>Records a score; returns true if it is a new best.</summary>
        public bool RecordScore(int mission, int score)
        {
            if (mission < 0 || mission >= data.best.Length) return false;
            if (score <= data.best[mission]) return false;
            data.best[mission] = score;
            return true;
        }

        public void Unlock(int count) { data.unlocked = Mathf.Clamp(Mathf.Max(data.unlocked, count), 1, Tables.Missions); }

        public void AddPick(string id)
        {
            int idx = Upgrades.IndexOf(id);
            if (idx < 0) return;
            if (Upgrades.Count(data.picks, id) >= Upgrades.All[idx].max) return;
            data.picks.Add(id);
        }

        bool soon;
        public void SaveSoon() { soon = true; }
        public void Flush() { if (soon) SaveNow(); }

        public void SaveNow()
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Sanitize();
                string json = JsonUtility.ToJson(data, true);
                string tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    byte[] raw = new System.Text.UTF8Encoding(false).GetBytes(json);
                    fs.Write(raw, 0, raw.Length); fs.Flush(true);                       // on the disk before it takes the old one's place
                }
                soon = false;
                if (!File.Exists(path)) { File.Move(tmp, path); return; }
                try { File.Replace(tmp, path, path + ".bak"); }                      // in one step: there is always a whole file
                catch (Exception) { File.Delete(path); File.Move(tmp, path); }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Star] could not write save data: " + ex.Message);
            }
        }
    }
}
