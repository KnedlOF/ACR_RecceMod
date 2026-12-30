// ACR Recce - the engine: follows the car, writes notes, takes spoken calls and buttons, reads notes back.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AcrRecce
{
    public enum Mode { Off, Recce, Check, Rally }
    public enum Act { Talk, Faster, Tighter, Caution, DontCut, Crest, Delete, Accept, Next, Restore, Zero, Metres, New }

    public interface ISpeaker { void Say(string text); void Stop(); }

    public class Settings
    {
        public bool AskedShortcut, AskedWith; public bool RoadView = true; // the driver's view under the map
        public double LeadSeconds = 4.5;
        public bool Suggest = true, WriteSuggestions = false, Measured = false, ReadBack = true, AlwaysListen = false, SpeechInput = true, Overlay = true, PageLeft = false, Shorthand = true, NumberFirst = false, TripAuto = true; // TripAuto: the trip meter starts again by itself after every corner you wrote. NumberFirst: how you said your last corner, for suggestions you accept
        public int Traffic = 1; // other cars on the stage in Recce: 0 none, 1 a few, 2 many, 3 a traffic jam
        public string Voice = ""; public int Rate = 3, Volume = 100;
        public int OverlayX = -1, OverlayY = 30;
        public Dictionary<string, string> Binds = new Dictionary<string, string>
        {
            { "Talk", "Key NumPad0" }, { "Faster", "Key NumPad8" }, { "Tighter", "Key NumPad2" }, { "Caution", "Key NumPad1" },
            { "DontCut", "Key NumPad3" }, { "Crest", "Key NumPad5" }, { "Delete", "Key Decimal" }, { "Accept", "Key NumPad7" }, { "Next", "Key NumPad9" }, { "Restore", "Key NumPad4" }, { "Zero", "Key NumPad6" }, { "Metres", "Key Add" }, { "New", "Key Multiply" }
        };
        public Dictionary<string, double> SteerGain = new Dictionary<string, double>(); // per car: road curvature at full lock
    }

    public class Engine
    {
        public Mode Mode { get; private set; }
        public Notebook Book { get; private set; }
        public double Pos { get; private set; }
        public Sample Last = new Sample();
        public string Message = "";
        public readonly Settings Set;
        public event Action Changed = delegate { };  // notes or notebook changed
        readonly ISpeaker _voice; readonly string _dir;

        readonly List<PathPoint> _start = new List<PathPoint>(); // first metres, before we know which notebook this is
        PathPoint _prev; double _spoken = -1, _nextScan, _nextRoad; string _track = "";
        double _saveAt; bool _dirty; List<StageFile> _stages;
        StageMatch _road; List<Corner> _ahead; double _roadS; // the stage's own road, when the launcher has read it
        readonly Dictionary<Note, double> _now = new Dictionary<Note, double>(); // written on this drive, and where the car was then
        double _lastAt = double.MinValue, _peak; // where the last call was said; how far we've been: behind it we are going back
        PathPoint _lastP; // where the car was when it was last followed
        Note _last; // the call written or changed last: "correct it to..." is about this one
        readonly HashSet<string> _kept = new HashSet<string>(); // notebooks already copied to the backup folder this time
        double _time; bool _justDeleted;
        const double DefaultGain = 0.12;

        public Engine(Settings set, ISpeaker voice, string dir) { Set = set; _voice = voice; _dir = dir; }

        public void SetMode(Mode m)
        {
            if (Mode == Mode.Recce && m != Mode.Recce) Finish();
            _voice.Stop(); Asking = null; Mode = m; Message = ""; _spoken = Pos - 1; _peak = Pos; _now.Clear();
            if (Book == null) _start.Clear();
        }

        // The stage's road straight from the game: its distances are the game's own odometer, so corners are known before you reach them.
        List<PathPoint> _gameRoad; List<Corner> _gameCorners; int _way; double _lastD = double.NaN;
        public void SetRoad(List<PathPoint> road) { _gameRoad = road; _gameCorners = null; _way = 0; _lastD = double.NaN; _corners(1); }
        void _corners(int way)
        {
            if (_gameRoad == null || way == _way) return; _way = way; double len = _gameRoad[_gameRoad.Count - 1].S;
            var p = way > 0 ? _gameRoad : _gameRoad.AsEnumerable().Reverse().Select(q => new PathPoint { X = q.X, Y = q.Y, Z = q.Z, S = len - q.S }).ToList();
            _gameCorners = Road.Corners(p.Select(q => new PathPoint { X = q.X, Z = q.Z, S = q.S }).ToList(), 0, 1, true);
        }
        List<PathPoint> _liesOn; Notebook _liesIn; int _lies;
        /// <summary>Does the open notebook run along the game's road (1), against it (-1), or isn't that known (0)?</summary>
        int Lies()
        {
            if (Book == null || _gameRoad == null || Book.Path.Count < 2) return 0; if (_liesOn == _gameRoad && _liesIn == Book && _lies != 0) return _lies;
            var a = Book.Path[0]; var b = Book.Path.FirstOrDefault(q => q.S - a.S >= 12); if (b == null) return 0; double off, at = Locate.Find(_gameRoad, a.X, a.Y, a.Z, 0, 1e9, out off); if (off > 12) return 0;
            _liesOn = _gameRoad; _liesIn = Book; return _lies = Locate.SameWay(_gameRoad, at, a, b) ? 1 : -1;
        }
        /// <summary>The open notebook is the one for the stage being driven now, not one left over from before.</summary>
        public bool OnThisRoad { get { return Book != null && _lastP != null && Mode != Mode.Off && (_gameRoad == null || Lies() != 0); } }
        void OnRoad(Sample s)
        {
            if (_gameRoad == null) return;
            if (double.IsNaN(_lastD) || Math.Abs(s.Distance - _lastD) > 60) _lastD = s.Distance; // first look, or put back at the start
            int lies = Lies(); if (lies != 0) { _corners(lies); _lastD = s.Distance; } // the notebook knows which way the stage goes; the car can also be reversing
            else if (Math.Abs(s.Distance - _lastD) > 4) { if (!s.Back) _corners(s.Distance > _lastD ? 1 : -1); _lastD = s.Distance; }
            _roadS = _way > 0 ? s.Distance : _gameRoad[_gameRoad.Count - 1].S - s.Distance;
            if (Book != null && !Book.HandSure) SetHand(1, true);
        }

        /// <summary>Opens a notebook picked by hand. The car's own stage takes over as soon as it drives.</summary>
        public void Open(Notebook nb) { Save(); Asking = null; Book = nb; if (GiveRoad(nb)) { _dirty = true; if (nb.Notes.Count > 0) Backup(); } Fresh = false; _lastP = null; Pos = 0; _spoken = -1; _prev = null; _start.Clear(); Changed(); }

        // ---------------------------------------------------------------- several notebooks for one stage
        /// <summary>Do these two follow the same road the same way?</summary>
        public static bool SameStage(Notebook a, Notebook b)
        {
            if (a.NoRoad || b.NoRoad) return a.File == b.File && a.File != null || SamePlace(a.Stage, b.Stage) && Long(a, b.StageM, 100);
            if (a.Track == "" || b.Track == "") return SamePlace(a.Stage, b.Stage) && Long(a, b.StageM, 100) || (a.Stage == "" || b.Stage == "") && a.Path.Count > 8 && b.Path.Count > 8 && Math.Abs(a.StageM - b.StageM) < 100 && Along(a, b) && Along(b, a); // one of them was never driven
            if (a.Track != b.Track) return false; if (a.StageM > 0 && b.StageM > 0 && Math.Abs(a.StageM - b.StageM) > 100 && !(SamePlace(a.Stage, b.Stage) && Scene.Route(a.Stage) > 0)) return false;
            if (a.Path.Count < 9 || b.Path.Count < 9) return a.File == b.File; return Along(a, b) || Along(b, a);
        }
        /// <summary>Do two names from the game's menu mean one stage? The country can be translated; where it starts and the stage's own name are not. Two directions of a circuit start in one place, so both count.</summary>
        public static bool SamePlace(string a, string b)
        {
            if (a == b) return a != ""; int i = a.LastIndexOf('@'), j = b.LastIndexOf('@'); if (i < 0 || j < 0) return a.Trim() == b.Trim() && a.Trim() != ""; if (a.Substring(i).Trim() != b.Substring(j).Trim()) return false;
            Func<string, string> own = t => { int k = t.IndexOf(" - "); return (k < 0 ? t : t.Substring(k + 3)).Trim(); }; return own(a.Substring(0, i)) == own(b.Substring(0, j));
        }
        /// <summary>Is this stage so long? For a stage the app knows its name is enough: the menu and the road don't always agree.</summary>
        static bool Long(Notebook b, double metres, double room) { return metres <= 0 || b.StageM <= 0 || Math.Abs(b.StageM - metres) < room || Scene.Route(b.Stage) > 0; }
        static bool Along(Notebook a, Notebook b)
        {
            double off; var p = a.Path[0]; double at = Locate.Find(b.Path, p.X, p.Y, p.Z, 0, 1e9, out off); return off < 25 && Locate.SameWay(b.Path, at, p, a.Path.FirstOrDefault(q => q.S - p.S >= 12) ?? a.Path[a.Path.Count - 1]);
        }
        /// <summary>The notebooks stage by stage, the stage used last first. Inside a stage they keep their order, and each has a name of its own.</summary>
        public static List<List<Notebook>> Stages(IEnumerable<Notebook> books)
        {
            var r = new List<List<Notebook>>(); foreach (var b in books) { var g = r.FirstOrDefault(q => q.Any(x => SameStage(x, b))); if (g == null) r.Add(new List<Notebook> { b }); else g.Add(b); }
            foreach (var g in r) foreach (var b in g.OrderBy(q => q.File).ToList()) if (b.Title != "" && g.Any(q => q != b && q.Title == b.Title && string.CompareOrdinal(q.File, b.File) < 0)) b.Title = ""; // two of the same name: one came back from the deleted ones
            foreach (var g in r) foreach (var b in g.Where(q => q.Title == "").OrderBy(q => q.File)) b.Title = FreeTitle(g);
            foreach (var g in r) g.Sort((x, y) => { int nx = Number(x.Title), ny = Number(y.Title); return nx != ny ? nx.CompareTo(ny) : string.CompareOrdinal(x.File, y.File); });
            return r.OrderByDescending(g => g.Max(b => b.LastUse)).ToList();
        }
        static int Number(string t) { int n; return t.StartsWith("Notes ") && int.TryParse(t.Substring(6), out n) ? n : 9999; }
        static string FreeTitle(List<Notebook> g) { for (int i = 1; ; i++) if (g.All(b => b.Title != "Notes " + i)) return "Notes " + i; }
        /// <summary>The one the next drive on this stage opens.</summary>
        public static Notebook Current(List<Notebook> stage) { return stage.OrderByDescending(b => b.LastUse).First(); }
        /// <summary>The notebooks for the stage the game's menu shows: by the menu's own name for it, or, before it was ever driven with this version, by its words and length.</summary>
        public static List<Notebook> InMenu(List<List<Notebook>> stages, string menu, double metres)
        {
            if (menu == "") return null;
            var known = stages.FirstOrDefault(g => g.Any(b => b.Stage == menu && Long(b, metres, 60))) ?? stages.FirstOrDefault(g => g.Any(b => SamePlace(b.Stage, menu) && metres > 0 && Long(b, metres, 60))); if (known != null) return known;
            var words = menu.ToLowerInvariant().Split(new[] { ' ', '-', '|', ',' }, StringSplitOptions.RemoveEmptyEntries);
            return stages.FirstOrDefault(g => g.All(b => b.Stage == "") && g.Any(b => metres > 0 && Math.Abs(b.StageM - metres) < 60 && b.Track.ToLowerInvariant().Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).All(words.Contains)));
        }
        List<Notebook> StageOf(Notebook b) { var all = Books(_dir); if (Book != null && Book.File != null) { all.RemoveAll(q => q.File == Book.File); all.Add(Book); } return Stages(all).FirstOrDefault(g => g.Any(q => q.File == b.File)) ?? new List<Notebook> { b }; }

        long Stamp(Notebook b) { return Math.Max(DateTime.UtcNow.Ticks, StageOf(b).Where(q => q.File != b.File).Select(q => q.LastUse + 1).DefaultIfEmpty(0).Max()); }
        /// <summary>From now on this stage is driven with these notes.</summary>
        public void Choose(string file)
        {
            var b = Book != null && Book.File == file ? Book : Notebook.Load(file); var t = StageOf(b).FirstOrDefault(q => q.File == file); b.Used = Stamp(b); if (t != null) b.Title = t.Title; b.Save(_dir); Changed();
        }
        /// <summary>One set of a stage is read by the game's own co-driver in its other modes, or none (file null). What Recce opens doesn't change.</summary>
        public void Everywhere(string file, List<Notebook> stage)
        {
            foreach (var q in stage.Where(q => q.File != null && q.Everywhere != (q.File == file)))
            {
                var b = Book != null && Book.File == q.File ? Book : Notebook.Load(q.File); if (b.Used == 0) b.Used = b.LastUse; if (b.Title == "") b.Title = q.Title; b.Everywhere = q.Everywhere = q.File == file; b.Save(_dir);
            }
            Changed();
        }
        /// <summary>A second notebook for the same stage: the same road, with the notes or without. It becomes the one to drive with. An empty one that is there already is used again.</summary>
        public Notebook Another(Notebook from, bool withNotes)
        {
            if (Book != null && _dirty) Save(); var g = StageOf(from); var me = g.FirstOrDefault(q => q.File == from.File); if (me != null && from.Title == "") { from.Title = me.Title; from.Save(_dir); }
            var empty = withNotes ? null : g.FirstOrDefault(q => q.Notes.Count == 0 && q.Deleted.Count == 0); if (empty != null) { Choose(empty.File); return Book != null && Book.File == empty.File ? Book : Notebook.Load(empty.File); }
            var n = new Notebook { Track = from.Track, Name = from.Name, Car = from.Car, Hand = from.Hand, HandSure = from.HandSure, Scanned = from.Scanned, NoRoad = from.NoRoad, Version = 2, StageM = from.StageM, Stage = from.Stage, Title = FreeTitle(g), Used = Stamp(from), Driven = withNotes ? from.Driven : 0 };
            n.Path.AddRange(from.Path.Select(p => new PathPoint { X = p.X, Y = p.Y, Z = p.Z, S = p.S, Steer = p.Steer, D = p.D })); n.Shapes.AddRange(Editor.Copy(from.Shapes)); if (withNotes) n.Notes.AddRange(Editor.Copy(from.Notes)); n.Save(_dir); return n;
        }

        /// <summary>Copies notes from a stage that shares its road. into is changed on disk, and in here when it is the open one. Returns how many came, and how many old ones made room.</summary>
        public int Bring(Notebook from, Notebook into, out int gone)
        {
            Save(); if (Book != null && Book.File == into.File) into = Book; GiveRoad(from); GiveRoad(into); if (into.Notes.Count > 0) Backup(into); int n = Share.Put(from, into, out gone); if (n == 0) return 0; if (into == Book) { Touch(); Save(); } else { into.Save(_dir); Changed(); } return n;
        }
        /// <summary>An empty notebook for a stage that was never driven, to be written by hand. stage: the game's own name for it, or any name.</summary>
        public Notebook ByHand(string stage, double metres)
        {
            Save(); var known = InMenu(Stages(Books(_dir)), stage, metres); if (known != null) return Another(Current(known), false);
            int at = stage.LastIndexOf('@'); var name = (at < 0 ? stage : stage.Substring(0, at)).Trim(); var n = new Notebook { Name = name, Stage = stage, StageM = metres, NoRoad = true, Driven = 0, Version = 2, Title = "Notes 1", Used = DateTime.UtcNow.Ticks }; GiveRoad(n); n.Save(_dir); return n;
        }
        /// <summary>The road from the game's files, so a stage has its map and its corners before it is ever driven, and a half driven one its other half. Notes stay where they are. False: nothing changed.</summary>
        public static bool GiveRoad(Notebook b)
        {
            var sc = Scene.For(b.Stage, b.StageM); if (sc == null) return false; double from = 0;
            if (b.NoRoad || b.Path.Count < 2) { b.Path = sc.Copy(); b.NoRoad = false; b.Hand = 1; b.HandSure = true; b.Shapes.Clear(); b.Scanned = 0; if (b.Driven < 0) b.Driven = 0; }
            else
            {
                if (!b.HandSure || b.Hand != 1 || b.Path.Count < 9) return false; var end = b.Path[b.Path.Count - 1]; double off, at = Locate.Find(sc.Path, end.X, end.Y, end.Z, 0, 1e9, out off); if (off > 6 || at > sc.Length - 12 || at < end.S - 60 || at > end.S + 60 || !Locate.SameWay(sc.Path, at, b.Path[b.Path.Count - 6], end)) return false;
                from = Math.Min(b.Scanned, end.S); if (b.Driven < 0) b.Driven = end.S; foreach (var q in sc.Copy().Where(q => q.S > at + 1.5)) { q.S += end.S - at; b.Path.Add(q); }
            }
            foreach (var c in Road.Corners(b.Path, from, 1, true)) { if (!b.Shapes.Any(q => q.S < c.End && q.End > c.S)) b.Shapes.Add(new Note { S = c.S, Len = c.End - c.S, Tokens = c.Tokens }); b.Scanned = c.End + 1; }
            return true;
        }

        /// <summary>The stage being driven, in the words of the game's menu; "" when not known.</summary>
        public string GameStage = "";
        /// <summary>How long the bar in the game says the stage is, 0 when not known.</summary>
        public double GameM;
        /// <summary>Can this notebook be for the stage being driven? Several stages can begin in one place, so the length decides; one that was never driven has no track name yet, and the game's road has to run through it.</summary>
        bool Mine(Notebook b, string track)
        {
            if (b.Path.Count < 9 || b.Track != "" && b.Track != track) return false; double r = Scene.Route(b.Stage); if (GameM > 0 && r > 0 && Math.Abs(r - GameM) > 90 && !SamePlace(b.Stage, GameStage)) return false; if (b.Track != "") return true;
            if (GameStage != "" && SamePlace(b.Stage, GameStage)) return true; if (_gameRoad == null) return false; for (int i = 1; i < 5; i++) { var p = b.Path[b.Path.Count * i / 5]; double off; Locate.Find(_gameRoad, p.X, p.Y, p.Z, 0, 1e9, out off); if (off > 12) return false; } return true;
        }
        /// <summary>The game's road from a to its end or for so many metres, the way b lies. Null when a isn't on it.</summary>
        List<PathPoint> RoadFrom(PathPoint a, PathPoint b, double metres)
        {
            if (_gameRoad == null || _gameRoad.Count < 12) return null; double off, at = Locate.Find(_gameRoad, a.X, a.Y, a.Z, 0, 1e9, out off); if (off > 12) return null;
            int way = Locate.SameWay(_gameRoad, at, a, b) ? 1 : -1; var road = way > 0 ? _gameRoad : _gameRoad.AsEnumerable().Reverse();
            return road.Where(q => (q.S - at) * way > 1.5 && (q.S - at) * way <= metres).Select(q => new PathPoint { X = q.X, Y = q.Y, Z = q.Z, S = (q.S - at) * way, D = q.S }).ToList();
        }
        /// <summary>The rest of the stage from the game's own road, so the whole of it is on the map from the first metres on.</summary>
        void Complete()
        {
            if (_gameRoad == null || Book.StageM <= 0 || Book.Path.Count < 6 || Book.Length > Book.StageM - 30) return; var p = Book.Path; var end = p[p.Count - 1]; double s0 = end.S;
            var more = RoadFrom(end, new PathPoint { X = 2 * end.X - p[p.Count - 6].X, Y = 2 * end.Y - p[p.Count - 6].Y, Z = 2 * end.Z - p[p.Count - 6].Z }, Book.StageM + 20 - s0); if (more == null || more.Count == 0) return;
            if (Book.Driven < 0) Book.Driven = s0; foreach (var q in more) { q.S += s0; p.Add(q); } Touch();
        }

        /// <summary>Forget the notebook, after it was deleted.</summary>
        public void Drop() { _dirty = false; Asking = null; Book = null; _lastP = null; Pos = 0; _prev = null; _start.Clear(); Changed(); }

        /// <summary>End of a recce: measure the corner we were still in.</summary>
        public void Finish()
        {
            if (Book == null) return;
            Scan(true);
            Save();
        }

        /// <summary>These notes were begun on this drive; false when they are older ones being changed.</summary>
        public bool Fresh { get; private set; }
        double _newAsked = -99;
        /// <summary>Begins a new notebook for this stage. The old one stays as it is. Asks for a second press.</summary>
        public string StartNew()
        {
            if (Book == null || Mode == Mode.Off || Mode == Mode.Rally) return ""; if (Fresh && Book.Notes.Count == 0) return "These are new notes already";
            if (Pos > 300) return "Restart the stage first, then start new notes"; int n = Book.Notes.Count;
            if (_time - _newAsked > 8) { _newAsked = _time; return "Start new notes? The " + n + " you have are kept. Press it again"; }
            _newAsked = -99; Finish(); var b = Another(Book, false); double at = Pos; _now.Clear(); _last = null; Trip = Total = 0; _tripFrom = null; Opened(b, at); return "New notes: " + b.Title + ". The old ones are kept";
        }
        /// <summary>Moves the open notebook to the "deleted" folder, from where it can come back.</summary>
        public void PutAway()
        {
            if (Book == null) return; if (_dirty) Save(); var f = Book.File; if (f != null && File.Exists(f)) { var d = Path.Combine(_dir, "deleted"); Directory.CreateDirectory(d); File.Move(f, Free(d, Path.GetFileNameWithoutExtension(f))); }
            Drop(); _now.Clear(); _last = null; Trip = Total = 0; _tripFrom = null;
        }
        public static string Free(string dir, string stem) { var f = Path.Combine(dir, stem + ".json"); for (int i = 2; File.Exists(f); i++) f = Path.Combine(dir, stem + " " + i + ".json"); return f; }

        public void Save() { if (Book != null && _dirty) { Book.Save(_dir); _dirty = false; } }
        public void Touch() { _dirty = true; Changed(); }

        static double Dist(PathPoint a, PathPoint b) { double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z; return Math.Sqrt(x * x + y * y + z * z); }

        // ---------------------------------------------------------------- following the car
        /// <summary>Call often (about 50 times a second). now: seconds on any steady clock.</summary>
        public void Tick(Sample s, double now)
        {
            Last = s; _time = now; if (Asking != null && now > Asking.Until) Asking = null;
            if (_dirty && now > _saveAt) { _saveAt = now + 10; Save(); }
            if (!s.Live) return;
            var p = new PathPoint { X = s.X, Y = s.Y, Z = s.Z, Steer = s.Steer, D = s.Distance };
            if (s.Track != _track && Mode != Mode.Off) { if (_track != "" || (Book != null && Book.Track != s.Track)) Detach(); _track = s.Track; }
            if (Mode == Mode.Off) { _prev = null; return; }
            OnRoad(s);

            if (_prev != null)
            {
                double step = Dist(p, _prev);
                if (step > 12 + s.SpeedKmh / 3.6 * 0.5) Jumped(p); /* restarted, or put back on the road */ else { step *= Way(_prev, p); Trip += step; Total = Math.Max(0, Total + step); }
            }
            else if (Book != null && Book.Track == s.Track && _lastP != null && Dist(p, _lastP) < 10) { } // back from a break in the same place: same notebook, same page
            else if (Book != null) Detach(); // recording or reading starts here: check it's the right notebook
            _prev = p;
            if (Book == null) { Attach(p, s); return; }
            Complete(); Follow(p); _lastP = p; AutoTrip(); foreach (var n in _now.Where(q => q.Value > Pos + 8 && q.Value < double.MaxValue).Select(q => q.Key).ToList()) _now[n] = double.MaxValue; // backed up in front of where these were said: they can be said again
            if (Mode == Mode.Recce) Write(now); else ReadAhead(s.SpeedKmh / 3.6);
        }

        // ---------------------------------------------------------------- the trip meter
        /// <summary>1 when the car moved on along the stage, -1 when it went back.</summary>
        int Way(PathPoint a, PathPoint b)
        {
            if (Book == null || Book.Path.Count < 2) return Last.Back ? -1 : 1; var p = Book.Path; int i = Math.Max(0, Math.Min(p.Count - 2, Scene.Index(p, Pos))); var u = p[i]; var v = p[i + 1];
            return (v.X - u.X) * (b.X - a.X) + (v.Y - u.Y) * (b.Y - a.Y) + (v.Z - u.Z) * (b.Z - a.Z) < 0 ? -1 : 1;
        }
        /// <summary>Metres since it was last set to zero, and since the start of the drive, along the stage: going back counts down, below zero when you back up past the place it was zeroed.</summary>
        public double Trip { get; private set; }
        public double Total { get; private set; }
        Note _tripFrom; // the corner the trip is counted from
        Note Passed() { return Book.Notes.LastOrDefault(n => n.IsTurn && n.End <= Pos); }
        void AutoTrip()
        {
            if (!Set.TripAuto || Mode == Mode.Rally) return; var n = Passed(); if (n == null || n == _tripFrom || _tripFrom != null && n.S <= _tripFrom.S && Book.Notes.Contains(_tripFrom)) return; // backing up past a corner doesn't start it again
            _tripFrom = n; if (Pos - n.End < 400) Trip = Pos - n.End; // also right when you call the corner after driving it
        }
        string Zero() { Trip = 0; _tripFrom = Book.Notes.LastOrDefault(n => n.IsTurn && n.S <= Pos + 5); return "Trip 0"; }
        /// <summary>Writes the trip's metres behind the corner they are counted from.</summary>
        string Metres()
        {
            var n = Trip >= 0 && _tripFrom != null && Book.Notes.Contains(_tripFrom) ? _tripFrom : Passed(); if (n == null) return "No corner before this to write a distance to"; double m = Math.Abs(Trip); // measured backwards: it belongs to the corner you backed up to
            if (m < 30) return "Say \"into\": it's only " + (int)m + " m";
            n.Tokens.RemoveAll(t => Words.IsDistance(t) || t == "LongStraight"); n.Tokens.Add(m > 450 ? "LongStraight" : "Dist" + Words.Distances.OrderBy(d => Math.Abs(d - m)).First());
            n.Spoken = true; Mark(n, Pos); if (Set.ReadBack) { _voice.Stop(); _voice.Say(Words.Say(n)); } Touch(); return Words.Show(n) + "   (trip " + (int)m + " m)";
        }

        void Detach()
        {
            if (Mode == Mode.Recce) Finish(); else Save();
            Book = null; Asking = null; _last = null; _now.Clear(); Trip = Total = 0; _tripFrom = null; _road = null; _ahead = null; _start.Clear(); _voice.Stop(); Pos = 0; Changed();
        }

        void Jumped(PathPoint p)
        {
            if (Book == null) { _start.Clear(); return; }
            double off, at = Locate.Find(Book.Path, p.X, p.Y, p.Z, 0, 1e9, out off);
            // put back on the road a little further than we'd been: keep going in the same notebook
            if (off > 25 && Mode == Mode.Recce && Dist(p, Book.Path[Book.Path.Count - 1]) < 300) return;
            Detach();
        }

        void Attach(PathPoint p, Sample s)
        {
            if (s.Back) { _start.Clear(); return; } // the first metres tell which way the stage goes
            if (_start.Count > 0 && Dist(p, _start[_start.Count - 1]) < 1.9) return;
            p.S = _start.Count == 0 ? 0 : _start[_start.Count - 1].S + Dist(p, _start[_start.Count - 1]);
            _start.Add(p);
            // written by hand before the stage was ever driven: it gets its road now
            var hand = GameStage == "" ? null : Books(_dir).Where(b => b.NoRoad && SamePlace(b.Stage, GameStage)).OrderByDescending(b => b.LastUse).FirstOrDefault();
            // of the notebooks that follow this road the one picked, or used, last
            double o;
            if (_start.Count == 1)
            {
                // standing where a notebook starts: open it at once, so the page is never empty after a restart
                var here = Books(_dir).Where(b => Mine(b, s.Track)).Select(b => new { b, at = Locate.Find(b.Path, p.X, p.Y, p.Z, 0, 40, out o), off = o }).Where(b => b.off < 8 && b.at < 30).OrderByDescending(b => b.b.LastUse).FirstOrDefault();
                if (here != null && (hand == null || here.b.LastUse > hand.LastUse)) { Opened(here.b, here.at); return; }
            }
            if (p.S < 12) { Message = "Drive off when you're ready"; return; }

            Notebook found = null; double best = 25, at = 0; var books = Books(_dir).Where(b => Mine(b, s.Track)).OrderByDescending(b => b.LastUse).ToList();
            foreach (var nb in books)
            {
                double off, q = Locate.Find(nb.Path, p.X, p.Y, p.Z, 0, 1e9, out off);
                if (off < best - (found == null ? 0 : 3) && Locate.SameWay(nb.Path, q, _start[0], p) && (found == null || !SameStage(found, nb))) { best = off; found = nb; at = q; }
            }
            if (hand != null && _gameRoad != null && (found == null || hand.LastUse > found.LastUse))
            {
                var road = RoadFrom(_start[0], p, hand.StageM + 20); if (road != null && road.Count > 8)
                {
                    road.Insert(0, new PathPoint { X = _start[0].X, Y = _start[0].Y, Z = _start[0].Z, D = _start[0].D }); hand.Path = road; hand.NoRoad = false; hand.Track = s.Track; hand.Car = s.Car; Opened(hand, p.S); SetHand(1, true); return;
                }
            }
            // the picked one may stop before this place while another goes on: never write into the other one unasked
            if (found != null) { var pick = books.First(b => b == found || SameStage(b, found)); if (pick != found) { Message = "Your notes stop before here. Restart the stage"; _start.RemoveAt(0); foreach (var q in _start) q.S -= _start[0].S; return; } }
            if (found != null) Opened(found, at);
            else if (Mode == Mode.Recce)
            {
                Book = new Notebook { Track = s.Track, Name = s.Track, Car = s.Car, Version = 2 }; Book.Path.AddRange(_start); Fresh = true; Book.Used = DateTime.UtcNow.Ticks;
                Pos = p.S; _spoken = -1; _nextRoad = 130; _nextScan = 0; Message = ""; _dirty = true; Save(); Changed();
            }
            else { Message = "No notes for this stage yet: do a recce first"; _start.RemoveAt(0); foreach (var q in _start) q.S -= _start[0].S; }
        }

        void Opened(Notebook nb, double at)
        {
            if (nb.Track == "") { nb.Track = _track; } if (nb.Car == "") nb.Car = Last == null ? "" : Last.Car;
            Book = nb; Fresh = nb.Notes.Count == 0; Pos = _peak = at; _lastAt = double.MinValue; nb.Used = Math.Max(nb.Used, DateTime.UtcNow.Ticks); _dirty = true; _spoken = at - 1; _nextScan = 0; _nextRoad = 130; Message = "";
            if (nb.File != null && nb.Notes.Count > 0 && _kept.Add(nb.File)) Backup(); // yesterday's notes stay safe whatever today's drive does to them
            Changed();
        }

        /// <summary>A copy of the notebook as it is on disk. The last twenty are kept.</summary>
        public void Backup(Notebook of = null)
        {
            var nb = of ?? Book; if (nb == null || nb.File == null || !File.Exists(nb.File)) return;
            try
            {
                var d = Path.Combine(_dir, "backup"); Directory.CreateDirectory(d); var name = Path.GetFileNameWithoutExtension(nb.File);
                File.Copy(nb.File, Path.Combine(d, name + " " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".json"), true);
                foreach (var old in new DirectoryInfo(d).GetFiles(name + " 20*.json").OrderByDescending(q => q.Name).Skip(20)) old.Delete();
            }
            catch (IOException) { }
        }

        public static List<Notebook> Books(string dir)
        {
            var r = new List<Notebook>(); if (!Directory.Exists(dir)) return r;
            foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(f => f)) try { r.Add(Notebook.Load(f)); } catch (Exception) { }
            return r;
        }

        void Follow(PathPoint p)
        {
            var path = Book.Path; double off, at = Locate.Find(path, p.X, p.Y, p.Z, Pos - 15, Pos + 30, out off);
            if (off > 15) { double o2, a2 = Locate.Find(path, p.X, p.Y, p.Z, Pos - 60, Pos + 150, out o2); if (o2 < off) { off = o2; at = a2; } }
            var end = path[path.Count - 1];
            if (Mode == Mode.Recce && (at >= end.S - 0.01 || (off > 25 && Dist(p, end) < 300 && Pos > end.S - 60)))
            {
                double d = Dist(p, end); var b = path[path.Count - 2];
                bool ahead = (end.X - b.X) * (p.X - end.X) + (end.Y - b.Y) * (p.Y - end.Y) + (end.Z - b.Z) * (p.Z - end.Z) > 0;
                if (d >= 2 && ahead) { p.S = end.S + d; path.Add(p); Pos = p.S; if (Book.Driven >= 0) Book.Driven = Pos; _dirty = true; }
                else Pos = end.S;
                return;
            }
            if (off < 40 && at >= 0) Pos = at;
            if (Mode == Mode.Recce && Book.Driven >= 0 && Pos > Book.Driven)
            {
                double was = Book.Driven; Book.Driven = Pos; _dirty = true;
                if (Set.WriteSuggestions) foreach (var c in Book.Shapes.Where(q => q.End > was && q.End <= Pos).ToList()) Suggested(c);
            }
        }
        /// <summary>Writes a measured corner by itself, when that is switched on and you said nothing for it.</summary>
        void Suggested(Note c)
        {
            if (Book.Notes.Any(q => q.IsTurn && q.S < c.End && q.End > c.S)) return;
            Book.Notes.Add(new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens), Placed = true, NumberFirst = Set.NumberFirst }); Book.Sort(); if (Set.ReadBack) _voice.Say(Words.Say(c.Tokens)); Touch();
        }

        // ---------------------------------------------------------------- writing notes
        void Write(double now)
        {
            if (now < _nextScan) return; _nextScan = now + 0.25;
            if (_gameRoad == null && _road == null && Book.Length > _nextRoad)
            {
                _nextRoad = Book.Length + 700; if (_stages == null) _stages = Launcher.Stages();
                _road = Launcher.Find(Book, _stages).FirstOrDefault();
                if (_road != null) { SetHand(_road.Hand, true); _ahead = Launcher.Ahead(_road.Stage); _roadS = -1; }
            }
            if (_gameRoad == null && _road != null)
            {
                var u = _road.Map(new PathPoint { X = Last.X, Y = Last.Y, Z = Last.Z }); double off;
                _roadS = Launcher.Project(_road.Stage.Road, u[0], u[1], _roadS < 0 ? 0 : _roadS, _roadS < 0 ? 1e9 : 200, out off); if (off > 40) _roadS = -1;
            }
            Scan(false);
        }

        public void SetHand(int hand, bool sure)
        {
            if (Book == null) return;
            if (Book.Hand != 0 && Book.Hand != hand) Book.FlipSides();
            Book.Hand = hand; Book.HandSure |= sure; Touch();
        }

        void Scan(bool finished)
        {
            if (Book == null || Book.Length <= Book.Scanned) return;
            if (!Book.HandSure)
            {
                // until the road itself tells: turning the wheel right bends the path right
                var k = Road.Curvature(Book.Path, Road.UpAxis(Book.Path)); double sum = 0;
                for (int i = 0; i < k.Length; i++) sum += k[i] * Book.Path[i].Steer;
                int hand = Math.Abs(sum) < 1e-4 ? (Book.Hand == 0 ? 1 : Book.Hand) : Math.Sign(sum);
                if (hand != Book.Hand) SetHand(hand, false);
            }
            foreach (var c in Road.Corners(Book.Path, Book.Scanned, Book.Hand, finished))
            {
                Book.Scanned = c.End + 1;
                Learn(c);
                var shape = new Note { S = c.S, Len = c.End - c.S, Tokens = c.Tokens }; Book.Shapes.Add(shape);
                // your call stays word for word; the drive only says exactly where the corner is
                var n = Book.Notes.FirstOrDefault(q => q.Spoken && !q.Placed && q.Dir == c.Dir && q.S > c.S - 150 && q.S < c.End + 40);
                if (n != null) { n.S = c.S; n.Len = shape.Len; n.Placed = true; Book.Sort(); }
                else if (Set.WriteSuggestions && (Book.Driven < 0 || c.End <= Book.Driven) && !Book.Notes.Any(q => q.IsTurn && q.S < c.End && q.End > c.S))
                { Book.Notes.Add(new Note { S = c.S, Len = shape.Len, Tokens = new List<string>(c.Tokens), Placed = true, NumberFirst = Set.NumberFirst }); Book.Sort(); if (!finished && Set.ReadBack) _voice.Say(Words.Say(c.Tokens)); }
                Touch();
            }
        }

        static int Side(List<string> t) { var i = t.FindIndex(Words.IsTurn); return i < 0 ? 0 : t[i].StartsWith("Left") ? -1 : 1; }

        // how fast a corner is: 0 hairpin, 1 to 6, 7 flat; 4 when the word says nothing about it
        static double Speed(List<string> t)
        {
            var w = t.FirstOrDefault(Words.IsTurn); if (w == null) return 4; w = w.Replace("Left", "").Replace("Right", ""); int n;
            return int.TryParse(w, out n) ? n : w.StartsWith("HP") ? 0 : w.StartsWith("Sq") ? 1 : w.StartsWith("Fl") ? 7 : 4;
        }

        static void AddWord(Note n, string t)
        {
            if (n.Tokens.Contains(t)) return;
            if (t == "Caution") n.Tokens.Insert(0, t); else n.Tokens.Add(t);
        }

        /// <summary>The corner a button or a spoken detail is about.</summary>
        public Note Target()
        {
            if (Book == null) return null;
            if (Mode == Mode.Recce) return Book.Notes.LastOrDefault(n => n.IsTurn && n.S <= Pos + 150);
            return Book.Notes.FirstOrDefault(n => n.IsTurn && n.End + 25 >= Pos);
        }

        /// <summary>A call was spoken. at: where the car was when talking began. Returns what was understood.</summary>
        public string Hear(string text, double at)
        {
            if (Book == null || Mode == Mode.Off || Mode == Mode.Rally) return "";
            var said = new List<string>();
            if (Asking != null)
            {
                var a = Words.Answer(text); if (a == "yes") return Confirm(); if (a == "no") return Keep(); if (a == "up" || a == "down") return Move(a == "up" ? -1 : 1);
                if (a != "") { var l = AskList(); int k = int.Parse(a) - 1; if (k >= l.Count) return "There is no number " + a; Asking.Pick = l[k]; Asking.Many = 1; return Confirm(); }
                // naming one that is on the page only points at it: it could also be your next corner
                var o = Words.Orders(text); if (o.Count == 1 && !o[0].Fix && o[0].Tokens.Any(Words.IsTurn)) { var hit = AskList().LastOrDefault(n => o[0].Tokens.All(n.Tokens.Contains)); if (hit != null) { Asking.Pick = hit; Asking.Many = 1; Asking.Until = _time + 15; return ""; } }
                if (o.Count == 0) return ""; Asking = null;
            }
            foreach (var o in Words.Orders(text))
            {
                string r;
                if (o.Back) r = o.Undo && !_justDeleted ? AskDelete(null) : Restore(null);
                else if (o.Drop) r = AskDelete(o.Tokens, Math.Max(1, o.Many));
                else if (o.Zero || o.Metres) r = Do(o.Zero ? Act.Zero : Act.Metres);
                else if (o.Step != 0) r = Do(o.Step > 0 ? Act.Faster : Act.Tighter);
                else { if (o.First.Count > 0) Set.NumberFirst = o.First[o.First.Count - 1]; _justDeleted = false; r = o.Fix ? Correct(o, at) : Write(o.Tokens, o.First, at); }
                if (r != "") said.Add(r);
            }
            return string.Join(", ", said);
        }

        // ---------------------------------------------------------------- deleting: always asks first, and can be taken back
        public class Question { public Note Pick; public int Many = 1; public double Until; }
        /// <summary>The notes that go when you say yes: the one picked, and those right before it.</summary>
        public List<Note> Doomed() { if (Asking == null || Book == null) return new List<Note>(); int i = Book.Notes.IndexOf(Asking.Pick); return i < 0 ? new List<Note>() : Book.Notes.Skip(Math.Max(0, i - Asking.Many + 1)).Take(Math.Min(i + 1, Asking.Many)).ToList(); }
        /// <summary>Set while the page asks "delete this one?".</summary>
        public Question Asking { get; private set; }

        /// <summary>The lines to choose from: up to seven notes around the one picked.</summary>
        public List<Note> AskList()
        {
            if (Asking == null || Book == null) return new List<Note>(); int i = Book.Notes.IndexOf(Asking.Pick);
            return Book.Notes.Skip(Math.Max(0, Math.Min(Math.Min(i - 4, i - Asking.Many + 1), Book.Notes.Count - 7))).Take(7).ToList();
        }
        string AskDelete(List<string> named, int many = 1)
        {
            Note n; if (many > 7) return "No more than 7 at once";
            if (named != null && named.Count > 0) { n = Book.Notes.Where(q => named.All(q.Tokens.Contains)).OrderBy(q => Math.Abs(q.S - Pos)).FirstOrDefault(); if (n == null) return "No " + Words.Say(named) + " in the notebook"; }
            else n = _last != null && Book.Notes.Contains(_last) ? _last : (Mode == Mode.Recce ? Book.Notes.LastOrDefault(q => q.S <= Pos + 150) : Target()) ?? Book.Notes.LastOrDefault();
            if (n == null) return "Nothing to delete"; many = Math.Max(1, Math.Min(many, Book.Notes.IndexOf(n) + 1)); Asking = new Question { Pick = n, Many = many, Until = _time + 15 };
            if (Set.ReadBack) { _voice.Stop(); _voice.Say(many > 1 ? "delete " + many + " notes?" : "delete " + Words.Say(n) + "?"); } return "";
        }
        string Move(int by) { int i = Book.Notes.IndexOf(Asking.Pick) + by; if (i >= Asking.Many - 1 && i < Book.Notes.Count) Asking.Pick = Book.Notes[i]; Asking.Until = _time + 15; return ""; }
        string Keep() { Asking = null; return "Kept, nothing deleted"; }
        string Confirm()
        {
            var l = Doomed(); Asking = null; if (l.Count == 0) return "Nothing to delete"; int batch = l.Count == 1 ? 0 : 1 + Book.Deleted.Select(q => q.Batch).DefaultIfEmpty(0).Max(); foreach (var n in l) { n.Batch = batch; Remove(n); }
            if (Set.ReadBack) _voice.Say("deleted"); return l.Count == 1 ? "Deleted: " + Words.Show(l[0]) : "Deleted " + l.Count + " notes";
        }

        /// <summary>Takes a note out. It stays in the notebook's list of deleted ones.</summary>
        public void Remove(Note n)
        {
            if (Book == null || !Book.Notes.Remove(n)) return; n.Gone = DateTime.Now.ToString("yyyy-MM-dd HH:mm"); Book.Deleted.Add(n); if (Book.Deleted.Count > 300) Book.Deleted.RemoveAt(0);
            if (_last == n) _last = null; _justDeleted = true; Touch(); Save();
        }
        /// <summary>Puts a deleted note back where it was: the last one when none is named.</summary>
        public string Restore(Note n)
        {
            if (Book == null) return ""; Asking = null;
            if (n == null && Book.Deleted.Count > 0 && Book.Deleted[Book.Deleted.Count - 1].Batch > 0) // gone together, back together
            {
                int batch = Book.Deleted[Book.Deleted.Count - 1].Batch; var l = Book.Deleted.Where(q => q.Batch == batch).ToList(); foreach (var q in l) { Book.Deleted.Remove(q); q.Gone = null; q.Batch = 0; Book.Notes.Add(q); Mark(q, Pos); }
                Book.Sort(); _justDeleted = Book.Deleted.Count > 0 && _justDeleted; Touch(); Save(); return "Back: " + l.Count + " notes";
            }
            if (n == null) n = Book.Deleted.LastOrDefault(); if (n == null || !Book.Deleted.Remove(n)) return "Nothing to bring back";
            n.Gone = null; n.Batch = 0; Book.Notes.Add(n); Book.Sort(); Mark(n, Pos); _justDeleted = Book.Deleted.Count > 0 && _justDeleted; if (Set.ReadBack && Mode != Mode.Off) _voice.Say(Words.Say(n)); Touch(); Save(); return "Back: " + Words.Show(n);
        }

        void Mark(Note n, double at) { _now[n] = at; _last = n; _lastAt = at; }
        /// <summary>Said while going on from the last call, not after backing up: then it comes after it on the page too.</summary>
        bool GoingOn(double at) { return _last != null && Mode == Mode.Recce && Book.Notes.Contains(_last) && _now.ContainsKey(_last) && at >= _lastAt - 8 && _last.S < at + 160; }
        /// <summary>May a call replace this note? One from an earlier drive, or one you have backed up in front of.</summary>
        bool Open_(Note n, double at) { double was; return !_now.TryGetValue(n, out was) || at < was - 8; }
        static bool Over(Note n, double s, double end) { return Math.Abs(n.S - s) < 8 || n.S < end - 2 && n.End > s + 2; }

        Note At(double at) { return Mode == Mode.Recce ? Book.Notes.LastOrDefault(n => n.S <= at + 150) : Target(); }

        /// <summary>"Correct it to left three", "make it four", "correct it to right", "make it long".</summary>
        string Correct(Words.Order o, double at)
        {
            var n = _last != null && Book.Notes.Contains(_last) ? _last : At(at); if (n == null) return o.Tokens.Any(Words.IsTurn) ? Write(o.Tokens, o.First, at) : "";
            int turns = o.Tokens.Count(Words.IsTurn), was = n.Dir; List<string> more = null;
            if (turns > 1) { int second = o.Tokens.FindIndex(o.Tokens.FindIndex(Words.IsTurn) + 1, Words.IsTurn); if (second > 0 && (o.Tokens[second - 1] == "Into" || o.Tokens[second - 1] == "And")) second--; more = o.Tokens.Skip(second).ToList(); o.Tokens = o.Tokens.Take(second).ToList(); }
            if (turns > 0) { n.Tokens = o.Tokens; n.NumberFirst = o.First.FirstOrDefault(); }
            else if (o.Grade > 0 || o.Side != 0)
            {
                if (!n.IsTurn) return "Say left or right too";
                var t = n.Tokens[n.TurnIndex]; n.Tokens[n.TurnIndex] = o.Side != 0 ? (o.Side == was ? t : Words.Mirror(t)) : (was < 0 ? "Left" : "Right") + o.Grade;
                foreach (var d in o.Tokens) AddWord(n, d);
            }
            else if (n.IsTurn && o.Tokens.All(t => Words.IsDetail(t) || Words.IsDistance(t))) { if (o.Tokens.Any(Words.IsDistance)) n.Tokens.RemoveAll(Words.IsDistance); foreach (var d in o.Tokens) AddWord(n, d); }
            else n.Tokens = o.Tokens;
            if (n.Dir != was && n.Dir != 0) { var c = Coming(n.Dir, n.S - 20, n.Tokens, n); if (c != null) { n.S = c.S + Pos - _roadS; n.Len = c.End - c.S; n.Placed = true; } } // the other side is another bend
            n.Spoken = true; Mark(n, at); Book.Sort(); if (Set.ReadBack) _voice.Say(Words.Say(n)); Touch();
            var r = "Corrected: " + Words.Show(n); if (more != null) r += ", " + Write(more, o.First.Skip(1).ToList(), n.End + 26); return r;
        }

        /// <summary>The corner on the game's own road that a call can mean and that has no note yet.</summary>
        Corner Coming(int side, double from, List<string> g, Note not, double after = double.MinValue)
        {
            if (_gameCorners == null) return null; double ds = Pos - _roadS;
            return _gameCorners.Where(q => q.Dir == side && q.End + ds >= from - 25 && q.S + ds <= from + 150 && q.S + ds > after && !Book.Notes.Any(n => n != not && n.IsTurn && Math.Abs(n.S - q.S - ds) < 8))
                // two could be meant, the one you're leaving and the next: the one that looks most like your call, then the nearest
                .OrderBy(q => 25 * Math.Abs(Speed(q.Tokens) - Speed(g)) + 2 * Math.Max(0, from - q.End - ds) + 0.3 * Math.Max(0, q.S + ds - from)).FirstOrDefault();
        }

        /// <summary>One breath can hold several corners: "left four into right three".</summary>
        internal static List<List<string>> Groups(List<string> tok)
        {
            var groups = new List<List<string>>(); var cur = new List<string>();
            foreach (var t in tok)
            {
                bool split = t == "Into" || t == "And";
                if ((split || Words.IsTurn(t)) && cur.Any(Words.IsTurn)) { groups.Add(cur); cur = new List<string>(); }
                cur.Add(t);
            }
            if (cur.Count > 0) groups.Add(cur); return groups;
        }
        string Write(List<string> tok, List<bool> first, double at)
        {
            var groups = Groups(tok);
            double from = at; int corner = 0;
            foreach (var g in groups)
            {
                if (g.All(t => t == "Into" || t == "And")) continue;
                int side = Side(g); bool on = GoingOn(at);
                if (side == 0 && g.All(t => Words.IsDetail(t) || Words.IsDistance(t)))
                {
                    // "don't cut" or "one hundred" straight after a corner belongs to it; after backing up, to the corner you stand at
                    var last = Mode != Mode.Recce ? Target() : on ? (_last.IsTurn ? _last : Target()) : _now.Count == 0 ? Target() : Book.Notes.FirstOrDefault(n => n.IsTurn && n.End + 35 > at && n.S < at + 60) ?? Target();
                    if (last != null && (Mode != Mode.Recce || at < last.End + 35)) { foreach (var t in g) AddWord(last, t); Mark(last, at); continue; }
                }
                if (side == 0)
                {
                    double s = at + 5; if (on && s <= _last.S) s = _last.IsTurn ? _last.End + 1 : _last.S + 1; // the page keeps the order you say things in
                    var same = Mode != Mode.Recce ? null : Book.Notes.Where(n => !n.IsTurn && n.Tokens[0] == g[0] && Math.Abs(n.S - s) < 40 && Open_(n, at)).OrderBy(n => Math.Abs(n.S - s)).FirstOrDefault(); // said again: not twice
                    if (same != null) { same.S = s; same.Tokens = g; same.Spoken = same.Placed = true; Mark(same, at); } else { var n = new Note { S = s, Len = 10, Tokens = g, Spoken = true, Placed = true }; Book.Notes.Add(n); Mark(n, at); }
                    Book.Sort(); continue;
                }
                // A call is the next corner on that side: a new one, or one with a note from an earlier drive, or from before you backed up.
                double after = !on ? double.MinValue : _last.IsTurn ? _last.S + 1 : _last.S - 30, ds = Pos - _roadS; Note hit = null; Corner spot = null; double best = double.MaxValue;
                Action<double, double, double, Note, Corner> look = (s, end, speed, n, c) =>
                {
                    if (end < from - 25 || s > from + 150 || s <= after) return; double w = Book.Driven < 0 && n == null ? 1000 + s - from : 25 * Math.Min(Math.Abs(speed - Speed(g)), n == null ? 9 : Math.Abs(Speed(n.Tokens) - Speed(g))) + 2 * Math.Max(0, from - end) + 0.3 * Math.Max(0, s - from);
                    if (w < best) { best = w; hit = n; spot = c; }
                };
                foreach (var q in Book.Shapes.Where(q => q.Dir == side)) { var n = Book.Notes.Where(x => x.Dir == side && Over(x, q.S, q.End)).OrderBy(x => Math.Abs(x.S - q.S)).FirstOrDefault(); if (n == null || Open_(n, at)) look(q.S, q.End, Speed(q.Tokens), n, new Corner { S = q.S, End = q.End }); }
                foreach (var n in Book.Notes.Where(n => n.Dir == side && Open_(n, at) && !Book.Shapes.Any(q => q.Dir == side && Over(n, q.S, q.End)))) look(n.S, n.End, Speed(n.Tokens), n, null);
                if (hit == null)
                {
                    if (spot == null) { var c = Coming(side, from, g, null, after); if (c != null) spot = new Corner { S = c.S + ds, End = c.End + ds }; } // the corner may still be ahead: the game's road says exactly where it is
                    hit = spot != null ? new Note { S = spot.S, Len = spot.End - spot.S, Placed = true } : new Note { S = Math.Max(from + 20, on ? _last.S + 2 : 0), Len = 15 };
                    // "caution" said just before belongs to this corner, also when you stand in it already
                    var early = Book.Notes.LastOrDefault(n => !n.IsTurn && n.S > at - 100 && (n.S <= hit.S || on && n == _last) && n.Tokens.All(Words.IsDetail));
                    if (early != null) { Book.Notes.Remove(early); _now.Remove(early); g.InsertRange(0, early.Tokens); }
                    else if (on && !_last.IsTurn && _last.S >= hit.S) _last.S = Math.Max(0, hit.S - 1); // "jump", then the corner you stand in: the jump stays in front
                    Book.Notes.Add(hit);
                }
                hit.Tokens = g; hit.NumberFirst = corner < first.Count && first[corner]; corner++; hit.Spoken = true; Mark(hit, at); Book.Sort(); from = hit.End + 26;
            }
            if (Set.ReadBack && Mode == Mode.Recce) _voice.Say(Words.Say(tok, first));
            Touch(); return Words.Show(tok, first);
        }

        public string Do(Act a)
        {
            if (Book == null || Mode == Mode.Off || Mode == Mode.Rally) return "";
            if (Asking != null)
            {
                if (a == Act.Delete) return Confirm(); if (a == Act.Faster) return Move(-1); if (a == Act.Tighter) return Move(1); // the same buttons go up and down the page
                if (a == Act.Restore) return Keep(); Asking = null;
            }
            if (a == Act.New) return StartNew(); if (a == Act.Zero) return Zero(); if (a == Act.Metres) return Metres(); if (a == Act.Delete) return AskDelete(null); if (a == Act.Restore) return Restore(null); _justDeleted = false;
            if (a == Act.Accept)
            {
                double s; var sg = Suggestion(out s); if (sg == null) return "No suggestion";
                return Hear(Words.Say(sg, new[] { Set.NumberFirst }), Pos + s);
            }
            if (a == Act.Crest) { Book.Notes.Add(new Note { S = Pos, Len = 10, Tokens = new List<string> { "Crest" }, Spoken = true }); Book.Sort(); Touch(); return "Crest"; }
            var n = Target();
            if (n == null) return "No corner yet";
            string r;
            switch (a)
            {
                case Act.Faster: case Act.Tighter:
                    int i = n.TurnIndex; n.Tokens[i] = Words.Step(n.Tokens[i], a == Act.Faster ? 1 : -1); r = Words.Show(n);
                    if (Mode == Mode.Check || Set.ReadBack) { _voice.Stop(); _voice.Say(Words.Say(new[] { n.Tokens[i] }, new[] { n.NumberFirst })); }
                    break;
                default: // press again to take it off
                    var t = a == Act.Caution ? "Caution" : "DontCut"; if (!n.Tokens.Remove(t)) AddWord(n, t); r = Words.Show(n); break;
            }
            Touch(); return r;
        }

        /// <summary>What the app would call: the corner coming up when it knows the stage, else the one just driven.
        /// away: metres to it, negative when it's behind.</summary>
        public List<string> Suggestion(out double away)
        {
            away = 0; if (Book == null || !Set.Suggest || Mode == Mode.Rally) return null;
            var known = _gameCorners ?? _ahead; if (known != null && _roadS >= 0)
            {
                // not again what you have just written
                double ds = Pos - _roadS; var c = known.FirstOrDefault(q => q.End > _roadS + 5 && !(Mode == Mode.Recce && _now.Keys.Any(n => n.Dir == q.Dir && Math.Abs(n.S - q.S - ds) < 12))); if (c == null || c.S > _roadS + 200) return null;
                away = c.S - _roadS; return c.Tokens;
            }
            var l = Book.Shapes.LastOrDefault(q => q.S <= Pos); if (l == null || Pos - l.End > 80) return null;
            away = l.S - Pos; return l.Tokens;
        }
        public bool KnowsRoad { get { return _road != null || _gameRoad != null; } }

        // ---------------------------------------------------------------- steering
        void Learn(Corner c)
        {
            // how sharply this car turns for a given wheel angle, from the corner just driven
            var up = Road.UpAxis(Book.Path); var p = Book.Path.Where(q => q.S >= c.S - 25 && q.S <= c.End + 25).ToList(); var k = Road.Curvature(p, up);
            double ks = 0, ss = 0; int n = 0;
            for (int i = 0; i < p.Count; i++) if (Math.Abs(p[i].Steer) > 0.02 && p[i].S >= c.S && p[i].S <= c.End) { ks += k[i] * Book.Hand * p[i].Steer; ss += p[i].Steer * p[i].Steer; n++; }
            if (n < 5 || ss < 1e-6) return;
            double g = ks / ss, old = Gain(); if (Math.Abs(g) < 0.005 || Math.Abs(g) > 2) return;
            Set.SteerGain[Last.Car ?? ""] = Set.SteerGain.ContainsKey(Last.Car ?? "") ? old * 0.8 + g * 0.2 : g;
        }
        public double Gain() { double g; return Set.SteerGain.TryGetValue(Last.Car ?? "", out g) && Math.Abs(g) > 0.005 ? g : DefaultGain; }

        /// <summary>The grade the wheel is asking for right now: 0 straight, else -7..7 (sign is the side, 7 = flat).</summary>
        public int LiveGrade()
        {
            double k = Gain() * Last.Steer; if (!Last.Live || Math.Abs(k) < 1 / 400.0) return 0;
            return Math.Sign(k) * Road.Grade(1 / Math.Abs(k));
        }

        // ---------------------------------------------------------------- reading back
        void ReadAhead(double v)
        {
            if (Pos > _peak) _peak = Pos; if (Pos < _peak - 30) { _peak = Pos + 30; _spoken = Math.Min(_spoken, Pos); return; } // backing up: nothing is read, and what comes again is read again
            if (Pos < _spoken - 200 && Pos < 100) _spoken = Pos - 1;
            var calls = Calls.Build(Book.Notes, Set.Measured); double lead = Math.Max(45, 15 + v * Set.LeadSeconds);
            for (int i = 0; i < calls.Count; i++)
            {
                var c = calls[i]; if (c.S <= _spoken) continue;
                if (c.S > Pos + lead) break;
                if (c.S + c.Len < Pos) { _spoken = c.S; continue; } // already behind us
                var say = Words.Say(c); int turns = 1;
                while (i + 1 < calls.Count && ((calls[i].Link && turns < 3) || calls[i + 1].Note == null))
                {
                    i++; say += " " + Words.Say(calls[i]); if (calls[i].Note == null) break; turns++;
                }
                _spoken = calls[i].S; _voice.Say(say);
            }
        }

        public List<Call> Upcoming(int max)
        {
            if (Book == null) return new List<Call>();
            return Calls.Build(Book.Notes, Set.Measured).Where(c => c.S + c.Len > Pos).Take(max).ToList();
        }
    }
}
