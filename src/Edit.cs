// ACR Recce - changing notes after the drive: what the review screen does, without the screen.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AcrRecce
{
    /// <summary>Every change goes through here, so every change can be undone.</summary>
    public class Editor
    {
        class Before { public List<Note> Notes, Deleted; public string What; public int At; }
        readonly Engine _e; readonly List<Before> _undo = new List<Before>(); string _file; readonly HashSet<string> _kept = new HashSet<string>();
        public Editor(Engine e) { _e = e; }

        public static readonly string[] Grades = { "HP", "1", "2", "3", "4", "5", "6", "Flat" };
        /// <summary>Extras offered as buttons; anything else can be typed.</summary>
        public static readonly string[] Extras = { "DontCut", "Caution", "Long", "Tightens", "Opens", "Crest", "Jump", "Bump", "Narrows", "Into" };

        /// <summary>Every sign that can be added to a note by its name, in the order of the alphabet.</summary>
        public static readonly string[] Signs = Words.All.Where(t => !Words.IsTurn(t) && !Words.IsDistance(t) && t != "And" && t != "Into").OrderBy(t => Words.Say(t)).ToArray();
        /// <summary>The signs a few typed letters can mean: names that begin so first, then names with a word that begins so, then the rest.</summary>
        public static List<string> Find(string typed)
        {
            var q = typed.Trim().ToLowerInvariant().Replace("’", "'"); if (q == "") return Signs.ToList(); Func<string, string, int> fit = (name, w) => name == w ? 0 : name.StartsWith(w) ? 1 : (" " + name).Contains(" " + w) ? 2 : name.Contains(w) && w.Length > 2 ? 4 : 9; string bare = q.Replace("'", "");
            // other names for a sign count too: "bumpy" finds bumps
            return Signs.Select(t => new { t, n = Math.Min(Math.Min(fit(Words.Say(t), q), fit(Words.Say(t).Replace("'", ""), bare)), Words.Phrases.Where(p => p.Value == t).Select(p => fit(p.Key, q) + 1).DefaultIfEmpty(9).Min()) }).Where(x => x.n < 9).OrderBy(x => x.n).ThenBy(x => Words.Say(x.t).Length).Select(x => x.t).ToList();
        }

        internal static List<Note> Copy(List<Note> l) { return l.Select(n => new Note { S = n.S, Len = n.Len, Tokens = new List<string>(n.Tokens), Spoken = n.Spoken, Placed = n.Placed, NumberFirst = n.NumberFirst, Gone = n.Gone }).ToList(); }

        /// <summary>Remembers the notes as they are now. Call before a change.</summary>
        public void Keep(string what, Note about = null)
        {
            var b = _e.Book; if (b == null) return; if (b.File != _file) { _undo.Clear(); _file = b.File; }
            if (b.File != null && _kept.Add(b.File)) _e.Backup();
            _undo.Add(new Before { Notes = Copy(b.Notes), Deleted = Copy(b.Deleted), What = what, At = about == null ? -1 : b.Notes.IndexOf(about) }); if (_undo.Count > 200) _undo.RemoveAt(0);
        }
        /// <summary>What Undo would take back, or null.</summary>
        public string CanUndo { get { return _undo.Count == 0 || _e.Book == null || _e.Book.File != _file ? null : _undo[_undo.Count - 1].What; } }
        public Note Undone; // the note the last undo was about, null when it isn't there any more
        public string Undo()
        {
            var what = CanUndo; if (what == null) return null; var b = _undo[_undo.Count - 1]; _undo.RemoveAt(_undo.Count - 1);
            _e.Book.Notes = b.Notes; _e.Book.Deleted = b.Deleted; Undone = b.At < 0 ? null : b.Notes[b.At]; Done(); return what;
        }
        void Done() { _e.Touch(); _e.Save(); }

        /// <summary>Puts the middle of a note at this many metres. No undo step of its own: a drag is many of these.</summary>
        public void Drag(Note n, double middle)
        {
            var b = _e.Book; if (b == null || !b.Notes.Contains(n)) return; n.S = Math.Max(0, Math.Min(Math.Max(0, b.Length - n.Len), middle - n.Len / 2)); n.Placed = true; b.Sort();
        }
        public void Dropped() { Done(); }
        /// <summary>Puts the start of a note at this many metres.</summary>
        public void MoveTo(Note n, double s) { var b = _e.Book; if (b == null || !b.Notes.Contains(n) || Math.Abs(n.S - s) < 5) return; Keep("Move " + Words.Show(n), n); n.S = Math.Max(0, Math.Min(Math.Max(0, b.Room - n.Len), s)); n.Placed = true; b.Sort(); Done(); }

        // ---------------------------------------------------------------- writing by hand, without driving
        static bool Taken(Notebook b, Note c) { return b.Notes.Any(n => n.IsTurn && n.S < c.End && n.End > c.S); }
        /// <summary>Where the next note belongs: the next corner on the map without one, or, when the road isn't known, as far on as the last note says. corner: what the road looks like there, or null.</summary>
        public double Next(double after, out Note corner)
        {
            corner = null; var b = _e.Book; if (b == null) return 0; corner = b.Shapes.Where(c => c.S >= after - 1 && !Taken(b, c)).OrderBy(c => c.S).FirstOrDefault(); if (corner != null) return corner.S;
            var last = b.Notes.LastOrDefault(n => n.S <= after + 1); if (last == null) return Math.Min(after, b.Room); int d = DistanceOf(last); return Math.Min(Math.Max(after, last.End + (d > 0 ? d : 50)), b.Room);
        }
        /// <summary>The corner of the road at this place that has no note yet.</summary>
        public Note Corner(double s) { var b = _e.Book; return b == null ? null : b.Shapes.Where(c => c.S - 25 <= s && c.End + 10 >= s && !Taken(b, c)).OrderBy(c => Math.Abs(c.S - s)).FirstOrDefault(); }
        /// <summary>Writes a typed call at this many metres; one line can hold several corners, and each gets a note. Returns the last one, or null and what is wrong.</summary>
        public Note Write(double s, string text, out string bad)
        {
            bad = ""; var b = _e.Book; if (b == null) { bad = "No stage is open"; return null; } var no = new List<string>(); var first = new List<bool>(); var tok = Words.Parse(text, no, first);
            if (no.Count > 1) { var w = no.Where(q => !Words.Ones.Contains(q)).ToList(); if (w.Count > 0) no = w; } if (no.Count > 0) { bad = "The co-driver doesn't know: " + string.Join(", ", no); return null; } var groups = Engine.Groups(tok).Where(g => g.Any(t => t != "Into" && t != "And")).ToList(); if (groups.Count == 0) { bad = "Type a call, like: left 4 long"; return null; }
            if (s < 0 || s > b.Room && b.Room > 0) { bad = "The stage ends at " + (b.Room / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " km"; return null; }
            var there = b.Notes.FirstOrDefault(n => Math.Abs(n.S - s) < 5); if (there != null) { bad = "There is a note here already: " + Words.Show(there); return null; }
            Keep("Write " + Words.Show(tok, first)); Note note = null; int corner = 0;
            foreach (var g in groups)
            {
                int i = g.FindIndex(Words.IsTurn), side = i < 0 ? 0 : g[i].StartsWith("Left") ? -1 : 1; double at = s; Note c = null;
                if (note != null) { int d = DistanceOf(note); at = Math.Min(note.End + (d > 0 ? d : 10), b.Room); }
                if (side != 0) c = note == null ? b.Shapes.Where(q => q.Dir == side && q.S - 25 <= s && q.End + 10 >= s && !Taken(b, q)).OrderBy(q => Math.Abs(q.S - s)).FirstOrDefault() : b.Shapes.Where(q => q.Dir == side && q.S >= note.End - 10 && q.S <= at + 150 && !Taken(b, q)).OrderBy(q => q.S).FirstOrDefault();
                note = new Note { S = c != null ? c.S : at, Len = c != null ? c.Len : 15, Tokens = g, Spoken = true, Placed = true, NumberFirst = side != 0 && corner < first.Count && first[corner] }; if (side != 0) corner++; b.Notes.Add(note); b.Sort();
            }
            Done(); return note;
        }

        /// <summary>A new note here. Starts as the corner measured on the drive when there is one nearby without a note.</summary>
        /// <summary>A note for every corner that has none yet. Undo takes them all away again.</summary>
        public int FillIn()
        {
            var b = _e.Book; if (b == null) return 0; var l = b.Shapes.Where(c => c.IsTurn && !Taken(b, c)).ToList(); if (l.Count == 0) return 0; Keep("Write " + l.Count + " corners");
            foreach (var c in l) b.Notes.Add(new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens), Placed = true, NumberFirst = _e.Set.NumberFirst }); b.Sort(); Done(); return l.Count;
        }
        public Note Add(double s)
        {
            var b = _e.Book; if (b == null) return null; Keep("Add note");
            var c = b.Shapes.Where(q => q.S - 25 <= s && q.End + 25 >= s && !b.Notes.Any(n => n.IsTurn && n.S < q.End && n.End > q.S)).OrderBy(q => Math.Abs(q.S + q.Len / 2 - s)).FirstOrDefault();
            var note = c != null ? new Note { S = c.S, Len = c.Len, Tokens = new List<string>(c.Tokens) } : new Note { Len = 15, S = Math.Max(0, Math.Min(Math.Max(0, b.Length - 15), s - 7.5)), Tokens = new List<string> { Bend(s) } };
            note.Spoken = note.Placed = true; note.NumberFirst = _e.Set.NumberFirst; b.Notes.Add(note); b.Sort(); Done(); return note;
        }
        /// <summary>Which way the road goes here, for a note where no corner was measured.</summary>
        string Bend(double s)
        {
            var b = _e.Book; var p = b.Path.Where(q => q.S >= s - 30 && q.S <= s + 30).ToList(); if (p.Count < 5) return "Right4";
            var k = Road.Curvature(p, Road.UpAxis(b.Path)).Sum() * (b.Hand == 0 ? 1 : b.Hand); return k < 0 ? "Left4" : "Right4";
        }

        public void Side(Note n, bool left)
        {
            Keep("Change " + Words.Show(n), n); int i = n.TurnIndex; var side = left ? "Left" : "Right";
            if (i < 0) n.Tokens.Insert(n.Tokens.TakeWhile(t => t == "Caution" || t == "Into" || t == "And").Count(), side + "4"); else if ((n.Dir < 0) != left) n.Tokens[i] = Words.Mirror(n.Tokens[i]); Fixed(n);
        }
        public void Grade(Note n, string g)
        {
            Keep("Change " + Words.Show(n), n); int i = n.TurnIndex; if (i < 0) { n.Tokens.Insert(n.Tokens.TakeWhile(t => t == "Caution" || t == "Into" || t == "And").Count(), Bend(n.S + n.Len / 2).Substring(0, 4) == "Left" ? "Left" + g : "Right" + g); }
            else n.Tokens[i] = (n.Dir < 0 ? "Left" : "Right") + g; Fixed(n);
        }
        /// <summary>On, or off again.</summary>
        public void Extra(Note n, string t)
        {
            if (n.Tokens.Contains(t) && n.Tokens.Count == 1) return; Keep("Change " + Words.Show(n), n);
            if (!n.Tokens.Remove(t))
            {
                if (t == "Into") n.Tokens.Insert(0, t); else if (t == "Caution") n.Tokens.Insert(n.Tokens.Count > 0 && n.Tokens[0] == "Into" ? 1 : 0, t);
                else { int d = n.Tokens.FindIndex(q => Words.IsDistance(q) || q == "LongStraight"); n.Tokens.Insert(d < 0 ? n.Tokens.Count : d, t); }
            }
            Fixed(n);
        }
        /// <summary>The distance said after the corner; 0 for none.</summary>
        public void Distance(Note n, int metres)
        {
            if (metres == DistanceOf(n)) return; Keep("Change " + Words.Show(n), n); n.Tokens.RemoveAll(t => Words.IsDistance(t) || t == "LongStraight"); if (metres > 0) n.Tokens.Add("Dist" + metres); Fixed(n);
        }
        public static int DistanceOf(Note n) { int m; var t = n.Tokens.LastOrDefault(Words.IsDistance); return t != null && int.TryParse(t.Substring(4), out m) ? m : 0; }

        /// <summary>The whole call as words. Returns what is wrong with them, or "".</summary>
        public string Text(Note n, string text)
        {
            var bad = new List<string>(); var first = new List<bool>(); var tok = Words.Parse(text, bad, first);
            if (bad.Count > 0) return "The co-driver doesn't know: " + string.Join(", ", bad); if (tok.Count == 0) return "No pacenote words in that";
            if (tok.Count(Words.IsTurn) > 1) return "One corner in each note, please"; if (tok.SequenceEqual(n.Tokens) && (first.Count == 0 || first[0] == n.NumberFirst)) return "";
            Keep("Change " + Words.Show(n), n); n.Tokens = tok; n.NumberFirst = first.Count > 0 && first[0]; Fixed(n); return "";
        }
        void Fixed(Note n) { n.Spoken = n.Placed = true; Done(); }
        public void Remove(Note n) { Keep("Delete " + Words.Show(n), n); _e.Remove(n); }
    }
}
