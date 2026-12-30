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
                float w = Letters(g, p, f, null, 0, 0), top = y + h * (small ? 0.2f : far ? 0.08f : -0.02f);
                if (draw)
                {
                    using (var b = new SolidBrush(red ? Red : Ink)) Letters(g, p, f, b, x, top);
                    if (far) using (var pen = Pen(Ink, h * 0.035f)) g.DrawLine(pen, x - h * 0.03f, y + h * 0.93f, x + w + h * 0.04f, y + h * 0.9f); // distances are underlined
                }
                return w + h * (far ? 0.3f : 0.2f);
            }
        }
        static readonly StringFormat Tight = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormat.GenericTypographic.FormatFlags | StringFormatFlags.MeasureTrailingSpaces };
        static Random _shake = new Random(1);
        static float Shake(float most) { return (float)(_shake.NextDouble() * 2 - 1) * most; }
        /// <summary>Letter by letter, none quite straight: a pen in a moving car. ink null: only measures.</summary>
        static float Letters(Graphics g, string s, Font f, Brush ink, float x, float y)
        {
            float all = 0; foreach (var c in s)
            {
                var t = c.ToString(); float w = g.MeasureString(t, f, 9999, Tight).Width;
                if (ink != null && c != ' ') { var st = g.Save(); g.TranslateTransform(x + all + w / 2, y + f.Size * 0.9f + Shake(f.Size * 0.035f)); g.RotateTransform(Shake(3.2f)); float k = 1 + Shake(0.04f); g.ScaleTransform(k, k); g.DrawString(t, f, ink, -w / 2, -f.Size * 0.9f, Tight); g.Restore(st); }
                all += w;
            }
            return all;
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
            int seed = 17; foreach (var t in tokens) foreach (var c in t) seed = seed * 31 + c; _shake = new Random(seed + (int)y); // the same note always looks the same
            foreach (var q in p) x += Piece(g, q, x, y + h * (1 - k) / 2, h * k, true);
        }

        // ---------------------------------------------------------------- a page
        /// <summary>Round the sheet: room for the wire on top, the pages below and the shadow.</summary>
        public const int Side = 22, Top = 26, Below = 26;
        static Bitmap _empty; static string _emptyFor = "";
        static readonly TextureBrush Grain = MakeGrain();
        static TextureBrush MakeGrain()
        {
            var r = new Random(5); var b = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int y = 0; y < 256; y++) for (int x = 0; x < 256; x++) { int v = r.Next(100); b.SetPixel(x, y, v < 50 ? Color.FromArgb(r.Next(13), 96, 76, 40) : Color.FromArgb(r.Next(22), 255, 253, 244)); }
            using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; for (int i = 0; i < 90; i++) { float x = r.Next(256), y = r.Next(256); double a = r.NextDouble() * 6.3; using (var p = new Pen(Color.FromArgb(10 + r.Next(16), 120, 98, 60), 0.7f)) g.DrawBezier(p, x, y, x + 5 * (float)Math.Cos(a), y + 5 * (float)Math.Sin(a), x + 9 * (float)Math.Cos(a + 0.6), y + 9 * (float)Math.Sin(a + 0.6), x + 14 * (float)Math.Cos(a + 0.9), y + 14 * (float)Math.Sin(a + 0.9)); } }
            return new TextureBrush(b, WrapMode.TileFlipXY);
        }
        static GraphicsPath Leaf(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath(); p.AddLine(x + 2, y, x + w - 2, y); p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90); p.CloseFigure(); return p;
        }
        /// <summary>The pad without writing: card, a few pages under the top one, wire, lines, dirt from the road.</summary>
        static Bitmap Empty(int lines, float foot, float k)
        {
            var key = lines + "/" + foot + "/" + k; if (key == _emptyFor) return _empty; float high = 54 + lines * 46 + foot; var b = new Bitmap((int)((400 + 2 * Side) * k), (int)((high + Top + Below) * k), System.Drawing.Imaging.PixelFormat.Format32bppArgb); var rnd = new Random(11);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(k, k); g.TranslateTransform(Side, Top);
                for (int i = 9; i > 0; i--) using (var p = Leaf(2 - i, 6 - i, 402 + 2 * i, high + 4 + 2 * i, 9 + i)) using (var s = new SolidBrush(Color.FromArgb(9, 0, 0, 0))) g.FillPath(s, p);
                using (var p = Leaf(-3, -2, 407, high + 9, 8)) using (var s = new LinearGradientBrush(new RectangleF(-4, -3, 410, high + 12), Color.FromArgb(112, 88, 60), Color.FromArgb(78, 60, 42), 70f)) g.FillPath(s, p); // the card behind
                for (int i = 4; i > 0; i--) using (var p = Leaf(i * 0.5f, 0, 400 + i * 0.5f, high + i * 1.3f, 6)) using (var s = new SolidBrush(Color.FromArgb(226 - i * 6, 217 - i * 6, 192 - i * 6))) using (var e = new Pen(Color.FromArgb(70, 84, 68, 40), 0.6f)) { g.FillPath(s, p); g.DrawPath(e, p); }
                using (var p = Leaf(0, 0, 400, high, 6))
                {
                    using (var s = new LinearGradientBrush(new RectangleF(-1, -1, 402, high + 2), Color.FromArgb(247, 241, 222), Color.FromArgb(233, 224, 198), 62f)) g.FillPath(s, p); var keep = g.Save(); g.SetClip(p, CombineMode.Intersect);
                    using (var line = new Pen(Color.FromArgb(150, Rule), 1.1f)) for (int i = 0; i <= lines; i++) g.DrawLine(line, 0, 51 + i * 46, 400, 51 + i * 46 + 0.5f);
                    if (foot > 40) using (var line = new Pen(Color.FromArgb(110, Rule), 1.1f)) g.DrawLine(line, 0, 51 + (lines + 1) * 46, 400, 51 + (lines + 1) * 46);
                    using (var m = new Pen(Color.FromArgb(170, Margin), 1.3f)) g.DrawLine(m, 62, 51, 62, high);
                    // a cup stood here once, a thumb held it there, and it was folded in a door pocket
                    using (var c = new Pen(Color.FromArgb(20, 116, 76, 30), 5)) using (var c2 = new Pen(Color.FromArgb(26, 100, 62, 22), 1.4f)) { g.DrawArc(c, 286, high - 150, 124, 120, 20, 250); g.DrawArc(c2, 283, high - 153, 130, 126, 10, 280); }
                    for (int i = 0; i < 3; i++) { float x = 330 + i * 16, y = high - 40 - i * 13; for (int q = 0; q < 5; q++) using (var s = new SolidBrush(Color.FromArgb(5, 70, 54, 34))) g.FillEllipse(s, x + q * 2, y + q * 2, 44 - q * 5, 34 - q * 5); }
                    for (int i = 0; i < 46; i++) { float x = (float)(rnd.NextDouble() * 400), y = (float)(rnd.NextDouble() * high), d = 0.6f + (float)rnd.NextDouble() * 1.7f; using (var s = new SolidBrush(Color.FromArgb(24 + rnd.Next(50), 92, 70, 42))) g.FillEllipse(s, x, y, d, d * 0.8f); }
                    using (var c = new Pen(Color.FromArgb(34, 90, 74, 44), 1.2f)) using (var c2 = new Pen(Color.FromArgb(90, 255, 252, 240), 1.2f)) { g.DrawCurve(c, new[] { new PointF(0, high * 0.62f), new PointF(150, high * 0.615f), new PointF(400, high * 0.63f) }); g.DrawCurve(c2, new[] { new PointF(0, high * 0.62f + 1.3f), new PointF(150, high * 0.615f + 1.3f), new PointF(400, high * 0.63f + 1.3f) }); }
                    using (var s = new LinearGradientBrush(new RectangleF(0, 0, 400, 30), Color.FromArgb(58, 60, 46, 24), Color.FromArgb(0, 60, 46, 24), 90f)) g.FillRectangle(s, 0, 0.5f, 400, 29); // it bends into the wire
                    using (var s = new LinearGradientBrush(new RectangleF(359, 0, 42, high), Color.FromArgb(0, 70, 54, 30), Color.FromArgb(40, 70, 54, 30), 0f)) g.FillRectangle(s, 360, 0, 40, high);
                    g.FillRectangle(Grain, 0, 0, 400, high); g.Restore(keep);
                    // the corner everybody turns the page with
                    var turned = new[] { new PointF(400.6f, high - 30), new PointF(372, high + 0.6f), new PointF(381, high - 22) }; using (var under = new SolidBrush(Color.FromArgb(214, 204, 178))) g.FillPolygon(under, new[] { turned[0], new PointF(401, high + 1), turned[1] });
                    using (var fold = new LinearGradientBrush(new RectangleF(368, high - 34, 36, 38), Color.FromArgb(252, 247, 232), Color.FromArgb(206, 194, 164), 45f)) using (var fp = new GraphicsPath()) { fp.AddCurve(new[] { turned[0], new PointF(389, high - 27), turned[2] }, 0.4f); fp.AddCurve(new[] { turned[2], new PointF(375, high - 11), turned[1] }, 0.4f); fp.CloseFigure(); g.FillPath(fold, fp); using (var e = new Pen(Color.FromArgb(60, 70, 54, 30), 0.8f)) g.DrawPath(e, fp); }
                }
                if (foot > 40) // a strip of tape with the printed line on it
                {
                    float y0 = 54 + lines * 46 + 5, y1 = y0 + 60; var tape = new List<PointF>(); for (int i = 0; i <= 12; i++) tape.Add(new PointF(8 + (i % 2) * 2.2f, y0 + (y1 - y0) * i / 12)); for (int i = 12; i >= 0; i--) tape.Add(new PointF(366 - (i % 2) * 2.2f, y0 + (y1 - y0) * i / 12 + 1));
                    using (var s = new SolidBrush(Color.FromArgb(26, 0, 0, 0))) { g.TranslateTransform(1.2f, 1.6f); g.FillPolygon(s, tape.ToArray()); g.TranslateTransform(-1.2f, -1.6f); } using (var s = new LinearGradientBrush(new RectangleF(0, y0 - 1, 400, 64), Color.FromArgb(226, 250, 246, 232), Color.FromArgb(226, 236, 229, 208), 90f)) g.FillPolygon(s, tape.ToArray());
                }
                for (int i = 0; i < 17; i++) // the wire: two turns through each pair of holes
                {
                    float x = 14 + i * 23.2f; using (var hole = new SolidBrush(Color.FromArgb(52, 42, 30))) g.FillRectangle(hole, x - 4.6f, 7, 9.4f, 8.4f);
                    foreach (float q in new[] { x - 2.6f, x + 2.4f })
                    {
                        using (var s = new Pen(Color.FromArgb(60, 0, 0, 0), 2.6f)) g.DrawBezier(s, q + 2, 13, q + 3.6f, -8, q + 1.6f, -14, q, -14);
                        using (var s = Pen(Color.FromArgb(48, 50, 56), 2.8f)) g.DrawBezier(s, q, 12, q + 2.6f, -4, q + 1.4f, -16, q - 1.4f, -17); using (var s = Pen(Color.FromArgb(168, 172, 180), 1.5f)) g.DrawBezier(s, q - 0.2f, 11, q + 2.2f, -4, q + 1, -15, q - 1.4f, -16.4f); using (var s = Pen(Color.FromArgb(240, 243, 248), 0.7f)) g.DrawBezier(s, q + 0.5f, 3, q + 1.7f, -4, q + 1.2f, -9, q + 0.5f, -13);
                    }
                }
            }
            if (_empty != null) _empty.Dispose(); _emptyFor = key; return _empty = b;
        }

        /// <summary>One sheet: 400 wide and what lies round it, k pixels for each. head and note are written small at the top.</summary>
        public static Bitmap Page(string head, string note, IList<Row> rows, int lines, float foot, bool shorthand, float k)
        {
            var b = (Bitmap)Empty(lines, foot, k).Clone();
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.ScaleTransform(k, k); g.TranslateTransform(Side, Top); _shake = new Random(3);
                using (var f = new Font(Hand, 17, FontStyle.Bold, GraphicsUnit.Pixel)) using (var ink = new SolidBrush(Ink)) using (var red = new SolidBrush(Red)) { Letters(g, head, f, ink, 14, 21); float w = Letters(g, note, f, null, 0, 0); Letters(g, note, f, red, 386 - w, 21); }
                for (int i = 0; i < rows.Count && i < lines; i++)
                {
                    var r = rows[i]; float y = 52 + i * 46; int seed = 7; foreach (var c in r.Km + string.Join("", r.Tokens)) seed = seed * 31 + c; var own = new Random(seed); float tilt = (float)(own.NextDouble() * 1.5 - 1), up = (float)(own.NextDouble() * 3 - 1.5), along = (float)(own.NextDouble() * 6 - 1);
                    if (r.Struck) using (var mark = new SolidBrush(Color.FromArgb(120, 255, 214, 64))) g.FillPolygon(mark, new[] { new PointF(66, y + 5), new PointF(392, y + 3), new PointF(394, y + 40), new PointF(65, y + 43) });
                    _shake = new Random(seed); using (var f = new Font(Hand, r.Number > 0 ? 25 : 13.5f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var c = new SolidBrush(r.Number > 0 ? Red : Pencil)) Letters(g, r.Number > 0 ? r.Number.ToString() : r.Km, f, c, r.Number > 0 ? 22 : 13, y + (r.Number > 0 ? 3 : 14));
                    var st = g.Save(); g.TranslateTransform(74 + along, y + 23); g.RotateTransform(tilt); Call(g, r.Tokens, r.First, shorthand, 0, -21 + up, 42, 306); g.Restore(st);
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
