// ACR Recce - the co-driver's voice: the game's own recordings, read from the installed game with the game's own sound library. Nothing is copied or changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;

namespace AcrRecce
{
    /// <summary>One recording per pacenote word, in a version for the start, the middle and the end of a sentence.</summary>
    class Recordings
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public int Size; public uint Length, Offset; public int Channels, Hz, Format; public uint Decode; public int FirstSub, Subs; public IntPtr List; public int ListN; public IntPtr A, B, C, D, Key; public int Poly; public IntPtr User; public int Type;
            public IntPtr F1, F2, F3, F4, F5, F6, F7; public int FileBuffer, Order; public IntPtr Group; public uint Seek; public int SeekType, IgnoreFs; public uint Queue, Midi; public int Thread; public IntPtr Guid;
        }
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string s);
        [DllImport("fmod")] static extern int FMOD_System_Create(out IntPtr s, uint version);
        [DllImport("fmod")] static extern int FMOD_System_SetOutput(IntPtr s, int o);
        [DllImport("fmod")] static extern int FMOD_System_Init(IntPtr s, int channels, uint flags, IntPtr x);
        [DllImport("fmod")] static extern int FMOD_System_CreateSound(IntPtr s, byte[] name, uint mode, ref Info i, out IntPtr sound);
        [DllImport("fmod")] static extern int FMOD_Sound_GetSubSound(IntPtr s, int i, out IntPtr sub);
        [DllImport("fmod")] static extern int FMOD_Sound_GetLength(IntPtr s, out uint l, uint unit);
        [DllImport("fmod")] static extern int FMOD_Sound_GetFormat(IntPtr s, out int type, out int format, out int channels, out int bits);
        [DllImport("fmod")] static extern int FMOD_Sound_SeekData(IntPtr s, uint pcm);
        [DllImport("fmod")] static extern int FMOD_Sound_ReadData(IntPtr s, byte[] b, uint n, out uint got);

        public const int Hz = 48000;
        readonly IntPtr _bank; readonly Dictionary<string, List<int>>[] _sets = new Dictionary<string, List<int>>[2]; readonly Dictionary<int, float[]> _clips = new Dictionary<int, float[]>(); readonly Dictionary<string, float[]> _turned = new Dictionary<string, float[]>(); readonly Random _any = new Random();

        /// <summary>win64: the folder acr.exe is in. Throws when the game's files aren't as expected.</summary>
        public Recordings(string win64)
        {
            var root = Path.GetFullPath(Path.Combine(win64, "..", "..", "..")); var bank = Path.Combine(root, "acr", "Content", "FMod", "Desktop", "Dialogue", "General", "FMB_Pacenotes.assets.bank");
            long at; var names = Names(bank, out at);
            // every language is a run of names from A to Z. The second English co-driver is the only one with loose numbers; the first one comes right before
            var starts = new List<int> { 0 }; for (int i = 1; i < names.Length; i++) if (names[i].StartsWith("PN_A") && !names[i - 1].StartsWith("PN_A")) starts.Add(i); starts.Add(names.Length);
            int two = Enumerable.Range(0, starts.Count - 1).First(k => names.Skip(starts[k]).Take(starts[k + 1] - starts[k]).Any(n => n.StartsWith("PN_Numb"))); if (two == 0) throw new InvalidDataException("co-drivers not found");
            for (int v = 0; v < 2; v++)
            {
                var d = _sets[v] = new Dictionary<string, List<int>>();
                for (int i = starts[two - 1 + v]; i < starts[two + v]; i++)
                { var p = names[i].Split('_'); if (p.Length < 4) continue; var k = p[1] + "_" + p[3]; List<int> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<int>(); l.Add(i); } // PN_Left3-Long_Any_Mid_2
            }
            if (LoadLibrary(Path.Combine(root, "Engine", "Plugins", "fmod", "FMODStudio", "Binaries", "Win64", "fmod.dll")) == IntPtr.Zero) throw new FileNotFoundException("fmod.dll");
            IntPtr sys = IntPtr.Zero; int r = -1; foreach (uint ver in new uint[] { 0x20308, 0x20225, 0x20300 }) if ((r = FMOD_System_Create(out sys, ver)) == 0) break; if (r != 0) throw new InvalidOperationException("fmod " + r);
            FMOD_System_SetOutput(sys, 2); if ((r = FMOD_System_Init(sys, 8, 0, IntPtr.Zero)) != 0) throw new InvalidOperationException("fmod " + r); // silent: it only unpacks
            var x = new Info { Size = Marshal.SizeOf(typeof(Info)), Offset = (uint)at, Length = (uint)(new FileInfo(bank).Length - at) };
            if ((r = FMOD_System_CreateSound(sys, Encoding.UTF8.GetBytes(bank + "\0"), 0x2000 | 0x80, ref x, out _bank)) != 0) throw new InvalidOperationException("fmod " + r);
        }

        static string[] Names(string bank, out long at)
        {
            using (var f = new FileStream(bank, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var b = new byte[4 << 20]; int n = f.Read(b, 0, b.Length);
                for (int i = 0; i + 60 < n; i++)
                {
                    if (b[i] != 'F' || b[i + 1] != 'S' || b[i + 2] != 'B' || b[i + 3] != '5') continue; int count = BitConverter.ToInt32(b, i + 8), heads = BitConverter.ToInt32(b, i + 12), size = BitConverter.ToInt32(b, i + 16);
                    if (count < 5000 || count > 1000000) continue;
                    var t = new byte[size]; f.Position = i + 60L + heads; int got = 0; while (got < size) { int k = f.Read(t, got, size - got); if (k <= 0) break; got += k; }
                    at = i; return Enumerable.Range(0, count).Select(q => { int p = BitConverter.ToInt32(t, q * 4), e = Array.IndexOf(t, (byte)0, p); return Encoding.ASCII.GetString(t, p, e - p); }).ToArray();
                }
            }
            throw new InvalidDataException("no recordings in the game's file");
        }

        public bool Has(int voice, string word) { return new[] { "_Any", "_Mid", "_End", "_Start" }.Any(p => _sets[voice].ContainsKey(word + p)); }

        float[] Clip(int voice, string word, string place)
        {
            List<int> l = null; foreach (var p in new[] { place, place == "Any" ? "End" : "Mid", "End", "Mid", "Start", "Any" }) if (_sets[voice].TryGetValue(word + "_" + p, out l)) break; if (l == null) return null;
            return Take(l[_any.Next(l.Count)]);
        }
        float[] Take(int i)
        {
            float[] c; if (_clips.TryGetValue(i, out c)) return c;
            IntPtr s; uint len, got; int ty, fm, ch, bits; if (FMOD_Sound_GetSubSound(_bank, i, out s) != 0) return null; FMOD_Sound_GetLength(s, out len, 4); FMOD_Sound_GetFormat(s, out ty, out fm, out ch, out bits);
            var b = new byte[len]; FMOD_Sound_SeekData(s, 0); FMOD_Sound_ReadData(s, b, len, out got); int w = bits / 8 * Math.Max(1, ch), n = w == 0 ? 0 : (int)got / w;
            var x = new float[n]; for (int k = 0; k < n; k++) x[k] = bits == 32 ? BitConverter.ToSingle(b, k * w) : BitConverter.ToInt16(b, k * w) / 32768f;
            int a = 0, z = n; while (a < z && Math.Abs(x[a]) < 0.012f) a++; while (z > a && Math.Abs(x[z - 1]) < 0.012f) z--; a = Math.Max(0, a - 480); z = Math.Min(n, z + 1200); // words follow each other closely
            c = new float[z - a]; Array.Copy(x, a, c, 0, c.Length); return _clips[i] = c;
        }

        // He only recorded "two right". For "right two" the two words are cut out of his recordings and joined the other way round.
        // Which recordings, and where to cut (ms), was picked by trying every pair and letting a recogniser judge: corner=side word;number word
        static readonly Dictionary<string, string[]> Turned = ("Left1=Left5_Mid:2:245;Right1_Mid:1:225|Left2=Left5_Mid:2:245;Right2_End:1:160|Left3=Left5_Mid:2:245;Left3_End:3:240|Left4=LeftFlat_Mid:0:375;Right4_Mid:0:300|Left5=Left5_Mid:2:245;Right5_End:3:335|Left6=Left5_Mid:2:245;Left6_Start:1:285|" +
            "LeftHP=Left5_Mid:2:245;LeftHP_Mid:1:370|LeftOpenHP=LeftChicane_Mid:1:565;RightOpenHP_Start:1:555|LeftFlat=Left5_Mid:2:245;LeftFlat_Mid:0:375|LeftSquare=Left5_Mid:2:245;RightSquare_Mid:0:405|LeftKink=Left5_Mid:2:245;LeftKink_Mid:0:330|LeftChicane=LeftChicane_Mid:1:565;RightChicane_Mid:0:480|" +
            "Right1=Right5_Mid:1:200;Left1_Mid:2:260|Right2=RightFlat_End:3:230;Right2_End:1:160|Right3=Right4_Mid:3:300;Left3_End:3:240|Right4=RightFlat_Any:0:265;Right4_Mid:0:300|Right5=Right4_Mid:3:300;Right5_End:3:335|Right6=Right5_Mid:2:190;Left6_Start:3:260|" +
            "RightHP=Right4_End:1:160;LeftHP_Mid:1:370|RightOpenHP=RightFlat_End:1:195;RightOpenHP_Start:1:555|RightFlat=Right4_Mid:3:300;LeftFlat_Mid:0:375|RightSquare=Right5_Mid:1:200;RightSquare_Mid:0:405|RightKink=Right5_Mid:1:200;LeftKink_Mid:0:330|RightChicane=RightFlat_End:1:195;RightChicane_Mid:0:480")
            .Split('|').ToDictionary(p => p.Split('=')[0], p => p.Split('=')[1].Split(';'));
        float[] Cut(string what, bool tail)
        {
            var p = what.Split(':'); List<int> l; int nth = int.Parse(p[1]), at = int.Parse(p[2]) * 48; if (!_sets[0].TryGetValue(p[0], out l) || nth >= l.Count) return null; var x = Take(l[nth]); if (x == null || at >= x.Length - 2400) return null;
            var y = new float[tail ? x.Length - at : at]; Array.Copy(x, tail ? at : 0, y, 0, y.Length); int f = Math.Min(240, y.Length / 4); for (int i = 0; i < f; i++) { y[i] *= i / (float)f; y[y.Length - 1 - i] *= i / (float)f; } return y;
        }
        static double Loud(float[] x) { double e = 0; foreach (var v in x) e += v * v; return Math.Sqrt(e / x.Length); }
        /// <summary>"Right two", the side first. Null when it can't be made: then the recorded order is used.</summary>
        float[] SideFirst(int voice, string turn)
        {
            float[] o; if (_turned.TryGetValue(voice + turn, out o)) return o; float[] a = null, b = null; string[] t; int n; var side = turn.StartsWith("Left") ? "Left" : "Right";
            if (voice == 0) { if (Turned.TryGetValue(turn, out t)) { a = Cut(t[0], true); b = Cut(t[1], false); } }
            else if (int.TryParse(turn.Substring(side.Length), out n) && Has(1, side) && Has(1, "Numb0" + n)) { a = Clip(1, side, "Start"); b = Clip(1, "Numb0" + n, "End"); } // the second one has them as single words
            if (a != null && b != null)
            {
                float g = (float)Math.Max(0.6, Math.Min(1.3, Loud(a) / Loud(b) * 0.95)); const int over = 480; o = new float[a.Length + b.Length - over]; Array.Copy(a, o, a.Length); for (int i = 0; i < b.Length; i++) o[a.Length - over + i] += b[i] * g;
            }
            return _turned[voice + turn] = o;
        }

        /// <summary>The game's words that say these tokens: joined recordings ("three left long" in one breath) where there are some.</summary>
        public List<string> Plan(int voice, IList<string> tokens, IList<bool> numberFirst = null)
        {
            var r = new List<string>(); int corner = 0;
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                // a corner called with the side first: "<" marks it, and it can't use a joined recording, which has the number first
                if (Words.IsTurn(t)) { int k = corner++; if (numberFirst != null && k < numberFirst.Count && !numberFirst[k] && SideFirst(voice, t) != null) { r.Add("<" + t); continue; } }
                else if (numberFirst != null && i + 1 < tokens.Count && Words.IsTurn(tokens[i + 1]) && corner < numberFirst.Count && !numberFirst[corner] && SideFirst(voice, tokens[i + 1]) != null) { if (Has(voice, t)) { r.Add(t); continue; } }
                if (i + 1 < tokens.Count && Has(voice, t + "-" + tokens[i + 1])) { r.Add(t + "-" + tokens[++i]); if (Words.IsTurn(tokens[i])) corner++; continue; }
                if (t == "UpHill" && !Has(voice, t)) t = "Uphill"; if (Has(voice, t)) { r.Add(t); continue; }
                int m; if (t.StartsWith("Dist") && int.TryParse(t.Substring(4), out m)) { var near = Words.Distances.Where(d => Has(voice, "Dist" + d)).OrderBy(d => Math.Abs(d - m)).FirstOrDefault(); if (near > 0 && Math.Abs(near - m) <= 60) r.Add("Dist" + near); continue; }
                foreach (var p in new[] { "Over", "Into", "Big", "Small", "On", "Flat" }) if (t.StartsWith(p) && t.Length > p.Length && Has(voice, t.Substring(p.Length))) { if (Has(voice, p)) r.Add(p); r.Add(t.Substring(p.Length)); break; }
            }
            return r;
        }

        /// <summary>A sentence as a sound file, or null when there is nothing to say.</summary>
        public MemoryStream Sentence(int voice, IList<string> tokens, double volume, IList<bool> numberFirst = null)
        {
            var plan = Plan(voice, tokens, numberFirst); var all = new List<float[]>();
            for (int i = 0; i < plan.Count; i++) { var c = plan[i][0] == '<' ? SideFirst(voice, plan[i].Substring(1)) : Clip(voice, plan[i], plan.Count == 1 ? "Any" : i == 0 ? "Start" : i == plan.Count - 1 ? "End" : "Mid"); if (c != null) all.Add(c); }
            int n = all.Sum(c => c.Length); if (n == 0) return null; float top = Math.Max(0.05f, all.Max(c => c.Max(v => Math.Abs(v)))), g = (float)(volume * 0.95 / top);
            var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Hz); w.Write(Hz * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            foreach (var c in all) foreach (var v in c) w.Write((short)(Math.Max(-1, Math.Min(1, v * g)) * 32767)); w.Flush(); m.Position = 0; return m;
        }
    }

    /// <summary>Speaks with the game's recordings, or with a Windows voice.</summary>
    public class Speaker : ISpeaker, IDisposable
    {
        public const string One = "The game's co-driver", Two = "The game's second co-driver";
        readonly SpeechSynthesizer _s = new SpeechSynthesizer(); Recordings _rec; string _why = ""; bool _tried, _end; int _voice; double _volume = 1; string _want = ""; bool _windows;
        readonly Queue<string> _queue = new Queue<string>(); readonly object _lock = new object(); System.Media.SoundPlayer _player; volatile bool _busy; readonly Thread _thread;
        public bool Talking { get { return _busy || _s.State == SynthesizerState.Speaking; } }
        /// <summary>Why the game's recordings can't be used, or "".</summary>
        public string Why { get { return _why; } }

        public Speaker()
        {
            _s.SetOutputToDefaultAudioDevice(); Man();
            _thread = new Thread(Work) { IsBackground = true, Name = "co-driver" }; _thread.Start();
        }
        void Man() { try { _s.SelectVoiceByHints(VoiceGender.Male, VoiceAge.Adult, 0, new System.Globalization.CultureInfo("en-US")); } catch (Exception) { } }
        public string[] Voices() { return new[] { One, Two }.Concat(_s.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name)).ToArray(); }
        public void Use(Settings set)
        {
            _s.Rate = Math.Max(-10, Math.Min(10, set.Rate)); _s.Volume = Math.Max(0, Math.Min(100, set.Volume)); _want = set.Voice ?? "";
            lock (_lock) { _volume = set.Volume / 100.0; _voice = _want == Two ? 1 : 0; _windows = _want != "" && _want != One && _want != Two; Monitor.Pulse(_lock); }
            if (_windows) try { _s.SelectVoice(_want); } catch (Exception) { } else Man();
        }
        /// <summary>The game's co-driver has no word for "delete", and the corner alone would sound as if it was written: Windows says those.</summary>
        public void Say(string t) { lock (_lock) { if (!_windows && _why == "" && !t.StartsWith("delete")) { _busy = true; _queue.Enqueue(t); Monitor.Pulse(_lock); return; } } _s.SpeakAsync(t); }
        public void Stop() { lock (_lock) { _queue.Clear(); if (_player != null) _player.Stop(); } _s.SpeakAsyncCancelAll(); }
        public void Dispose() { lock (_lock) { _end = true; _queue.Clear(); if (_player != null) _player.Stop(); Monitor.Pulse(_lock); } _s.Dispose(); }

        void Work()
        {
            while (true)
            {
                string t = null; int voice; double volume;
                lock (_lock)
                {
                    while (!_end && _queue.Count == 0 && (_tried || _windows)) { _busy = false; Monitor.Wait(_lock); }
                    if (_end) return; if (_queue.Count > 0) t = _queue.Dequeue(); voice = _voice; volume = _volume;
                }
                if (!_tried)
                {
                    _tried = true; try { var g = GameLink.FindGame(); if (g == null) _why = "the game wasn't found"; else _rec = new Recordings(g); }
                    catch (Exception ex) { _why = ex.Message; }
                    if (_rec != null) try { foreach (var w in new[] { "left", "right" }) for (int i = 1; i <= 6; i++) _rec.Sentence(voice, Words.Parse(w + " " + i), 1); } catch (Exception ex) { _why = ex.Message; }
                }
                if (t == null) continue; if (_rec == null || _why != "") { _s.SpeakAsync(t); continue; }
                try
                {
                    // words he has no recording for are left out: he only knows pacenotes
                    var first = new List<bool>(); var said = Words.Parse(t, null, first); // word for word, in the order you said it
                    using (var m = _rec.Sentence(voice, said, volume, first)) if (m != null) using (var p = new System.Media.SoundPlayer(m)) { p.Load(); lock (_lock) _player = p; p.PlaySync(); lock (_lock) _player = null; }
                }
                catch (Exception ex) { _why = ex.Message; }
            }
        }
    }
}
