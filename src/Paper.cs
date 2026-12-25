// ACR Recce - the co-driver's notebook as it looks on paper: handwriting, shorthand and signs.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace AcrRecce
{
    static class Paper
    {
        public class Row { public string Km = ""; public List<string> Tokens; public bool First; public int Number; public bool Struck; }

        static readonly Color Sheet = Color.FromArgb(243, 236, 214), Rule = Color.FromArgb(176, 196, 214), Margin = Color.FromArgb(214, 120, 116), Ink = Color.FromArgb(24, 34, 78), Red = Color.FromArgb(196, 22, 28), Pencil = Color.FromArgb(120, 112, 98);
        static readonly string Hand = new[] { "Segoe Print", "Ink Free", "Comic Sans MS" }.FirstOrDefault(n => FontFamily.Families.Any(f => f.Name == n)) ?? "Segoe UI";

        // ---------------------------------------------------------------- shorthand
        // A piece is text or, starting with '#', a drawn sign. '!' in front makes it red, '~' small.
        static List<string> Short(IList<string> tokens, bool first)
        {
            var r = new List<string>();
            foreach (var t in tokens)
            {
                if (Words.IsTurn(t))
                {
                    var side = t[0] == 'L' ? "L" : "R"; var g = t.Substring(t[0] == 'L' ? 4 : 5); int n;
                    if (int.TryParse(g, out n)) { r.Add(first ? g + side : side + g); continue; }
                    var sign = g == "HP" ? "#hp" : g == "AcuteHP" ? "#hpa" : g == "OpenHP" ? "#hpo" : g == "Square" ? "#sq" : g == "Kink" ? "#kink" : g == "Chicane" ? "#chic" : "Fl"; if (sign[0] == '#') sign += side;
                    if (first) { r.Add(sign); r.Add(side); } else { r.Add(side); r.Add(sign); } continue;
                }
                if (Words.IsDistance(t)) { r.Add("=" + t.Substring(4)); continue; }
                string s; r.AddRange((Table.TryGetValue(t, out s) ? s : "~" + Words.Say(t)).Split(' ').Select(p => p.Replace('_', ' ')));
            }
            return r;
        }
        static readonly Dictionary<string, string> Table = ("Long=~lg|VeryLong=~v.lg|Short=~sh|Tightens=#tight|TightensLate=~late #tight|Tighten1=#tight 1|Tighten2=#tight 2|Tighten3=#tight 3|Tighten4=#tight 4|Tighten5=#tight 5|Opens=#open|OpensLate=~late #open|" +
            "Plus=+|Minus=−|Into=#to|And=&|Caution=!!|CautionInside=!! ~in|CautionOutside=!! ~out|DontCut=!DC|Cut=~cut|SmallCut=~s.cut|BigCut=~BIG_cut|Crest=#crest|SmallCrest=~s. #crest|BigCrest=~big #crest|FlatCrest=~fl #crest|OverCrest=~ov #crest|" +
            "Jump=#jump|JumpBig=~big #jump|JumpSmall=~s. #jump|JumpMaybe=#jump ?|OverJump=~ov #jump|OverBigJump=~ov_big #jump|Dip=#dip|IntoDip=#to #dip|BigDip=~big #dip|Bump=#bump|Bumps=#bumps|OverBump=~ov #bump|OverBumps=~ov #bumps|" +
            "KeepLeft=~k #left|KeepRight=~k #right|KeepIn=~k.in|KeepOut=~k.out|KeepMiddle=~k.mid|Brake=!BR|HeavyBrake=!BR!|Handbrake=~h/b|SlowDown=!slow|Bridge=~br|OverBridge=~ov_br|UnderBridge=~u/br|Junction=~jct|AtJunction=~@jct|Crossroad=#x|AtTheCrossroad=~@ #x|" +
            "Narrows=#narrow|Widens=#wide|Finish=FIN|FlatOut=FLAT|BadCamber=~camb|Slippery=!~slip|Water=#water|WaterSplash=#water|ThroughWater=#water|Wet=~wet|Ford=#water|Gravel=~grvl|OnGravel=~grvl|OnAsphalt=~tar|LongStraight=~lg_str|Sudden=~sudd|Hidden=~hid|Immediate=~imm|" +
            "AtTheGate=~@gate|ThroughGate=~gate|AtTheHouse=~@house|AtTheSign=~@sign|DitchInside=!~ditch_in|DitchOutside=!~ditch_out|RocksInside=!~rocks_in|RocksOutside=!~rocks_out|Rock=!~rock|Rocks=!~rocks|LogsInside=!~logs_in|LogsOutside=!~logs_out|Logs=!~logs|TreeInside=!~tree_in|TreeOutside=!~tree_out|" +
            "ThroughTunnel=~tunnel|Roundabout=~r/bout|UpHill=~up|Downhill=~down")
            .Split('|').ToDictionary(p => p.Substring(0, p.IndexOf('=')), p => p.Substring(p.IndexOf('=') + 1));

        // ---------------------------------------------------------------- drawing one call
        static float Piece(Graphics g, string p, float x, float y, float h, bool draw)
        {
            bool red = p.Length > 1 && p[0] == '!'; if (red) p = p.Substring(1); bool small = p.Length > 1 && p[0] == '~'; if (small) p = p.Substring(1); bool far = p.Length > 1 && p[0] == '='; if (far) p = p.Substring(1);
            if (p[0] == '#') { float w; Sign(g, p.Substring(1), x, y, h, red ? Red : Ink, draw, out w); return w + h * 0.16f; }
            using (var f = new Font(Hand, h * (small ? 0.5f : far ? 0.62f : 0.72f), FontStyle.Bold, GraphicsUnit.Pixel))
            {
                float w = g.MeasureString(p, f, 9999, StringFormat.GenericTypographic).Width, top = y + h * (small ? 0.2f : far ? 0.08f : -0.02f);
                if (draw)
                {
                    using (var b = new SolidBrush(red ? Red : Ink)) g.DrawString(p, f, b, x, top, StringFormat.GenericTypographic);
                    if (far) using (var pen = Pen(Ink, h * 0.035f)) g.DrawLine(pen, x - h * 0.03f, y + h * 0.93f, x + w + h * 0.04f, y + h * 0.9f); // distances are underlined
                }
                return w + h * (far ? 0.3f : 0.2f);
            }
        }
        static Pen Pen(Color c, float w) { return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }; }

        static void Sign(Graphics g, string s, float x, float y, float h, Color c, bool draw, out float w)
        {
            // every sign is drawn in a box 100 high; mirrored for the left
            bool left = s.Length > 1 && s.EndsWith("L"), turned = left || (s.Length > 1 && s.EndsWith("R")); var n = turned ? s.Substring(0, s.Length - 1) : s; if (s == "left") { n = "right"; left = true; }
            float wide = n == "tight" || n == "open" ? 78 : n == "to" || n == "right" ? 72 : n == "crest" || n == "dip" ? 88 : n == "jump" ? 100 : n == "bumps" ? 100 : n == "bump" ? 50 : n == "water" ? 80 : n == "x" ? 60 : n == "chic" ? 62 : n == "kink" ? 48 : n == "narrow" || n == "wide" ? 60 : 62;
            w = wide * h / 100; if (!draw) return; var st = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(h / 100, h / 100); if (left) { g.TranslateTransform(wide, 0); g.ScaleTransform(-1, 1); }
            using (var p = Pen(c, 7.5f))
            {
                Action<float[]> line = q => g.DrawLines(p, Enumerable.Range(0, q.Length / 2).Select(i => new PointF(q[2 * i], q[2 * i + 1])).ToArray()); Action<float[]> curve = q => g.DrawCurve(p, Enumerable.Range(0, q.Length / 2).Select(i => new PointF(q[2 * i], q[2 * i + 1])).ToArray(), 0.6f);
                switch (n)
                {
                    case "tight": line(new float[] { 6, 26, 70, 51, 8, 78 }); break;
                    case "open": line(new float[] { 70, 26, 8, 52, 71, 77 }); break;
                    case "to": case "right": line(new float[] { 5, 53, 64, 51 }); line(new float[] { 45, 34, 65, 51, 46, 69 }); break;
                    case "crest": curve(new float[] { 4, 72, 24, 38, 44, 29, 64, 38, 84, 73 }); break;
                    case "dip": curve(new float[] { 4, 34, 24, 66, 44, 75, 64, 66, 84, 33 }); break;
                    case "jump": curve(new float[] { 3, 82, 18, 58, 34, 52, 48, 60, 58, 82 }); curve(new float[] { 34, 36, 54, 18, 74, 24, 90, 48 }); line(new float[] { 72, 42, 91, 50, 95, 28 }); break;
                    case "bump": line(new float[] { 4, 72, 24, 36, 45, 73 }); break;
                    case "bumps": line(new float[] { 4, 72, 19, 38, 34, 71, 50, 37, 65, 72, 80, 38, 95, 71 }); break;
                    case "water": curve(new float[] { 4, 44, 18, 34, 34, 45, 50, 35, 74, 44 }); curve(new float[] { 4, 66, 18, 56, 34, 67, 50, 57, 74, 66 }); break;
                    case "x": line(new float[] { 8, 26, 50, 76 }); line(new float[] { 51, 27, 9, 75 }); break;
                    case "narrow": curve(new float[] { 8, 22, 22, 50, 8, 80 }); curve(new float[] { 52, 22, 38, 50, 52, 80 }); break;
                    case "wide": curve(new float[] { 22, 22, 8, 50, 22, 80 }); curve(new float[] { 38, 22, 52, 50, 38, 80 }); break;
                    case "kink": curve(new float[] { 12, 86, 14, 58, 32, 42, 34, 16 }); break;
                    case "chic": curve(new float[] { 10, 88, 14, 66, 46, 54, 46, 34, 20, 24 }); line(new float[] { 36, 8, 18, 23, 35, 38 }); break;
                    case "sq": line(new float[] { 12, 86, 13, 34, 54, 33 }); line(new float[] { 40, 17, 56, 33, 40, 50 }); break;
                    default: // hairpins: open, normal, acute
                        float d = n == "hpo" ? 10 : n == "hpa" ? -8 : 0; curve(new float[] { 10, 86, 11, 40, 28, 18, 46, 30, 47 + d, 70 }); line(new float[] { 33 + d, 56, 47 + d, 73, 60 + d, 55 }); break;
                }
            }
            g.Restore(st);
        }

        /// <summary>Draws a call at x, y in a line h high, squeezed when it is wider than most.</summary>
        internal static void Call(Graphics g, IList<string> tokens, bool first, bool shorthand, float x, float y, float h, float most)
        {
            var p = shorthand ? Short(tokens, first) : new List<string> { "~" + Words.Show(tokens, new[] { first, first, first }) }; float w = p.Sum(q => Piece(g, q, 0, 0, h, false)), k = Math.Min(1, most / w); if (!shorthand) k = Math.Min(1.35f, most / w);
            foreach (var q in p) x += Piece(g, q, x, y + h * (1 - k) / 2, h * k, true);
        }

        // ---------------------------------------------------------------- a page
        /// <summary>One sheet: 400 wide, k pixels for each. head and note are printed small at the top.</summary>
        public static Bitmap Page(string head, string note, IList<Row> rows, int lines, float foot, bool shorthand, float k)
        {
            float high = 54 + lines * 46 + foot; var b = new Bitmap((int)(400 * k), (int)(high * k), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Sheet); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.ScaleTransform(k, k);
                using (var ring = new Pen(Color.FromArgb(92, 94, 100), 2.4f)) using (var hole = new SolidBrush(Color.FromArgb(70, 62, 50)))
                    for (int i = 0; i < 16; i++) { float x = 13 + i * 24.9f; g.FillEllipse(hole, x - 4, 7, 8, 8); g.DrawArc(ring, x - 4, -7, 8, 19, 0, 180); }
                using (var f = new Font(Hand, 17, FontStyle.Bold, GraphicsUnit.Pixel)) using (var ink = new SolidBrush(Ink)) using (var red = new SolidBrush(Red)) using (var sf = new StringFormat { Alignment = StringAlignment.Far })
                { g.DrawString(head, f, ink, 14, 19); g.DrawString(note, f, red, 390, 19, sf); }
                using (var line = new Pen(Rule, 1.2f)) for (int i = 0; i <= lines; i++) g.DrawLine(line, 0, 51 + i * 46, 400, 51 + i * 46);
                using (var m = new Pen(Margin, 1.4f)) g.DrawLine(m, 62, 51, 62, 51 + lines * 46);
                for (int i = 0; i < rows.Count && i < lines; i++)
                {
                    var r = rows[i]; float y = 52 + i * 46;
                    if (r.Struck) using (var mark = new SolidBrush(Color.FromArgb(120, 255, 214, 64))) g.FillRectangle(mark, 64, y + 4, 330, 39);
                    using (var f = new Font(Hand, r.Number > 0 ? 25 : 13.5f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var c = new SolidBrush(r.Number > 0 ? Red : Pencil)) g.DrawString(r.Number > 0 ? r.Number.ToString() : r.Km, f, c, r.Number > 0 ? 20 : 11, y + (r.Number > 0 ? 0 : 11));
                    Call(g, r.Tokens, r.First, shorthand, 74, y + 2, 42, 314);
                    if (r.Struck) using (var p = Pen(Red, 3.2f)) g.DrawCurve(p, new[] { new PointF(70, y + 28), new PointF(160, y + 21), new PointF(270, y + 26), new PointF(384, y + 18) });
                }
            }
            return b;
        }

        /// <summary>What the signs mean.</summary>
        public static Bitmap Key(float k)
        {
            var all = "right 3;three left;hairpin left;acute hairpin right;open hairpin right;square right;left kink;right chicane;left flat;caution;don't cut;cut;tightens;tightens to two;opens;long;very long;into;crest;over crest;jump;jump maybe;dip;bump;bumps;narrows;widens;keep left;keep right;keep in;crossroad;water;brake;junction;plus;100".Split(';').Select(t => { var f = new List<bool>(); var w = Words.Parse(t, null, f); return new { t, w, f = f.Count > 0 && f[0] }; }).ToList();
            var b = new Bitmap((int)(800 * k), (int)(590 * k), System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(b)) using (var f = new Font("Segoe UI", 14, GraphicsUnit.Pixel))
            {
                g.Clear(Sheet); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.ScaleTransform(k, k); using (var h = new Font(Hand, 20, FontStyle.Bold, GraphicsUnit.Pixel)) using (var i = new SolidBrush(Ink)) g.DrawString("What the signs mean", h, i, 14, 8);
                for (int i = 0; i < all.Count; i++) { float x = 16 + i / 12 * 262, y = 50 + i % 12 * 44; Call(g, all[i].w, all[i].f, true, x, y, 38, 100); g.DrawString(all[i].t == "100" ? "distance in metres" : all[i].t, f, Brushes.Black, x + 104, y + 11); }
            }
            return b;
        }
    }
}
