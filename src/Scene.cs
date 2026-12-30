// ACR Recce - what a stage really looks like: its road, trees, houses and ground, read from the game's own files.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace AcrRecce
{
    /// <summary>One stage of the game, known before it is ever driven. Metres count from where the car stands at the start.</summary>
    public class Scene
    {
        public struct Thing { public byte Kind; public bool Over; public float X, Z, Y, HX, HZ, H, Yaw; }
        public string Key = "", Surface = ""; public double GameM, Width, Lead; public double[] Sectors; public List<PathPoint> Path = new List<PathPoint>(); public Thing[] Things;
        public float GX, GZ, Cell; public int W, H; public byte[] Ground;
        const float Box = 60; readonly Dictionary<long, List<int>> _things = new Dictionary<long, List<int>>(), _road = new Dictionary<long, List<int>>();
        public double Length { get { return Path[Path.Count - 1].S; } }

        // ---------------------------------------------------------------- finding and reading
        /// <summary>The folder with the stage files; null: none.</summary>
        public static string Dir;
        class Known { public string File, Key; public double Menu, Route; }
        static string _dir; static List<Known> _index = new List<Known>(); static readonly List<Scene> _open = new List<Scene>();
        static Known Look_(string stage, double metres)
        {
            if (string.IsNullOrEmpty(stage)) return null;
            if (_dir != Dir && Dir != null) { _dir = Dir; _open.Clear(); _index = new List<Known>(); try { foreach (var l in File.ReadAllLines(System.IO.Path.Combine(Dir, "index.txt"))) { var q = l.Split('|'); if (q.Length == 4) _index.Add(new Known { File = q[0], Key = q[1], Menu = double.Parse(q[2], CultureInfo.InvariantCulture), Route = double.Parse(q[3], CultureInfo.InvariantCulture) }); } } catch (Exception) { } }
            return _index.Concat(_made.Values.Where(m => !_index.Any(k => System.IO.Path.GetFileNameWithoutExtension(k.File) == m.Id)).Select(m => m.Known)).Where(k => Engine.SamePlace(k.Key, stage)).OrderBy(k => metres <= 0 ? 0 : Math.Min(Math.Abs(k.Menu - metres), Math.Abs(k.Route - metres))).FirstOrDefault();
        }
        /// <summary>From the start line to the finish as the game measures it, 0 when not known. The game's menu can say something else.</summary>
        public static double Route(string stage) { var k = Look_(stage, 0); return k == null ? 0 : k.Route; }
        /// <summary>The game's own name of a stage, or null.</summary>
        public static string FileOf(string stage) { var k = string.IsNullOrEmpty(stage) ? null : Look_(stage, 0); return k == null ? null : System.IO.Path.GetFileNameWithoutExtension(k.File); }
        /// <summary>The file with the names of all stages: the game's own name|what its menu says|metres.</summary>
        public static string Names;
        /// <summary>The other stages in the same valley and direction: what the menu calls them, and their metres.</summary>
        public static List<KeyValuePair<string, double>> Kin(string stage)
        {
            var r = new List<KeyValuePair<string, double>>(); if (string.IsNullOrEmpty(stage)) return r; var all = Names == null || !File.Exists(Names) ? new List<string[]>() : File.ReadAllLines(Names).Select(x => x.Split('|')).Where(x => x.Length == 3).ToList();
            var me = all.FirstOrDefault(x => Engine.SamePlace(x[1], stage)); var fam = me == null ? null : Share.Family(me[0]); if (fam != null) foreach (var x in all) if (x != me && Share.Family(x[0]) == fam) r.Add(new KeyValuePair<string, double>(x[1], double.Parse(x[2], CultureInfo.InvariantCulture)));
            if (me == null) foreach (var m in _made.Values) if (!all.Any(x => x[0] == m.Id) && !Engine.SamePlace(m.Known.Key, stage)) r.Add(new KeyValuePair<string, double>(m.Known.Key, m.Known.Menu)); return r; // stages from mods: only their roads can tell
        }
        public static Scene For(string stage, double metres)
        {
            var k = Look_(stage, metres); if (k == null) return null; var had = _open.FirstOrDefault(q => q.Key == k.Key); if (had != null) return had;
            try { Lesson own; var s = _made.TryGetValue(k.File, out own) && own.Known == k ? own.Build() : Load(System.IO.Path.Combine(Dir, k.File)); _open.Insert(0, s); if (_open.Count > 3) _open.RemoveAt(3); return s; } catch (Exception) { return null; } // a missing or broken file: the stage is then like one the app doesn't know
        }
        /// <summary>A notebook could get the name of the stage driven before it. When the name shares no word with the track and the road isn't that stage's, it gets its own back. True: changed.</summary>
        public static bool Rename(Notebook b)
        {
            Func<string, string[]> words = t => System.Text.RegularExpressions.Regex.Split((t ?? "").ToLowerInvariant(), "[^\\p{L}]+").Where(w => w.Length > 2).ToArray(); var mine = words(b.Track); if (b.Stage == "" || b.NoRoad || b.Path.Count < 9 || mine.Length == 0 || words(b.Stage).Intersect(mine).Any()) return false;
            Func<Scene, bool> fits = s => { if (s == null) return false; for (int i = 0; i < 4; i++) { var p = b.Path[(b.Path.Count - 1) * i / 4]; double off; Locate.Find(s.Path, p.X, p.Y, p.Z, 0, 1e9, out off); if (off > 25) return false; } double o, at = Locate.Find(s.Path, b.Path[0].X, b.Path[0].Y, b.Path[0].Z, 0, 1e9, out o); return at < 60 && Locate.SameWay(s.Path, at, b.Path[0], b.Path[6]); };
            var now = For(b.Stage, b.StageM); if (now == null || fits(now)) return false; Look_("-", 0);
            var k = _index.Concat(_made.Values.Select(m => m.Known)).Where(q => mine.All(words(q.Key).Contains)).FirstOrDefault(q => fits(For(q.Key, q.Menu))); b.Stage = k == null ? "" : k.Key; b.StageM = k == null ? 0 : k.Menu; return true;
        }
        public static Scene Load(string file)
        {
            var s = new Scene(); using (var z = new BufferedStream(new GZipStream(File.OpenRead(file), CompressionMode.Decompress), 1 << 16)) using (var r = new BinaryReader(z))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "ACRSTAG1") throw new InvalidDataException(file); Func<string> str = () => Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                s.Key = str(); s.GameM = r.ReadSingle(); s.Width = r.ReadSingle(); s.Surface = str(); s.Lead = r.ReadSingle(); s.Sectors = new double[r.ReadInt32()]; for (int i = 0; i < s.Sectors.Length; i++) s.Sectors[i] = r.ReadSingle();
                int n = r.ReadInt32(); PathPoint b = null; for (int i = 0; i < n; i++) { var p = new PathPoint { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle() }; if (b != null) p.S = b.S + Math.Sqrt((p.X - b.X) * (p.X - b.X) + (p.Y - b.Y) * (p.Y - b.Y) + (p.Z - b.Z) * (p.Z - b.Z)); s.Path.Add(b = p); Put(s._road, (float)p.X, (float)p.Z, i); }
                float ox = r.ReadSingle(), oz = r.ReadSingle(); s.Things = new Thing[r.ReadInt32()];
                for (int i = 0; i < s.Things.Length; i++) { byte k = r.ReadByte(); var t = new Thing { Kind = (byte)(k & 127), Over = k > 127, X = ox + r.ReadInt16() / 4f, Z = oz + r.ReadInt16() / 4f, HX = r.ReadByte() / 4f, HZ = r.ReadByte() / 4f, H = r.ReadByte() / 4f, Yaw = (float)(r.ReadByte() / 255.0 * 2 * Math.PI) }; double off; t.Y = (float)s.Path[s.Near(t.X, t.Z, out off)].Y; s.Things[i] = t; Put(s._things, t.X, t.Z, i); }
                s.GX = r.ReadSingle(); s.GZ = r.ReadSingle(); s.Cell = r.ReadSingle(); s.W = r.ReadInt32(); s.H = r.ReadInt32(); s.Ground = r.ReadBytes(s.W * s.H); if (s.Ground.Length != s.W * s.H) throw new InvalidDataException(file);
            }
            return s;
        }
        // ---------------------------------------------------------------- made on this PC
        /// <summary>What the mod wrote down when a stage was loaded in the game: enough for its road, its map and the co-driver's table, but no trees or houses.</summary>
        class Lesson
        {
            public string Id; public long Stamp; public Known Known; public StageFile Stage; public double Start, Line, End; public List<PathPoint> Road;
            public Scene Build()
            {
                var s = new Scene { Key = Known.Key, GameM = Known.Menu, Width = 6, Lead = Line - Start, Sectors = new[] { End - Line }, Things = new Thing[0], Cell = 3, W = 1, H = 1, Ground = new byte[1] };
                Action<double> add = d => { var a = At(Road, d); s.Path.Add(new PathPoint { X = a[0], Y = a[1], Z = a[2], S = d - Start }); }; add(Start); foreach (var p in Road) if (p.S > Start + 1 && p.S < End - 1) add(p.S); add(End);
                s.GX = (float)s.Path[0].X; s.GZ = (float)s.Path[0].Z; for (int i = 0; i < s.Path.Count; i++) Put(s._road, (float)s.Path[i].X, (float)s.Path[i].Z, i); return s;
            }
        }
        static readonly Dictionary<string, Lesson> _made = new Dictionary<string, Lesson>();
        /// <summary>The stages of the game loaded so far on this PC, with their note tables.</summary>
        public static IEnumerable<StageFile> Tables { get { return _made.Values.Select(m => m.Stage); } }
        /// <summary>Reads what the mod wrote down since the last look; true when there was something new. names: the game's own short names and what its menu calls them.</summary>
        public static bool Learn(string dir, string names)
        {
            if (!Directory.Exists(dir)) return false; bool news = false; Func<string, double> num = x => double.Parse(x, CultureInfo.InvariantCulture);
            foreach (var f in new DirectoryInfo(dir).GetFiles("*.txt"))
            {
                var id = System.IO.Path.GetFileNameWithoutExtension(f.Name); Lesson had; if (_made.TryGetValue(id, out had) && had.Stamp == f.LastWriteTimeUtc.Ticks) continue;
                try
                {
                    var l = File.ReadAllLines(f.FullName); if (l.Length < 20 || l[l.Length - 1] != "end" || !l[0].StartsWith("stage ")) continue; var a = l[0].Substring(6).Split('|'); if (a.Length != 9 || a[0] != id) continue;
                    var m = new Lesson { Id = id, Stamp = f.LastWriteTimeUtc.Ticks, Start = num(a[4]), Line = num(a[5]), End = num(a[6]) }; var known = names != null && File.Exists(names) ? File.ReadAllLines(names).Select(x => x.Split('|')).FirstOrDefault(x => x.Length == 3 && x[0] == id) : null;
                    var key = known != null ? known[1] : a[1]; if (key == "") continue; m.Known = new Known { File = id, Key = key, Menu = known != null ? num(known[2]) : num(a[2]) * 1000, Route = m.End - m.Line };
                    m.Road = l.Skip(1).Take(l.Length - 2).Select(x => x.Split(' ')).Select(p => new PathPoint { S = num(p[0]), X = num(p[1]), Y = num(p[2]), Z = num(p[3]) }).ToList();
                    m.Stage = new StageFile { Variant = id, Table = a[3], Finish = num(a[7]), Stop = num(a[8]), Build = GameLink.GameBuild(), Road = new RoadLine { Points = m.Road.Select(p => new[] { p.X, p.Z, 0, p.S }).ToList(), LengthM = m.Road[m.Road.Count - 1].S } };
                    if (had != null) _open.RemoveAll(q => q.Key == had.Known.Key); _made[id] = m; news = true;
                }
                catch (IOException) { } catch (FormatException) { } catch (IndexOutOfRangeException) { }
            }
            return news;
        }
        /// <summary>Only what is in Dir counts again.</summary>
        public static void Unlearn() { _made.Clear(); _open.Clear(); }
        static long Key_(int x, int z) { return ((long)x << 32) ^ (uint)z; }
        static void Put(Dictionary<long, List<int>> d, float x, float z, int i) { var k = Key_((int)Math.Floor(x / Box), (int)Math.Floor(z / Box)); List<int> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<int>(); l.Add(i); }
        static IEnumerable<int> In(Dictionary<long, List<int>> d, float x0, float z0, float x1, float z1)
        {
            for (int x = (int)Math.Floor(x0 / Box); x <= (int)Math.Floor(x1 / Box); x++) for (int z = (int)Math.Floor(z0 / Box); z <= (int)Math.Floor(z1 / Box); z++) { List<int> l; if (d.TryGetValue(Key_(x, z), out l)) foreach (var i in l) yield return i; }
        }
        public IEnumerable<int> ThingsIn(float x0, float z0, float x1, float z1) { return In(_things, x0, z0, x1, z1); }
        public IEnumerable<int> RoadIn(float x0, float z0, float x1, float z1) { return In(_road, x0, z0, x1, z1); }
        int Near(float x, float z, out double off)
        {
            for (float r = 40; ; r *= 2.5f) { double best = 1e18; int at = 0; foreach (var i in RoadIn(x - r, z - r, x + r, z + r)) { double dx = Path[i].X - x, dz = Path[i].Z - z, d = dx * dx + dz * dz; if (d < best) { best = d; at = i; } } if (best <= r * r || r > 2000) { off = Math.Sqrt(best); return at; } }
        }

        // ---------------------------------------------------------------- the road as notes need it
        public List<PathPoint> Copy() { return Path.Select(p => new PathPoint { X = p.X, Y = p.Y, Z = p.Z, S = p.S }).ToList(); }
        public static int Index(List<PathPoint> p, double s) { int lo = 0, hi = p.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (p[m].S <= s) lo = m; else hi = m; } return lo; }
        public static double[] At(List<PathPoint> p, double s) { int i = Index(p, s); var a = p[i]; var b = p[Math.Min(p.Count - 1, i + 1)]; double t = Math.Max(0, Math.Min(1, (s - a.S) / Math.Max(1e-6, b.S - a.S))); return new[] { a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t }; }
        /// <summary>How steep it is here, in percent; up is positive.</summary>
        public double Steep(double s) { double a = Math.Max(0, s - 12), b = Math.Min(Length, s + 12); return b - a < 1 ? 0 : (At(Path, b)[1] - At(Path, a)[1]) / (b - a) * 100; }

        // ---------------------------------------------------------------- colours
        static readonly Color[] Soil = { Color.FromArgb(58, 70, 48), Color.FromArgb(66, 82, 52), Color.FromArgb(86, 90, 64), Color.FromArgb(120, 102, 78), Color.FromArgb(92, 94, 98), Color.FromArgb(158, 166, 176), Color.FromArgb(48, 80, 104) };
        public static Color Mix(Color a, Color b, double t) { t = Math.Max(0, Math.Min(1, t)); return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        public static Color Times(Color c, double k) { return Color.FromArgb((int)Math.Min(255, c.R * k), (int)Math.Min(255, c.G * k), (int)Math.Min(255, c.B * k)); }
        public Color GroundAt(double x, double z) { int cx = (int)((x - GX) / Cell), cz = (int)((z - GZ) / Cell); byte v = cx < 0 || cz < 0 || cx >= W || cz >= H ? (byte)0 : Ground[cz * W + cx]; int k = v >> 5; return Times(Soil[Kind(k, true)], v == 0 ? 0.95 : 0.6 + (v >> 2 & 7) * 0.1); }
        public bool Snowy { get { return Surface.IndexOf("Snow", StringComparison.OrdinalIgnoreCase) >= 0 || Surface.IndexOf("Ice", StringComparison.OrdinalIgnoreCase) >= 0; } }
        int Kind(int k, bool road) { return Snowy && k != 6 ? 5 : road && (k == 0 || k == 3 || k == 4) ? 1 : k; }
        public Color RoadColor { get { return Snowy ? Color.FromArgb(206, 214, 224) : Surface.IndexOf("Tarmac", StringComparison.OrdinalIgnoreCase) >= 0 ? Color.FromArgb(104, 107, 113) : Color.FromArgb(158, 134, 102); } }
        public string SurfaceWord { get { return Snowy ? "snow" : Surface.ToLowerInvariant(); } }
        public static bool Tree(byte kind) { return kind <= 1; }

        Bitmap _top;
        /// <summary>The ground and the woods from above, one dot per cell.</summary>
        public Bitmap Top()
        {
            if (_top != null) return _top; var px = new int[W * H];
            for (int i = 0; i < px.Length; i++) { byte v = Ground[i]; int al = v & 3; if (al == 0) continue; int k = v >> 5; var c = Times(Soil[Kind(k, false)], 0.5 + (v >> 2 & 7) * 0.1); px[i] = Prem(c, al == 3 ? 255 : al == 2 ? 170 : 85); }
            foreach (var t in Things) if (t.Kind <= 2) { float r = Math.Max(0.6f, t.HX * 0.8f / Cell); int x0 = (int)((t.X - GX) / Cell - r), x1 = (int)((t.X - GX) / Cell + r), z0 = (int)((t.Z - GZ) / Cell - r), z1 = (int)((t.Z - GZ) / Cell + r); for (int z = Math.Max(0, z0); z <= Math.Min(H - 1, z1); z++) for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++) { int v = px[z * W + x], a = v >> 24 & 255; if (a == 0) continue; var c = Color.FromArgb((v >> 16 & 255) * 255 / a, (v >> 8 & 255) * 255 / a, (v & 255) * 255 / a); px[z * W + x] = Prem(Mix(c, Leaf(t), 0.55), a); } }
            var b = new Bitmap(W, H, PixelFormat.Format32bppPArgb); var d = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb); for (int z = 0; z < H; z++) Marshal.Copy(px, z * W, new IntPtr(d.Scan0.ToInt64() + (long)z * d.Stride), W); b.UnlockBits(d); return _top = b;
        }
        static int Prem(Color c, int a) { return a << 24 | c.R * a / 255 << 16 | c.G * a / 255 << 8 | c.B * a / 255; }
        /// <summary>A tree's green: firs dark, the others lighter, no two quite alike.</summary>
        public Color Leaf(Thing t) { double v = 0.82 + ((uint)(t.X * 7.3f + t.Z * 13.1f) % 32) / 32.0 * 0.4; var c = t.Kind == 0 ? Color.FromArgb(36, 66, 44) : t.Kind == 1 ? Color.FromArgb(62, 92, 44) : Color.FromArgb(76, 96, 54); return Times(Snowy ? Mix(c, Color.FromArgb(190, 200, 210), 0.22) : c, v); }
    }
}
