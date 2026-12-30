// ACR Recce - core logic: telemetry, notebooks, corner detection, words, export. No UI in here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace AcrRecce
{
    // ------------------------------------------------------------------ telemetry
    public class Sample
    {
        public bool Live;            // the car is on a stage and the numbers can be trusted
        public double X, Y, Z;       // world position, metres
        public double Steer;         // -1..1, right positive
        public double SpeedKmh;
        public bool Back;            // reverse gear is in
        public double Distance;      // the game's own odometer
        public string Track = "", Car = "";
    }

    public interface ISource { Sample Read(); string Status { get; } }

    /// <summary>Reads the game's shared memory. Read-only: nothing is ever written to the game.</summary>
    public class GameSource : ISource
    {
        MemoryMappedFile _p, _g, _s;
        MemoryMappedViewAccessor _pv, _gv, _sv;
        DateTime _retry = DateTime.MinValue;
        public string Status { get; private set; }
        public GameSource() { Status = "Start Assetto Corsa Rally"; }

        bool Open()
        {
            if (_pv != null) return true;
            if (DateTime.Now < _retry) return false;
            _retry = DateTime.Now.AddSeconds(2);
            try
            {
                _p = MemoryMappedFile.OpenExisting("Local\\acpmf_physics", MemoryMappedFileRights.Read);
                _g = MemoryMappedFile.OpenExisting("Local\\acpmf_graphics", MemoryMappedFileRights.Read);
                _s = MemoryMappedFile.OpenExisting("Local\\acpmf_static", MemoryMappedFileRights.Read);
                _gv = _g.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                _sv = _s.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                _pv = _p.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                return true;
            }
            catch (Exception) { Close(); return false; }
        }

        void Close()
        {
            foreach (var d in new IDisposable[] { _pv, _gv, _sv, _p, _g, _s }) if (d != null) d.Dispose();
            _pv = _gv = _sv = null; _p = _g = _s = null;
        }

        static string Str(MemoryMappedViewAccessor v, long at, int chars)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < chars; i++) { var c = (char)v.ReadUInt16(at + i * 2); if (c == 0) break; sb.Append(c); }
            return sb.ToString().Trim();
        }

        // We keep the memory open, so it outlives the game: packetId standing still means the game is gone.
        bool _geared; int _lastPacket; DateTime _lastMove = DateTime.Now;

        public Sample Read()
        {
            var r = new Sample();
            if (!Open()) { Status = "Start Assetto Corsa Rally"; return r; }
            try
            {
                int packet = _pv.ReadInt32(0);
                if (packet != _lastPacket) { _lastPacket = packet; _lastMove = DateTime.Now; }
                else if ((DateTime.Now - _lastMove).TotalSeconds > 5)
                { Close(); _lastMove = DateTime.Now; Status = "Start Assetto Corsa Rally"; return r; }
                r.Steer = _pv.ReadSingle(24);
                r.SpeedKmh = _pv.ReadSingle(28); int gear = _pv.ReadInt32(16); if (gear > 1 && gear < 12) _geared = true; r.Back = _geared && gear == 0; // 0 reverse, 1 neutral; only believed once it has shown a real gear
                bool wheels = _pv.ReadSingle(88) != 0;
                r.Distance = _gv.ReadSingle(156);
                r.X = _gv.ReadSingle(256); r.Y = _gv.ReadSingle(260); r.Z = _gv.ReadSingle(264);
                r.Car = Str(_sv, 68, 33);
                r.Track = Str(_sv, 134, 33);
                bool sane = Ok(r.X) && Ok(r.Y) && Ok(r.Z) && Ok(r.Steer) && r.SpeedKmh >= 0 && r.SpeedKmh < 500;
                r.Live = wheels && sane && r.Track.Length > 0 && (r.X != 0 || r.Y != 0 || r.Z != 0);
                Status = r.Live ? "" : r.Track.Length == 0 ? "Load a stage" : "Drive off to begin";
            }
            catch (Exception) { Close(); r.Live = false; }
            return r;
        }
        static bool Ok(double d) { return !double.IsNaN(d) && !double.IsInfinity(d) && Math.Abs(d) < 1e6; }
    }

    // ------------------------------------------------------------------ notebook
    public class PathPoint
    {
        public double X, Y, Z, S, Steer, D; // S: metres along the recce drive, D: the game's odometer
    }

    public class Note
    {
        public double S, Len;
        public List<string> Tokens = new List<string>();
        public bool Spoken, Placed; // Placed: moved onto the corner it was said for
        public bool NumberFirst; // said "two right", so written and read that way round
        public string Gone;      // when it was deleted
        public int Batch;        // deleted together with others: they come back together. 0: alone
        [ScriptIgnore] public double End { get { return S + Len; } }
        [ScriptIgnore] public int TurnIndex { get { return Tokens.FindIndex(Words.IsTurn); } }
        [ScriptIgnore] public bool IsTurn { get { return TurnIndex >= 0; } }
        /// <summary>-1 left, 1 right, 0 not a corner.</summary>
        [ScriptIgnore] public int Dir { get { var i = TurnIndex; return i < 0 ? 0 : Tokens[i].StartsWith("Left") ? -1 : 1; } }
    }

    public class Notebook
    {
        public string Track = "", Name = "", Car = "";
        public int Hand;             // +1/-1: turns raw path curvature into "right is positive"
        public bool HandSure;        // read from the stage's own road, not guessed from the steering
        public double Scanned;       // corners up to here have been written
        public List<PathPoint> Path = new List<PathPoint>();
        public List<Note> Notes = new List<Note>();
        public List<Note> Deleted = new List<Note>(); // can be brought back, the last one first
        public List<Note> Shapes = new List<Note>(); // corners measured from the drive: suggestions, never read out
        public int Version;
        public double StageM;        // how long the game says the stage is, 0 when not known
        public string Title = "";    // one stage can have several notebooks: "Notes 1", "Notes 2", or your own name
        public string Stage = "";    // how the game's menu calls the stage, learned when it is driven
        public long Used;            // when it was last picked or driven with: the newest is the one the next drive opens
        public bool Everywhere;      // picked in the game: the game's own co-driver reads these in Rally, Time Attack and Free Practice. One per stage
        public double Driven = -1;   // begun on a road that was known already: how far you have written. -1: as far as the road goes
        /// <summary>How far these notes were written.</summary>
        [ScriptIgnore] public double Reach { get { return Driven < 0 ? Length : Math.Max(Driven, Notes.Count == 0 ? 0 : Notes.Max(n => n.End)); } }
        /// <summary>The first part has no notes yet: they were copied from a stage that begins further on.</summary>
        [ScriptIgnore] public bool Late { get { return Notes.Count > 0 && Notes.Min(n => n.S) > Math.Max(1000, StageM * 0.15); } }
        public bool NoRoad;          // written by hand for a stage that was never driven: only kilometres, the road comes with the first drive
        /// <summary>The last place a note can stand.</summary>
        [ScriptIgnore] public double Room { get { return Math.Max(Length, StageM); } }
        [ScriptIgnore] public long LastUse { get { return Used > 0 ? Used : File != null && System.IO.File.Exists(File) ? System.IO.File.GetLastWriteTimeUtc(File).Ticks : 0; } }
        [ScriptIgnore] public string File;
        [ScriptIgnore] public double Length { get { return Path.Count == 0 ? 0 : Path[Path.Count - 1].S; } }

        public void Sort() { Notes = Notes.OrderBy(n => n.S).ToList(); }
        public void FlipSides()
        {
            foreach (var n in Notes.Where(n => !n.Spoken).Concat(Shapes))
                for (int i = 0; i < n.Tokens.Count; i++) n.Tokens[i] = Words.Mirror(n.Tokens[i]);
        }

        public static Notebook Load(string f)
        {
            var nb = Json.Read<Notebook>(f); nb.File = f;
            if (nb.Version < 2) // the first version mixed its own corners in with yours: keep those as suggestions only
            {
                nb.Shapes = nb.Notes.Where(n => !n.Spoken && n.IsTurn).ToList(); nb.Notes = nb.Notes.Where(n => n.Spoken).ToList(); nb.Version = 2;
                if (!System.IO.File.Exists(f + ".v1.bak")) System.IO.File.Copy(f, f + ".v1.bak");
            }
            return nb;
        }
        public void Save(string dir)
        {
            Directory.CreateDirectory(dir);
            if (File == null)
            {
                var stem = Regex.Replace(Name.Length > 0 ? Name : Track, "[^A-Za-z0-9 _-]", "_");
                File = Path2(dir, stem, "");
                for (int i = 2; System.IO.File.Exists(File); i++) File = Path2(dir, stem, " " + i);
            }
            Json.Write(File, this);
        }
        static string Path2(string dir, string stem, string n) { return System.IO.Path.Combine(dir, stem + n + ".json"); }
    }

    public static class Json
    {
        static JavaScriptSerializer S() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        public static T Read<T>(string f) { return S().Deserialize<T>(File.ReadAllText(f)); }
        public static void Write(string f, object o)
        {
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, S().Serialize(o), new UTF8Encoding(false));
            for (int i = 0; ; i++) // a virus scanner or a backup can hold the file for a moment
                try { if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f); return; }
                catch (Exception e) { if (i >= 12 || !(e is IOException || e is UnauthorizedAccessException)) throw; System.Threading.Thread.Sleep(50); }
        }
    }

    // ------------------------------------------------------------------ words
    /// <summary>The words the game's co-driver knows, and turning them to and from speech.</summary>
    public static class Words
    {
        const string Known =
            "And AtJunction AtTheCrossroad AtTheGate AtTheHouse AtTheSign BadCamber BigCrest BigCut BigDip Blind Brake Bridge Bump Bumps " +
            "Caution CautionInside CautionOutside Chicane Crest Crossroad Cut Dip Ditch DitchInside DitchOutside DontCut Downhill Early Finish " +
            "FlatCrest FlatOut Ford Gate Gravel Handbrake HeavyBrake Hidden Hole Holes Ice Immediate Into IntoDip Jump JumpBig JumpMaybe JumpSmall " +
            "Junction KeepIn KeepLeft KeepMiddle KeepOut KeepRight Late Left1 Left2 Left3 Left4 Left5 Left6 LeftAcuteHP LeftChicane LeftFlat LeftHP " +
            "LeftKink LeftOpenHP LeftSquare Logs LogsInside LogsOutside Long LongStraight Loose Minus Mud Narrows OnAsphalt OnCobbles OnConcrete OnGravel " +
            "OnIce OnSnow Opens OpensLate OverBigJump OverBridge OverBump OverBumps OverCrest OverJump Plus Right1 Right2 Right3 Right4 Right5 " +
            "Right6 RightAcuteHP RightChicane RightFlat RightHP RightKink RightOpenHP RightSquare Rock Rocks RocksInside RocksOutside Rough Roundabout " +
            "Ruts Short Slippery SlowDown SmallCrest SmallCut Snow Sudden ThroughGate ThroughTunnel ThroughWater Tighten1 Tighten2 Tighten3 Tighten4 " +
            "Tighten5 Tightens TightensLate Tree TreeInside TreeOutside Tunnel UnderBridge UpHill VeryLong Water WaterSplash Wet Widens";
        public static readonly string[] All = Known.Split(' ');
        public static readonly int[] Distances = { 40, 50, 60, 70, 80, 90, 100, 130, 150, 170, 200, 250, 300, 350, 400 };

        /// <summary>Said first, it replaces the last call instead of adding one.</summary>
        public const string Correction = "Correction";
        internal static readonly string[] Ones = { "zero", "one", "two", "three", "four", "five", "six" };
        // words that carry nothing: "three right hander", "keep to the left"
        static readonly Regex Empty = new Regex("\\b(hander|hand|turn|corner|bend|a|an|the|then|please|is|it's|its|there's|with|and then)\\b");
        // phrase -> token
        public static readonly Dictionary<string, string> Phrases = Build();
        static int _longest;

        // other ways people say the same thing
        const string Alike = "watch out,look out,danger,dangerous,attention=Caution|tightening,closes,closing,gets tighter,gets tight=Tightens|closes late,tightening late=TightensLate|opening,opens up,gets wider=Opens|" +
            "really long,extra long=VeryLong|cut it,can cut,you can cut=Cut|no cutting,never cut=DontCut|braking,brakes=Brake|hard braking,brake hard,hard brake=HeavyBrake|slow,slowly=SlowDown|" +
            "bumpy=Bumps|slippy,slick=Slippery|narrow,gets narrow=Narrows|wide,gets wide=Widens|jump maybe,maybe jump=JumpMaybe|stay left=KeepLeft|stay right=KeepRight|stay in,hold in=KeepIn|stay out,hold out=KeepOut|" +
            "on crest=Crest|large crest=BigCrest|little crest=SmallCrest|full throttle,full speed=FlatOut|on tarmac,tarmac,asphalt=OnAsphalt|finish line,end of stage=Finish|cross roads,crossroads=Crossroad";

        const string Grades = "one|two|three|four|five|six";
        const string NotAlone = "(?! (left|right|hundred|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety))";
        public const string FixWords = "correction,correct,correct it,correct it to,correct that,correct that to,correct to,change it,change it to,change that to,change to,make it,make that,make it a,fix it to,should be,it should be,i mean,i meant,sorry,no,actually,replace it with";
        public const string DropWords = "delete,delete that,delete it,delete last,delete the last one,delete a note,delete one,remove,remove that,remove it,scratch that,cancel that,cancel,forget it";
        public const string BackWords = "undo,undo that,bring it back,bring that back,get it back,put it back,restore,restore it,restore that,undelete";
        // the answer to "delete this one?"
        public const string TripWords = "reset trip,zero trip,trip to zero,write distance,write the distance,add the distance";
        public const string AnswerWords = "yes,yes delete it,delete it,no,keep it,cancel,never mind,number one,number two,number three,number four,number five,number six,number seven,one up,one down,previous,next";
        static readonly Regex Fix = new Regex("\\b(" + string.Join("|", FixWords.Split(',').OrderByDescending(w => w.Length).ToArray()) + ")\\b(?! (cut|cutting)\\b)");
        static readonly Regex Drop = new Regex("\\b(" + string.Join("|", DropWords.Split(',').OrderByDescending(w => w.Length).ToArray()) + ")\\b");

        /// <summary>"remove last three", "delete the last 2 notes", "delete three notes".</summary>
        static readonly Regex Several = new Regex("^(delete|remove|scratch|cancel) (?:(?:the )?last (one|two|three|four|five|six|seven|\\d+)(?: (?:notes?|corners?|ones|calls?))?|(?:the )?(one|two|three|four|five|six|seven|\\d+) (?:notes|corners|ones|calls))$".Replace("|(?:the )?(one|", "|(?:the )?(?<2>one|"));
        public static readonly string[] SeveralWords = new[] { "delete last", "remove last", "delete the last", "remove the last" }.SelectMany(v => new[] { "two", "three", "four", "five", "six", "seven" }.SelectMany(n => new[] { v + " " + n, v + " " + n + " notes" })).ToArray();
        static readonly Regex Back = new Regex("^(" + string.Join("|", BackWords.Split(',').OrderByDescending(w => w.Length).ToArray()) + ")$");

        /// <summary>Answer to "delete this one?": yes, no, up, down, a line number, or "" when it is something else.</summary>
        public static string Answer(string text)
        {
            var t = Clean(text); if (Regex.IsMatch(t, "^(yes|yeah|yep|yes please|yes delete( it)?|delete( it| that)?|confirm|sure|ok|okay|do it)$")) return "yes";
            if (Regex.IsMatch(t, "^(no|nope|keep( it)?|leave it|cancel( that)?|never mind|stop|no keep it|forget it)$")) return "no";
            if (Regex.IsMatch(t, "^(one up|up|previous)$")) return "up"; if (Regex.IsMatch(t, "^(one down|down|next)$")) return "down";
            var m = Regex.Match(t, "^(?:number |line )?(one|two|three|four|five|six|seven|7)$"); if (!m.Success) return "";
            return m.Groups[1].Value == "seven" || m.Groups[1].Value == "7" ? "7" : Array.IndexOf(Ones, m.Groups[1].Value).ToString();
        }

        /// <summary>What a sentence asks for, in order. "left four, no, left three" is a call and then its correction.</summary>
        public class Order { public bool Zero, Metres, Fix, Drop, Back, Undo; public int Step, Side, Grade, Many; public List<string> Tokens = new List<string>(); public List<bool> First = new List<bool>(); } // First: for each corner, was its number said first
        public static List<Order> Orders(string text)
        {
            var t = Clean(text); var r = new List<Order>(); if (t == "") return r;
            if (Back.IsMatch(t)) { r.Add(new Order { Back = true, Undo = t.StartsWith("undo") }); return r; }
            if (TripWords.Split(',').Contains(t)) { r.Add(new Order { Zero = t.Contains("trip"), Metres = t.Contains("distance") }); return r; }
            var many = Several.Match(t); if (many.Success) { var w = many.Groups[2].Value; int n = Array.IndexOf(Ones, w); if (n < 0 && !int.TryParse(w, out n)) n = 7; r.Add(new Order { Drop = true, Many = n }); return r; }
            var gone = Drop.Match(t);
            if (gone.Success)
            {
                // "delete right four" names it; "scratch that, right three" says what it should have been; "left two, scratch that" was never meant
                var o = new Order(); o.Tokens = Parse(Drop.Replace(t.Substring(gone.Index), " "), null, o.First); bool named = gone.Value == "delete" || gone.Value == "remove";
                if (!named && o.Tokens.Count > 0) o.Fix = true; else if (gone.Index > 0 && Parse(t.Substring(0, gone.Index)).Count > 0) return r; else o.Drop = true;
                r.Add(o); return r;
            }
            var m = Fix.Match(t);
            if (!m.Success) { var o = new Order(); o.Tokens = Parse(t, null, o.First); if (o.Tokens.Count > 0) r.Add(o); else if (Regex.IsMatch(t, "^faster$")) r.Add(new Order { Step = 1 }); else if (Regex.IsMatch(t, "^(tighter|slower)$")) r.Add(new Order { Step = -1 }); return r; }
            var before = new Order(); before.Tokens = Parse(t.Substring(0, m.Index), null, before.First); if (before.Tokens.Count > 0) r.Add(before);
            // several in a row are one: "no, correct it to left three"
            var after = Fix.Replace(t.Substring(m.Index), " ").Trim(); after = Regex.Replace(after, "^to ", ""); after = Regex.Replace(after, " +", " ");
            var f = new Order { Fix = true };
            var g = Regex.Match(after, "^(" + Grades + ")\\b" + NotAlone); if (g.Success) { f.Grade = Array.IndexOf(Ones, g.Value); after = after.Substring(g.Length).Trim(); }
            else if (Regex.IsMatch(after, "^(left|right)$")) { f.Side = after == "left" ? -1 : 1; after = ""; }
            else if (after == "faster" || after == "tighter" || after == "slower") { f.Fix = false; f.Step = after == "faster" ? 1 : -1; after = ""; }
            f.Tokens = Parse(after, null, f.First); if (f.Grade > 0 || f.Side != 0 || f.Step != 0 || f.Tokens.Count > 0) r.Add(f); return r;
        }

        static string Clean(string text)
        {
            var t = Regex.Replace(text.ToLowerInvariant().Replace("’", "'"), "\\bhp\\b", "hairpin");
            t = Regex.Replace(t, "([a-z])([1-6])\\b", "$1 $2"); t = Regex.Replace(t, "\\b([1-6])(left|right|l|r)\\b", "$1 $2"); t = Regex.Replace(t, "\\bl\\b", "left"); t = Regex.Replace(t, "\\br\\b", "right");
            for (int i = 1; i <= 6; i++) t = Regex.Replace(t, "\\b" + i + "\\b", Ones[i]);
            t = Regex.Replace(t, "[^a-z0-9']+", " "); return Regex.Replace(t, " +", " ").Trim();
        }

        static Dictionary<string, string> Build()
        {
            var d = new Dictionary<string, string>();
            foreach (var t in All) d[Say(t)] = t;
            d["tightens to one"] = "Tighten1"; d["tightens to two"] = "Tighten2"; d["tightens to three"] = "Tighten3";
            d["tightens to four"] = "Tighten4"; d["tightens to five"] = "Tighten5";
            d["over jump"] = "OverJump"; d["big jump"] = "JumpBig"; d["small jump"] = "JumpSmall"; d["careful"] = "Caution"; d["correction"] = Correction;
            d["do not cut"] = "DontCut"; d["dont cut"] = "DontCut"; d["no cut"] = "DontCut";
            foreach (var p in Alike.Split('|')) { int eq = p.IndexOf('='); foreach (var w in p.Substring(0, eq).Split(',')) d[w] = p.Substring(eq + 1); }
            foreach (var s in new[] { "left", "right" })
            {
                var T = s == "left" ? "Left" : "Right";
                for (int i = 1; i <= 6; i++) d[Ones[i] + " " + s] = T + i;
                foreach (var g in new[] { "HP hairpin", "Square square", "Flat flat", "Kink kink", "Chicane chicane", "AcuteHP acute hairpin", "OpenHP open hairpin" })
                { int sp = g.IndexOf(' '); d[g.Substring(sp + 1) + " " + s] = d[s + " " + g.Substring(sp + 1)] = T + g.Substring(0, sp); }
                d[s + " ninety"] = d[s + " square"];
            }
            var tens = new[] { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
            for (int i = 0; i < 8; i++) { d[tens[i]] = "Dist" + (20 + i * 10); d["one " + tens[i]] = d["one hundred and " + tens[i]] = "Dist" + (120 + i * 10); }
            for (int h = 1; h <= 5; h++) { d[Ones[h] + " hundred"] = "Dist" + h * 100; d[Ones[h] + " fifty"] = d[Ones[h] + " hundred and fifty"] = "Dist" + (h * 100 + 50); }
            foreach (var k in d.Keys.ToList()) { var bare = Regex.Replace(Empty.Replace(k, " "), " +", " ").Trim(); if (bare != "" && !d.ContainsKey(bare)) d[bare] = d[k]; } // "at the gate" is looked up without its "the"
            _longest = d.Keys.Max(k => k.Split(' ').Length);
            return d;
        }

        public static bool IsTurn(string t) { return Regex.IsMatch(t, "^(Left|Right)([1-6]|HP|AcuteHP|OpenHP|Square|Flat|Kink|Chicane)$"); }

        /// <summary>Details that belong to a corner rather than to a spot on the road.</summary>
        public static bool IsDetail(string t)
        {
            return Regex.IsMatch(t, "^(Caution|CautionInside|CautionOutside|Cut|DontCut|BigCut|SmallCut|Early|Late|Long|VeryLong|Short|Tighten.*|Opens.*|Widens|Narrows|" +
                "Keep.*|BadCamber|Plus|Minus|.*Inside|.*Outside|Handbrake|Brake|HeavyBrake|Sudden|Hidden|Blind|Slippery)$");
        }

        public static string Mirror(string t)
        {
            if (t.StartsWith("Left")) return "Right" + t.Substring(4);
            if (t.StartsWith("Right")) return "Left" + t.Substring(5);
            if (t == "KeepLeft") return "KeepRight";
            if (t == "KeepRight") return "KeepLeft";
            return t;
        }

        /// <summary>Right4 -> "right four", DontCut -> "don't cut".</summary>
        public static string Say(string t)
        {
            if (t.StartsWith("Dist")) return t.Substring(4);
            if (t == "DontCut") return "don't cut";
            if (t == "UpHill") return "uphill";
            var parts = Regex.Matches(t, "HP|[A-Z][a-z]*|\\d").Cast<Match>().Select(m => m.Value);
            return string.Join(" ", parts.Select(p => p == "HP" ? "hairpin" : char.IsDigit(p[0]) ? Ones[p[0] - '0'] : p.ToLowerInvariant()));
        }
        public static string Say(IEnumerable<string> tokens) { return string.Join(" ", tokens.Select(Say)); }
        /// <summary>The way round it was said: "two right". first: one for each corner.</summary>
        public static string Say(IEnumerable<string> tokens, IList<bool> first)
        {
            int i = 0; return string.Join(" ", tokens.Select(t => { if (!IsTurn(t)) return Say(t); bool turned = first != null && i < first.Count && first[i]; i++; return turned ? NumberFirst(t) : Say(t); }));
        }
        static string NumberFirst(string t) { var s = Say(t); int sp = s.IndexOf(' '); return s.Substring(sp + 1) + " " + s.Substring(0, sp); }
        public static string Say(Note n) { return Say(n.Tokens, new[] { n.NumberFirst }); }
        public static string Say(Call c) { return Say(c.Tokens, new[] { c.Note != null && c.Note.NumberFirst }); }
        public static string Show(Note n) { return Pretty(Say(n)); }
        public static string Show(Call c) { return Pretty(Say(c)); }
        public static string Show(IEnumerable<string> tokens, IList<bool> first) { return Pretty(Say(tokens, first)); }

        /// <summary>Screen form: "Right 4 long, don't cut".</summary>
        public static string Show(IEnumerable<string> tokens) { return Pretty(Say(tokens)); }
        static string Pretty(string s)
        {
            for (int i = 1; i <= 6; i++) s = Regex.Replace(s, "\\b" + Ones[i] + "\\b", i.ToString());
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        /// <summary>Text to game words, longest phrase first. Unknown words land in <paramref name="unknown"/>.</summary>
        public static List<string> Parse(string text, List<string> unknown = null, List<bool> first = null)
        {
            var t = Empty.Replace(Clean(text), " ");
            var w = Regex.Matches(t, "[a-z']+|\\d+").Cast<Match>().Select(m => m.Value).ToArray();
            var r = new List<string>();
            for (int i = 0; i < w.Length; )
            {
                int len = Math.Min(_longest, w.Length - i); string tok = null;
                for (; len > 0; len--) if (Phrases.TryGetValue(string.Join(" ", w, i, len), out tok)) break;
                if (len == 0) { if (char.IsDigit(w[i][0]) && w[i].Length < 5) r.Add("Dist" + int.Parse(w[i])); else if (unknown != null) unknown.Add(w[i]); i++; continue; }
                r.Add(tok); if (first != null && IsTurn(tok)) first.Add(w[i] != "left" && w[i] != "right");
                i += len;
            }
            return r;
        }

        static readonly string[] Scale = { "HP", "1", "2", "3", "4", "5", "6", "Flat" };
        /// <summary>Makes a corner one step faster (+1) or tighter (-1).</summary>
        public static string Step(string turn, int by)
        {
            var side = turn.StartsWith("Left") ? "Left" : "Right"; var g = turn.Substring(side.Length);
            int i = Array.IndexOf(Scale, g);
            if (i < 0) i = g == "Square" ? 1 : g == "Kink" ? 7 : g == "Chicane" ? 3 : 0;
            return side + Scale[Math.Max(0, Math.Min(Scale.Length - 1, i + by))];
        }

        public static bool IsDistance(string t) { return t.StartsWith("Dist"); }
        public static string NearestDistance(double m)
        {
            return "Dist" + Distances.OrderBy(d => Math.Abs(d - m)).First();
        }
    }

    // ------------------------------------------------------------------ road shape
    public class Corner { public double S, End, Radius, Angle; public int Dir; public List<string> Tokens; }

    public static class Road
    {
        // Tightest radius (m) that still counts as each grade. Fitted to the game's own notes for Saverne:
        // median radius there is 20 m for a 2, 40 for a 3, 81 for a 4, 125 for a 5 and 159 for a 6.
        public static readonly double[] MaxRadius = { 0, 17.5, 28, 55, 100, 145, 260 };

        public static int Grade(double radius)
        {
            for (int g = 1; g <= 6; g++) if (radius < MaxRadius[g]) return g;
            return 7;
        }

        /// <summary>The axis that points up is the one the car moved along least.</summary>
        public static int UpAxis(IList<PathPoint> p)
        {
            double x = 0, y = 0, z = 0;
            for (int i = 1; i < p.Count; i++) { x += Math.Abs(p[i].X - p[i - 1].X); y += Math.Abs(p[i].Y - p[i - 1].Y); z += Math.Abs(p[i].Z - p[i - 1].Z); }
            if (x + y + z < 60) return 1;
            return y <= x && y <= z ? 1 : z <= x ? 2 : 0;
        }
        public static void Flat(PathPoint p, int up, out double a, out double b)
        {
            a = up == 0 ? p.Y : p.X; b = up == 2 ? p.Y : p.Z;
        }

        /// <summary>Signed curvature (1/m) at each point, over about 10 m either side.</summary>
        public static double[] Curvature(IList<PathPoint> p, int up)
        {
            int n = p.Count; var k = new double[n]; if (n < 4) return k;
            var h = new double[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                double a0, b0, a1, b1; Flat(p[i], up, out a0, out b0); Flat(p[i + 1], up, out a1, out b1);
                h[i] = Math.Atan2(b1 - b0, a1 - a0);
                if (i > 0) { while (h[i] - h[i - 1] > Math.PI) h[i] -= 2 * Math.PI; while (h[i] - h[i - 1] < -Math.PI) h[i] += 2 * Math.PI; }
            }
            int lo = 0, hi = 0;
            for (int i = 0; i < n - 1; i++)
            {
                while (p[i].S - p[lo].S > 10.5) lo++;
                while (hi < n - 2 && p[hi + 1].S - p[i].S <= 10.5) hi++;
                var ds = p[hi].S - p[lo].S; k[i] = ds < 1 ? 0 : (h[hi] - h[lo]) / ds;
            }
            k[n - 1] = k[n - 2];
            return k;
        }

        /// <summary>Corners fully driven between <paramref name="from"/> and the end of the path.</summary>
        public static List<Corner> Corners(IList<PathPoint> all, double from, int hand, bool finished)
        {
            const double Bend = 1 / 300.0;
            var res = new List<Corner>();
            int first = 0; while (first < all.Count && all[first].S < from - 30) first++;
            var p = all.Skip(first).ToList(); if (p.Count < 8) return res;
            var k = Curvature(p, UpAxis(all)); double end = p[p.Count - 1].S;
            for (int i = 0; i < k.Length; i++) k[i] *= hand;
            for (int i = 0; i < p.Count; )
            {
                if (Math.Abs(k[i]) < Bend) { i++; continue; }
                int d = Math.Sign(k[i]), a = i, b = i, j = i + 1;
                for (; j < p.Count; j++)
                {
                    if (d * k[j] >= Bend) b = j;
                    else if (d * k[j] <= -Bend || p[j].S - p[b].S > 12) break; // the other way, or straight for 12 m
                }
                if (!finished && end - p[b].S < 24) break; // still in it
                i = b + 1;
                // two bends the same way with the road easing off between them are two corners
                double hi = 0, lo = double.MaxValue; int dip = a;
                for (int q = a; q <= b; q++)
                {
                    double v = d * k[q];
                    if (v > hi && lo > hi * 0.5) { hi = v; lo = double.MaxValue; }
                    else if (v < lo) { lo = v; dip = q; }
                    else if (lo < hi * 0.5 && v > Math.Max(2 * lo, 1 / 200.0) && p[dip].S - p[a].S > 12) { b = dip; i = dip + 1; break; }
                }
                if (p[a].S < from) continue;
                double turn = 0, peak = 0; int pi = a;
                for (int q = a; q <= b; q++)
                {
                    if (q > a) turn += d * k[q] * (p[q].S - p[q - 1].S);
                    if (d * k[q] > peak) { peak = d * k[q]; pi = q; }
                }
                var c = new Corner { S = p[a].S, End = p[b].S, Dir = d, Radius = 1 / peak, Angle = turn * 180 / Math.PI };
                if (c.Radius >= MaxRadius[6] || c.Angle < 7) continue;
                c.Tokens = Describe(c, p, k, a, b, pi);
                res.Add(c);
            }
            return res;
        }

        static List<string> Describe(Corner c, List<PathPoint> p, double[] k, int a, int b, int peak)
        {
            var side = c.Dir < 0 ? "Left" : "Right"; var t = new List<string>();
            int g = Grade(c.Radius); double len = c.End - c.S;
            if (g == 1 && c.Angle >= 125) { t.Add(side + "HP"); return t; }
            double at = len < 1 ? 0.5 : (p[peak].S - c.S) / len;
            if (len > 60 && at > 0.55)
            {
                int entry = Grade(1 / Math.Max(1e-6, Mean(p, k, c.S + len * 0.12, c.S + len * 0.4)));
                if (entry >= g + 2 && g <= 5) { t.Add(side + Math.Min(6, entry)); t.Add("Tighten" + g); return t; }
            }
            t.Add(side + g);
            if (len > 60 && at < 0.4)
            {
                int exit = Grade(1 / Math.Max(1e-6, Mean(p, k, c.S + len * 0.6, c.S + len * 0.88)));
                if (exit >= g + 2) { t.Add("Opens"); return t; }
            }
            double[] lng = { 0, 45, 60, 80, 105, 130, 150 };
            if (len > lng[g]) t.Add("Long");
            return t;
        }
        static double Mean(List<PathPoint> p, double[] k, double s0, double s1)
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < p.Count; i++) if (p[i].S >= s0 && p[i].S <= s1) { sum += Math.Abs(k[i]); n++; }
            return n == 0 ? 0 : sum / n;
        }
    }

    // ------------------------------------------------------------------ calls (notes + links + distances)
    public class Call { public double S, Len; public List<string> Tokens; public bool Link; public Note Note; }

    public static class Calls
    {
        /// <summary>Notes as they are read out: "into" / "and" when corners run together, a distance when they don't.</summary>
        public static List<Call> Build(IList<Note> notes, bool measured)
        {
            var r = new List<Call>();
            if (!measured) // exactly what was said
            {
                for (int i = 0; i < notes.Count; i++)
                    r.Add(new Call { S = notes[i].S, Len = Math.Max(5, notes[i].Len), Tokens = new List<string>(notes[i].Tokens), Note = notes[i], Link = i + 1 < notes.Count && notes[i + 1].Tokens[0] == "Into" });
                return r;
            }
            if (notes.Count > 0 && notes[0].S > 45)
                r.Add(new Call { S = 0, Len = notes[0].S, Tokens = new List<string> { Words.NearestDistance(notes[0].S) } });
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i]; var tok = new List<string>(n.Tokens); bool link = false;
                if (i > 0)
                {
                    var gap = n.S - notes[i - 1].End;
                    if (tok[0] != "Into" && tok[0] != "And" && !tok[0].StartsWith("Over") && !Words.IsDistance(tok[0]) && !notes[i - 1].Tokens.Any(Words.IsDistance))
                    { if (gap < 12) tok.Insert(0, "Into"); else if (gap < 35) tok.Insert(0, "And"); }
                }
                double next = i + 1 < notes.Count ? notes[i + 1].S - n.End : 0;
                if (i + 1 < notes.Count && next < 12) link = true;
                r.Add(new Call { S = n.S, Len = Math.Max(5, n.Len), Tokens = tok, Link = link, Note = n });
                if (next >= 35 && !n.Tokens.Any(Words.IsDistance) && !Words.IsDistance(notes[i + 1].Tokens[0]))
                    r.Add(new Call { S = n.End, Len = next, Tokens = new List<string> { Words.NearestDistance(next) } });
            }
            return r;
        }
    }

    // ------------------------------------------------------------------ finding the car on a recorded path
    public static class Locate
    {
        /// <summary>Distance along the path nearest to a point, searching from s0 to s1. off: how far away that is.</summary>
        public static double Find(IList<PathPoint> p, double x, double y, double z, double s0, double s1, out double off)
        {
            double best = double.MaxValue, at = -1;
            int i = 0, hi = p.Count; while (i < hi) { int m = (i + hi) / 2; if (p[m].S < s0 - 5) i = m + 1; else hi = m; }
            for (; i < p.Count - 1 && p[i].S <= s1; i++)
            {
                var a = p[i]; var b = p[i + 1]; double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z, l = dx * dx + dy * dy + dz * dz;
                double t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((x - a.X) * dx + (y - a.Y) * dy + (z - a.Z) * dz) / l));
                double ex = a.X + dx * t - x, ey = a.Y + dy * t - y, ez = a.Z + dz * t - z, q = ex * ex + ey * ey + ez * ez;
                if (q < best) { best = q; at = a.S + (b.S - a.S) * t; }
            }
            off = Math.Sqrt(best); return at;
        }
        /// <summary>Is a short drive a..b going the same way as the path at s?</summary>
        public static bool SameWay(IList<PathPoint> p, double s, PathPoint a, PathPoint b)
        {
            int i = 0; while (i < p.Count - 2 && p[i + 1].S < s) i++;
            int j = Math.Min(p.Count - 1, i + 4); i = Math.Max(0, i - 1);
            return (p[j].X - p[i].X) * (b.X - a.X) + (p[j].Y - p[i].Y) * (b.Y - a.Y) + (p[j].Z - p[i].Z) * (b.Z - a.Z) > 0;
        }
    }

    // ------------------------------------------------------------------ ACR Launcher
    public class StageFile // the launcher's cached stage: which note table it uses, and its road
    {
        public string Variant, Table; public RoadLine Road;
        [ScriptIgnore] public string Build; [ScriptIgnore] public double Finish, Stop; // where the game says "finish" and "stop at the marshals"
    }
    public class RoadLine { public List<double[]> Points; public double LengthM; }

    public class StageMatch
    {
        public StageFile Stage; public double Error, Cover; public int Hand; public Func<PathPoint, double[]> Map;
    }

    /// <summary>Hands notes to ACR Launcher in its own saved-notes format, so the game's co-driver can read them.</summary>
    public static class Launcher
    {
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcrLauncher");
        public const string Layout = "My recce";

        public static List<StageFile> Stages()
        {
            var r = new List<StageFile>(); var dir = Path.Combine(Root, "cache", "pacenotes");
            if (!Directory.Exists(dir)) return r;
            // newest game build first; an older copy of the same stage is ignored
            foreach (var b in new DirectoryInfo(dir).GetDirectories().OrderByDescending(d => d.LastWriteTime))
                foreach (var f in b.GetFiles("*.json"))
                    try
                    {
                        var s = Json.Read<StageFile>(f.FullName); s.Build = b.Name;
                        if (!string.IsNullOrEmpty(s.Table) && s.Road != null && s.Road.Points != null && s.Road.Points.Count > 10 && !r.Any(o => o.Table == s.Table)) r.Add(s);
                    }
                    catch (Exception) { }
            return r;
        }

        static string _tablesOf = ""; static readonly List<StageFile> _tables = new List<StageFile>();
        /// <summary>The game's own stages with their note tables, from game\stages\tables.gz. The launcher needn't have opened them.</summary>
        public static List<StageFile> Tables(string dir)
        {
            var file = dir == null ? "" : Path.Combine(dir, "tables.gz"); if (_tablesOf == file) return _tables; _tables.Clear(); _tablesOf = file; if (!File.Exists(file)) return _tables;
            var roads = new List<RoadLine>(); var build = ""; Func<string, double> num = x => double.Parse(x, CultureInfo.InvariantCulture);
            using (var t = new StreamReader(new System.IO.Compression.GZipStream(File.OpenRead(file), System.IO.Compression.CompressionMode.Decompress)))
            {
                string l; while ((l = t.ReadLine()) != null)
                {
                    if (l == "R") { roads.Add(new RoadLine { Points = new List<double[]>() }); continue; } if (l.StartsWith("B ")) { build = l.Substring(2); continue; }
                    if (l.StartsWith("T ")) { var a = l.Substring(2).Split('|'); _tables.Add(new StageFile { Variant = a[0], Table = a[1], Road = roads[int.Parse(a[2])], Finish = num(a[3]), Stop = num(a[4]), Build = build }); continue; }
                    var p = l.Split(' '); roads[roads.Count - 1].Points.Add(new[] { num(p[0]), num(p[1]), 0, num(p[2]) }); roads[roads.Count - 1].LengthM = num(p[2]);
                }
            }
            return _tables;
        }
        /// <summary>The stage of these notes in the launcher, or null when that isn't known for sure.</summary>
        public static StageMatch For(Notebook nb)
        {
            var id = Scene.FileOf(nb.Stage); var st = id == null ? null : Tables(Scene.Dir).Concat(Scene.Tables).FirstOrDefault(t => t.Variant == id); if (st == null) return null;
            var m = Find(nb, new List<StageFile> { st }).FirstOrDefault(); if (m != null) m.Cover = nb.Length / Math.Max(1, Scene.Route(nb.Stage)); return m; // the table's road is the whole valley's, longer than the stage
        }
        public static string NameOf(Notebook nb) { var t = (nb.Title ?? "").Trim(); return "Recce " + (t == "" ? "notes" : t.StartsWith("Recce ") ? t.Substring(6) : t).Replace('~', '-'); }
        static string FileOf(StageFile st, string name) { var bad = Path.GetInvalidFileNameChars(); return Path.Combine(Root, "pacenotes", st.Table.Split('/').Last().Split('.')[0] + "~" + new string(name.Trim().Select(c => bad.Contains(c) || c == '~' ? '_' : c).ToArray()) + ".json"); }
        static string Print(string file) // what the calls say and where, whoever wrote the file
        {
            var d = Json.Read<Dictionary<string, object>>(file); var b = new System.Text.StringBuilder(); foreach (Dictionary<string, object> c in (System.Collections.IEnumerable)d["Calls"]) b.Append(Convert.ToDouble(c["DistanceM"]).ToString("0.0", CultureInfo.InvariantCulture)).Append(' ').Append(string.Join(" ", ((System.Collections.IEnumerable)c["Tokens"]).Cast<object>())).Append(c["LinkToNext"]).Append('\n'); return b.ToString();
        }
        /// <summary>True when somebody changed these notes in the launcher after we sent them.</summary>
        public static bool ChangedThere(StageFile st, string name, string sent)
        {
            var f = FileOf(st, name); if (!File.Exists(f)) return false; var was = Path.Combine(sent, Path.GetFileName(f)); try { return !File.Exists(was) || Print(f) != Print(was); } catch (Exception) { return true; }
        }

        static void Off(string file) { var t = File.ReadAllText(file); File.WriteAllText(file, new System.Text.RegularExpressions.Regex("\"Enabled\"\\s*:\\s*true").Replace(t, "\"Enabled\": false", 1)); }
        /// <summary>Were these notes sent to the launcher before, and are they the ones switched on there?</summary>
        public static bool InUse(StageFile st, string name, string sent)
        {
            var f = FileOf(st, name); try { return File.Exists(f) && File.Exists(Path.Combine(sent, Path.GetFileName(f))) && Equals(Json.Read<Dictionary<string, object>>(f)["Enabled"], true); } catch (Exception) { return false; }
        }
        /// <summary>Back to the game's own notes for this stage. Only what we sent is switched off, never the launcher's own layouts.</summary>
        public static int SwitchOff(StageFile st, string sent)
        {
            int n = 0; if (!Directory.Exists(sent)) return 0; var table = Path.GetFileName(FileOf(st, "x")).Split('~')[0];
            foreach (var c in Directory.GetFiles(sent, table + "~*.json")) { var f = Path.Combine(Root, "pacenotes", Path.GetFileName(c)); if (!File.Exists(f)) continue; try { if (Equals(Json.Read<Dictionary<string, object>>(f)["Enabled"], true)) { Off(f); n++; } } catch (Exception) { } }
            return n;
        }

        static double[] At(RoadLine r, double d)
        {
            var p = r.Points; int lo = 0, hi = p.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (p[m][3] <= d) lo = m; else hi = m; }
            double span = p[hi][3] - p[lo][3], t = span <= 0 ? 0 : Math.Max(0, Math.Min(1, (d - p[lo][3]) / span));
            return new[] { p[lo][0] + (p[hi][0] - p[lo][0]) * t, p[lo][1] + (p[hi][1] - p[lo][1]) * t };
        }

        /// <summary>Nearest distance along the road, and how far off it.</summary>
        public static double Project(RoadLine r, double x, double y, double near, double range, out double off)
        {
            double best = double.MaxValue, at = 0; var p = r.Points;
            for (int i = 0; i < p.Count - 1; i++)
            {
                if (p[i + 1][3] < near - range || p[i][3] > near + range) continue;
                double dx = p[i + 1][0] - p[i][0], dy = p[i + 1][1] - p[i][1], l = dx * dx + dy * dy;
                double t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((x - p[i][0]) * dx + (y - p[i][1]) * dy) / l));
                double ex = p[i][0] + dx * t - x, ey = p[i][1] + dy * t - y, q = ex * ex + ey * ey;
                if (q < best) { best = q; at = p[i][3] + (p[i + 1][3] - p[i][3]) * t; }
            }
            off = Math.Sqrt(best); return at;
        }

        /// <summary>Finds which cached stage a recce was driven on. The axes the game reports may be swapped or mirrored
        /// against its road data, so all eight ways are tried and only a tight fit in the right direction counts.</summary>
        public static List<StageMatch> Find(Notebook nb, List<StageFile> stages)
        {
            int shifts = nb.Length < 1000 ? 1 : 2; // a short bit of road fits anywhere if it may be moved
            var res = new List<StageMatch>(); if (nb.Path.Count < 60) return res;
            int up = Road.UpAxis(nb.Path), step = Math.Max(1, nb.Path.Count / 50);
            var pts = nb.Path.Where((q, i) => i % step == 0).ToList();
            foreach (var st in stages)
            {
                StageMatch best = null;
                for (int m = 0; m < 8; m++) for (int shift = 0; shift < shifts; shift++)
                    {
                        double sa = (m & 1) == 0 ? 1 : -1, sb = (m & 2) == 0 ? 1 : -1; bool swap = (m & 4) != 0; double tx = 0, ty = 0;
                        Func<PathPoint, double[]> raw = q => { double a, b; Road.Flat(q, up, out a, out b); a *= sa; b *= sb; return swap ? new[] { b, a } : new[] { a, b }; };
                        if (shift == 1) // different origin: line the two up by the game's odometer
                        {
                            foreach (var q in pts) { var u = raw(q); var v = At(st.Road, q.D); tx += (v[0] - u[0]) / pts.Count; ty += (v[1] - u[1]) / pts.Count; }
                        }
                        double ox = tx, oy = ty;
                        Func<PathPoint, double[]> map = q => { var u = raw(q); return new[] { u[0] + ox, u[1] + oy }; };
                        double err = 0, off; int forward = 0; double last = -1;
                        foreach (var q in pts)
                        {
                            var u = map(q); double s = Project(st.Road, u[0], u[1], 0, 1e9, out off); err += Math.Min(off, 200);
                            if (last >= 0) forward += s > last ? 1 : -1; last = s;
                        }
                        err /= pts.Count;
                        if (err > 8 || forward < pts.Count * 0.6 || (best != null && best.Error <= err)) continue;
                        int det = (sa * sb > 0 ? 1 : -1) * (swap ? -1 : 1);
                        best = new StageMatch { Stage = st, Error = err, Hand = det, Map = map, Cover = nb.Length / st.Road.LengthM };
                    }
                if (best != null) res.Add(best);
            }
            return res.OrderByDescending(m => Math.Min(1, m.Cover)).ThenBy(m => m.Error).ToList();
        }

        /// <summary>Every corner of a stage, measured from its road. Distances are along that road.</summary>
        public static List<Corner> Ahead(StageFile st)
        {
            var p = new List<PathPoint>(); // even 2 m steps, like a drive
            for (double s = 0; s < st.Road.LengthM; s += 2) { var a = At(st.Road, s); p.Add(new PathPoint { X = a[0], Z = a[1], S = s }); }
            return Road.Corners(p, 0, 1, true);
        }

        static PathPoint PointAt(Notebook nb, double s)
        {
            var p = nb.Path; int lo = 0, hi = p.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (p[m].S <= s) lo = m; else hi = m; }
            double span = p[hi].S - p[lo].S, t = span <= 0 ? 0 : Math.Max(0, Math.Min(1, (s - p[lo].S) / span));
            return new PathPoint { X = p[lo].X + (p[hi].X - p[lo].X) * t, Y = p[lo].Y + (p[hi].Y - p[lo].Y) * t, Z = p[lo].Z + (p[hi].Z - p[lo].Z) * t, S = s };
        }

        /// <summary>The notes as the game's own co-driver takes them: metres along the game's road, and his words.</summary>
        static List<Dictionary<string, object>> GameCalls(Notebook nb, StageMatch m, bool measured)
        {
            var calls = new List<Dictionary<string, object>>(); double last = 0, off, from = 0; bool first = true;
            foreach (var c in Calls.Build(nb.Notes, measured))
            {
                // the game's co-driver knows only some distances, from 40 up
                var say = c.Tokens.Where(t => !Words.IsDistance(t) || int.Parse(t.Substring(4)) >= 35).Select(t => Words.IsDistance(t) ? Words.NearestDistance(int.Parse(t.Substring(4))) : t).ToList();
                if (say.Count == 0) continue;
                var u = m.Map(PointAt(nb, c.S));
                double d = Project(m.Stage.Road, u[0], u[1], first ? 0 : last + Math.Max(0, c.S - from), first ? 1e9 : 80 + 0.15 * Math.Max(0, c.S - from), out off); from = c.S;
                d = Math.Max(last, Math.Min(m.Stage.Road.LengthM, d)); last = d; first = false;
                calls.Add(new Dictionary<string, object> { { "DistanceM", Math.Round(d, 2) }, { "LengthM", Math.Round(c.Len, 2) },
                    { "Tokens", say }, { "LinkToNext", c.Link }, { "Description", "" } });
            }
            // the game's own last two calls, unless your notes already say them
            Action<double, string[]> end = (d, t) => { if (d <= 0 || calls.Any(c => ((List<string>)c["Tokens"]).Contains(t.Last()))) return; int i = calls.FindIndex(c => (double)c["DistanceM"] > d); calls.Insert(i < 0 ? calls.Count : i, new Dictionary<string, object> { { "DistanceM", d }, { "LengthM", 0.0 }, { "Tokens", t.ToList() }, { "LinkToNext", false }, { "Description", "" } }); };
            if (m.Cover > 0.8) { end(m.Stage.Finish, new[] { "Finish" }); end(m.Stage.Stop, new[] { "SlowDown", "StopAtMarshals" }); }
            return calls;
        }

        /// <summary>The same calls for the mod: it puts them into the game's own table when the stage loads. dir gets one file per table; head says what they were made from.</summary>
        public static string HandOver(Notebook nb, StageMatch m, bool measured, string dir, string head)
        {
            var t = new System.Text.StringBuilder(head + "\n"); foreach (var c in GameCalls(nb, m, measured)) t.Append("call|" + ((double)c["DistanceM"]).ToString("0.00", CultureInfo.InvariantCulture) + "|" + ((double)c["LengthM"]).ToString("0.00", CultureInfo.InvariantCulture) + "|" + ((bool)c["LinkToNext"] ? 1 : 0) + "|" + string.Join(",", (List<string>)c["Tokens"]) + "\n");
            Directory.CreateDirectory(dir); var file = Path.Combine(dir, m.Stage.Table.Split('/').Last().Split('.')[0] + ".txt"); File.WriteAllText(file, t + "end\n"); return file;
        }

        public static string Export(Notebook nb, StageMatch m, bool measured, string name = Layout, string sent = null)
        {
            var calls = GameCalls(nb, m, measured);
            Directory.CreateDirectory(Path.Combine(Root, "pacenotes"));
            var file = FileOf(m.Stage, name);
            if (File.Exists(file)) File.Copy(file, file + ".bak", true);
            Json.Write(file, new Dictionary<string, object> { { "Name", name }, { "Table", m.Stage.Table }, { "Variant", m.Stage.Variant }, { "BuildId", m.Stage.Build },
                { "Enabled", true }, { "Own", true }, { "Saved", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) }, { "Calls", calls } });
            // one layout per stage is switched on in the launcher: this one now, like after saving there
            foreach (var o in Directory.GetFiles(Path.GetDirectoryName(file), "DT_*.json").Where(o => o != file && o.EndsWith(".json")))
                try { var d = Json.Read<Dictionary<string, object>>(o); if (string.Equals((string)d["Table"], m.Stage.Table, StringComparison.OrdinalIgnoreCase) && Equals(d["Enabled"], true)) Off(o); } catch (Exception) { }
            if (sent != null) { Directory.CreateDirectory(sent); File.Copy(file, Path.Combine(sent, Path.GetFileName(file)), true); }
            return file;
        }
    }
}
