// ACR Recce - stages that run over the same road: carrying notes from one to the other.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AcrRecce
{
    /// <summary>The bit of road two stages have in common: from where to where on each, in metres from its start.</summary>
    public class Stretch { public double From0, From1, To0, To1; public double Length { get { return From1 - From0; } } }

    /// <summary>Many stages are a piece of a longer one. Notes for the same road in the same direction can be carried over.</summary>
    public static class Share
    {
        const double Step = 10, Least = 200, Off = 8;
        static readonly Regex Part = new Regex("^(.+?)(Full|Short|Cut?)\\d*(Forward|Reverse)$");
        /// <summary>The valley and the direction of a stage, from the game's own name for it; null when it doesn't say.</summary>
        public static string Family(string id) { var m = id == null ? null : Part.Match(id); return m == null || !m.Success ? null : m.Groups[1].Value + " " + m.Groups[3].Value; }

        /// <summary>The longest bit of a that lies on b and goes the same way, or null.</summary>
        public static Stretch Same(List<PathPoint> a, List<PathPoint> b)
        {
            if (a.Count < 9 || b.Count < 9) return null; double x0 = b.Min(p => p.X) - Off, x1 = b.Max(p => p.X) + Off, z0 = b.Min(p => p.Z) - Off, z1 = b.Max(p => p.Z) + Off, end = a[a.Count - 1].S, len = b[b.Count - 1].S; Stretch best = null, run = null;
            for (double s = a[0].S; s <= end; s += Step)
            {
                var p = Scene.At(a, s); double off = 1e9, t = 0; bool on = p[0] >= x0 && p[0] <= x1 && p[2] >= z0 && p[2] <= z1;
                if (on && run != null) { t = Locate.Find(b, p[0], p[1], p[2], run.To1 - 5, run.To1 + 3 * Step, out off); on = off <= Off && t > run.To1 - 5; } // goes on where it was
                else if (on) { t = Locate.Find(b, p[0], p[1], p[2], 0, 1e9, out off); on = off <= Off; }
                if (on) { var q = Scene.At(a, s < end - 6 ? s + 6 : s - 6); int k = s < end - 6 ? 1 : -1; var u = Scene.At(b, Math.Max(0, t - 6)); var v = Scene.At(b, Math.Min(len, t + 6)); on = k * ((q[0] - p[0]) * (v[0] - u[0]) + (q[2] - p[2]) * (v[2] - u[2])) > 0; }
                if (!on) { run = null; continue; }
                if (run == null) run = new Stretch { From0 = s, To0 = t }; run.From1 = s; run.To1 = t; if (best == null || run.Length > best.Length) best = run;
            }
            if (best == null || best.Length < Least) return null; double add = Math.Min(Math.Min(best.From0 - a[0].S, best.To0), Step); best.From0 -= add; best.To0 -= add; add = Math.Min(Math.Min(end - best.From1, len - best.To1), Step); best.From1 += add; best.To1 += add; return best; // it was measured in steps
        }

        /// <summary>Where a place on the one road is on the other.</summary>
        static double Over(List<PathPoint> from, List<PathPoint> to, Stretch st, double s)
        {
            double off, guess = st.To0 + (s - st.From0) * (st.To1 - st.To0) / Math.Max(1, st.Length); var p = Scene.At(from, s); double t = Locate.Find(to, p[0], p[1], p[2], guess - 60, guess + 60, out off); return Math.Max(st.To0, Math.Min(st.To1, off <= Off + 4 && t >= 0 ? t : guess));
        }

        /// <summary>The notes on the shared road, with their places on the other stage.</summary>
        public static List<Note> Carry(Notebook from, List<PathPoint> to, Stretch st)
        {
            var r = new List<Note>(); double len = to[to.Count - 1].S;
            foreach (var n in from.Notes.OrderBy(q => q.S))
            {
                double mid = n.S + n.Len / 2; if (mid < st.From0 || mid > st.From1) continue; double a = Math.Max(n.S, st.From0), b = Math.Min(n.End, st.From1), s = Over(from.Path, to, st, a); var tok = new List<string>(n.Tokens);
                if (s < len - 80) { if (tok.Remove("StopAtMarshals")) tok.Remove("SlowDown"); tok.Remove("Finish"); } // the other stage doesn't end here
                if (tok.Count == 0) continue; double l = a > n.S || b < n.End ? Math.Max(1, b - a) : n.Len; r.Add(new Note { S = Math.Max(0, Math.Min(s, len - l)), Len = l, Tokens = tok, Spoken = n.Spoken, Placed = true, NumberFirst = n.NumberFirst });
            }
            return r;
        }

        /// <summary>Copies the notes on the shared road into another set. What was written there goes to its deleted notes; the rest of it stays. Returns how many were copied, and how many made room.</summary>
        public static int Put(Notebook from, Notebook into, out int gone)
        {
            gone = 0; if (from.Notes.Count == 0) return 0; var st = Same(from.Path, into.Path); if (st == null) return 0; var add = Carry(from, into.Path, st); if (add.Count == 0) return 0;
            double a = st.To0, b = from.Reach >= st.From1 ? st.To1 : Over(from.Path, into.Path, st, Math.Max(st.From0, from.Reach)); var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            foreach (var o in into.Notes.ToList())
            {
                double mid = o.S + o.Len / 2; if ((mid < a || mid > b) && !add.Any(n => n.IsTurn && n.Dir == o.Dir && n.S < o.End && n.End > o.S)) continue; into.Notes.Remove(o);
                if (!add.Any(n => Math.Abs(n.S - o.S) < 5 && n.NumberFirst == o.NumberFirst && n.Tokens.SequenceEqual(o.Tokens))) { o.Gone = now; into.Deleted.Add(o); gone++; }
            }
            if (!into.Notes.Any(n => n.S < add[0].S)) { var t = add[0].Tokens; int i = t.FindIndex(q => q == "Into" || q == "And"); if (i >= 0 && t.Count > 1 && t.Take(i).All(q => q == "Caution")) t.RemoveAt(i); } // nothing comes before it any more
            into.Notes.AddRange(add); into.Sort(); if (into.Driven >= 0 && a <= into.Driven + 60) into.Driven = Math.Max(into.Driven, b); return add.Count;
        }
    }
}
