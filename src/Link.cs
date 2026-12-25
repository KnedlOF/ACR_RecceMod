// ACR Recce - the connection to the part that runs inside the game: small text files in the "link" folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AcrRecce
{
    public class GameLink
    {
        readonly string _dir; string _beat = ""; DateTime _seen = DateTime.MinValue, _read = DateTime.MinValue; string _road = "0"; int _seq;
        public bool Recce, Driving; public int Id; public double LengthM;
        public Action<List<PathPoint>> Road = delegate { };
        public GameLink(string home) { _dir = Path.Combine(home, "link"); Directory.CreateDirectory(_dir); }

        static Dictionary<string, string> Read(string file)
        {
            try
            {
                using (var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    var all = r.ReadToEnd().Split('\n').Select(l => l.Trim('\r')).ToList(); if (!all.Contains("end")) return null; // still being written
                    var d = new Dictionary<string, string>(); foreach (var l in all) { int i = l.IndexOf(' '); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } return d;
                }
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        static double Num(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }

        /// <summary>Call often. Notices the game's news a few times a second; a game that stopped talking is gone.</summary>
        public void Poll()
        {
            if ((DateTime.Now - _read).TotalSeconds < 0.2) return; _read = DateTime.Now;
            var d = Read(Path.Combine(_dir, "game.txt")); string v;
            if (d != null && d.TryGetValue("beat", out v) && v != _beat)
            {
                bool first = _beat == ""; _beat = v; if (first) return; // could be left over from yesterday
                _seen = DateTime.Now; Recce = d.ContainsKey("session") && d["session"] == "recce"; Driving = d.ContainsKey("drive") && d["drive"] == "1";
                if (d.TryGetValue("aset", out v)) { PageClicks = (int)Num(v); d.TryGetValue("apick", out PagePick); }
                if (d.TryGetValue("id", out v)) Id = (int)Num(v); if (d.TryGetValue("length", out v)) LengthM = Num(v) * 1000;
                if (d.TryGetValue("stage", out v)) { int bar = v.LastIndexOf('|'); Stage = bar < 0 ? "" : v.Substring(0, bar); StageM = bar < 0 ? 0 : Num(v.Substring(bar + 1)) * 1000; }
                if (d.TryGetValue("nset", out v)) { // the file's name can hold spaces: it is the whole rest of the line
                    NotesClicks = (int)Num(v); d.TryGetValue("npick", out NotesPick); d.TryGetValue("nfor", out NotesFor); }
                if (d.TryGetValue("tset", out v)) TrafficClicks = (int)Num(v); if (d.TryGetValue("tpick", out v)) TrafficPick = (int)Num(v);
                if (d.TryGetValue("road", out v) && v != _road) { if (v == "0") { _road = v; Road(null); } else { var p = LoadRoad(Path.Combine(_dir, "road.txt")); if (p != null) { _road = v; Road(p); } } }
            }
            if ((DateTime.Now - _seen).TotalSeconds > 6) { Recce = Driving = false; if (_road != "0") { _road = "0"; Road(null); } }
        }
        public bool Connected { get { return (DateTime.Now - _seen).TotalSeconds <= 6; } }

        public static List<PathPoint> LoadRoad(string file)
        {
            try
            {
                var l = File.ReadAllLines(file); if (l.Length < 12 || l[l.Length - 1] != "end") return null;
                return l.Take(l.Length - 1).Select(x => x.Split(' ')).Select(a => new PathPoint { S = Num(a[0]), X = Num(a[1]), Y = Num(a[2]), Z = Num(a[3]) }).ToList();
            }
            catch (IOException) { return null; }
        }

        /// <summary>Changes each time traffic is switched on the game's own Recce page; TrafficPick is then what was picked.</summary>
        public int TrafficClicks = -1, TrafficPick; // -1: nothing heard from the game yet
        /// <summary>The stage picked in the game's menu, or the one being driven, in the game's words; and its metres.</summary>
        public string Stage = ""; public double StageM;
        /// <summary>Changes each time notes are picked in the game's menu; NotesPick is then the file, or "new".</summary>
        public int NotesClicks = -1; public string NotesPick = "", NotesFor = "";
        /// <summary>Changes each time something is clicked on the Pacenotes page of the main menu; PagePick is then "use|file", "game|file", "new|file" or "open|file".</summary>
        public int PageClicks = -1; public string PagePick = "";
        string _shelf = ""; int _shelfNo = Environment.TickCount & 0xFFFFFF;
        /// <summary>The stages and sets for the Pacenotes page. The number tells the game when to read them again.</summary>
        public int Shelf(string text)
        {
            if (text == _shelf) return _shelfNo; try { File.WriteAllText(Path.Combine(_dir, "library.txt"), text + "end\n", new UTF8Encoding(false)); _shelf = text; _shelfNo++; } catch (IOException) { } catch (UnauthorizedAccessException) { } return _shelfNo;
        }
        public string Dir { get { return _dir; } }
        public void Show(Dictionary<string, string> d)
        {
            var s = new StringBuilder("seq " + (++_seq) + "\n"); foreach (var p in d) s.Append(p.Key + " " + p.Value.Replace("\n", " ") + "\n"); s.Append("end\n");
            try { File.WriteAllText(Path.Combine(_dir, "hud.txt"), s.ToString()); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        // ---------------------------------------------------------------- the game's folder
        const string AppId = "3917090";
        public static string FindGame()
        {
            var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; if (steam == null) return null;
            var libs = new List<string> { steam }; var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf)) foreach (System.Text.RegularExpressions.Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            return libs.Select(l => Path.Combine(l, "steamapps", "common", "Assetto Corsa Rally", "acr", "Binaries", "Win64")).FirstOrDefault(p => File.Exists(Path.Combine(p, "acr.exe")));
        }
        static string _build;
        /// <summary>The number of the installed game version, from Steam's own list; "" when not known.</summary>
        public static string GameBuild()
        {
            if (_build != null) return _build; _build = ""; try { var g = FindGame(); if (g != null) { var f = Path.GetFullPath(Path.Combine(g, "..", "..", "..", "..", "..", "appmanifest_3917090.acf")); if (File.Exists(f)) _build = Regex.Match(File.ReadAllText(f), "\"buildid\"\\s+\"(\\d+)\"").Groups[1].Value; } } catch (IOException) { } return _build;
        }
        static string ModDir(string game) { return Path.Combine(game, "ue4ss", "Mods", "ACR Recce"); }
        const string OurLoader = "acrrecce-installed.txt";
        static string LuaOf(string home) { return new[] { Path.Combine(home, "game", "ACR Recce", "Scripts", "main.lua"), Path.Combine(home, "Scripts", "main.lua") }.FirstOrDefault(File.Exists); }
        /// <summary>Is Recce in the game, with the loader it needs? Then the game can be started from anywhere.</summary>
        public static bool InGame(string game) { return File.Exists(Path.Combine(game, "dwmapi.dll")) && File.Exists(Path.Combine(game, "ue4ss", "UE4SS.dll")) && File.Exists(Path.Combine(ModDir(game), "Scripts", "main.lua")) && File.Exists(Path.Combine(ModDir(game), "enabled.txt")); }
        /// <summary>The mod loader (UE4SS) comes with the app, in game\loader. It is only put in when there is none; one from ACR Launcher or your own stays as it is. Returns what went wrong, or "".</summary>
        public static string Loader(string game, string home)
        {
            bool dll = File.Exists(Path.Combine(game, "ue4ss", "UE4SS.dll")) || File.Exists(Path.Combine(game, "UE4SS.dll")), door = File.Exists(Path.Combine(game, "dwmapi.dll")); if (dll && door) return "";
            if (door) return "Another mod uses dwmapi.dll in the game's folder, so the mod loader (UE4SS) can't be put there. Install UE4SS yourself, or remove that mod."; var from = Path.Combine(home, "game", "loader"); var list = Path.Combine(from, "files.txt"); if (!File.Exists(list)) return "The mod loader is missing from ACR Recce. Unpack the whole zip again.";
            var made = new List<string>(); foreach (var l in File.ReadAllLines(list).Where(l => l.Contains("|")))
            {
                var a = l.Split('|'); var to = Path.Combine(game, a[1]); if (File.Exists(to)) continue; Directory.CreateDirectory(Path.GetDirectoryName(to)); using (var i = new System.IO.Compression.GZipStream(File.OpenRead(Path.Combine(from, a[0])), System.IO.Compression.CompressionMode.Decompress)) using (var o = File.Create(to)) i.CopyTo(o); made.Add(a[1]);
            }
            var txt = Path.Combine(game, "ue4ss", "Mods", "mods.txt"); if (!File.Exists(txt)) { File.WriteAllText(txt, ""); made.Add("ue4ss\\Mods\\mods.txt"); } File.WriteAllLines(Path.Combine(game, "ue4ss", OurLoader), made); return "";
        }
        /// <summary>Takes out Recce, and the loader too if it came from here and no other mod is there to need it.</summary>
        public static bool Unload(string game)
        {
            var mods = Path.Combine(game, "ue4ss", "Mods"); if (Directory.Exists(ModDir(game))) Directory.Delete(ModDir(game), true); var note = Path.Combine(game, "ue4ss", OurLoader); if (!File.Exists(note) || Directory.GetDirectories(mods).Any(d => !Path.GetFileName(d).Equals("shared", StringComparison.OrdinalIgnoreCase))) return false;
            foreach (var f in File.ReadAllLines(note).Concat(new[] { "ue4ss\\UE4SS.log", "ue4ss\\" + OurLoader })) File.Delete(Path.Combine(game, f));
            foreach (var d in new[] { Path.Combine(mods, "shared", "UEHelpers"), Path.Combine(mods, "shared"), mods, Path.Combine(game, "ue4ss") }) if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); return true;
        }
        /// <summary>The mod was called AcrRecce before. Two of them would both run in the game, so the old one goes, unless there are notes in it.</summary>
        public static bool Retire(string mods)
        {
            var old = Path.Combine(mods, "AcrRecce"); if (!Directory.Exists(old) || Directory.Exists(Path.Combine(old, "notebooks")) || !(File.Exists(Path.Combine(old, "Scripts", "main.lua")) || File.Exists(Path.Combine(old, "Scripts", "main.lua.old")))) return false;
            try { Directory.Delete(old, true); } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
            var txt = Path.Combine(mods, "mods.txt"); try { if (File.Exists(txt)) { var l = File.ReadAllLines(txt); var keep = l.Where(x => !System.Text.RegularExpressions.Regex.IsMatch(x, @"^\s*AcrRecce\s*:")).ToArray(); if (keep.Length != l.Length) File.WriteAllLines(txt, keep); } } catch (IOException) { } catch (UnauthorizedAccessException) { } return true;
        }
        /// <summary>True when the app itself sits in the game's mod folder, where ACR Launcher puts it.</summary>
        public static bool InMods(string home) { return Regex.IsMatch(home.Replace('/', '\\'), @"\\ue4ss\\Mods\\[^\\]+\\?$", RegexOptions.IgnoreCase); }
        /// <summary>Where the notes live. Next to the app, but never in the game's mod folder: deleting the mod there would delete them.
        /// An app installed by the launcher takes over the folder used before, else it makes one in the documents.</summary>
        public static string DataFor(string home, string docs)
        {
            if (!InMods(home)) return home; var mine = Path.Combine(docs, "ACR Recce"); var note = Path.Combine(mine, "folder.txt");
            foreach (var f in new[] { Path.Combine(home, "Scripts", "link.txt"), Path.Combine(home, "..", "AcrRecce", "Scripts", "link.txt"), note }) try
                { if (!File.Exists(f)) continue; var p = File.ReadAllText(f).Trim().Replace('/', '\\').TrimEnd('\\'); if (f != note) { if (!p.EndsWith("\\link", StringComparison.OrdinalIgnoreCase)) continue; p = p.Substring(0, p.Length - 5); } if (!Directory.Exists(Path.Combine(p, "notebooks")) || InMods(p)) continue; if (!string.Equals(p, mine, StringComparison.OrdinalIgnoreCase)) { Directory.CreateDirectory(mine); File.WriteAllText(note, p); } return p; }
                catch (IOException) { } catch (ArgumentException) { }
            Directory.CreateDirectory(mine); return mine;
        }

        /// <summary>Puts the in-game part in place and starts the game itself rather than through Steam: by a protected Steam, Windows
        /// makes it ignore the mod loader. Nothing else on the PC changes. Returns what went wrong, or "".</summary>
        public string StartGame(string home, string args = "")
        {
            var game = FindGame(); if (game == null) return "I can't find Assetto Corsa Rally in your Steam libraries.";
            if (Process.GetProcessesByName("acr").Length > 0) return "The game is already running. Close it first, then start it from here.";
            if (Process.GetProcessesByName("steam").Length == 0) return "Start Steam first. The game needs it running.";
            if (Starter.Held()) return "ACR Recce was opened by Steam, and Windows then keeps mods out of the game. Open ACR Recce.exe from its folder instead.";
            var from = LuaOf(home); if (from == null) return "A part of ACR Recce is missing. Install it again."; var bad = Loader(game, home); if (bad != "") return bad;
            var to = Path.Combine(ModDir(game), "Scripts"); Directory.CreateDirectory(to); Retire(Path.Combine(game, "ue4ss", "Mods"));
            if (!string.Equals(Path.GetFullPath(from), Path.GetFullPath(Path.Combine(to, "main.lua")), StringComparison.OrdinalIgnoreCase)) File.Copy(from, Path.Combine(to, "main.lua"), true); File.Delete(Path.Combine(ModDir(game), "enabled.txt.off")); File.WriteAllText(Path.Combine(to, "link.txt"), _dir.Replace('\\', '/') + "\n"); File.WriteAllText(Path.Combine(ModDir(game), "enabled.txt"), ""); Place(home);
            var i = new ProcessStartInfo(Path.Combine(game, "acr.exe")) { WorkingDirectory = game, UseShellExecute = false, Arguments = args };
            i.EnvironmentVariables["SteamAppId"] = AppId; i.EnvironmentVariables["SteamGameId"] = AppId; Process.Start(i); return "";
        }

        /// <summary>Tells the part inside the game where the app is, so the game can open it by itself.</summary>
        public static void Place(string home)
        {
            try { var game = FindGame(); if (game == null) return; var to = Path.Combine(ModDir(game), "Scripts"); var lua = Path.Combine(to, "main.lua"); var mine = LuaOf(home); if (mine != null && File.Exists(lua) && Process.GetProcessesByName("acr").Length == 0 && !File.ReadAllBytes(mine).SequenceEqual(File.ReadAllBytes(lua))) File.Copy(mine, lua, true); // a newer version of the app brings its own
                if (Directory.Exists(to)) File.WriteAllText(Path.Combine(to, "app.txt"), Path.Combine(home, "ACR Recce.exe") + "\n", Encoding.Default); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public static string RemoveFromGame()
        {
            var game = FindGame(); if (game == null || !Directory.Exists(ModDir(game))) return "It isn't in the game.";
            if (Process.GetProcessesByName("acr").Length > 0) return "Close the game first.";
            if (File.Exists(Path.Combine(ModDir(game), "ACR Recce.exe"))) return "This one was installed with ACR Launcher. Delete ACR Recce on its Mods page. Your notebooks stay where they are.";
            return (Unload(game) ? "Removed from the game, with the mod loader." : "Removed from the game.") + " Your notebooks are still here.";
        }
    }

    /// <summary>Lets the game started by ACR Launcher or Steam have its mods. Usually nothing is needed. But Steam can run
    /// with a protection that it hands on; then Steam starts "ACR Recce.exe --game (the game)" when the player has put that in the game's launch options. What such a Steam starts may only load Windows' own copy of a DLL, and so may everything started from it,
    /// so this one only asks an ACR Recce opened through Windows itself to start the game, and stays until the game is closed, for Steam to see.
    /// If anything goes wrong the game is started plainly: never a click on Play with no game.</summary>
    public static class Starter
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessMitigationPolicy(IntPtr h, int policy, out uint flags, IntPtr size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        /// <summary>Does Windows make this program, and what it starts, prefer its own DLLs?</summary>
        public static bool Held() { uint f; try { return GetProcessMitigationPolicy(GetCurrentProcess(), 10, out f, (IntPtr)4) && (f & 4) != 0; } catch (EntryPointNotFoundException) { return false; } }

        /// <summary>Is that so for the Steam that runs now? It depends on what opened Steam: started from some programs it takes their protection over, and hands it on to the game.</summary>
        public static bool SteamHeld()
        {
            foreach (var p in Process.GetProcessesByName("steam")) using (p) { uint f; try { if (GetProcessMitigationPolicy(p.Handle, 10, out f, (IntPtr)4) && (f & 4) != 0) return true; } catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } } return false;
        }

        public static string Quote(string a) { return a != "" && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? a : "\"" + a.Replace("\"", "\\\"") + (a.EndsWith("\\") ? "\\" : "") + "\""; }
        public static string Option(string app) { return "\"" + Path.Combine(app, "ACR Recce.exe") + "\" --game %command%"; }

        static string Wish(string dir) { return Path.Combine(dir, "start.txt"); }
        static string Answer(string dir) { return Path.Combine(dir, "started.txt"); }
        public static void Ask(string dir, string args) { Directory.CreateDirectory(dir); File.Delete(Answer(dir)); File.WriteAllText(Wish(dir) + ".tmp", args + "\n"); File.Delete(Wish(dir)); File.Move(Wish(dir) + ".tmp", Wish(dir)); }
        /// <summary>Was the game asked for in the last minute? Its arguments then, once; else null.</summary>
        public static string Asked(string dir)
        {
            var f = Wish(dir); try { if (!File.Exists(f)) return null; bool fresh = Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalSeconds) < 60; var t = File.ReadAllText(f).Trim(); File.Delete(f); return fresh ? t : null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        /// <summary>Small notes between two copies of the app, or from the game: "hide" - opened by the game, stay out of sight; "show" - the player opened it again.</summary>
        public static void Note(string dir, string what) { try { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, what + ".txt"), "1"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static bool Noted(string dir, string what)
        {
            var f = Path.Combine(dir, what + ".txt"); try { if (!File.Exists(f)) return false; bool fresh = Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalSeconds) < 30; File.Delete(f); return fresh; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        public static void Tell(string dir, string bad) { try { File.WriteAllText(Answer(dir), bad == "" ? "ok" : bad); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        static string Told(string dir) { try { return File.Exists(Answer(dir)) ? File.ReadAllText(Answer(dir)) : ""; } catch (IOException) { return ""; } }

        /// <summary>The whole job of "--game". open: starts ACR Recce through Windows. runs: is the game there? plain: starts the game without us. Returns what it did.</summary>
        public static string Run(string dir, string args, bool here, Action open, Func<bool> runs, Action plain, Action<int> wait, int patience = 40000)
        {
            if (runs()) { while (runs()) wait(1000); return "ran already"; }
            string did = "ours"; int t = 0;
            try { Ask(dir, args); if (!here) open(); while (!runs() && t < patience) { var told = Told(dir); if (told != "" && told != "ok") break; wait(250); t += 250; } } catch (Exception) { }
            if (!runs()) { Asked(dir); did = "plain"; plain(); for (t = 0; !runs() && t < 60000; t += 500) wait(500); }
            int gone = 0; while (gone < 3) { gone = runs() ? 0 : gone + 1; wait(1000); } return did;
        }
        public static void Main_(string app, string dir, string[] cmd)
        {
            var exe = cmd[0]; var args = string.Join(" ", cmd.Skip(1).Select(Quote)); System.Threading.Mutex m; bool here = System.Threading.Mutex.TryOpenExisting("AcrRecceApp", out m); if (m != null) m.Dispose();
            Action plain = () => { var i = new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(exe)) }; Process.Start(i); };
            Run(dir, args, here, () => Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.Combine(app, "ACR Recce.exe") + "\"") { UseShellExecute = false }), GameRuns, plain, System.Threading.Thread.Sleep);
        }
        public static bool GameRuns() { var p = Process.GetProcessesByName("acr"); foreach (var q in p) q.Dispose(); return p.Length > 0; }

        /// <summary>The launch options the player gave this game in Steam, "" when there are none. Only read, never changed: that's the player's own setting.</summary>
        public static string InSteam()
        {
            try
            {
                var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; if (steam == null || !Directory.Exists(Path.Combine(steam, "userdata"))) return "";
                foreach (var f in Directory.GetDirectories(Path.Combine(steam, "userdata")).Select(d => Path.Combine(d, "config", "localconfig.vdf")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc)) { var o = OptionIn(File.ReadAllText(f)); if (o != "") return o; }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } return "";
        }
        public static string OptionIn(string vdf)
        {
            foreach (System.Text.RegularExpressions.Match m in Regex.Matches(vdf, "\"3917090\"\\s*\\{"))
            {
                int depth = 1, i = m.Index + m.Length; while (i < vdf.Length && depth > 0) { char c = vdf[i]; if (c == '"') { int j = i + 1; while (j < vdf.Length && vdf[j] != '"') j += vdf[j] == '\\' ? 2 : 1; if (depth == 1 && vdf.Substring(i, Math.Min(vdf.Length, j + 1) - i) == "\"LaunchOptions\"") { var v = Regex.Match(vdf.Substring(j + 1), "^\\s*\"((?:[^\"\\\\]|\\\\.)*)\""); if (v.Success) return Regex.Replace(v.Groups[1].Value, @"\\(.)", "$1"); } i = j; } else if (c == '{') depth++; else if (c == '}') depth--; i++; }
            }
            return "";
        }
    }
}
