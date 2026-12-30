// ACR Recce - checks, run by test.bat. Uses a stage the launcher has cached, and optionally the game's stock notes for it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;

namespace AcrRecce
{
    class FakeVoice : ISpeaker { public List<string> Said = new List<string>(); public void Say(string t) { Said.Add(t); } public void Stop() { } }

    static class Tests
    {
        static Settings Auto() { return new Settings { WriteSuggestions = true, Measured = true }; }
        static int _bad;
        static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what); if (!ok) _bad++; }

        static Engine Drive(string dir, SimSource sim, Mode m, FakeVoice v, Settings set, Action<Engine, SimSource> each)
        {
            var e = new Engine(set, v, dir); e.SetMode(m); double t = 0;
            while (sim.Read().Live) { e.Tick(sim.Read(), t); if (each != null) each(e, sim); sim.Move(0.02); t += 0.02; }
            e.Finish(); return e;
        }

        /// <summary>Every word the app can write has a recording, and the recordings say what they should.</summary>
        static void Voice()
        {
            var g = GameLink.FindGame(); if (g == null) { Console.WriteLine("SKIP  the game isn't installed"); return; } var t0 = System.Diagnostics.Stopwatch.StartNew(); var r = new Recordings(g); Console.WriteLine("      opened in " + t0.ElapsedMilliseconds + " ms");
            for (int v = 0; v < 2; v++)
            {
                var none = Words.All.Where(w => r.Plan(v, new[] { w }).Count == 0).ToList(); Console.WriteLine("      co-driver " + (v + 1) + " has no recording for: " + string.Join(" ", none));
                Check(none.Count(Words.IsTurn) == 0 && !none.Contains("Caution") && !none.Contains("DontCut") && !none.Contains("Tightens") && !none.Contains("Long") && !none.Contains("OverCrest"), "co-driver " + (v + 1) + ": every corner and the common words are there");
            }
            var info = SpeechRecognitionEngine.InstalledRecognizers().First(x => x.Culture.Name == "en-US"); var all = new[] { "left", "right" }.SelectMany(s => "one two three four five six".Split(' ').SelectMany(n => new[] { n + " " + s, s + " " + n })).ToArray(); int same = 0, first = 0, heard = 0;
            foreach (var side in new[] { "left", "right" }) foreach (var n in new[] { "two", "three", "four", "five", "six" })
                    using (var e = new SpeechRecognitionEngine(info))
                    {
                        e.UpdateRecognizerSetting("AdaptationOn", 0); e.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(all)))); var m = r.Sentence(0, Words.Parse(n + " " + side), 1); var b = m.ToArray(); int pad = 48000; var o = new byte[b.Length + 2 * pad]; Array.Copy(b, 0, o, 0, 44); Array.Copy(b, 44, o, 44 + pad, b.Length - 44); Array.Copy(BitConverter.GetBytes(o.Length - 8), 0, o, 4, 4); Array.Copy(BitConverter.GetBytes(o.Length - 44), 0, o, 40, 4);
                        string got = ""; e.SpeechRecognized += (q, a) => got = a.Result.Text; e.SpeechRecognitionRejected += (q, a) => { if (a.Result.Alternates.Count > 0) got = a.Result.Alternates[0].Text; }; e.SetInputToWaveStream(new MemoryStream(o)); e.Recognize(); if (got == "") continue; heard++; if (string.Join(",", Words.Parse(got)) == string.Join(",", Words.Parse(n + " " + side))) same++; if (got == n + " " + side) first++;
                    }
            // and the other way round, from the same recordings: he repeats a corner the way it was called
            var kinds = "one two three four five six hairpin square flat kink chicane".Split(' '); var any = new[] { "left", "right" }.SelectMany(s => kinds.SelectMany(n => new[] { n + " " + s, s + " " + n })).ToArray();
            for (int v = 0; v < 2; v++) foreach (var sideFirst in new[] { true, false })
            {
                int good = 0, swapped = 0, other = 0, made = 0; var odd = "";
                using (var e = new SpeechRecognitionEngine(info))
                {
                    e.UpdateRecognizerSetting("AdaptationOn", 0); e.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(any)))); string got = ""; e.SpeechRecognitionRejected += (q, a) => { if (a.Result.Alternates.Count > 0) got = a.Result.Alternates[0].Text; };
                    foreach (var side in new[] { "left", "right" }) foreach (var n in kinds.Take(v == 0 ? 11 : 6))
                    {
                        var call = sideFirst ? side + " " + n : n + " " + side; var f = new List<bool>(); var tk = Words.Parse(call, null, f); if (r.Plan(v, tk, f)[0].StartsWith("<") == sideFirst) made++;
                        var b = r.Sentence(v, tk, 1, f).ToArray(); int pad = 80000; var o = new byte[b.Length + 2 * pad]; Array.Copy(b, 0, o, 0, 44); Array.Copy(b, 44, o, 44 + pad, b.Length - 44); Array.Copy(BitConverter.GetBytes(o.Length - 8), 0, o, 4, 4); Array.Copy(BitConverter.GetBytes(o.Length - 44), 0, o, 40, 4);
                        got = ""; e.SetInputToWaveStream(new MemoryStream(o)); var z = e.Recognize(); if (z != null) got = z.Text; if (got == call) good++; else { odd += "  " + call + ">" + got; if (string.Join(",", Words.Parse(got)) == string.Join(",", tk)) swapped++; else other++; }
                    }
                }
                Check(made == (v == 0 ? 22 : 12) && swapped == 0, "co-driver " + (v + 1) + (sideFirst ? " says the side first when you do" : " says the number first when you do") + ": " + good + " heard right, " + swapped + " the other way round, " + other + " unclear" + odd);
            }
            var fst = new List<bool>(); var two = Words.Parse("caution right two long into three left 100", null, fst); Check(string.Join(" ", r.Plan(0, two, fst)) == "Caution <Right2 Long Into-Left3 Dist100", "both orders in one sentence: " + string.Join(" ", r.Plan(0, two, fst)));
            Check(heard >= 6 && same >= heard * 0.7, "the recordings say the right corner: " + same + " of the " + heard + " a recogniser could make out, " + first + " with the number first");
            var full = r.Sentence(0, Words.Parse("three left long don't cut 100 into four right"), 0.8); Check(full != null && full.Length > 48000 * 2 * 1.5 && full.Length < 48000 * 2 * 7, "a whole sentence lasts " + (full.Length / 96000.0).ToString("0.0") + " s: " + string.Join(" ", r.Plan(0, Words.Parse("three left long don't cut 100 into four right"))));
        }

        /// <summary>Changing notes afterwards, and starting new ones over old.</summary>
        static void Edit()
        {
            var dir = Path.Combine(Path.GetTempPath(), "acr-edit-" + Guid.NewGuid().ToString("N")); var set = new Settings { WriteSuggestions = true };
            var e = Drive(dir, new SimSource(SimSource.MadeUp(), "Edit", 60, false, 0), Mode.Recce, new FakeVoice(), set, null); int c = e.Book.Notes.Count; Check(e.Fresh && c > 3, "a first recce makes new notes: " + c); var file = e.Book.File; e.SetMode(Mode.Off); e.Open(Notebook.Load(file)); Check(!e.Fresh, "opened later they are old notes"); var ed = new Editor(e);
            Func<string> all = () => string.Join(" / ", e.Book.Notes.Select(n => (int)n.S + " " + Words.Say(n))); var was = all(); var t = e.Book.Notes.First(n => n.IsTurn); bool left = t.Dir < 0; t.Tokens.RemoveAll(q => !Words.IsTurn(q)); was = all();
            ed.Side(t, !left); Check(t.Dir == (left ? 1 : -1), "other side"); ed.Grade(t, "2"); ed.Extra(t, "DontCut"); ed.Extra(t, "Caution"); ed.Distance(t, 100); ed.Extra(t, "Long"); ed.Extra(t, "Into"); Check(string.Join(",", t.Tokens) == "Into,Caution," + (left ? "Right2" : "Left2") + ",DontCut,Long,Dist100", "extras go where they are said: " + Words.Show(t));
            ed.Extra(t, "Into"); ed.Distance(t, 0); Check(string.Join(",", t.Tokens) == "Caution," + (left ? "Right2" : "Left2") + ",DontCut,Long", "and come off again"); Check(ed.Text(t, "three left opens 80") == "" && string.Join(",", t.Tokens) == "Left3,Opens,Dist80" && t.NumberFirst, "typed, number first"); Check(ed.Text(t, "left banana") != "" && ed.Text(t, "left 3 right 4") != "" && ed.Text(t, "") != "" && t.Tokens[0] == "Left3", "nonsense changes nothing");
            ed.Keep("Move"); double far = e.Book.Notes.Last().End + 5; for (double s = t.S; s < far + 40; s += 7) ed.Drag(t, s); ed.Drag(t, 1e9); ed.Dropped(); Check(e.Book.Notes.IndexOf(t) >= c - 3 && e.Book.Notes.Zip(e.Book.Notes.Skip(1), (x, y) => x.S <= y.S).All(x => x) && t.End <= e.Book.Length + 0.01, "dragged past the end it stops there, and the order follows"); ed.Drag(t, -50); Check(t.S == 0 && e.Book.Notes[0] == t, "and at the start");
            ed.Remove(t); Check(e.Book.Notes.Count == c - 1 && Notebook.Load(file).Notes.Count == c - 1, "deleted and saved"); var a = ed.Add(e.Book.Length / 2); Check(a.IsTurn && e.Book.Notes.Contains(a), "a note added in the middle: " + Words.Show(a)); int steps = 0; while (ed.Undo() != null) steps++; Check(all() == was && Notebook.Load(file).Notes.Count == c, "undo takes back all " + steps + " steps"); Check(Directory.GetFiles(Path.Combine(dir, "backup")).Length > 0, "a copy from before is kept");
            // the same stage again: old notes, then new ones over them
            var e2 = new Engine(set, new FakeVoice(), dir); var sim = new SimSource(SimSource.MadeUp(), "Edit", 60, false, 0); e2.SetMode(Mode.Recce); double time = 0; Action<double> go = m => { while (sim.S < m) { e2.Tick(sim.Read(), time); sim.Move(0.02); time += 0.02; } }; go(40); Check(e2.Book != null && !e2.Fresh && e2.Book.Notes.Count == c, "driving it again opens the old notes");
            var q1 = e2.Do(Act.New); Check(q1.Contains("again") && e2.Book.Notes.Count == c, "new notes: asks first"); var q2 = e2.Do(Act.New); Check(e2.Book != null && e2.Book.File != file && e2.Fresh && e2.Book.Notes.Count == 0 && Notebook.Load(file).Notes.Count == c, "second press begins a new notebook, the old one stays: " + q2); go(90); Check(e2.Fresh && e2.Book.Title == "Notes 2", "and it goes on in the new one"); go(500); Check(e2.Do(Act.New).StartsWith("Restart"), "not in the middle of a stage"); e2.Finish(); Directory.Delete(dir, true);
        }

        /// <summary>Several notebooks for one stage.</summary>
        static void Hand()
        {
            var dir = Path.Combine(Path.GetTempPath(), "acr-hand-" + Guid.NewGuid().ToString("N")); var road = SimSource.MadeUp(); double len = road[road.Count - 1][3]; var set = new Settings(); string bad; Note c; const string Name = "Nowhere - Made Up @ 48° 0'24.51\"N 7° 8'0.68\"E";
            var line = road.Select(p => new PathPoint { X = p[0], Y = p[2], Z = p[1], S = p[3] }).ToList();
            Func<string, double, double, Engine> drive = (stage, from, to) => { var e = new Engine(set, new FakeVoice(), dir); e.SetRoad(line); e.GameStage = stage; var sim = new SimSource(road, "Hand", 60, false, 0); sim.S = from; e.SetMode(Mode.Recce); double t = 0; Sample s; while (sim.S < to && (s = sim.Read()).Live) { if (e.Book != null) e.Book.StageM = len; e.Tick(s, t += 0.02); sim.Move(0.02); } e.SetMode(Mode.Off); e.Save(); return e; };
            // a stage nobody drove: kilometres only
            var en = new Engine(set, new FakeVoice(), dir); var one = en.ByHand(Name, len); en.Open(one); var ed = new Editor(en); Check(one.NoRoad && one.Name == "Nowhere - Made Up" && Engine.Books(dir).Count == 1, "a stage that was never driven: " + one.Name);
            Check(ed.Next(0, out c) == 0 && c == null, "it begins at the start"); var n = ed.Write(120, "left 4 long 100", out bad); Check(n != null && bad == "" && n.S == 120 && Words.Say(n) == "left four long 100", "written at 120 m: " + (n == null ? bad : Words.Say(n)));
            Check(Math.Abs(ed.Next(n.End, out c) - n.End - 100) < 0.1, "the next one goes 100 m on, as the note says"); n = ed.Write(300, "R3 > into L5", out bad); Check(n == null && bad.Length > 0 || one.Notes.Count == 3, "short forms: " + bad); while (one.Notes.Count > 1) one.Notes.RemoveAt(1);
            n = ed.Write(300, "r3 tightens into l5 crest", out bad); Check(one.Notes.Count == 3 && one.Notes[1].Tokens[0] == "Right3" && one.Notes[2].Tokens.Contains("Left5") && one.Notes[2].S > one.Notes[1].S, "one line, two corners, two notes: " + bad);
            Check(ed.Write(301, "left 2", out bad) == null && bad.Contains("already"), "not two in one place: " + bad); Check(ed.Write(len + 900, "left 2", out bad) == null && bad.Contains("ends"), bad); Check(ed.Write(500, "banana", out bad) == null && bad.Contains("banana"), bad); Check(ed.Write(500, "", out bad) == null, bad);
            ed.MoveTo(one.Notes[0], 150); Check(one.Notes[0].S == 150, "moved by its kilometres"); ed.Undo(); Check(one.Notes[0].S == 120, "and back"); ed.Undo(); Check(en.Book.Notes.Count == 1, "undo takes the whole line back"); ed.Write(300, "r3 tightens into l5 crest", out bad); var was = string.Join("/", en.Book.Notes.Select(q => (int)q.S + Words.Say(q)));
            Check(StageOf(dir).Count == 1 && Engine.InMenu(Engine.Stages(Engine.Books(dir)), Name, len) != null, "the game's menu finds it"); Check(Engine.InMenu(Engine.Stages(Engine.Books(dir)), Name.Replace("Made Up", "Made Up Reverse"), len) == null, "but not for the same circuit the other way round");
            // the first drive brings the road, and nothing that was written is lost
            var other = drive("Nowhere - Elsewhere @ 1", 0, 150); Check(other.Book.File != one.File && other.Book.Notes.Count == 0, "another stage doesn't take it"); File.Delete(other.Book.File);
            var d = drive(Name, 0, 250); Check(d.Book != null && d.Book.File == one.File && !d.Book.NoRoad, "the first drive opens it"); Check(string.Join("/", d.Book.Notes.Select(q => (int)q.S + Words.Say(q))) == was, "with every note where you put it"); Check(Math.Abs(d.Book.Length - len) < 40, "and the whole road: " + (int)d.Book.Length + " of " + (int)len + " m"); Check(d.Book.Shapes.Count > 3, d.Book.Shapes.Count + " corners to choose from");
            var far = road[road.Count / 2]; double off, at = Locate.Find(d.Book.Path, far[0], far[2], far[1], 0, 1e9, out off); Check(off < 2 && Math.Abs(at - far[3]) < 15, "the middle of the stage is where it should be: " + off.ToString("0.0") + " m off, " + (at - far[3]).ToString("0.0") + " m along");
            d = drive(Name, 0, 250); Check(d.Book.File == one.File && Engine.Books(dir).Count == 1, "the second drive opens the same one");
            // on a known road it goes from corner to corner
            var e2 = new Engine(set, new FakeVoice(), dir); var two = e2.ByHand(Name, len); Check(!two.NoRoad && two.Title == "Notes 2" && two.Notes.Count == 0 && two.Length > len * 0.9, "by hand on a known stage: a second set with its road"); e2.Open(two); ed = new Editor(e2); int k = 0; double s0 = ed.Next(0, out c); while (c != null && k < 99) { var w = ed.Write(s0, Words.Say(c), out bad); if (w == null || w.S != c.S || w.Len != c.Len) break; k++; s0 = ed.Next(w.End, out c); }
            Check(k == two.Shapes.Count && k > 3, "every corner gets its note, one after the other: " + k + " of " + two.Shapes.Count + " " + bad); Check(two.Reach > len * 0.7, "it knows how far you wrote");
            // a stage left half way gets the rest of its road
            foreach (var f in Directory.GetFiles(dir, "*.json")) File.Delete(f); var half = Drive(dir, new SimSource(road, "Hand", 60, false, 0), Mode.Recce, new FakeVoice(), new Settings { WriteSuggestions = true }, null); var hb = half.Book; half.Save(); hb = Notebook.Load(hb.File); hb.Path.RemoveAll(p => p.S > len * 0.5); hb.Notes.RemoveAll(q => q.End > len * 0.5); hb.Shapes.RemoveAll(q => q.End > len * 0.5); hb.Scanned = Math.Min(hb.Scanned, len * 0.5); double l0 = hb.Length; int n0 = hb.Notes.Count; hb.Save(dir);
            d = drive("", 0, 100); Check(d.Book.File == hb.File && d.Book.Length > len - 40 && d.Book.Notes.Count == n0, "half a stage: the rest of the road is added, " + (int)l0 + " to " + (int)d.Book.Length + " m, notes untouched"); Check(Math.Abs(d.Book.Driven - l0) < 5 && d.Book.Shapes.Any(q => q.S > l0 + 50), "still counted as written up to " + (int)d.Book.Driven + " m, with the corners after it to choose from");
            bool grows = true; for (int i = 1; i < d.Book.Path.Count; i++) if (d.Book.Path[i].S <= d.Book.Path[i - 1].S || d.Book.Path[i].S - d.Book.Path[i - 1].S > 12) grows = false; Check(grows, "no hole where the two meet");
            set.WriteSuggestions = true; d = drive("", l0 - 100, len - 5); set.WriteSuggestions = false; Check(d.Book.File == hb.File && d.Book.Notes.Count > n0 && d.Book.Driven > len - 60, "driving on writes the corners as they come: " + d.Book.Notes.Count + " notes"); Directory.Delete(dir, true);
        }
        /// <summary>The game's own stages, known before they are driven.</summary>
        static void Real()
        {
            if (!HasStages) { Console.WriteLine("SKIP  real: needs the full stage files in game\\stages"); return; } var home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game"); Scene.Dir = Path.Combine(home, "stages"); var list = File.ReadAllLines(Path.Combine(home, "stages.txt")).Where(l => l.Contains("|")).Select(l => new { key = l.Substring(0, l.LastIndexOf('|')), m = double.Parse(l.Substring(l.LastIndexOf('|') + 1), System.Globalization.CultureInfo.InvariantCulture) }).ToList();
            var set = new Settings(); var top = Path.Combine(Path.GetTempPath(), "acr-real-" + Guid.NewGuid().ToString("N")); int known = 0, holes = 0, few = 0, wrong = 0, thin = 0; var bad = new List<string>(); var keys = new HashSet<string>();
            foreach (var q in list)
            {
                var sc = Scene.For(q.key, q.m); if (sc == null) { if (!q.key.StartsWith("Livigno")) bad.Add("no file: " + q.key); continue; } known++; if (sc.Key != q.key || !keys.Add(sc.Key)) { wrong++; bad.Add("mixed up: " + q.key); }
                for (int i = 1; i < sc.Path.Count; i++) { double d = sc.Path[i].S - sc.Path[i - 1].S; if (d <= 0 || d > 9 || Math.Abs(sc.Path[i].Y - sc.Path[i - 1].Y) > d * 0.5) { holes++; bad.Add(q.key + " hole at " + (int)sc.Path[i].S + ": " + d.ToString("0.0")); break; } }
                double line = sc.Sectors.Sum(); if (Math.Abs(sc.Length - sc.Lead - line) > 60) { wrong++; bad.Add(q.key + " length " + (int)(sc.Length - sc.Lead) + " but the sectors say " + (int)line); }
                var b = new Notebook { Stage = q.key, StageM = q.m, NoRoad = true }; Engine.GiveRoad(b); if (b.Shapes.Count < b.Length / 400) { few++; bad.Add(q.key + " corners: " + b.Shapes.Count); } if (sc.Things.Length < 500 || sc.Things.All(t => t.Kind == 3)) { thin++; bad.Add(q.key + " things " + sc.Things.Length); }
            }
            Check(list.Count == 60 && known == 58, known + " of " + list.Count + " stages come with their road"); Check(holes == 0, "no road has a hole or a step"); Check(wrong == 0, "each is its own stage, as long as the game measures it"); Check(few == 0, "each has its corners"); Check(thin == 0, "each has its trees and bushes"); foreach (var x in bad.Take(12)) Console.WriteLine("      " + x);
            // three of them from the list to the first drive
            int no = 0; foreach (var pick in new[] { "Sommet de Munster", "Elatia Reverse", "Vargåsvägen South", "Mézien - St. Geniez" })
            {
                var q = list.First(z => z.key.Substring(0, z.key.LastIndexOf('@')).Trim().EndsWith(" - " + pick)); var sc = Scene.For(q.key, q.m); var dir = Path.Combine(top, "s" + no++); var e = new Engine(set, new FakeVoice(), dir); var n = e.ByHand(q.key, q.m); e.Open(n); var ed = new Editor(e);
                Check(!n.NoRoad && n.Shapes.Count > 10 && Math.Abs(n.Length - sc.Length) < 1 && n.Reach == 0, pick + ": opened without a drive, " + (int)n.Length + " m and " + n.Shapes.Count + " corners"); int c = ed.FillIn(); Check(c > 10 && n.Notes.Count == c && ed.FillIn() == 0, c + " corners filled in, not twice"); ed.Undo(); Check(e.Book.Notes.Count == 0, "undo takes them away"); ed.FillIn(); ed.Grade(e.Book.Notes[2], "2"); e.Save(); var was = string.Join("/", e.Book.Notes.Select(z => (int)z.S + Words.Say(z)));
                var road = sc.Path.Select(p => new[] { p.X, p.Z, p.Y, p.S }).ToList(); var line = sc.Path.Select(p => new PathPoint { X = p.X, Y = p.Y, Z = p.Z, S = p.S }).ToList();
                foreach (var name in new[] { q.key, "" }) { var d = new Engine(set, new FakeVoice(), dir); d.SetRoad(line); d.GameStage = name; d.GameM = Math.Round(Scene.Route(q.key) / 100) * 100; var sim = new SimSource(road, "Car " + no, 60, false, 0); d.SetMode(Mode.Recce); double t = 0; while (sim.S < 300) { d.Tick(sim.Read(), t += 0.02); sim.Move(0.02); } d.SetMode(Mode.Off); d.Save(); Check(d.Book != null && d.Book.File == n.File && d.Book.Track != "" && string.Join("/", d.Book.Notes.Select(z => (int)z.S + Words.Say(z))) == was && Engine.Books(dir).Count == 1, "the first drive opens them, as they were" + (name == "" ? ", also when the menu's name is not known" : "")); }
                // another stage that begins in the same place must not take them
                var o = new Engine(set, new FakeVoice(), dir); o.SetRoad(line); o.GameM = Scene.Route(q.key) + 2500; var far = new SimSource(road, "Car " + no, 60, false, 0); o.SetMode(Mode.Recce); double u = 0; while (far.S < 200) { o.Tick(far.Read(), u += 0.02); far.Move(0.02); } o.SetMode(Mode.Off); Check(o.Book != null && o.Book.File != n.File, "a longer stage from the same start gets notes of its own");
            }
            // notes from a drive that stopped half way, and notes with kilometres only from before
            { var q = list.First(z => z.key.Contains("Sommet de Munster")); var sc = Scene.For(q.key, q.m); var dir = Path.Combine(top, "half"); var b = new Notebook { Track = "T", Name = "T", Stage = q.key, StageM = q.m, Hand = 1, HandSure = true, Version = 2 }; b.Path = sc.Copy().Where(p => p.S < 2500).ToList(); b.Notes.Add(new Note { S = 400, Len = 40, Tokens = new List<string> { "Left3" }, Spoken = true }); b.Save(dir); var e = new Engine(set, new FakeVoice(), dir); e.Open(Notebook.Load(b.File)); Check(Math.Abs(e.Book.Length - sc.Length) < 5 && e.Book.Notes.Count == 1 && e.Book.Notes[0].S == 400 && Math.Abs(e.Book.Driven - 2500) < 5 && e.Book.Shapes.Any(z => z.S > 4000), "a half driven stage gets its other half: " + (int)e.Book.Length + " m"); double l = e.Book.Length; Check(!Engine.GiveRoad(e.Book) && e.Book.Length == l, "only once"); Check(Directory.GetFiles(Path.Combine(dir, "backup")).Length == 1, "with a copy kept from before");
              var old = new Notebook { Name = "Old", Stage = q.key, StageM = q.m, NoRoad = true, Driven = 0, Version = 2 }; old.Notes.Add(new Note { S = 900, Len = 30, Tokens = new List<string> { "Right5" }, Spoken = true }); old.Save(dir); e.Open(Notebook.Load(old.File)); Check(!e.Book.NoRoad && e.Book.Notes[0].S == 900 && e.Book.Path.Count > 100, "notes written with kilometres only get their map"); Check(Engine.SameStage(e.Book, Notebook.Load(b.File)), "driven and never driven are one stage in the list"); }
            Directory.Delete(top, true); Scene.Dir = null;
        }
        static bool HasStages { get { return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game", "stages", "index.txt")); } }
        /// <summary>Notes carried between stages that run over the same road.</summary>
        static void Shares()
        {
            var dir = Path.Combine(Path.GetTempPath(), "acr-share-" + Guid.NewGuid().ToString("N")); Scene.Dir = null; Scene.Unlearn(); var road = new List<PathPoint>(); double x = 0, z = 0, h = 0; for (double d = 0; d <= 9000; d += 2) { road.Add(new PathPoint { S = d, X = x, Y = 50 + d * 0.03, Z = z }); h += Math.Sin(d / 90) * 0.03; x += Math.Cos(h) * 2; z += Math.Sin(h) * 2; }
            Func<double, double, bool, double, List<PathPoint>> cut = (a, b, back, side) => { var p = road.Where(q => q.S >= a && q.S <= b).Select(q => new PathPoint { X = q.X, Y = q.Y, Z = q.Z + side, S = back ? b - q.S : q.S - a }).ToList(); if (back) p.Reverse(); return p; };
            Func<string, List<PathPoint>, Notebook> book = (name, p) => { var b = new Notebook { Name = name, Track = name, Stage = name, StageM = p[p.Count - 1].S, Path = p, Hand = 1, HandSure = true, Version = 2, Title = "Notes 1", Driven = 0 }; b.Save(dir); return b; }; Action<Notebook, double, string> say = (b, s, t) => { var f = new List<bool>(); b.Notes.Add(new Note { S = s, Len = 30, Tokens = Words.Parse(t, null, f), Spoken = true, NumberFirst = f.Count > 0 && f[0] }); }; Func<Notebook, string> all = b => string.Join(" / ", b.Notes.Select(n => Math.Round(n.S / 5) * 5 + " " + Words.Show(n)));
            var full = book("Full", cut(0, 9000, false, 0)); var tail = book("Tail", cut(4000, 9000, false, 1.5)); var head = book("Head", cut(0, 5000, false, -1.5)); var rev = book("Back", cut(0, 9000, true, 0)); var st = Share.Same(tail.Path, full.Path);
            Check(st != null && st.From0 < 5 && Math.Abs(st.To0 - 4000) < 12 && Math.Abs(st.To1 - 9000) < 12, "a short stage is found on the long one: " + (st == null ? "-" : (int)st.To0 + " to " + (int)st.To1)); Check(Share.Same(full.Path, rev.Path) == null, "the other direction is never taken for the same"); st = Share.Same(head.Path, tail.Path); Check(st != null && Math.Abs(st.From0 - 4000) < 12 && Math.Abs(st.Length - 1000) < 25, "two short ones share only the middle"); Check(Share.Same(book("Else", cut(0, 5000, false, 60)).Path, full.Path) == null, "a road beside it is another road");
            say(full, 1000, "left 3 long"); say(full, 3950, "right 2"); say(full, 4200, "into caution 4 left dont cut 100"); say(full, 7000, "right 5 over crest"); say(full, 8950, "finish"); full.Driven = 9000; full.Save(dir); var e = new Engine(new Settings(), new FakeVoice(), dir); int gone, n0 = e.Bring(Notebook.Load(full.File), tail, out gone); tail = Notebook.Load(tail.File); Check(n0 == 3 && gone == 0 && Math.Abs(tail.Notes[0].S - 200) < 3 && Math.Abs(tail.Notes[1].S - 3000) < 3 && Words.IsTurn(tail.Notes[0].Tokens[1]) && tail.Notes[0].Tokens[0] == "Caution" && tail.Notes[0].NumberFirst && tail.Notes[2].Tokens.Contains("Finish"), "long to short, at the same corners: " + all(tail)); Check(Math.Abs(tail.Reach - 5000) < 15 && Notebook.Load(full.File).Notes.Count == 5, "written to the end, and the long one is untouched");
            // short to long: only its part changes
            tail.Notes[1].Tokens = new List<string> { "Right3" }; tail.Save(dir); say(tail, 1500, "left 6"); tail.Sort(); tail.Save(dir); var fresh = Notebook.Load(full.File); int n1 = e.Bring(Notebook.Load(tail.File), fresh, out gone); fresh = Notebook.Load(full.File); Check(n1 == 4 && fresh.Notes.Count == 6 && fresh.Notes[0].Tokens[0] == "Left3" && fresh.Notes[1].Tokens[0] == "Right2" && fresh.Notes[4].Tokens[0] == "Right3" && fresh.Notes.Count(q => q.Tokens.Contains("Finish")) == 1, "short to long: the start stays, the rest is new: " + all(fresh)); Check(fresh.Deleted.Any(q => q.Tokens[0] == "Right5" && q.Gone != null) && fresh.Deleted.Count == gone && Directory.GetFiles(Path.Combine(dir, "backup")).Length > 0, "what made room can be brought back: " + gone); int was = fresh.Notes.Count; e.Bring(Notebook.Load(tail.File), fresh, out gone); Check(Notebook.Load(full.File).Notes.Count == was && gone == 0, "twice the same changes nothing");
            // a finish in the middle, a half written one, and undo
            say(head, 4900, "slow down"); head.Notes[0].Tokens.Add("StopAtMarshals"); say(head, 4600, "left 5"); say(head, 300, "right 1"); head.Sort(); head.Driven = 5000; head.Save(dir); var empty = book("Full", cut(0, 9000, false, 0)); e.Bring(Notebook.Load(head.File), empty, out gone); empty = Notebook.Load(empty.File); Check(empty.Notes.Count == 2 && Math.Abs(empty.Reach - 5000) < 15 && !empty.Late, "a short stage's finish isn't copied into the middle: " + all(empty)); var late = book("Full", cut(0, 9000, false, 0)); e.Bring(Notebook.Load(tail.File), late, out gone); late = Notebook.Load(late.File); Check(late.Late, "notes for the end only: the start still has to be written");
            head.Notes.RemoveAll(q => q.S > 1000); head.Driven = 1000; head.Save(dir); e.Open(Notebook.Load(full.File)); var ed = new Editor(e); var before = all(e.Book); ed.Keep("Copy"); e.Bring(Notebook.Load(head.File), Notebook.Load(full.File), out gone); Check(all(e.Book) != before && e.Book.Notes.Any(q => q.Tokens[0] == "Right2") && !e.Book.Notes.Any(q => q.Tokens[0] == "Left3" && q.S < 990), "half written: only that far is changed: " + all(e.Book)); ed.Undo(); Check(all(e.Book) == before && all(Notebook.Load(full.File)) == before, "undo takes it back");
            Check(Share.Family("SwedenS3FredriksbergCu1Reverse") == Share.Family("SwedenS3FredriksbergFullReverse") && Share.Family("AlsaceS2MunsterShort2Forward") != Share.Family("AlsaceS2MunsterFullReverse") && Share.Family("Test") == null, "stages of one valley by their names"); Scene.Names = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game", "names.txt"); var kin = Scene.Kin("Alsace - Sommet de Munster  @ 48° 0'24.51\"N 7° 8'0.68\"E"); Check(kin.Count == 2 && kin.All(k => k.Key.Contains("Luttenbach") || k.Key.Contains("Montée")), "Sommet de Munster belongs to " + string.Join(" and ", kin.Select(k => k.Key.Split('@')[0].Trim())));
            { // two stages from a mod, loaded in the game: no list knows them
                var ic = System.Globalization.CultureInfo.InvariantCulture; Action<string, string, double, double> made = (id, key, from, to) => File.WriteAllText(Path.Combine(dir, id + ".txt"), string.Format(ic, "stage {0}|{1}|{2:0.00}|/Game/DT_{0}|{3:0.00}|{3:0.00}|{4:0.00}|0|0\n", id, key, (to - from) / 1000, from, to) + string.Join("\n", road.Select(p => string.Format(ic, "{0:0.00} {1:0.00} {2:0.00} {3:0.00}", p.S, p.X, p.Y, p.Z))) + "\nend\n"); made("ModHill", "Modland - Hill @ 1", 0, 9000); made("ModTop", "Modland - Top @ 2", 4000, 9000); Scene.Learn(dir, Scene.Names);
                var k2 = Scene.Kin("Modland - Top @ 2"); var s3 = k2.Count == 1 ? Share.Same(Scene.For("Modland - Top @ 2", 5000).Path, Scene.For(k2[0].Key, k2[0].Value).Path) : null; Check(s3 != null && Math.Abs(s3.To0 - 4000) < 12, "stages from a mod are found by their roads"); Scene.Unlearn();
            }
            if (HasStages) // every stage of the game against the others of its valley, there and back
            {
                Scene.Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game", "stages"); int pairs = 0, back = 0, notes = 0, far = 0; double worst = 0, off; var bad = new List<string>(); var made = new Dictionary<string, Notebook>();
                Func<string, double, Notebook> get = (k, m) => { Notebook b; if (made.TryGetValue(k, out b)) return b; b = new Notebook { Stage = k, StageM = m, NoRoad = true }; Engine.GiveRoad(b); foreach (var c in b.Shapes.Where(q => q.IsTurn)) b.Notes.Add(new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens) }); b.Driven = -1; return made[k] = b; };
                foreach (var l in File.ReadAllLines(Scene.Names).Select(q => q.Split('|')).Where(q => q.Length == 3)) foreach (var k in Scene.Kin(l[1]))
                    {
                        var a = get(l[1], double.Parse(l[2])); var b = get(k.Key, k.Value); var s1 = Share.Same(a.Path, b.Path); bool shorts = !l[0].Contains("Full") && Scene.FileOf(k.Key).Contains("Full") == false; if (s1 == null) { if (!shorts) bad.Add(l[0] + " and " + k.Key + ": nothing in common"); continue; } pairs++;
                        foreach (var n in Share.Carry(a, b.Path, s1)) { notes++; var p = Scene.At(b.Path, n.S); Locate.Find(a.Path, p[0], p[1], p[2], 0, 1e9, out off); worst = Math.Max(worst, off); if (off > 8) far++; }
                        var there = Share.Carry(a, b.Path, s1); var tmp = new Notebook { Path = b.Path, Notes = there }; var s2 = Share.Same(b.Path, a.Path); var home = s2 == null ? new List<Note>() : Share.Carry(tmp, a.Path, s2); if (Math.Abs(home.Count - there.Count) <= 1 && home.All(n => a.Notes.Any(q => (Math.Abs(q.S - n.S) < 15 || n.S < s1.From0 + 15 && q.S < n.S && Math.Abs(q.End - n.End) < 15) && q.Tokens.SequenceEqual(n.Tokens)))) back++; else bad.Add(l[0] + " and " + k.Key + ": " + there.Count + " there, " + home.Count + " back");
                    }
                Check(pairs >= 100 && bad.Count == 0, pairs + " pairs of stages share road"); Check(far == 0 && notes > 1000, notes + " notes carried, at most " + worst.ToString("0.0") + " m beside the road"); Check(back == pairs, back + " of " + pairs + " come back to the same corners"); foreach (var q in bad.Take(10)) Console.WriteLine("      " + q);
            }
            { var f = Path.Combine(dir, "held.json"); Json.Write(f, "old"); var held = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read); var th = new System.Threading.Thread(() => { System.Threading.Thread.Sleep(200); held.Dispose(); }); th.Start(); bool ok = true; try { Json.Write(f, "new"); } catch (IOException) { ok = false; } th.Join(); Check(ok && Json.Read<string>(f) == "new" && !File.Exists(f + ".tmp"), "a file another program holds for a moment is still saved"); }
            Scene.Dir = null; Scene.Unlearn(); Directory.Delete(dir, true);
        }
        /// <summary>What the mod writes down when a stage loads, turned into its road and its note table.</summary>
        static void Learn()
        {
            var top = Path.Combine(Path.GetTempPath(), "acr-learn-" + Guid.NewGuid().ToString("N")); var dir = Path.Combine(top, "learned"); var ic = System.Globalization.CultureInfo.InvariantCulture; Directory.CreateDirectory(dir); Scene.Dir = null; Scene.Unlearn(); var keepRoot = Launcher.Root; Launcher.Root = Path.Combine(top, "launcher");
            Action<string, string, double, string, double, double, double, double, double, IEnumerable<double[]>> write = (id, key, km, table, start, line, end, fin, stop, pts) => File.WriteAllText(Path.Combine(dir, id + ".txt"), string.Format(ic, "stage {0}|{1}|{2:0.00}|{3}|{4:0.00}|{5:0.00}|{6:0.00}|{7:0.00}|{8:0.00}\n", id, key, km, table, start, line, end, fin, stop) + string.Join("\n", pts.Select(p => string.Format(ic, "{0:0.00} {1:0.00} {2:0.00} {3:0.00}", p[0], p[1], p[2], p[3]))) + "\nend\n");
            // a made-up stage from a mod: a valley of 4 km with bends, the stage is 1.2 to 3.4 km of it
            var road = new List<double[]>(); double x = 0, z = 0, h = 0; for (double d = 0; d <= 4000; d += 3) { road.Add(new[] { d, x, 100 + d * 0.02, z }); h += Math.Sin(d / 90) * 0.045; x += Math.Cos(h) * 3; z += Math.Sin(h) * 3; }
            var name = "Modland - Test hill @ 1°N 2°E"; var books = Path.Combine(top, "notebooks"); var e = new Engine(new Settings(), new FakeVoice(), books); var hand = e.ByHand(name, 2200); hand.Notes.Add(new Note { S = 700, Len = 30, Tokens = new List<string> { "Left3" }, Spoken = true }); hand.Save(books); Check(hand.NoRoad && Scene.FileOf(name) == null && Launcher.For(hand) == null, "a stage nobody loaded yet has no road");
            File.WriteAllText(Path.Combine(dir, "Half.txt"), "stage Half|" + name + "|2.20|/Game/DT_Half|0|1|2|0|0\n1 2 3 4\n"); Check(!Scene.Learn(dir, null), "a file still being written is left for later"); write("ModHill", name, 2.2, "/Game/Mods/DT_PacenoteModHill", 1100, 1200, 3400, 3390, 3600, road); Check(Scene.Learn(dir, null) && !Scene.Learn(dir, null), "loaded once in the game: noticed, and only once");
            var sc = Scene.For(name, 2200); Check(sc != null && Math.Abs(sc.Length - 2300) < 1 && Math.Abs(sc.Lead - 100) < 0.1 && Math.Abs(Scene.Route(name) - 2200) < 1, "its road goes from the car's place to the finish"); hand = Notebook.Load(hand.File); Check(Engine.GiveRoad(hand) && !hand.NoRoad && hand.Shapes.Count > 5 && hand.Notes[0].S == 700, "notes written by hand get their map: " + hand.Shapes.Count + " corners"); Check(sc.Top().Width == 1 && sc.GroundAt(0, 0).A == 255, "and it can be drawn without trees");
            var m = Launcher.For(hand); var f = m == null ? null : Launcher.HandOver(hand, m, false, Path.Combine(top, "calls"), "set|x"); var ls = f == null ? new string[0] : File.ReadAllLines(f); Check(f != null && Path.GetFileName(f) == "DT_PacenoteModHill.txt" && ls[1].StartsWith("call|1800.") && ls.Any(l => l.StartsWith("call|3390.00") && l.EndsWith("|Finish")), "the co-driver gets them at the right place: " + (ls.Length > 1 ? ls[1] : "-"));
            write("ModHill", name, 2.2, "/Game/Mods/DT_Other", 1100, 1200, 3000, 0, 0, road); File.SetLastWriteTimeUtc(Path.Combine(dir, "ModHill.txt"), DateTime.UtcNow.AddSeconds(5)); Check(Scene.Learn(dir, null) && Math.Abs(Scene.For(name, 0).Length - 1900) < 1 && Launcher.For(hand).Stage.Table.EndsWith("DT_Other"), "after a change in the game it is read again");
            if (HasStages) // every stage of the game this way, against the files made from the game itself
            {
                var game = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game"); var full = Path.Combine(game, "stages"); var names = Path.Combine(game, "names.txt"); var truth = new Dictionary<string, Scene>(); var tables = Launcher.Tables(full).ToList(); double off; Scene.Unlearn(); File.Delete(Path.Combine(dir, "ModHill.txt")); File.Delete(Path.Combine(dir, "Half.txt"));
                foreach (var t in tables)
                {
                    var o = Scene.Load(Path.Combine(full, t.Variant + ".stage")); truth[t.Variant] = o; var a = o.Path[0]; var b = o.Path[o.Path.Count - 1]; double from = Launcher.Project(t.Road, a.X, a.Z, 0, 1e9, out off), to = Launcher.Project(t.Road, b.X, b.Z, 0, 1e9, out off);
                    write(t.Variant, "", 0, t.Table, from, from + o.Lead, to, t.Finish, t.Stop, t.Road.Points.Select(p => new[] { p[3], p[0], 0, p[1] }));
                }
                Check(Scene.Learn(dir, names), "all of the game's stages"); int ok = 0, same = 0; var bad = new List<string>();
                foreach (var t in tables)
                {
                    var o = truth[t.Variant]; var n = Scene.For(o.Key, o.GameM); if (n == null || n.Key != o.Key) { bad.Add("missing " + t.Variant); continue; } double worst = 0; for (double q = 0; q < Math.Min(o.Length, n.Length); q += 25) { var u = Scene.At(o.Path, q); var v = Scene.At(n.Path, q); worst = Math.Max(worst, Math.Sqrt((u[0] - v[0]) * (u[0] - v[0]) + (u[2] - v[2]) * (u[2] - v[2]))); }
                    if (worst < 12 && Math.Abs(o.Length - n.Length) < 15) ok++; else bad.Add(t.Variant + ": up to " + worst.ToString("0.0", ic) + " m apart, length " + (int)o.Length + " and " + (int)n.Length);
                    var bk = new Notebook { Stage = o.Key, StageM = o.GameM, NoRoad = true, Title = "Notes 1" }; Engine.GiveRoad(bk); foreach (var c in bk.Shapes.Where(q => q.IsTurn)) bk.Notes.Add(new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens) }); var mm = Launcher.For(bk); if (mm != null && mm.Stage.Table == t.Table && mm.Hand == 1 && mm.Error < 1 && mm.Cover > 0.98) same++; else bad.Add(t.Variant + ": its table isn't found");
                }
                Check(ok == 58, ok + " of 58 roads are the same as in the game's files"); Check(same == 58, same + " of 58 have their note table"); foreach (var q in bad.Take(12)) Console.WriteLine("      " + q);
            }
            Launcher.Root = keepRoot; Scene.Unlearn(); Directory.Delete(top, true);
        }
        /// <summary>Notes for ACR Launcher, for every stage of the game; and where the notes live when the launcher installed the app.</summary>
        /// <summary>Started with the game, and notes read in every mode.</summary>
        static void With()
        {
            var top = Path.Combine(Path.GetTempPath(), "acr-with-" + Guid.NewGuid().ToString("N")); var dir = Path.Combine(top, "link"); Directory.CreateDirectory(dir);
            // the starter: t counts its waits, the game runs from t1 to t2
            int t = 0, t1 = 0, t2 = 0, plains = 0, opens = 0; string got = null; Func<bool> runs = () => t >= t1 && t < t2; Action<int> wait = ms => { t += ms; if (t1 == 999999 && plains > 0) { t1 = t + 1000; t2 = t + 9000; } };
            t1 = 5000; t2 = 60000; Check(Starter.Run(dir, "-a \"b c\"", false, () => { opens++; got = Starter.Asked(dir); Starter.Tell(dir, ""); }, runs, () => plains++, wait) == "ours" && opens == 1 && plains == 0 && got == "-a \"b c\"" && t >= t2, "the game comes with the mod, and Steam sees it until it is closed");
            t = 0; opens = 0; Starter.Run(dir, "", true, () => opens++, runs, () => plains++, wait); Check(opens == 0 && plains == 0 && Starter.Asked(dir) == "", "an app that is open already is asked, not opened twice"); Check(Starter.Asked(dir) == null, "and asked only once");
            t = 0; t1 = 999999; t2 = 9999999; Check(Starter.Run(dir, "", false, () => Starter.Tell(dir, "no loader"), runs, () => plains++, wait) == "plain" && plains == 1 && t < 15000 + 9000, "when the mod can't, the plain game starts at once"); t = 0; t1 = 999999; plains = 0; Check(Starter.Run(dir, "", false, () => { throw new IOException(); }, runs, () => plains++, wait) == "plain" && plains == 1, "also when nothing answers"); Check(Starter.Asked(dir) == null, "and no second game later");
            t = 0; t1 = 0; t2 = 5000; plains = 0; Check(Starter.Run(dir, "", false, () => opens++, runs, () => plains++, wait) == "ran already" && plains == 0, "a game that runs is left alone"); Starter.Ask(dir, "x"); File.SetLastWriteTimeUtc(Path.Combine(dir, "start.txt"), DateTime.UtcNow.AddMinutes(-5)); Check(Starter.Asked(dir) == null, "an old wish is forgotten");
            Starter.Note(dir, "hide"); Check(Starter.Noted(dir, "hide") && !Starter.Noted(dir, "hide"), "a note from the game counts once"); Starter.Note(dir, "show"); File.SetLastWriteTimeUtc(Path.Combine(dir, "show.txt"), DateTime.UtcNow.AddMinutes(-2)); Check(!Starter.Noted(dir, "show"), "and not when it is old");
            Check(!Starter.Held(), "these checks run without Steam's rule"); Check(Starter.Quote("a b") == "\"a b\"" && Starter.Quote("-x") == "-x" && Starter.Quote("") == "\"\"", "arguments are passed on"); Check(Starter.Option("C:\\My mods\\") == "\"C:\\My mods\\ACR Recce.exe\" --game %command%", Starter.Option("C:\\My mods\\"));
            var vdf = "\"apps\"\n{\n\"10\"\n{\n\"LaunchOptions\"\t\t\"other\"\n}\n\"3917090\"\n{\n\"cloud\"\n{\n\"LaunchOptions\" \"inner\"\n}\n\"LaunchOptions\"\t\t\"\\\"C:\\\\My mods\\\\ACR Recce.exe\\\" --game %command%\"\n}\n}"; Check(Starter.OptionIn(vdf) == Starter.Option("C:\\My mods\\"), "Steam's own list is understood: " + Starter.OptionIn(vdf)); Check(Starter.OptionIn("\"3917090\"\n{\n\"x\" \"1\"\n}\n\"11\"\n{\n\"LaunchOptions\" \"no\"\n}") == "", "another game's options are not ours");
            // one set for every mode
            if (!HasStages) { Console.WriteLine("SKIP  the sets for every mode: need the full stage files in game\\stages"); Directory.Delete(top, true); return; }
            var books = Path.Combine(top, "notebooks"); Directory.CreateDirectory(books); Scene.Dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game", "stages"); var key = File.ReadAllLines(Path.Combine(Scene.Dir, "..", "stages.txt")).First(l => l.Contains("Sommet de Munster")); var bk = new Notebook { Stage = key.Substring(0, key.LastIndexOf('|')), StageM = 5300, NoRoad = true, Title = "Notes 1", Version = 2 }; Engine.GiveRoad(bk); bk.Notes.Add(new Note { S = 500, Len = 20, Tokens = new List<string> { "Left3", "DontCut" } }); bk.Notes.Add(new Note { S = 900, Len = 30, Tokens = new List<string> { "Right5" } }); bk.Save(books);
            var one = Notebook.Load(bk.File); var en = new Engine(new Settings(), new FakeVoice(), books); var two = en.Another(one, true); var g = StageOf(books)[0];
            en.Everywhere(one.File, g); g = StageOf(books)[0]; Check(g.Count(b => b.Everywhere) == 1 && g.First(b => b.Everywhere).File == one.File && Engine.Current(g).File == two.File, "one set is picked for every mode, Recce keeps its own");
            en.Everywhere(two.File, StageOf(books)[0]); Check(StageOf(books)[0].Single(b => b.Everywhere).File == two.File, "another one takes over"); en.Everywhere(null, StageOf(books)[0]); Check(StageOf(books)[0].All(b => !b.Everywhere), "or none");
            var gm = Launcher.For(bk); var hand = Launcher.HandOver(bk, gm, true, Path.Combine(top, "calls"), "set|x"); var ls = File.ReadAllLines(hand); Check(Path.GetFileName(hand).StartsWith("DT_Pacenote") && ls[0] == "set|x" && ls.Last() == "end", "the game's co-driver gets them as " + Path.GetFileName(hand)); Check(ls.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^call\|[\d.]+\|20\.00\|\d\|Left3,DontCut")) && ls.Any(l => l.EndsWith("|Finish")) && ls.Any(l => l.EndsWith("|SlowDown,StopAtMarshals")), "with his words, the finish and the stop"); var at = ls.Where(l => l.StartsWith("call|")).Select(l => double.Parse(l.Split('|')[1], System.Globalization.CultureInfo.InvariantCulture)).ToList(); Check(at.SequenceEqual(at.OrderBy(x => x)) && at.Count >= 4, "in the order of the road: " + string.Join(", ", at));
            // and in the launcher
            var keepRoot = Launcher.Root; Launcher.Root = Path.Combine(top, "launcher"); var sent = Path.Combine(top, "sent");
            var m = Launcher.For(bk); var f = Launcher.Export(bk, m, true, "Recce Notes 1", sent); Check(Launcher.InUse(m.Stage, "Recce Notes 1", sent), "switched on in the launcher"); var own = f.Replace("Recce Notes 1", "Mine"); File.WriteAllText(own, File.ReadAllText(f)); Check(Launcher.SwitchOff(m.Stage, sent) == 1 && !Launcher.InUse(m.Stage, "Recce Notes 1", sent) && !File.ReadAllText(own).Contains("\"Enabled\": false"), "the game's own notes again: only ours is switched off");
            Launcher.Root = keepRoot; Scene.Dir = null; Directory.Delete(top, true);
        }
        static void Send()
        {
            if (!HasStages) { Console.WriteLine("SKIP  send: needs the full stage files in game\\stages"); return; } var top = Path.Combine(Path.GetTempPath(), "acr-send-" + Guid.NewGuid().ToString("N")); var keepRoot = Launcher.Root; var outDir = Environment.GetEnvironmentVariable("ACR_SEND_OUT"); Launcher.Root = outDir ?? Path.Combine(top, "launcher"); var home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "game"); Scene.Dir = Path.Combine(home, "stages"); int ok = 0, late = 0, off = 0; var bad = new List<string>(); var files = new HashSet<string>(); StageFile one = null; Notebook book = null; StageMatch mm = null;
            foreach (var l in File.ReadAllLines(Path.Combine(home, "stages.txt")).Where(l => l.Contains("|") && !l.StartsWith("Livigno")))
            {
                var key = l.Substring(0, l.LastIndexOf('|')); var b = new Notebook { Stage = key, StageM = 5000, NoRoad = true, Title = "Notes 1" }; Engine.GiveRoad(b); foreach (var c in b.Shapes.Where(q => q.IsTurn)) b.Notes.Add(new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens) });
                var m = Launcher.For(b); if (m == null || m.Hand != 1 || m.Error > 3 || m.Cover < 0.98) { bad.Add(key + ": " + (m == null ? "not found" : "off by " + m.Error.ToString("0.0") + " cover " + m.Cover.ToString("0.00") + " hand " + m.Hand)); continue; }
                double o0, lastD = -1, lastS = 0; foreach (var p in b.Path) { var u = m.Map(p); double d = Launcher.Project(m.Stage.Road, u[0], u[1], lastD < 0 ? 0 : lastD + p.S - lastS, lastD < 0 ? 1e9 : 60, out o0); if (lastD >= 0 && Math.Abs(d - lastD - (p.S - lastS)) > 12) { late++; bad.Add(key + " jumps at " + (int)p.S + ": " + (int)(d - lastD)); break; } if (o0 > 12) { off++; bad.Add(key + " is off the road at " + (int)p.S + " by " + (int)o0); break; } lastD = d; lastS = p.S; }
                var f = Launcher.Export(b, m, true, Launcher.NameOf(b)); if (files.Add(f)) ok++; if (key.Contains("Sommet de Munster")) { one = m.Stage; book = b; mm = m; }
            }
            Check(ok == 58, ok + " stages can be sent without opening them in the launcher"); Check(late == 0 && off == 0, "the notes lie on the launcher's road all the way"); foreach (var x in bad.Take(12)) Console.WriteLine("      " + x);
            if (outDir != null) { Launcher.Root = keepRoot; Scene.Dir = null; return; }
            var sent = Path.Combine(top, "sent"); var name = Launcher.NameOf(book); var g = Launcher.Export(book, mm, true, name, sent); var text = File.ReadAllText(g); Check(name == "Recce Notes 1" && text.Contains("Finish") && text.Contains("StopAtMarshals") && text.Contains("\"Own\":true"), "named after the set, with the finish");
            Check(!Launcher.ChangedThere(one, name, sent), "unchanged there"); File.WriteAllText(g, text.Replace("Left4", "Left3")); Check(Launcher.ChangedThere(one, name, sent), "a change made in the launcher is noticed"); Check(!Launcher.ChangedThere(one, "Recce other", sent), "a new name is free");
            book.Title = "Fast ~ wet"; var h = Launcher.Export(book, mm, true, Launcher.NameOf(book), sent); Check(h != g && File.Exists(g) && Path.GetFileName(h).Count(c => c == '~') == 1, "a second set has a file of its own"); Check(File.ReadAllText(g).Contains("\"Enabled\": false") && !File.ReadAllText(h).Contains("\"Enabled\": false") && File.ReadAllText(g).Contains("Left3"), "only the last one sent is on, the other keeps its calls");
            book.Notes.RemoveAll(q => q.S > 1000); book.Path.RemoveAll(q => q.S > 1000); var part = Launcher.For(book); Check(part != null && part.Cover < 0.25, "a short drive is known to be short"); Check(part != null && !File.ReadAllText(Launcher.Export(book, part, true, "Recce part")).Contains("Finish"), "and gets no finish");
            Check(Launcher.For(new Notebook { Stage = "Livigno - Circuit @ x" }) == null, "Livigno is refused");
            // where the notes live
            var docs = Path.Combine(top, "docs"); var app = Path.Combine(top, "game", "ue4ss", "Mods", "ACR Recce"); Directory.CreateDirectory(Path.Combine(app, "Scripts")); Directory.CreateDirectory(Path.Combine(app, "notebooks")); var plain = Path.Combine(top, "plain"); Directory.CreateDirectory(Path.Combine(plain, "notebooks"));
            Check(GameLink.DataFor(plain + "\\", docs) == plain + "\\", "beside the app as before"); Check(GameLink.DataFor(app + "\\", docs) == Path.Combine(docs, "ACR Recce"), "installed by the launcher: in the documents, not in the game");
            var link = Path.Combine(app, "Scripts", "link.txt"); File.WriteAllText(link, plain.Replace('\\', '/') + "/link\n"); Check(GameLink.DataFor(app + "\\", docs) == plain, "notes you had before are taken over"); File.Delete(link); Check(GameLink.DataFor(app, docs) == plain, "and still known after a new install");
            File.WriteAllText(link, app.Replace('\\', '/') + "/link\n"); File.Delete(Path.Combine(docs, "ACR Recce", "folder.txt")); Check(GameLink.DataFor(app, docs) == Path.Combine(docs, "ACR Recce"), "never in the mod folder");
            // without ACR Launcher
            var bare = Path.Combine(top, "bare"); Directory.CreateDirectory(bare); File.WriteAllText(Path.Combine(bare, "acr.exe"), ""); var us = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."); Check(!GameLink.InGame(bare) && GameLink.Loader(bare, us) == "", "the mod loader is put into a bare game"); Func<string, long> size = f => File.Exists(Path.Combine(bare, f)) ? new FileInfo(Path.Combine(bare, f)).Length : -1; Check(size("dwmapi.dll") > 100000 && size("ue4ss\\UE4SS.dll") > 10000000 && size("ue4ss\\Mods\\shared\\UEHelpers\\UEHelpers.lua") > 1000 && size("ue4ss\\LICENSE") > 500 && size("ue4ss\\Mods\\mods.txt") == 0, "all of it, with its licence");
            var recce = Path.Combine(bare, "ue4ss", "Mods", "ACR Recce"); Directory.CreateDirectory(Path.Combine(recce, "Scripts")); File.WriteAllText(Path.Combine(recce, "Scripts", "main.lua"), ""); File.WriteAllText(Path.Combine(recce, "enabled.txt"), ""); Check(GameLink.InGame(bare), "then Recce is in the game"); File.WriteAllText(Path.Combine(bare, "ue4ss", "UE4SS-settings.ini"), "mine"); Check(GameLink.Loader(bare, us) == "" && File.ReadAllText(Path.Combine(bare, "ue4ss", "UE4SS-settings.ini")) == "mine", "a loader that is there stays as it is");
            var other = Path.Combine(bare, "ue4ss", "Mods", "Other"); Directory.CreateDirectory(other); Check(!GameLink.Unload(bare) && !Directory.Exists(recce) && size("dwmapi.dll") > 0, "taken out: the loader stays while another mod needs it"); Directory.Delete(other); Check(GameLink.Unload(bare) && Directory.GetFileSystemEntries(bare).Length == 1, "else the game is as it was"); File.WriteAllText(Path.Combine(bare, "dwmapi.dll"), "x"); Check(GameLink.Loader(bare, us).Contains("dwmapi.dll") && File.ReadAllText(Path.Combine(bare, "dwmapi.dll")) == "x" && !Directory.Exists(Path.Combine(bare, "ue4ss")), "somebody else's file is never replaced");
            // the old name
            var mods = Path.Combine(top, "game2", "ue4ss", "Mods"); var old = Path.Combine(mods, "AcrRecce"); var fresh = Path.Combine(mods, "ACR Recce"); var txt = Path.Combine(mods, "mods.txt"); Directory.CreateDirectory(Path.Combine(old, "Scripts")); Directory.CreateDirectory(fresh); File.WriteAllText(Path.Combine(old, "Scripts", "main.lua"), ""); File.WriteAllText(Path.Combine(old, "Scripts", "link.txt"), plain.Replace('\\', '/') + "/link\n"); File.WriteAllLines(txt, new[] { "Other : 1", "AcrRecce : 1", "ACR Recce : 1" });
            Check(GameLink.DataFor(fresh + "\\", Path.Combine(top, "docs2")) == plain, "notes used under the old name are taken over"); Check(GameLink.Retire(mods) && !Directory.Exists(old) && Directory.Exists(fresh) && File.ReadAllLines(txt).SequenceEqual(new[] { "Other : 1", "ACR Recce : 1" }), "the old one goes, the others stay");
            Directory.CreateDirectory(Path.Combine(old, "Scripts")); File.WriteAllText(Path.Combine(old, "Scripts", "main.lua"), ""); Directory.CreateDirectory(Path.Combine(old, "notebooks")); Check(!GameLink.Retire(mods) && Directory.Exists(old), "but never with notes in it");
            Directory.Delete(top, true); Launcher.Root = keepRoot; Scene.Dir = null;
        }
        static List<List<Notebook>> StageOf(string dir) { return Engine.Stages(Engine.Books(dir)); }
        static void Sets()
        {
            var dir = Path.Combine(Path.GetTempPath(), "acr-sets-" + Guid.NewGuid().ToString("N")); var road = SimSource.MadeUp(); double len = road[road.Count - 1][3]; var write = new Settings { WriteSuggestions = true }; var quiet = new Settings();
            Func<Settings, double, double, Engine> drive = (set, from, to) => { var e = new Engine(set, new FakeVoice(), dir); var sim = new SimSource(road, "Sets", 60, false, 0); sim.S = from; e.SetMode(Mode.Recce); double t = 0; while (sim.S < to && sim.Read().Live) { e.Tick(sim.Read(), t); sim.Move(0.02); t += 0.02; } e.Finish(); return e; };
            Func<string, string> notes = file => string.Join("/", Notebook.Load(file).Notes.Select(n => (int)n.S + Words.Say(n))); Func<List<Notebook>> stage = () => { var g = Engine.Stages(Engine.Books(dir)); return g.Count == 1 ? g[0] : new List<Notebook>(); };
            var e1 = drive(write, 0, 1e9); var one = e1.Book.File; var was = notes(one); int c = e1.Book.Notes.Count; Check(c > 3 && stage().Count == 1 && stage()[0].Title == "Notes 1", "the first notes are called Notes 1");
            var two = e1.Another(Notebook.Load(one), false).File; Check(two != one && stage().Count == 2 && Engine.Current(stage()).File == two && Notebook.Load(two).Title == "Notes 2", "new notes: a second notebook, picked for the next drive"); Check(e1.Another(Notebook.Load(one), false).File == two && stage().Count == 2, "asking again uses the empty one instead of making a third");
            var e2 = drive(quiet, 0, len * 0.4); Check(e2.Book.File == two && e2.Fresh && e2.Book.Notes.Count == 0, "the drive opens the empty one"); e2 = new Engine(quiet, new FakeVoice(), dir); { var sim = new SimSource(road, "Sets", 60, false, 0); e2.SetMode(Mode.Recce); double t = 0; while (sim.S < len * 0.4) { e2.Tick(sim.Read(), t); if (e2.Book != null && e2.Book.Notes.Count == 0 && sim.S > 60) e2.Hear("left four don't cut", e2.Pos); sim.Move(0.02); t += 0.02; } e2.Finish(); }
            var b2 = Notebook.Load(two); Check(b2.Notes.Count == 1 && notes(one) == was, "what you say goes into the new one, the old one is untouched"); Check(Math.Abs(b2.Reach - len * 0.4) < 25 && b2.Length > len * 0.9, "it knows it's written up to " + (int)b2.Reach + " of " + (int)b2.Length + " m");
            e2.Choose(one); Check(Engine.Current(stage()).File == one, "the old one picked again"); e2 = drive(quiet, 0, 200); Check(e2.Book.File == one && !e2.Fresh, "and the drive opens it"); e2 = drive(quiet, 0, 200); Check(e2.Book.File == one, "a restart keeps it");
            var ed = new Editor(e2); e2.SetMode(Mode.Off); e2.Open(Notebook.Load(two)); ed.Add(100); Check(Engine.Current(stage()).File == one, "changing the other one in the app doesn't switch"); 
            var copy = e2.Another(Notebook.Load(one), true); Check(copy.Title == "Notes 3" && notes(copy.File) == was && Engine.Current(stage()).File == copy.File, "a copy has the same notes"); var e3 = new Engine(quiet, new FakeVoice(), dir); e3.Open(Notebook.Load(copy.File)); new Editor(e3).Remove(e3.Book.Notes[0]); Check(notes(one) == was && Notebook.Load(copy.File).Notes.Count == c - 1, "and changing it leaves the first alone");
            e3.PutAway(); Check(stage().Count == 2 && Engine.Current(stage()).File == one, "deleted: the one used before it is next"); File.Move(Path.Combine(dir, "deleted", Path.GetFileName(copy.File)), copy.File); Check(string.Join(",", stage().Select(b => b.Title)) == "Notes 1,Notes 2,Notes 3", "brought back with its name");
            // a short one picked, and the car put down past its end: the long one must not be written into
            var shortOne = Notebook.Load(two); shortOne.Path.RemoveAll(p => p.S > 300); shortOne.Shapes.Clear(); shortOne.Notes.Clear(); shortOne.Save(dir); e3 = new Engine(quiet, new FakeVoice(), dir); e3.Choose(two); e3 = drive(quiet, len * 0.6, len * 0.6 + 80); Check(e3.Book == null && e3.Message.Contains("Restart"), "past the end of the picked one: no other one is opened (" + e3.Message + ")"); e3 = drive(quiet, 0, len * 0.5); Check(e3.Book.File == two && e3.Book.Length > len * 0.45, "from the start it goes on in the picked one, and past its end");
            // suggestions that write themselves work on a known road too
            Check(e3.Another(Notebook.Load(one), true) != null, "another copy"); foreach (var f in Directory.GetFiles(dir, "*.json").Where(q => q != one)) File.Delete(f); var em = new Engine(write, new FakeVoice(), dir).Another(Notebook.Load(one), false); var e4 = drive(write, 0, 1e9); Check(e4.Book.File == em.File && Math.Abs(e4.Book.Notes.Count - c) <= 1, "suggested corners are written on a known road: " + e4.Book.Notes.Count + " of " + c);
            // the other way round and the game's menu
            Engine rev; { var back = road.AsEnumerable().Reverse().Select(p => new[] { p[0], p[1], p[2], len - p[3] }).ToList(); rev = Drive(dir, new SimSource(back, "Sets", 60, false, 0), Mode.Recce, new FakeVoice(), write, null); } Check(Engine.Stages(Engine.Books(dir)).Count == 2, "the reverse stage is a stage of its own");
            var m = new List<List<Notebook>> { new List<Notebook> { new Notebook { Track = "Alsace Sommet", StageM = 5300 } }, new List<Notebook> { new Notebook { Track = "Alsace Sommet", StageM = 11200 } } }; Check(Engine.InMenu(m, "Alsace - Sommet de Munster", 5300) == m[0] && Engine.InMenu(m, "Alsace - Sommet de Munster", 11200) == m[1] && Engine.InMenu(m, "Alsace - Grendelbruch", 5300) == null && Engine.InMenu(m, "", 5300) == null, "the menu's stage finds its notes"); m[1][0].Stage = "X"; Check(Engine.InMenu(m, "X", 0) == m[1], "or by the name learned on a drive"); m[0][0].Stage = "Alsace - Sommet @ 48 N 7 E"; Check(Engine.InMenu(m, "Elsass - Sommet @ 48 N 7 E", 5300) == m[0] && Engine.InMenu(m, "Alsace - Sommet @ 48 N 8 E", 5300) == null, "in another language by where it starts; the other way round it's another stage");
            // finding a sign by a few letters
            Func<string, string> find = q => string.Join(",", Editor.Find(q).Take(3)); Check(Editor.Find("ro").Take(4).OrderBy(x => x).SequenceEqual(new[] { "Rock", "Rocks", "Rough", "Roundabout" }.OrderBy(x => x)), "ro: " + find("ro")); foreach (var q in new[] { "ice=Ice", "hand=Handbrake", "bumpy=Bumps", "dont=DontCut", "rocks out=RocksOutside", "outside=DitchOutside", "tree=Tree", "careful=Caution" }) { var h = q.Split('='); var got = Editor.Find(h[0]); Check(got.Count > 0 && (got[0] == h[1] || h[0] == "outside" && got.Contains(h[1])), "typed " + h[0] + ": " + find(h[0])); } Check(Editor.Find("banana").Count == 0 && Editor.Find("").Count == Editor.Signs.Length && Editor.Signs.Length > 70, "nonsense finds nothing, nothing typed shows all " + Editor.Signs.Length); Directory.Delete(dir, true);
        }

        static int Main(string[] args)
        {
            // parts can run side by side: tests.exe <straight|mirror|other|speech|all> [stock notes.yml]
            var part = args.Length > 0 ? args[0] : "all"; var yml = args.Length > 1 ? args[1] : null; Func<string, bool> on = p => part == "all" || part == p;
            if (part == "edit") { Edit(); return _bad; } if (part == "sets") { Sets(); return _bad; } if (part == "hand") { Hand(); return _bad; } if (part == "real") { Real(); return _bad; } if (part == "send") { Send(); return _bad; } if (part == "with") { With(); return _bad; } if (part == "learn") { Learn(); return _bad; } if (part == "share") { Shares(); return _bad; }
            if (part == "memory") { Memory(); return _bad; }
            if (part == "speech") { Speech(); return _bad; }
            if (part == "voice") { Voice(); return _bad; }
            Check(string.Join(",", Words.Parse("left four long don't cut 100 into right 3 tightens to two")) == "Left4,Long,DontCut,Dist100,Into,Right3,Tighten2", "words: a full call");
            Check(string.Join(",", Words.Parse("hairpin left, over crest")) == "LeftHP,OverCrest", "words: hairpin and crest");
            Check(Words.All.All(t => Words.Parse(Words.Say(t)).SequenceEqual(new[] { t })), "words: every game word can be said and read back");

            foreach (var c in new[] { "3 right=Right3", "three left don't cut=Left3,DontCut", "right hander four long=Right4,Long", "square left=LeftSquare", "left square=LeftSquare", "3 right, opening=Right3,Opens", "L4 into 2r=Left4,Into,Right2", "watch out hairpin right=Caution,RightHP", "at the gate=AtTheGate" })
            { var h = c.Split('='); Check(string.Join(",", Words.Parse(h[0])) == h[1], "said \"" + h[0] + "\""); }
            Func<string, string> ord = t => string.Join(" ; ", Words.Orders(t).Select(o => (o.Undo ? "undo" : o.Back ? "back" : o.Drop ? "drop" : o.Step != 0 ? "step" + o.Step : o.Fix ? "fix" + (o.Grade > 0 ? " grade" + o.Grade : "") + (o.Side != 0 ? " side" + o.Side : "") : "add") + (o.Tokens.Count > 0 ? " " + string.Join(",", o.Tokens) : "")));
            foreach (var c in new[] { "correct it to left three=fix Left3", "correct to 3 left long=fix Left3,Long", "no, correct it to right two=fix Right2", "make it four=fix grade4", "make it a four long=fix grade4 Long", "change it to right=fix side1", "make it don't cut=fix DontCut",
                "left four, no, left three=add Left4 ; fix Left3", "delete that=drop", "delete right four=drop Right4", "remove the four left=drop Left4", "delete=drop", "scratch that, right three=fix Right3", "left two, scratch that=", "bring it back=back", "undo=undo", "make it faster=step1", "right three no cut=add Right3,DontCut", "correction right four=fix Right4", "right four one hundred=add Right4,Dist100", "make it one hundred=fix Dist100" })
            { int q = c.IndexOf('='); var got = ord(c.Substring(0, q)); Check(got == c.Substring(q + 1), "said \"" + c.Substring(0, q) + "\": " + got); }

            var tmp = Path.Combine(Path.GetTempPath(), "acr-recce-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            var st = Launcher.Stages().FirstOrDefault(); bool real = st != null;
            var road = real ? st.Road.Points : SimSource.MadeUp(); Console.WriteLine("road: " + (real ? st.Variant : "made up"));

            if (part == "all" || part == "words" || part == "break")
            {
                var dir = Path.Combine(tmp, "break"); var sim = new SimSource(road, "Test", 60, false, 1.0); var set = Auto(); set.WriteSuggestions = false; var e = new Engine(set, new FakeVoice(), dir); double t = 0; e.SetMode(Mode.Recce);
                Action<double> to = m => { while (sim.S < m) { e.Tick(sim.Read(), t); sim.Move(0.02); t += 0.02; } };
                to(200); e.Hear("three left", e.Pos); to(420); e.Hear("right four long", e.Pos); Func<string> all = () => e.Book == null ? "none" : string.Join(" ", e.Book.Notes.Select(n => string.Join("+", n.Tokens)));
                Check(all() == "Left3 Right4+Long", "either order is written: " + all());
                e.Hear("correct it to left two", e.Pos); Check(all() == "Left3 Left2", "correct it to left two: " + all());
                e.Hear("make it five", e.Pos); Check(all() == "Left3 Left5", "make it five: " + all()); e.Hear("change it to right", e.Pos); Check(all() == "Left3 Right5", "change it to right: " + all());
                e.Hear("make it don't cut", e.Pos); Check(all() == "Left3 Right5+DontCut", "make it don't cut: " + all()); e.Hear("delete that", e.Pos); Check(all() == "Left3 Right5+DontCut" && e.Asking != null, "delete that only asks: " + all());
                e.Hear("no", e.Pos); Check(all() == "Left3 Right5+DontCut" && e.Asking == null, "no keeps it: " + all()); e.Hear("delete that", e.Pos); e.Hear("yes", e.Pos); Check(all() == "Left3", "yes deletes it: " + all());
                e.Hear("bring it back", e.Pos); Check(all() == "Left3 Right5+DontCut" && e.Book.Deleted.Count == 0, "bring it back: " + all());
                e.Hear("delete three left", e.Pos); Check(e.Asking != null && e.Asking.Pick.Tokens[0] == "Left3", "delete three left points at that one"); e.Hear("yes", e.Pos); Check(all() == "Right5+DontCut", "and yes deletes it: " + all());
                Check(Notebook.Load(e.Book.File).Deleted.Count == 1, "a deleted note is kept in the file"); e.Hear("undo", e.Pos); Check(all() == "Left3 Right5+DontCut", "undo brings it back in its place: " + all());
                e.Do(Act.Delete); e.Do(Act.Faster); e.Do(Act.Delete); Check(all() == "Right5+DontCut", "with the buttons, one line up: " + all()); e.Do(Act.Restore); Check(all() == "Left3 Right5+DontCut", "and back with a button: " + all());
                e.Do(Act.Delete); e.Hear("number one", e.Pos); Check(all() == "Right5+DontCut", "number one: " + all()); e.Do(Act.Restore);
                e.Do(Act.Delete); t += 20; e.Tick(sim.Read(), t); Check(e.Asking == null && e.Book.Notes.Count == 2, "no answer: nothing is deleted");
                e.Do(Act.Delete); e.Hear("left six", e.Pos); Check(e.Asking == null && all().Contains("Left6") && e.Book.Notes.Count == 3, "calling the next corner instead: " + all()); e.Do(Act.Delete); e.Do(Act.Delete);
                e.Hear("delete that", e.Pos); e.Hear("yes", e.Pos); Check(all() == "Left3", "back to one: " + all());
                Check(Words.Show(e.Book.Notes[0]) == "3 left", "said three left, written: " + Words.Show(e.Book.Notes[0]));
                e.Hear("right six, no, right five", e.Pos); Check(all() == "Left3 Right5", "changed my mind in one breath: " + all()); Check(Words.Show(e.Book.Notes[1]) == "Right 5", "said right five, written: " + Words.Show(e.Book.Notes[1]));
                e.Hear("correct it to 2 right long", e.Pos); Check(Words.Show(e.Book.Notes[1]) == "2 right long", "corrected to 2 right long, written: " + Words.Show(e.Book.Notes[1])); e.Hear("make it five", e.Pos); Check(Words.Show(e.Book.Notes[1]) == "5 right long", "make it five: " + Words.Show(e.Book.Notes[1])); e.Hear("correct it to right five", e.Pos);
                var b = e.Book; e.SetMode(Mode.Off); e.Tick(sim.Read(), t); e.SetMode(Mode.Recce); e.Tick(sim.Read(), t + 1); Check(e.Book == b, "a break mid-stage keeps the page"); to(500); Check(all() == "Left3 Right5", "and its notes: " + all());
                sim.S = 0; e.Tick(sim.Read(), t); e.Tick(sim.Read(), t + 0.1); Check(all() == "Left3 Right5", "restarted, not moved yet: " + all()); to(300); Check(all() == "Left3 Right5", "driving again: " + all());
                Check(Directory.GetFiles(Path.Combine(dir, "backup")).Length == 1, "the notes were backed up");
                // the trip meter
                e.Do(Act.Zero); double z0 = sim.S; to(z0 + 97); Check(Math.Abs(e.Trip - 97) < 3, "trip meter: drove 97 m, shows " + e.Trip.ToString("0.0")); Check(e.Total > 90, "total " + (int)e.Total + " m");
                sim.S = 0; t += 1; e.Tick(sim.Read(), t); var nn = e.Book != null ? e.Book.Notes[0] : null; to(60); nn = e.Book.Notes[0]; to(nn.End + 84); Check(Math.Abs(e.Trip - 84) < 4, "it starts again by itself after a written corner: " + e.Trip.ToString("0") + " m, 84 m after it");
                var wrote2 = e.Do(Act.Metres); Check(nn.Tokens.Contains("Dist80"), "write it: " + wrote2); to(nn.End + 128); e.Hear("write the distance", e.Pos); Check(nn.Tokens.Contains("Dist130") && !nn.Tokens.Contains("Dist80"), "said \"write the distance\" further on: " + Words.Show(nn));
                e.Hear("reset trip", e.Pos); Check(e.Trip == 0, "said \"reset trip\""); to(sim.S + 12); int many = nn.Tokens.Count; Check(e.Do(Act.Metres).Contains("into") && nn.Tokens.Count == many, "12 m is no distance");
            }
            if (on("back"))
            {
                // backing up: the road stays the right way round, the meter counts down, and what you say again isn't written twice
                foreach (bool against in new[] { false, true })
                {
                    var line = SimSource.MadeUp(); double len = line[line.Count - 1][3]; var game = line.Select(p => new PathPoint { X = p[0], Y = p[2], Z = p[1], S = p[3] }).ToList(); var drive = !against ? line : line.AsEnumerable().Reverse().Select(p => new[] { p[0], p[1], p[2], len - p[3] }).ToList(); var w = against ? "against the game's road: " : "";
                    var dir = Path.Combine(tmp, "back" + against); var sim = new SimSource(drive, "Back" + against, 40, false, 0.5); var v = new FakeVoice(); var e = new Engine(new Settings { ReadBack = false }, v, dir); e.SetRoad(game); e.GameM = len; e.SetMode(Mode.Recce); double t = 0;
                    Action tick = () => { var q = sim.Read(); if (against) q.Distance = len - q.Distance; e.Tick(q, t); t += 0.02; if (e.Book != null && e.Book.StageM == 0) e.Book.StageM = len; }; Action<double> to = m => { double by = m > sim.S ? 0.2 : -0.2; while (Math.Abs(sim.S - m) > 0.15) { sim.S += by; tick(); } };
                    Func<string> all = () => string.Join(" ", e.Book.Notes.Select(n => string.Join("+", n.Tokens))); tick(); to(60); var truth = Road.Corners(e.Book.Path, 0, 1, true).Where(c => c.S > 150).ToList(); // the notebook's own metres
                    // two corners, one to each side, with a bit of road between them
                    int k = Enumerable.Range(0, truth.Count - 1).First(i => truth[i].Dir != truth[i + 1].Dir && truth[i + 1].S - truth[i].End > 40 && truth[i].End - truth[i].S > 15); var c1 = truth[k]; var c2 = truth[k + 1]; string s1 = c1.Dir < 0 ? "left" : "right", s2 = c2.Dir < 0 ? "left" : "right"; double d = sim.S - e.Pos;
                    double away; Func<string> next = () => string.Join(",", e.Suggestion(out away) ?? new List<string>()), right = () => { var c = truth.First(q => q.End > e.Pos + 5); return string.Join(",", c.Tokens); }; to(c1.S - 10 + d); string a1 = next(), b1 = right(); to(c1.S - 45 + d); string a2 = next(), b2 = right(); Check(a1 == b1 && a2 == b2, w + "backed up: still the right suggestion, " + a1 + "=" + b1 + ", " + a2 + "=" + b2);
                    // in the mouth of the corner: "brake", then the corner. They stay together, the brake first
                    to(c1.S + 3 + d); e.Hear("brake", e.Pos); e.Hear(s1 + " three", e.Pos); var g = (c1.Dir < 0 ? "Left3" : "Right3"); Check(all() == "Brake+" + g, w + "brake, then the corner you stand in: " + all()); Check(Math.Abs(e.Book.Notes[0].S - c1.S) < 3, w + "on its corner, " + (e.Book.Notes[0].S - c1.S).ToString("0.0") + " m off");
                    // a jump said after it comes after it
                    to(c1.S + 6 + d); e.Hear("jump maybe", e.Pos); Check(all() == "Brake+" + g + " JumpMaybe", w + "said after the corner, written after it: " + all());
                    to(c2.S - 20 + d); e.Hear(s2 + " four", e.Pos); var h = c2.Dir < 0 ? "Left4" : "Right4"; Check(all() == "Brake+" + g + " JumpMaybe " + h, w + "the next corner: " + all()); Check(Math.Abs(e.Book.Notes[2].S - c2.S) < 3, w + "and that on its corner too");
                    // back to before the first one and all again: nothing twice
                    to(c1.S - 30 + d); e.Hear(s1 + " two", e.Pos); Check(all() == "Left2 JumpMaybe Right4".Replace("Left2", c1.Dir < 0 ? "Left2" : "Right2").Replace("Right4", h), w + "backed up and said again: " + all()); to(c1.S + 10 + d); e.Hear("jump", e.Pos); e.Hear("jump", e.Pos); int jumps = e.Book.Notes.Count(n => n.Tokens[0].StartsWith("Jump"));
                    to(c2.S - 15 + d); e.Hear(s2 + " five", e.Pos); Check(e.Book.Notes.Count(n => n.IsTurn) == 2, w + "the second one again: " + all());
                    Check(e.Book.Notes.Zip(e.Book.Notes.Skip(1), (x, y) => y.S >= x.S).All(x => x) && Directory.GetFiles(dir, "*.json").Length == 1, w + "in road order, one notebook");
                    // several at once
                    while (e.Book.Notes.Count > 0) e.Remove(e.Book.Notes[0]); e.Book.Deleted.Clear(); for (int i = 0; i < 6; i++) e.Book.Notes.Add(new Note { S = 20 + i * 5, Len = 3, Tokens = new List<string> { "Left" + (i + 1) }, Spoken = true });
                    e.Hear("remove last three", e.Pos); Check(e.Book.Notes.Count == 6 && e.Doomed().Count == 3 && e.Doomed()[0].Tokens[0] == "Left4" && e.AskList().Count == 6, w + "remove last three asks about three"); e.Hear("yes", e.Pos); Check(all() == "Left1 Left2 Left3", w + "and yes: " + all());
                    e.Hear("bring it back", e.Pos); Check(all() == "Left1 Left2 Left3 Left4 Left5 Left6" && e.Book.Deleted.Count == 0, w + "all three come back: " + all()); e.Hear("delete the last 2 notes", e.Pos); e.Hear("no", e.Pos); Check(e.Book.Notes.Count == 6, w + "no keeps them"); e.Hear("remove last 7", e.Pos); Check(e.Doomed().Count == 6, w + "never more than there are"); e.Hear("number one", e.Pos); Check(all().StartsWith("Left2") && e.Book.Notes.Count == 5, w + "a number takes only that one: " + all());
                    // the meter
                    foreach (var n in e.Book.Notes.ToList()) e.Remove(n); double z = sim.S; e.Do(Act.Zero); to(z + 80); Check(Math.Abs(e.Trip - 80) < 3, w + "80 m on, the meter shows " + e.Trip.ToString("0")); double tot = e.Total; to(z + 30); Check(Math.Abs(e.Trip - 30) < 3 && Math.Abs(tot - e.Total - 50) < 3, w + "50 m back: " + e.Trip.ToString("0")); to(z - 60); Check(Math.Abs(e.Trip + 60) < 4, w + "and past zero: " + e.Trip.ToString("0")); to(z + 10); Check(Math.Abs(e.Trip - 10) < 3, w + "on again: " + e.Trip.ToString("0"));
                    e.Book.Notes.Add(new Note { S = e.Pos - 30, Len = 10, Tokens = new List<string> { "Left3" }, Spoken = true }); to(sim.S + 50); double was = e.Trip; Check(Math.Abs(was - 70) < 4, w + "counts from the corner: " + was.ToString("0")); to(sim.S - 90); Check(Math.Abs(e.Trip + 20) < 4, w + "backed up past the corner, still counted from it: " + e.Trip.ToString("0")); to(sim.S + 90); Check(Math.Abs(e.Trip - was) < 3, w + "and right again where it was: " + e.Trip.ToString("0"));
                    // reading: backed up, it is read again
                    v.Said.Clear(); e.SetMode(Mode.Check); double r = sim.S; to(r + 40); e.Book.Notes.Clear(); e.Book.Notes.Add(new Note { S = e.Pos + 60, Len = 10, Tokens = new List<string> { "Right2" }, Spoken = true }); to(r + 120); int once = v.Said.Count; to(r + 20); int still = v.Said.Count; to(r + 120); Check(once == 1 && still == 1 && v.Said.Count == 2, w + "read once, silent while backing up, read again: " + once + " " + still + " " + v.Said.Count);
                }
                foreach (var c in new[] { "remove last 3=3", "remove the last three=3", "delete last two notes=2", "delete the last four corners=4", "delete three notes=3", "delete last=1", "remove last one=1", "remove last 12=12" }) { var q = c.Split('='); var o = Words.Orders(q[0]); Check(o.Count == 1 && o[0].Drop && Math.Max(1, o[0].Many) == int.Parse(q[1]) && o[0].Tokens.Count == 0, "said \"" + q[0] + "\""); }
                { var o = Words.Orders("delete three left"); Check(o.Count == 1 && o[0].Many == 0 && o[0].Tokens[0] == "Left3", "delete three left is still that corner"); }
            }
            foreach (var mirror in new[] { false, true })
            {
                if (!on(mirror ? "mirror" : "straight")) continue;
                var dir = Path.Combine(tmp, "m" + mirror); var v = new FakeVoice();
                var e = Drive(dir, new SimSource(road, "Test", 60, mirror, 1.0), Mode.Recce, v, Auto(), null);
                var nb = e.Book; Console.WriteLine("mirror=" + mirror + " notes=" + nb.Notes.Count + " path=" + (int)nb.Length + " m, hand sure=" + nb.HandSure);
                Check(nb.Notes.Count > 15, "recce writes notes");
                Check(Math.Abs(nb.Length - road[road.Count - 1][3]) < road[road.Count - 1][3] * 0.02, "path length matches the road");
                Check(Math.Abs(e.Gain() - 0.15) < 0.04, "steering learned (" + e.Gain().ToString("0.000") + ", true 0.150)");

                if (real)
                {
                    var m = Launcher.Find(nb, Launcher.Stages()).FirstOrDefault();
                    Check(m != null && m.Stage.Table == st.Table && m.Error < 2, "stage recognised" + (m == null ? "" : ", " + m.Error.ToString("0.0") + " m off"));
                    if (m != null)
                    {
                        var keep = Launcher.Root; Launcher.Root = Path.Combine(tmp, "launcher"); var f = Launcher.Export(nb, m, true); Launcher.Root = keep;
                        var o = Json.Read<Dictionary<string, object>>(f); var calls = ((System.Collections.ArrayList)o["Calls"]).Cast<Dictionary<string, object>>().ToList();
                        var ds = calls.Select(c => Convert.ToDouble(c["DistanceM"])).ToList();
                        Check(ds.Zip(ds.Skip(1), (a, b) => b >= a).All(x => x), "export: calls in road order");
                        Check(ds.All(d => d >= 0 && d <= st.Road.LengthM), "export: calls on the road");
                        var known = new HashSet<string>(Words.All.Concat(Words.Distances.Select(d => "Dist" + d)));
                        Check(calls.All(c => ((System.Collections.ArrayList)c["Tokens"]).Cast<string>().All(known.Contains)), "export: only words the game has");
                        if (yml != null) Compare(yml, calls);
                    }
                }

                // second pass: everything is read, ahead of the car, in order
                var v2 = new FakeVoice(); double worst = 1e9; int said = 0;
                var e2 = Drive(dir, new SimSource(road, "Test", 90, mirror, -1.0), Mode.Rally, v2, Auto(), (en, sm) =>
                {
                    if (v2.Said.Count == said) return; said = v2.Said.Count;
                    var next = en.Book.Notes.FirstOrDefault(n => n.S > en.Pos); if (next != null) worst = Math.Min(worst, next.S - en.Pos);
                });
                var saidAll = string.Join(" | ", v2.Said); Console.WriteLine("      first calls: " + string.Join(" | ", v2.Said.Take(5)));
                int turns = v2.Said.Sum(x => Words.Parse(x).Count(Words.IsTurn)), want = nb.Notes.Count(n => n.IsTurn);
                var spoken = v2.Said.SelectMany(x => Words.Parse(x)).Where(Words.IsTurn).ToList(); var wanted = e2.Book.Notes.Where(n => n.IsTurn).ToList();
                for (int q = 0; q < wanted.Count; q++) if (q >= spoken.Count || spoken[q] != wanted[q].Tokens[wanted[q].TurnIndex]) { Console.WriteLine("      first difference at " + (int)wanted[q].S + " m of " + (int)e2.Book.Length + ": " + Words.Show(wanted[q].Tokens) + ", len " + (int)wanted[q].Len); break; }
                Check(turns >= want - 1, "read-back says every corner (" + turns + " of " + want + ")");
                Check(e2.Book != null && e2.Book.Notes.Count == nb.Notes.Count, "read-back leaves the notes alone");
            }

            if (on("other"))
            { // restart half way: same notebook, nothing doubled
                var dir = Path.Combine(tmp, "restart"); bool done = false; var sim = new SimSource(road, "Test", 60, false, 0.5);
                var e = Drive(dir, sim, Mode.Recce, new FakeVoice(), Auto(), (en, sm) => { if (!done && sm.S > 1500) { done = true; sm.S = 0; } });
                var n = e.Book.Notes; int dup = n.Zip(n.Skip(1), (a, b) => b.S < a.End - 3 ? 1 : 0).Sum();
                Check(Directory.GetFiles(dir, "*.json").Length == 1, "restart: one notebook"); Check(dup == 0, "restart: no doubled corners");
            }
            if (on("other"))
            { // the reverse direction gets its own notebook
                var dir = Path.Combine(tmp, "reverse"); double len = road[road.Count - 1][3];
                Drive(dir, new SimSource(road, "Test", 60, false, 0), Mode.Recce, new FakeVoice(), Auto(), null);
                var back = road.AsEnumerable().Reverse().Select(p => new[] { p[0], p[1], p[2], len - p[3] }).ToList();
                Drive(dir, new SimSource(back, "Test", 60, false, 0), Mode.Recce, new FakeVoice(), Auto(), null);
                Check(Directory.GetFiles(dir, "*.json").Length == 2, "reverse stage: second notebook");
            }
            if (on("ahead"))
            {
                // the road comes from the game itself: every corner is suggested before it, both ways along the road, and a call lands exactly on it
                foreach (bool back in new[] { false, true })
                {
                    var line = SimSource.MadeUp(); double len = line[line.Count - 1][3];
                    var game = line.Select(p => new PathPoint { X = p[0], Y = p[2], Z = p[1], S = p[3] }).ToList();
                    var drive = !back ? line : line.AsEnumerable().Reverse().Select(p => new[] { p[0], p[1], p[2], len - p[3] }).ToList();
                    var truth = Road.Corners(drive.Select(p => new PathPoint { X = p[0], Z = p[1], S = p[3] }).ToList(), 0, 1, true);
                    var sim = new SimSource(drive, "Ahead" + back, 60, false, 1); var set = new Settings { ReadBack = false }; var e = new Engine(set, new FakeVoice(), Path.Combine(tmp, "ahead" + back)); e.SetRoad(game); e.SetMode(Mode.Recce);
                    int seen = 0, k = 0; double now = 0, worst = 0;
                    while (true)
                    {
                        var smp = sim.Read(); if (!smp.Live) break; if (back) smp.Distance = len - smp.Distance; e.Tick(smp, now); double away; var g = e.Suggestion(out away);
                        while (k < truth.Count && truth[k].S < 60) k++; // the first metres only find the stage
                        if (k < truth.Count && sim.S > truth[k].S - 40)
                        {
                            if (g != null && away > 0 && g.SequenceEqual(truth[k].Tokens)) { seen++; e.Hear(Words.Say(new[] { truth[k].Tokens[0] }), e.Pos); var n = e.Book.Notes.OrderBy(q => Math.Abs(q.S - truth[k].S - (e.Pos - sim.S))).First(); double by = Math.Abs(n.S - truth[k].S - (e.Pos - sim.S)); /* the notebook has its own odometer */ worst = Math.Max(worst, by); if (by > 12) Console.WriteLine("      corner " + k + " " + string.Join(",", truth[k].Tokens) + " at " + truth[k].S + "-" + truth[k].End + ", called at " + (int)e.Pos + " (" + (int)sim.S + "), written at " + (int)n.S + " placed " + n.Placed + ", before it " + string.Join(",", truth[k - 1].Tokens) + " " + truth[k - 1].S + "-" + truth[k - 1].End); }
                            k++;
                        }
                        sim.Move(0.05); now += 0.05;
                    }
                    { double w; var again = e.Suggestion(out w); if (again != null && e.Book.Notes.Any(n => Math.Abs(n.S - e.Pos - w) < 1)) Check(false, "a written corner is not suggested again"); }
                    int all = truth.Count(c => c.S >= 60);
                    Check(seen >= all * 0.85, (back ? "road from the game, driven backwards: " : "road from the game: ") + seen + " of " + all + " corners suggested 40 m before"); Check(worst < 12, "calls land on their corner, worst " + worst.ToString("0.0") + " m off");
                }
            }
            if (on("words"))
            { // only what is said gets written, word for word, and is read back the same
                var plan = Drive(Path.Combine(tmp, "plan"), new SimSource(road, "Test", 60, false, 1.0), Mode.Recce, new FakeVoice(), Auto(), null).Book.Notes.Where(n => n.S > 60).ToList();
                var dir = Path.Combine(tmp, "words"); var said = new List<string>(); int next = 0, late = 0; var my = new[] { "two long", "six don't cut", "three over crest", "hairpin", "four one hundred" };
                var e = Drive(dir, new SimSource(road, "Test", 60, false, 1.0), Mode.Recce, new FakeVoice(), new Settings(), (en, sm) =>
                {
                    if (next >= plan.Count || en.Book == null || en.Pos < plan[next].S - 40) return;
                    var call = (plan[next].Dir < 0 ? "left " : "right ") + my[next % my.Length]; next++; int before = en.Book.Notes.Count;
                    en.Hear(call, en.Pos); said.Add(string.Join(",", Words.Parse(call))); if (en.Book.Notes.Count != before + 1) late++;
                });
                var wrote = e.Book.Notes.Select(n => string.Join(",", n.Tokens)).ToList();
                Console.WriteLine("      said " + said.Count + ", written " + wrote.Count + ", not written at once " + late + ", placed on a corner " + e.Book.Notes.Count(n => n.Placed));
                int same = said.Zip(wrote, (a, b) => a == b ? 1 : 0).Sum(); if (same < said.Count) for (int i = 0; i < said.Count; i++) if (i >= wrote.Count || said[i] != wrote[i]) { Console.WriteLine("      first difference: call " + i + " at " + (int)plan[i].S + " m, said " + said[i] + ", written " + (i < wrote.Count ? wrote[i] : "-") + "; before it " + (i > 0 ? said[i - 1] + " at " + (int)plan[i - 1].S + "-" + (int)plan[i - 1].End : "")); break; }
                Check(wrote.SequenceEqual(said), "the notebook is exactly what was said");
                { // "correction" replaces, and a second drive replaces too
                    var c = new Engine(new Settings(), new FakeVoice(), dir); var sim = new SimSource(road, "Test", 60, false, 1.0); c.SetMode(Mode.Recce); for (double t = 0; c.Book == null || c.Pos < plan[0].S - 40; t += 0.02) { c.Tick(sim.Read(), t); sim.Move(0.02); }
                    int had = c.Book.Notes.Count; var side = plan[0].Dir < 0 ? "left " : "right "; c.Hear(side + "five", c.Pos); Check(c.Book.Notes.Count == had && c.Book.Notes[0].Tokens[0].EndsWith("5"), "a second drive replaces the old call");
                    c.Hear("correction " + side + "two long", c.Pos); Check(c.Book.Notes.Count == had && string.Join(",", c.Book.Notes[0].Tokens).EndsWith("2,Long"), "\"correction\" replaces the last call");
                }
                var v = new FakeVoice(); Drive(dir, new SimSource(road, "Test", 80, false, 0), Mode.Rally, v, new Settings(), null);
                Check(v.Said.SelectMany(x => Words.Parse(x)).SequenceEqual(e.Book.Notes.SelectMany(n => n.Tokens)), "read back word for word");
                var q2 = Drive(Path.Combine(tmp, "silent"), new SimSource(road, "Test", 60, false, 1.0), Mode.Recce, new FakeVoice(), new Settings(), null).Book;
                Check(q2.Notes.Count == 0 && q2.Shapes.Count > 15, "say nothing, nothing is written (" + q2.Shapes.Count + " suggestions)");
            }
            if (on("other"))
            { // spoken call before a corner, and buttons after it
                var dir = Path.Combine(tmp, "speech"); var turns = Engine.Books(Path.Combine(tmp, "restart"))[0].Notes.Where(x => x.IsTurn).ToList(); var first = turns.First(x => x.S > 200 && turns.All(y => y == x || y.End < x.S - 90 || y.S > x.S)); // on its own: said just after another corner, the words could mean that one
                bool said = false, pressed = false, atOnce = false; string word = (first.Dir < 0 ? "left" : "right") + " two long don't cut";
                var e = Drive(dir, new SimSource(road, "Test", 60, false, 1.0), Mode.Recce, new FakeVoice(), Auto(), (en, sm) =>
                {
                    if (!said && en.Pos > first.S - 50) { said = true; en.Hear(word, en.Pos); atOnce = en.Book.Notes.Any(q => q.Spoken && string.Join(",", q.Tokens).EndsWith("2,Long,DontCut")); }
                    if (said && !pressed) { pressed = true; en.Do(Act.Faster); en.Do(Act.Caution); }
                });
                Check(atOnce, "a spoken call is written at once");
                var got = e.Book.Notes.FirstOrDefault(q => q.Spoken);
                Check(got != null && Math.Abs(got.S - first.S) < 5, "spoken call lands on its corner");
                Check(got != null && string.Join(",", got.Tokens) == "Caution," + (first.Dir < 0 ? "Left3" : "Right3") + ",Long,DontCut", "buttons change it: " + (got == null ? "-" : string.Join(",", got.Tokens)));
            }
            if (part == "all") { Speech(); Memory(); Edit(); }
            Directory.Delete(tmp, true);
            Console.WriteLine(_bad == 0 ? "ALL PASSED" : _bad + " FAILED"); return _bad;
        }

        /// <summary>How close automatic notes come to the game's own (Pacenote Pal .yml).</summary>
        static void Compare(string yml, List<Dictionary<string, object>> mine)
        {
            var stock = new List<KeyValuePair<double, string>>(); double d = 0;
            foreach (var l in File.ReadLines(yml))
            {
                var m = Regex.Match(l, "distance: ([\\d.]+)"); if (m.Success) d = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                m = Regex.Match(l, "notes: \\[(.*)\\]"); if (m.Success) { var t = m.Groups[1].Value.Split(new[] { ", " }, 0).FirstOrDefault(Words.IsTurn); if (t != null) stock.Add(new KeyValuePair<double, string>(d, t)); }
            }
            var my = mine.Select(c => new KeyValuePair<double, string>(Convert.ToDouble(c["DistanceM"]), ((System.Collections.ArrayList)c["Tokens"]).Cast<string>().FirstOrDefault(Words.IsTurn))).Where(c => c.Value != null).ToList();
            int slight = stock.RemoveAll(q => q.Value.EndsWith("Flat") || q.Value.EndsWith("Kink")); Console.WriteLine("      left out: " + slight + " flats and kinks, too slight to detect on purpose");
            int found = 0, side = 0, same = 0, near = 0;
            foreach (var s in stock)
            {
                var c = my.Where(q => Math.Abs(q.Key - s.Key) < 45).OrderBy(q => Math.Abs(q.Key - s.Key) + (q.Value[0] == s.Value[0] ? 0 : 30)).FirstOrDefault(); if (c.Value == null) { Console.WriteLine("      not here: " + s.Value + " at " + s.Key); continue; } found++;
                if (c.Value[0] == s.Value[0]) side++; else continue;
                int a = Lvl(c.Value), b = Lvl(s.Value); if (a == b) same++; if (Math.Abs(a - b) <= 1) near++;
            }
            Console.WriteLine(string.Format("      against the game's notes: {0} corners there, {1} here; found {2}, right side {3}, same grade {4}, within one {5}", stock.Count, my.Count, found, side, same, near));
            Check(side >= found * 0.95, "left and right agree with the game's notes"); Check(near >= stock.Count * 0.8, "grades within one step of the game's notes");
        }
        static int Lvl(string t) { var g = Regex.Replace(t, "Left|Right", ""); return g.EndsWith("HP") ? 0 : g == "Flat" || g == "Kink" ? 7 : g == "Square" ? 1 : g == "Chicane" ? 3 : int.Parse(g); }

        /// <summary>The real reader, on memory laid out as the game does it.</summary>
        static void Memory()
        {
            try { System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("Local\\acpmf_physics").Dispose(); Console.WriteLine("SKIP  the game is running"); return; } catch (FileNotFoundException) { }
            using (var p = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew("Local\\acpmf_physics", 800)) using (var g = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew("Local\\acpmf_graphics", 1500)) using (var s = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew("Local\\acpmf_static", 700))
            using (var pv = p.CreateViewAccessor()) using (var gv = g.CreateViewAccessor()) using (var sv = s.CreateViewAccessor())
            {
                var src = new GameSource(); Check(!src.Read().Live, "game memory: menus (all zero) are not a stage");
                pv.Write(0, 5); pv.Write(24, 0.25f); pv.Write(28, 61.5f); pv.Write(88, 30f); gv.Write(156, 1234.5f); gv.Write(256, 10f); gv.Write(260, 20f); gv.Write(264, 30f);
                sv.WriteArray(68, "acr_fabia".ToCharArray(), 0, 9); sv.WriteArray(134, "Saverne".ToCharArray(), 0, 7);
                var r = src.Read(); Check(r.Live && r.Track == "Saverne" && r.Car == "acr_fabia" && r.X == 10 && r.Y == 20 && r.Z == 30 && Math.Abs(r.Steer - 0.25) < 1e-6 && r.SpeedKmh == 61.5 && r.Distance == 1234.5, "game memory: every value lands");
            }
        }

        /// <summary>A synthetic voice says calls, the recogniser has to get them.</summary>
        static string Same(string t) { return string.Join(";", Words.Orders(t).Select(o => o.Drop + "," + o.Fix + "," + o.Grade + "," + o.Side + "," + o.Step + "," + string.Join("+", o.Tokens))); }
        static void Speech()
        {
            Speech(false); Speech(true); if (SpeechRecognitionEngine.InstalledRecognizers().Count == 0) return; int ok = 0, all = 0; // "remove last three": the right number, or asked again, never another one
            using (var tts = new SpeechSynthesizer()) using (var rec = Listener.Make(false)) foreach (var v in tts.GetInstalledVoices().Select(x => x.VoiceInfo.Name)) foreach (var s in new[] { "remove last two", "remove last three", "delete last three", "delete the last four", "remove the last five notes", "delete last two notes" })
            {
                tts.SelectVoice(v); var ms = new MemoryStream(); tts.SetOutputToWaveStream(ms); tts.Speak(s); tts.SetOutputToNull(); ms.Position = 0; rec.SetInputToWaveStream(ms); var r = rec.Recognize(); var got = r == null ? "" : Listener.Best(r); all++;
                var o = Words.Orders(got); if (o.Count == 1 && o[0].Drop && o[0].Many == Words.Orders(s)[0].Many) ok++; else Console.WriteLine("      " + v + " said \"" + s + "\" heard \"" + got + "\"");
            }
            Check(ok >= all * 0.7, "remove last three: " + ok + " of " + all + " understood");
        }
        static void Speech(bool rare)
        {
            if (SpeechRecognitionEngine.InstalledRecognizers().Count == 0) { Console.WriteLine("SKIP  no speech recogniser"); return; }
            var say = rare ? "right two rocks|left four rocks outside|right three tree|left five logs|right four ditch outside|left three handbrake|right five wet|left two mud|snow|ice|crossroad|roundabout|left four holes|right three big dip|left acute hairpin|right open hairpin|right six caution inside".Split('|') : "left four long|right two don't cut|hairpin left|caution right three tightens|over crest left five|left six into right four|right five one hundred|left three tightens to two|correction right four|don't cut|one fifty|and left two short|three right|four left long|two right don't cut|hairpin left opens|correct it to left three|make it four|change it to right|delete that|delete right four|remove two left|delete the left three".Split('|'); int ok = 0, all = 0, wrong = 0;
            using (var tts = new SpeechSynthesizer()) using (var rec = Listener.Make(false) /* never let Windows train your voice profile on robot voices */)
            {
                string rej = ""; rec.SpeechRecognitionRejected += (o, a) => { var t = Listener.Best(a.Result); rej = Listener.Usable(t) ? t : ""; };
                foreach (var v in tts.GetInstalledVoices().Select(x => x.VoiceInfo.Name))
                {
                    tts.SelectVoice(v); int mine = 0;
                    foreach (var s in say)
                    {
                        var ms = new MemoryStream(); tts.SetOutputToWaveStream(ms); tts.Speak(s); tts.SetOutputToNull(); ms.Position = 0; rej = "";
                        rec.SetInputToWaveStream(ms); var r = rec.Recognize(); var got = r != null ? Listener.Best(r) : rej; all++;
                        if (Same(got) == Same(s)) { ok++; mine++; } else { if (got != "") wrong++; Console.WriteLine("      " + v + " said \"" + s + "\" heard \"" + got + "\""); }
                    }
                    Console.WriteLine("      " + v + ": " + mine + " of " + say.Length);
                }
            }
            // robot voices on an untrained recogniser: a good two thirds when this was tuned. A real voice in a headset is the test that counts
            Check(ok >= all * (rare ? 0.4 : 0.7), (rare ? "seldom used words: " : "speech: ") + ok + " of " + all + " calls understood, " + wrong + " wrong, the rest asked again");
        }
    }
}
