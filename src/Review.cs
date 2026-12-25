// ACR Recce - the parts of the review screen: buttons, the map you can zoom and drag on, the list, the editor.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AcrRecce
{
    /// <summary>A flat rounded button that can stay lit.</summary>
    class Pill : Button
    {
        bool _on, _over, _down; public Color Lit = Look.Red, Rest = Color.FromArgb(46, 50, 58);
        public bool On { get { return _on; } set { if (_on != value) { _on = value; Invalidate(); } } }
        public Pill(string text, int w, int h, Action click) { Text = text; Size = new Size(w, h); Font = Look.F(10); ForeColor = Look.Text; TabStop = false; Margin = new Padding(0, 0, 6, 6); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); if (click != null) Click += (o, e) => click(); }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Cursor = Cursors.Hand; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        public static GraphicsPath Round(RectangleF r, float d) { var p = new GraphicsPath(); d = Math.Min(d, Math.Min(r.Width, r.Height)); p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p; }
        static Color Mix(Color c, int by) { return Color.FromArgb(Math.Max(0, Math.Min(255, c.R + by)), Math.Max(0, Math.Min(255, c.G + by)), Math.Max(0, Math.Min(255, c.B + by))); }
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.Clear(Parent == null ? Look.Back : Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; var c = _on ? Lit : Rest; if (!Enabled) c = Mix(Rest, -10); else if (_down) c = Mix(c, -12); else if (_over) c = Mix(c, 16);
            using (var p = Round(new RectangleF(0, 0, Width - 1, Height - 1), 12)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
            var ink = !Enabled ? Color.FromArgb(105, 111, 121) : _on && Lit.GetBrightness() > 0.6 ? Color.FromArgb(18, 20, 24) : ForeColor;
            const TextFormatFlags mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink, mid);
        }
    }

    /// <summary>A button that opens a list to choose from.</summary>
    class Choice : Pill
    {
        public readonly List<string> Items = new List<string>(); int _at = -1; public event Action Chosen = delegate { };
        public Choice(int w) : base("", w, 32, null) { Margin = new Padding(0, 3, 0, 5); }
        /// <summary>Which one shows. Setting it doesn't count as choosing.</summary>
        public int At { get { return _at; } set { _at = value; Text = (value < 0 || value >= Items.Count ? "other" : Items[value]) + "   ▾"; } }
        public string Item { get { return _at < 0 ? null : Items[_at]; } }
        protected override void OnClick(EventArgs e)
        {
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenu()) { RoundedEdges = false }, ShowImageMargin = false, Font = Look.F(10), BackColor = Color.FromArgb(40, 44, 51), MinimumSize = new Size(Width, 0) };
            for (int i = 0; i < Items.Count; i++) { int k = i; var it = new ToolStripMenuItem(Items[i]) { ForeColor = i == _at ? Look.Left : Look.Text }; it.Click += (o, a) => { At = k; Chosen(); }; m.Items.Add(it); } m.Show(this, new Point(0, Height + 2)); base.OnClick(e);
        }
    }

    // ------------------------------------------------------------------ map
    class Map : Panel
    {
        public Engine E; public Editor Ed; public Note Picked; public bool Adding;
        public event Action<Note> Pick = delegate { }; public event Action Moved = delegate { }; public event Action<double> AddAt = delegate { }, MarkAt = delegate { }; public double Mark = -1; public bool Marking; public event Action<double> Look_ = delegate { }; public double Car = -1; Bitmap _back; string _backOf = "";
        double _k, _cx, _cy; bool _fit = true; Notebook _of; int _n; double[][] _p = new double[0][]; double _x0, _x1, _y0, _y1;
        Point _at, _downAt; bool _pan, _dragging; Note _grab; double _hoverS = -1; Note _hover, _maybe;
        public Map() { SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Color.FromArgb(27, 30, 35); }

        bool Load()
        {
            var nb = E == null ? null : E.Book; if (nb == null || nb.Path.Count < 2) { _of = null; return false; }
            if (_of != nb || _n != nb.Path.Count)
            {
                if (_of != nb) _fit = true; _of = nb; _n = nb.Path.Count; _scene = RoadView.Of(nb); _backOf = ""; int up = Road.UpAxis(nb.Path); double flip = nb.Hand < 0 ? -1 : 1; // so a right turn looks like one
                _p = nb.Path.Select(q => { double x, y; Road.Flat(q, up, out x, out y); return new[] { x, y * flip, q.S }; }).ToArray(); _x0 = _p.Min(q => q[0]); _x1 = _p.Max(q => q[0]); _y0 = _p.Min(q => q[1]); _y1 = _p.Max(q => q[1]);
            }
            if (_fit) { _k = Full; _cx = (_x0 + _x1) / 2; _cy = (_y0 + _y1) / 2; } return true;
        }
        Scene _scene;
        /// <summary>Ground, woods, houses and the road as they are in the game. Kept as a picture until the map moves.</summary>
        void Land(Graphics to)
        {
            var key = _k.ToString("R") + " " + _cx.ToString("R") + " " + _cy.ToString("R") + " " + Width + " " + Height; if (_back != null && key == _backOf) { to.DrawImageUnscaled(_back, 0, 0); return; }
            if (_back == null || _back.Width != Width || _back.Height != Height) { if (_back != null) _back.Dispose(); _back = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb); } _backOf = key; var sc = _scene;
            using (var g = Graphics.FromImage(_back))
            {
                g.Clear(BackColor); g.PixelOffsetMode = PixelOffsetMode.Half; g.InterpolationMode = _k * sc.Cell < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.Bilinear; float x0 = (float)(_cx - Width / 2.0 / _k), z0 = (float)(_cy - Height / 2.0 / _k), x1 = x0 + (float)(Width / _k), z1 = z0 + (float)(Height / _k);
                g.DrawImage(sc.Top(), new RectangleF(0, 0, Width, Height), new RectangleF((x0 - sc.GX) / sc.Cell, (z0 - sc.GZ) / sc.Cell, (float)(Width / _k / sc.Cell), (float)(Height / _k / sc.Cell)), GraphicsUnit.Pixel);
                if (_k >= 0.9) { g.SmoothingMode = SmoothingMode.AntiAlias; using (var b = new SolidBrush(Color.Black)) using (var edge = new Pen(Color.FromArgb(70, 0, 0, 0)))
                    foreach (var i in sc.ThingsIn(x0 - 20, z0 - 20, x1 + 20, z1 + 20).OrderBy(i => sc.Things[i].H))
                    {
                        var t = sc.Things[i]; if (t.Kind == 6 && t.H > 3) continue; var c = To(t.X, t.Z); if (t.Kind <= 2) { float rr = (float)Math.Max(1.2, t.HX * 0.8 * _k); if (c.X < -rr || c.Y < -rr || c.X > Width + rr || c.Y > Height + rr) continue; var leaf = sc.Leaf(t); b.Color = Color.FromArgb(70, 0, 0, 0); g.FillEllipse(b, c.X - rr + rr * 0.35f, c.Y - rr + rr * 0.35f, 2 * rr, 2 * rr); b.Color = leaf; g.FillEllipse(b, c.X - rr, c.Y - rr, 2 * rr, 2 * rr); if (rr > 4) { b.Color = Scene.Times(leaf, 1.22); g.FillEllipse(b, c.X - rr * 0.62f, c.Y - rr * 0.66f, rr, rr); } continue; }
                        var st = g.Save(); g.TranslateTransform(c.X, c.Y); g.RotateTransform((float)(t.Yaw * 180 / Math.PI)); b.Color = t.Kind == 3 ? Color.FromArgb(206, 190, 160) : t.Kind == 4 ? Color.FromArgb(200, 70, 60) : t.Kind == 8 ? Color.FromArgb(190, 50, 50) : Color.FromArgb(166, 168, 172); float w = (float)Math.Max(1, t.HX * _k), h = (float)Math.Max(1, t.HZ * _k); g.FillRectangle(b, -w, -h, 2 * w, 2 * h); if (t.Kind == 3) { g.DrawRectangle(edge, -w, -h, 2 * w, 2 * h); if (w > h) g.DrawLine(edge, -w, 0, w, 0); else g.DrawLine(edge, 0, -h, 0, h); } g.Restore(st);
                    } }
            }
            to.DrawImageUnscaled(_back, 0, 0);
        }
        /// <summary>Keeps this place on the screen while riding.</summary>
        public void Follow(double s) { if (!Load()) return; var c = At(s); if (_fit || c.X > 80 && c.X < Width - 80 && c.Y > 80 && c.Y < Height - 80) return; var w = World(s); _cx = w[0]; _cy = w[1]; Hold(); }
        protected override void Dispose(bool d) { if (d && _back != null) _back.Dispose(); base.Dispose(d); }
        double Full { get { return Math.Max(0.001, Math.Min((Width - 90) / Math.Max(20, _x1 - _x0), (Height - (_scene != null ? 130 : 170)) / Math.Max(20, _y1 - _y0))); } }
        PointF To(double x, double y) { return new PointF((float)(Width / 2.0 + (x - _cx) * _k), (float)(Height / 2.0 + (y - _cy) * _k)); }
        /// <summary>The road at this many metres, on the screen.</summary>
        public PointF At(double s)
        {
            int lo = 0, hi = _p.Length - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (_p[m][2] <= s) lo = m; else hi = m; }
            var a = _p[lo]; var b = _p[hi]; double t = Math.Max(0, Math.Min(1, (s - a[2]) / Math.Max(1e-6, b[2] - a[2]))); return To(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t);
        }
        static double Mid(Note n) { return n.S + n.Len / 2; }

        /// <summary>The place on the road nearest to a spot on the screen. near: while dragging, so a note doesn't hop to another piece of road that passes close by.</summary>
        public double Find(Point m, double near, out double off)
        {
            double best = 1e18, at = 0; off = 1e18;
            for (int i = 0; i + 1 < _p.Length; i++)
            {
                var a = To(_p[i][0], _p[i][1]); var b = To(_p[i + 1][0], _p[i + 1][1]); double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy, t = l < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((m.X - a.X) * dx + (m.Y - a.Y) * dy) / l));
                double x = a.X + dx * t - m.X, y = a.Y + dy * t - m.Y, d = Math.Sqrt(x * x + y * y), s = _p[i][2] + (_p[i + 1][2] - _p[i][2]) * t, cost = d + (near < 0 ? 0 : Math.Abs(s - near) * _k * 0.25);
                if (cost < best) { best = cost; off = d; at = s; }
            }
            return at;
        }

        public void Whole() { _fit = true; Invalidate(); }
        public void Zoom(double by, Point m)
        {
            if (!Load()) return; double x = _cx + (m.X - Width / 2.0) / _k, y = _cy + (m.Y - Height / 2.0) / _k, k = Math.Min(12, _k * by); if (k <= Full * 1.001) { Whole(); return; }
            _fit = false; _k = k; _cx = x - (m.X - Width / 2.0) / _k; _cy = y - (m.Y - Height / 2.0) / _k; Hold(); Invalidate();
        }
        void Hold() { _cx = Math.Max(_x0, Math.Min(_x1, _cx)); _cy = Math.Max(_y0, Math.Min(_y1, _cy)); } // the stage can't be pushed off the screen
        /// <summary>Brings a note into view, closer when the whole stage is showing.</summary>
        public void Show(Note n, bool closer)
        {
            if (n == null || !Load()) { Invalidate(); return; } var c = At(Mid(n)); bool seen = c.X > 60 && c.X < Width - 60 && c.Y > 60 && c.Y < Height - 60; double want = Math.Max(Full, 1.1);
            if (closer && _k < want) { _fit = false; _k = want; seen = false; }
            if (!seen) { _fit = false; double x = _cx + (c.X - Width / 2.0) / _k, y = _cy; if (closer) { var w = World(Mid(n)); _cx = w[0]; _cy = w[1]; } else { _cx = x; _cy = y + (c.Y - Height / 2.0) / _k; } Hold(); }
            Invalidate();
        }
        double[] World(double s) { int i = Array.FindIndex(_p, q => q[2] >= s); return _p[i < 0 ? _p.Length - 1 : i]; }

        /// <summary>What stands in a note's dot.</summary>
        public static string Short(Note n)
        {
            int i = n.TurnIndex; if (i < 0) return n.Tokens.Contains("Caution") ? "!" : "•"; var t = n.Tokens[i]; var g = t.Substring(t.StartsWith("Left") ? 4 : 5);
            return (n.Dir < 0 ? "L" : "R") + (g == "Flat" ? "F" : g.EndsWith("HP") ? "H" : g.Length == 1 ? g : g.Substring(0, 1));
        }

        static readonly Font TagFont = Look.F(9, true), Call = Look.F(12, true), Tag2 = Look.F(8.5f, true);
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (!Load()) { TextRenderer.DrawText(g, E != null && E.Book != null && E.Book.NoRoad ? "No map yet: you never drove this stage with Recce.\n\nWrite your notes with the kilometres from the start.\nThe map appears the first time you drive it." : "The stage draws itself here as you drive", Look.F(11), ClientRectangle, Look.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
            var nb = E.Book; bool land = _scene != null; if (land) Land(g); float wide = (float)Math.Max(land ? 4 : 5, land ? _scene.Width * _k : Math.Min(26, 7 * _k)); // about seven metres when nothing better is known
            // only what is on the screen, and no more points than can be seen
            var view = new RectangleF(-60, -60, Width + 120, Height + 120); var runs = new List<List<PointF>>(); List<PointF> run = null; PointF last = new PointF(-1e6f, 0);
            for (int i = 0; i < _p.Length; i++)
            {
                var q = To(_p[i][0], _p[i][1]); bool end = i == _p.Length - 1; if (!view.Contains(q)) { if (run != null) { run.Add(q); run = null; } last = q; continue; }
                if (run == null) { run = new List<PointF>(); if (last.X > -1e5f) run.Add(last); runs.Add(run); } else if (!end && Math.Abs(q.X - last.X) + Math.Abs(q.Y - last.Y) < 1.5f) continue; run.Add(q); last = q;
            }
            foreach (var w in new[] { 1, 0 }) using (var pen = new Pen(land ? w == 1 ? Color.FromArgb(24, 26, 28) : _scene.RoadColor : w == 1 ? Color.FromArgb(94, 101, 113) : Color.FromArgb(62, 67, 76), w == 1 ? wide + 3 : wide) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) foreach (var r in runs) if (r.Count > 1) g.DrawLines(pen, r.ToArray());

            double each = new[] { 100.0, 200, 500, 1000, 2000, 5000 }.FirstOrDefault(d => d * _k > 130); if (each == 0) each = 5000;
            for (double s = each; s < nb.Length - each / 3; s += each) { var c = At(s); g.FillEllipse(Brushes.Gray, c.X - 2, c.Y - 2, 4, 4); if (_k * each > 60) TextRenderer.DrawText(g, (s / 1000).ToString(each < 1000 ? "0.0" : "0", CultureInfo.InvariantCulture) + " km", land ? Tag2 : Look.Small, new Point((int)(c.X + wide / 2 + 4), (int)c.Y - 8), land ? Color.FromArgb(236, 238, 240) : Color.FromArgb(112, 119, 130)); }
            Flag(g, At(0), "START", Color.FromArgb(80, 190, 120)); if (E.Mode == Mode.Off || !E.Fresh) Flag(g, At(nb.Length), "END", Color.FromArgb(200, 204, 210));

            if (E.Set.Suggest) foreach (var n in Free(nb)) { var c = At(Mid(n)); using (var pen = new Pen(Color.FromArgb(150, 157, 168), 1.5f) { DashStyle = DashStyle.Dot }) g.DrawEllipse(pen, c.X - 7, c.Y - 7, 14, 14); }
            // the picked one last, on top
            PointF before = new PointF(-1e6f, 0); var big = new HashSet<Note>(); foreach (var n in nb.Notes) { var c = At(Mid(n)); if (Math.Abs(c.X - before.X) + Math.Abs(c.Y - before.Y) > 34) { big.Add(n); before = c; } }
            foreach (var n in nb.Notes.Where(q => q != Picked).Concat(nb.Notes.Where(q => q == Picked)))
            {
                var c = At(Mid(n)); if (!view.Contains(c)) continue; bool me = n == Picked, hot = n == _hover; float r = me ? 16 : hot ? 15 : big.Contains(n) ? 13 : 6; var col = n.Dir == 0 ? Color.FromArgb(214, 218, 224) : Look.Side(n.Dir);
                using (var b = new SolidBrush(col)) g.FillEllipse(b, c.X - r, c.Y - r, 2 * r, 2 * r); using (var pen = new Pen(me ? Color.White : BackColor, me ? 3 : 2)) g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
                if (r > 10) TextRenderer.DrawText(g, Short(n), TagFont, new Rectangle((int)(c.X - 20), (int)(c.Y - 10), 41, 20), Color.FromArgb(18, 20, 24), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            var say = _hover ?? Picked; if (say != null && nb.Notes.Contains(say)) Bubble(g, At(Mid(say)), Words.Show(say) + (_dragging ? "   " + (Mid(say) / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " km" : ""));
            else if (_maybe != null && !Adding) Bubble(g, At(Mid(_maybe)), "Suggestion: " + Words.Show(_maybe).ToLowerInvariant() + ".  Double-click to add");
            if (Adding && _hoverS >= 0) { var c = At(_hoverS); using (var pen = new Pen(Color.White, 2)) g.DrawEllipse(pen, c.X - 13, c.Y - 13, 26, 26); TextRenderer.DrawText(g, "+", Call, new Rectangle((int)c.X - 14, (int)c.Y - 14, 29, 28), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
            if (Marking && Mark >= 0) { var c = At(Mark); using (var pen = new Pen(Color.FromArgb(90, 190, 125), 3)) g.DrawEllipse(pen, c.X - 18, c.Y - 18, 36, 36); if (Picked == null && _hover == null) Bubble(g, c, "Write here"); }
            if (Car >= 0 && land && E.Mode == Mode.Off)
            {
                var c = At(Car); var f = At(Math.Min(nb.Length, Car + 8)); var b0 = At(Math.Max(0, Car - 2)); double an = Math.Atan2(f.Y - b0.Y, f.X - b0.X) * 180 / Math.PI; float far = (float)Math.Max(46, Math.Min(150, 90 * _k)); using (var b = new SolidBrush(Color.FromArgb(56, 255, 255, 255))) g.FillPie(b, c.X - far, c.Y - far, 2 * far, 2 * far, (float)an - 27, 54);
                g.FillEllipse(Brushes.White, c.X - 8, c.Y - 8, 16, 16); using (var b = new SolidBrush(Color.FromArgb(40, 120, 220))) g.FillEllipse(b, c.X - 5, c.Y - 5, 10, 10);
            }
            if (E.Mode != Mode.Off) { var c = At(E.Pos); g.FillEllipse(Brushes.White, c.X - 8, c.Y - 8, 16, 16); using (var b = new SolidBrush(Look.Red)) g.FillEllipse(b, c.X - 5, c.Y - 5, 10, 10); }
            TextRenderer.DrawText(g, Adding ? "Click the road where the new note belongs" : Marking ? "Click the road where you want to write     Scroll: zoom     Drag the map: move around     Drag a dot: move that note" : (land ? "Click the road: look there     " : "") + "Scroll: zoom     Drag the map: move around     Drag a dot: move that note     Double-click the road: new note", Look.Small, new Rectangle(0, Height - 28, Width, 20), Adding ? Color.White : Look.Dim, BackColor, TextFormatFlags.HorizontalCenter);
        }
        /// <summary>Corners measured on the drive that have no note yet.</summary>
        static IEnumerable<Note> Free(Notebook nb) { return nb.Shapes.Where(n => !nb.Notes.Any(q => q.IsTurn && q.S < n.End && q.End > n.S)); }
        static void Flag(Graphics g, PointF c, string t, Color col) { using (var b = new SolidBrush(col)) g.FillEllipse(b, c.X - 6, c.Y - 6, 12, 12); TextRenderer.DrawText(g, t, TagFont, new Point((int)c.X - 18, (int)c.Y + 16), col); }
        void Bubble(Graphics g, PointF c, string t)
        {
            var s = TextRenderer.MeasureText(t, Call); var r = new Rectangle((int)Math.Max(6, Math.Min(Width - s.Width - 26, c.X - s.Width / 2f - 10)), (int)(c.Y - 60 < 6 ? c.Y + 24 : c.Y - 58), s.Width + 20, 34);
            using (var p = Pill.Round(r, 12)) { using (var b = new SolidBrush(Color.FromArgb(14, 15, 18))) g.FillPath(b, p); g.DrawPath(Pens.DimGray, p); } TextRenderer.DrawText(g, t, Call, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        Note Under(Point m) { if (E == null || E.Book == null || !Load()) return null; return E.Book.Notes.Select(n => { var c = At(Mid(n)); return new { n, d = Math.Sqrt((c.X - m.X) * (c.X - m.X) + (c.Y - m.Y) * (c.Y - m.Y)) - (n == Picked ? 4 : 0) }; }).Where(q => q.d < 17).OrderBy(q => q.d).Select(q => q.n).FirstOrDefault(); }

        protected override void OnMouseWheel(MouseEventArgs e) { Zoom(Math.Pow(1.25, e.Delta / 120.0), e.Location); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); if (!Load()) return; _at = _downAt = e.Location; _dragging = false; if (e.Button != MouseButtons.Left) { _pan = true; return; }
            if (Adding) { double off, s = Find(e.Location, -1, out off); if (off < 40) AddAt(s); return; }
            _grab = Under(e.Location); if (_grab != null) Pick(_grab); else _pan = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!Load()) return; bool far = Math.Abs(e.X - _downAt.X) + Math.Abs(e.Y - _downAt.Y) > 5;
            if (_grab != null && !E.Book.Notes.Contains(_grab)) _grab = null; // deleted by voice in the middle of a drag
            if (_grab != null && (_dragging || far)) { if (!_dragging) { _dragging = true; Ed.Keep("Move " + Words.Show(_grab), _grab); } double off; Ed.Drag(_grab, Find(e.Location, Mid(_grab), out off)); Moved(); Invalidate(); return; }
            if (_pan && (far || _dragging)) { _dragging = true; if (_fit && _k <= Full * 1.001) { _fit = false; } _cx -= (e.X - _at.X) / _k; _cy -= (e.Y - _at.Y) / _k; Hold(); _at = e.Location; Cursor = Cursors.SizeAll; Invalidate(); return; }
            if (e.Button != MouseButtons.None) return; double o; var h = Adding ? null : Under(e.Location); double s = Adding ? Find(e.Location, -1, out o) : -1; Cursor = h != null || Adding ? Cursors.Hand : Cursors.Default; 
            var maybe = h != null || Adding || !E.Set.Suggest ? null : Free(E.Book).FirstOrDefault(q => { var c = At(Mid(q)); return Math.Abs(c.X - e.X) < 10 && Math.Abs(c.Y - e.Y) < 10; }); if (maybe != null) Cursor = Cursors.Hand; if (h != _hover || s != _hoverS || maybe != _maybe) { _hover = h; _hoverS = s; _maybe = maybe; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { bool moved = _grab != null && _dragging; if (Marking && !Adding && _grab == null && _pan && !_dragging && e.Button == MouseButtons.Left && Load()) { double off, s = Find(e.Location, -1, out off); if (off < 25) MarkAt(s); }
            if (!Adding && _grab == null && _pan && !_dragging && e.Button == MouseButtons.Left && _scene != null && Load()) { double off, s = Find(e.Location, -1, out off); if (off < 25) Look_(s); } _grab = null; _pan = _dragging = false; Cursor = Cursors.Default; if (moved) { Ed.Dropped(); Moved(); } Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = _maybe = null; _hoverS = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (Adding || Marking || e.Button != MouseButtons.Left || !Load() || Under(e.Location) != null) return; if (_maybe != null) { AddAt(Mid(_maybe)); _maybe = null; return; } double off, s = Find(e.Location, -1, out off); if (off < 25) AddAt(s); }
    }

    // ------------------------------------------------------------------ list
    class NoteList : ListBox
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string a, string b);
        public NoteList() { DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 36; BorderStyle = BorderStyle.None; BackColor = Look.Panel; ForeColor = Look.Text; IntegralHeight = false; SetStyle(ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { SetWindowTheme(Handle, "DarkMode_Explorer", null); } catch (Exception) { } }
        static readonly Font TagFont = Look.F(9.5f, true), Txt = Look.F(10.5f);
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return; var n = (Note)Items[e.Index]; bool on = (e.State & DrawItemState.Selected) != 0; var r = new Rectangle(0, 0, e.Bounds.Width, e.Bounds.Height); if (r.Width < 1) return;
            using (var b = new Bitmap(r.Width, r.Height)) using (var g = Graphics.FromImage(b)) // drawn aside first, so it doesn't flicker
            {
                using (var f = new SolidBrush(on ? Color.FromArgb(62, 68, 79) : Look.Panel)) g.FillRectangle(f, r); g.SmoothingMode = SmoothingMode.AntiAlias; var box = new Rectangle(r.X + 8, r.Y + 6, 36, 24);
                using (var p = Pill.Round(box, 8)) using (var f = new SolidBrush(n.Dir == 0 ? Color.FromArgb(214, 218, 224) : Look.Side(n.Dir))) g.FillPath(f, p);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; // TextRenderer smears letters on a picture
                using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) using (var row = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) using (var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center }) using (var ink = new SolidBrush(Color.FromArgb(18, 20, 24))) using (var white = new SolidBrush(Look.Text)) using (var dim = new SolidBrush(Look.Dim))
                {
                    g.DrawString(Map.Short(n), TagFont, ink, new RectangleF(box.X - 4, box.Y, box.Width + 9, box.Height + 1), mid); g.DrawString(Words.Show(n), Txt, white, new RectangleF(52, 0, r.Width - 124, r.Height), row); g.DrawString((n.S / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " km", Look.Small, dim, new RectangleF(r.Right - 76, 0, 70, r.Height), far);
                }
                e.Graphics.DrawImageUnscaled(b, e.Bounds.Location);
            }
        }
    }

    // ------------------------------------------------------------------ editor
    /// <summary>Everything about the picked note, as buttons.</summary>
    /// <summary>The signs that fit what was typed, each drawn as in the notebook. Click one, or use the arrows and Enter.</summary>
    class SignList : ListBox
    {
        public Func<string, bool> Has = t => false; public event Action<string> Take = delegate { };
        public SignList() { DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 34; IntegralHeight = false; BorderStyle = BorderStyle.FixedSingle; BackColor = Color.FromArgb(40, 44, 51); ForeColor = Look.Text; Visible = false; TabStop = false; SetStyle(ControlStyles.Selectable, false); }
        public void Fill(List<string> l) { BeginUpdate(); Items.Clear(); Items.AddRange(l.ToArray()); if (l.Count > 0) SelectedIndex = 0; EndUpdate(); Height = Math.Max(1, Math.Min(8, l.Count)) * ItemHeight + 2; }
        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexFromPoint(e.Location); if (i >= 0 && i < Items.Count && i != SelectedIndex) SelectedIndex = i; base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); int i = IndexFromPoint(e.Location); if (e.Button == MouseButtons.Left && i >= 0 && i < Items.Count) Take((string)Items[i]); }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return; var t = (string)Items[e.Index]; var g = e.Graphics; var r = e.Bounds; bool on = (e.State & DrawItemState.Selected) != 0, has = Has(t); using (var b = new SolidBrush(on ? Color.FromArgb(66, 72, 84) : BackColor)) g.FillRectangle(b, r);
            var st = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; using (var p = Pill.Round(new RectangleF(r.X + 5, r.Y + 3, 92, r.Height - 6), 8)) using (var b = new SolidBrush(Color.FromArgb(243, 236, 215))) g.FillPath(b, p); Paper.Call(g, new[] { t }, false, true, r.X + 13, r.Y + 4, r.Height - 9, 78); g.Restore(st);
            var s = Words.Say(t); TextRenderer.DrawText(g, char.ToUpperInvariant(s[0]) + s.Substring(1), Look.F(10.5f), new Rectangle(r.X + 108, r.Y, r.Width - 190, r.Height), Look.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (has) TextRenderer.DrawText(g, "take off", Look.Small, new Rectangle(r.Right - 80, r.Y, 72, r.Height), Color.FromArgb(120, 200, 140), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
    }

    class EditPane : Panel
    {
        public Editor Ed; public event Action Hear = delegate { }, Delete = delegate { }; Note _n;
        readonly Label _title = new Label { Left = 14, Top = 10, Width = 356, Height = 30, Font = Look.F(15, true), AutoEllipsis = true, UseMnemonic = false }, _where = new Label { Left = 78, Top = 43, Width = 292, Height = 18, Font = Look.Small, ForeColor = Look.Dim }, _bad = new Label { Left = 15, Top = 330, Width = 356, Height = 18, Font = Look.Small, ForeColor = Color.FromArgb(255, 120, 110), UseMnemonic = false },
            _none = new Label { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 8), Font = Look.F(10.5f), ForeColor = Look.Dim, Text = "Click a note to change it, on the map or in the list." };
        readonly Pill _left, _right; readonly Dictionary<string, Pill> _g = new Dictionary<string, Pill>(), _x = new Dictionary<string, Pill>(); readonly List<Control> _all = new List<Control>();
        readonly Choice _dist = new Choice(110) { Left = 134, Top = 257 };
        readonly TextBox _text = new TextBox { Left = 14, Top = 299, Width = 284, Font = Look.F(11), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle, TabStop = false };
        readonly TextBox _find = new TextBox { Left = 14, Width = 284, Font = Look.F(11), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle, TabStop = false }; readonly SignList _signs = new SignList { Width = 356 }; readonly FlowLayoutPanel _chips; Pill _all2;
        readonly TextBox _km = new TextBox { Left = 14, Top = 40, Width = 58, Font = Look.F(9), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle, TabStop = false };
        readonly List<Pill> _extra = new List<Pill>(); readonly List<KeyValuePair<Control, int>> _below = new List<KeyValuePair<Control, int>>(); int _grow;
        const int Row = 38; public const int Tall = 398 + Row, Low = 46;
        public EditPane()
        {
            BackColor = Look.Panel; Height = Low; DoubleBuffered = true;
            _left = new Pill("Left", 174, 34, () => Do(() => Ed.Side(_n, true))) { Left = 14, Top = 64, Lit = Look.Left, Font = Look.F(11, true) }; _right = new Pill("Right", 174, 34, () => Do(() => Ed.Side(_n, false))) { Left = 194, Top = 64, Lit = Look.Right, Font = Look.F(11, true) }; _all.Add(_left); _all.Add(_right);
            for (int i = 0; i < Editor.Grades.Length; i++) { var id = Editor.Grades[i]; bool ends = i == 0 || i == 7; var b = new Pill(i == 0 ? "Hairpin" : id, ends ? 62 : 33, 34, () => Do(() => Ed.Grade(_n, id))) { Left = i == 0 ? 14 : 80 + (i - 1) * 37 - (i == 7 ? 0 : 0), Top = 106, Font = Look.F(ends ? 9.5f : 11, true) }; if (i == 7) b.Width = 352 - (b.Left - 16); _g[id] = b; _all.Add(b); }
            _all.Add(new Label { Text = "slow", Left = 14, Top = 142, Width = 60, Height = 16, Font = Look.Small, ForeColor = Look.Dim }); _all.Add(new Label { Text = "fast", Left = 308, Top = 142, Width = 60, Height = 16, Font = Look.Small, ForeColor = Look.Dim, TextAlign = ContentAlignment.TopRight });
            var chips = _chips = new FlowLayoutPanel { Left = 14, Top = 166, Width = 362, Height = 88 }; _all.Add(chips);
            foreach (var t in Editor.Extras) { var id = t; var s = Words.Say(t); s = char.ToUpperInvariant(s[0]) + s.Substring(1); var b = new Pill(s, TextRenderer.MeasureText(s, Look.F(9.5f)).Width + 14, 32, () => Do(() => Ed.Extra(_n, id))) { Font = Look.F(9.5f), Margin = new Padding(0, 0, 5, 6), Lit = Color.FromArgb(88, 160, 110) }; _x[id] = b; chips.Controls.Add(b); }
            _all.Add(new Label { Text = "Distance after it", Left = 14, Top = 264, Width = 116, Height = 20, Font = Look.F(10), ForeColor = Look.Text }); _dist.Items.Add("none"); foreach (var d in Words.Distances) _dist.Items.Add(d + " m"); _all.Add(_dist);
            _dist.Chosen += () => Do(() => Ed.Distance(_n, _dist.At == 0 ? 0 : Words.Distances[_dist.At - 1]));
            _all.Add(_text); _all.Add(new Pill("Set", 62, 27, Typed) { Left = 306, Top = 299 }); _text.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Typed(); } }; _all.Add(_bad);
            _all.Add(new Pill("Hear it", 174, 34, () => Hear()) { Left = 14, Top = 352 }); _all.Add(new Pill("Delete note", 174, 34, () => Delete()) { Left = 194, Top = 352, ForeColor = Color.FromArgb(255, 130, 125) });
            // any other sign: type a few letters
            foreach (var c in _all) if (c.Top > 250) c.Top += Row; _find.Top = 256; _all.Add(_find); _all.Add(_all2 = new Pill("All signs", 62, 27, () => { if (_signs.Visible) { Shut(); return; } _find.Text = ""; _find.Focus(); Offer(); }) { Left = 306, Top = 256, Font = Look.F(8.5f) }); _find.HandleCreated += (o, e) => SendMessage(_find.Handle, 0x1501, (IntPtr)1, "Add another sign: type rocks, ice...");
            foreach (var c in _all) if (c.Top > 250) _below.Add(new KeyValuePair<Control, int>(c, c.Top));
            _signs.Has = t => _n != null && _n.Tokens.Contains(t); _signs.Take += Put; _find.TextChanged += (o, e) => { if (_find.Focused) Offer(); }; _find.Click += (o, e) => Offer(); _find.LostFocus += (o, e) => { if (IsHandleCreated) BeginInvoke((Action)(() => { if (!_find.Focused && !_all2.Focused && !_signs.Focused) Shut(); })); }; _signs.LostFocus += (o, e) => { if (IsHandleCreated) BeginInvoke((Action)(() => { if (!_find.Focused && !_signs.Focused) Shut(); })); };
            _find.KeyDown += (o, e) =>
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up) { e.Handled = true; if (!_signs.Visible) Offer(); else if (_signs.Items.Count > 0) _signs.SelectedIndex = Math.Max(0, Math.Min(_signs.Items.Count - 1, _signs.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1))); }
                else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (_signs.Visible && _signs.SelectedItem != null) Put((string)_signs.SelectedItem); } else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _find.Text = ""; Shut(); }
            };
            _km.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Moved(); } }; _km.LostFocus += (o, e) => { if (_n != null) Moved(); }; _all.Add(_km); _all.Add(_title); _all.Add(_where); foreach (var c in _all) { c.Visible = false; Controls.Add(c); } Controls.Add(_none);
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        /// <summary>Shows the signs that fit, over whatever is below.</summary>
        void Offer()
        {
            var top = FindForm(); if (top == null || _n == null) return; var l = Editor.Find(_find.Text); if (_signs.Parent != top) top.Controls.Add(_signs); _signs.Fill(l); if (l.Count == 0) { Shut(); _bad.Text = "No sign with that name"; return; } _bad.Text = "";
            var at = top.PointToClient(_find.PointToScreen(new Point(0, _find.Height + 2))); _signs.Height = Math.Min(_signs.Height, Math.Max(_signs.ItemHeight * 3 + 2, top.ClientSize.Height - at.Y - 8)); _signs.Location = at; _signs.Visible = true; _signs.BringToFront();
        }
        void Shut() { _signs.Visible = false; }
        void Put(string t) { if (_n == null) return; if (_n.Tokens.Contains(t) && _n.Tokens.Count == 1) { _bad.Text = "The only sign in this note. Delete the note instead"; Shut(); return; } _find.Text = ""; Shut(); Do(() => Ed.Extra(_n, t)); _find.Focus(); }
        /// <summary>For the checks: what the list offers, and taking one.</summary>
        internal string[] Offered(string typed) { _find.Focus(); _find.Text = typed; Offer(); return _signs.Items.Cast<string>().ToArray(); }
        internal void TakeFirst() { Put((string)_signs.Items[0]); }
        internal bool ClickRow(int i) { var p = (IntPtr)(((i * _signs.ItemHeight + 10) << 16) | 120); SendMessage(_signs.Handle, 0x201, (IntPtr)1, p); Application.DoEvents(); bool open = _signs.Visible; SendMessage(_signs.Handle, 0x202, IntPtr.Zero, p); Application.DoEvents(); return open; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        /// <summary>Signs of this note without a button of their own get one while they are on it; a click takes them off.</summary>
        void Others()
        {
            var want = _n.Tokens.Where(Editor.Signs.Contains).Where(t => !_x.ContainsKey(t) && t != "LongStraight").Distinct().ToList(); if (!want.SequenceEqual(_extra.Select(p => (string)p.Tag)))
            {
                _chips.SuspendLayout(); foreach (var p in _extra) { _chips.Controls.Remove(p); var old = p; if (IsHandleCreated) BeginInvoke((Action)old.Dispose); } _extra.Clear();
                foreach (var t in want) { var id = t; var s = Words.Say(t); s = char.ToUpperInvariant(s[0]) + s.Substring(1) + "  ×"; var b = new Pill(s, TextRenderer.MeasureText(s, Look.F(9.5f)).Width + 14, 32, () => { if (_n.Tokens.Count == 1) _bad.Text = "The only sign in this note. Delete the note instead"; else Do(() => Ed.Extra(_n, id)); }) { Font = Look.F(9.5f), Margin = new Padding(0, 0, 5, 6), Lit = Color.FromArgb(88, 160, 110), On = true, Tag = t }; _extra.Add(b); _chips.Controls.Add(b); } _chips.ResumeLayout();
            }
            int grow = Math.Max(0, _chips.GetPreferredSize(new Size(_chips.Width, 0)).Height - 88); if (grow == _grow && Height == Tall + grow) return; _grow = grow; _chips.Height = 88 + grow; foreach (var c in _below) c.Key.Top = c.Value + grow; Height = Tall + grow;
        }
        void Do(Action a) { if (_n != null) { _bad.Text = ""; a(); } }
        /// <summary>Kilometres typed by a person: 0.35, 0,35 or 350 m. -1 when it isn't a number.</summary>
        public static double Metres(string t) { t = t.Trim().ToLowerInvariant().Replace(',', '.'); bool m = t.EndsWith("m") && !t.EndsWith("km"); double v; if (!double.TryParse(t.TrimEnd('k', 'm', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0) return -1; return m || v >= 100 ? v : v * 1000; }
        public static string Km(double s) { return (s / 1000).ToString("0.00", CultureInfo.InvariantCulture); }
        void Moved() { if (_n == null || _km.Text == Km(_n.S)) return; double s = Metres(_km.Text); if (s >= 0) Ed.MoveTo(_n, s); if (_n != null) _km.Text = Km(_n.S); }
        void Typed() { if (_n != null) _bad.Text = Ed.Text(_n, _text.Text); }
        public bool Typing { get { return _text.Focused || _find.Focused || _km.Focused; } }
        public void Fill(Note n)
        {
            bool same = n == _n && n != null; _n = n; if (!same) { Shut(); if (_find.Text != "") _find.Text = ""; } if (!same) _bad.Text = ""; bool on = n != null; if (_none.Visible == on || _title.Visible != on) { SuspendLayout(); foreach (var c in _all) c.Visible = on; _none.Visible = !on; Height = on ? Tall + _grow : Low; ResumeLayout(); } if (!on) return; Others();
            _title.Text = Words.Show(n); _title.ForeColor = Look.Side(n.Dir); _where.Text = "km from the start.  Or drag it on the map."; if (!_km.Focused || !same) _km.Text = Km(n.S); _left.On = n.Dir < 0; _right.On = n.Dir > 0;
            int i = n.TurnIndex; var g = i < 0 ? "" : n.Tokens[i].Substring(n.Dir < 0 ? 4 : 5); foreach (var b in _g) { b.Value.Lit = Look.Side(n.Dir); b.Value.On = b.Key == g; b.Value.Invalidate(); } foreach (var b in _x) b.Value.On = n.Tokens.Contains(b.Key);
            int d = Editor.DistanceOf(n), at = Array.IndexOf(Words.Distances, d); _dist.At = d == 0 ? 0 : at < 0 ? -1 : at + 1; if (!_text.Focused || !same || _bad.Text == "") _text.Text = Words.Say(n);
        }
        public void Forget() { _n = null; }
    }

    /// <summary>Writing notes without driving: where, what, Enter, and on to the next corner.</summary>
    class WritePane : Panel
    {
        public Editor Ed; public event Action<Note> Written = delegate { }; public event Action Moved = delegate { }, Shut = delegate { }; public double At_; Note _corner; string _err = "";
        readonly TextBox _km = Box(14, 62, 64), _call = Box(86, 62, 210); readonly Label _hint = new Label { Left = 14, Top = 96, Width = 356, Height = 20, Font = Look.F(10), ForeColor = Look.Dim, UseMnemonic = false, AutoEllipsis = true }; readonly Pill _use, _skip;
        static TextBox Box(int x, int y, int w) { return new TextBox { Left = x, Top = y, Width = w, Font = Look.F(12), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle }; }
        static Label Small(string t, int x) { return new Label { Text = t, Left = x, Top = 44, AutoSize = true, Font = Look.Small, ForeColor = Look.Dim }; }
        public WritePane()
        {
            BackColor = Look.Panel; Height = 164; DoubleBuffered = true; Controls.Add(new Label { Text = "Write by hand", Left = 12, Top = 10, AutoSize = true, Font = Look.F(13, true) }); Controls.Add(new Pill("×", 30, 28, () => Shut()) { Left = 342, Top = 8, Font = Look.F(12) });
            Controls.Add(Small("at km", 13)); Controls.Add(Small("what the co-driver says", 85)); Controls.Add(_km); Controls.Add(_call); Controls.Add(new Pill("Write", 66, 29, Put) { Left = 304, Top = 62, On = true }); Controls.Add(_hint);
            _use = new Pill("", 200, 32, () => { if (_corner != null) { _call.Text = Words.Show(_corner); Put(); } }) { Left = 14, Top = 122 }; _skip = new Pill("Skip this corner", 146, 32, Skip) { Left = 224, Top = 122 }; Controls.Add(_use); Controls.Add(_skip);
            _call.HandleCreated += (o, e) => SendMessage(_call.Handle, 0x1501, (IntPtr)1, "left 4 long into right 3"); _call.TextChanged += (o, e) => { _err = ""; Hint(); }; _call.KeyDown += Key; _km.KeyDown += Key;
            _km.TextChanged += (o, e) => { double s = EditPane.Metres(_km.Text); if (s >= 0 && _km.Focused) { At_ = s; _corner = Ed.Corner(s); _err = ""; Hint(); Moved(); } };
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        void Key(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (o == _km && _call.Text.Trim() == "") _call.Focus(); else Put(); } else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (_call.Text != "") _call.Text = ""; else Shut(); } }
        public bool Typing { get { return _km.Focused || _call.Focused; } }
        /// <summary>Goes to a place on the road.</summary>
        public void Go(double s) { At_ = s; _corner = Ed.Corner(s); if (_corner != null) At_ = _corner.S; Fill(); _call.Focus(); }
        /// <summary>Goes on to where the next note belongs.</summary>
        public void Next(double after) { At_ = Ed.Next(after, out _corner); Fill(); }
        public void Begin(double after) { _call.Text = ""; Next(after); _call.Focus(); }
        /// <summary>The corner that was meant may have got its note some other way, on the map or by Undo.</summary>
        public void Check_() { var c = Ed.Corner(At_); if (c != _corner) { _corner = c; Hint(); } }
        void Fill() { _err = ""; _km.Text = EditPane.Km(At_); Hint(); Moved(); }
        void Skip() { Next(_corner != null ? _corner.End + 2 : At_ + 50); _call.Focus(); }
        void Hint()
        {
            var t = _call.Text.Trim(); var bad = new List<string>(); var first = new List<bool>(); var tok = t == "" ? new List<string>() : Words.Parse(t, bad, first); bool wrong = _err != "";
            _hint.Text = wrong ? _err : tok.Count > 0 && bad.Count == 0 ? "Enter writes:  " + Words.Show(tok, first) : t != "" ? "Go on typing..." : _corner != null ? "The road turns here, it looks like " + Words.Show(_corner).ToLowerInvariant() : "Type the call and press Enter"; _hint.ForeColor = wrong ? Color.FromArgb(255, 120, 110) : tok.Count > 0 && bad.Count == 0 ? Color.FromArgb(120, 205, 150) : Look.Dim;
            _use.Visible = _corner != null; if (_corner != null) { _use.Text = "Write \"" + Words.Show(_corner) + "\""; _use.Invalidate(); } _skip.Text = _corner != null ? "Skip this corner" : "50 m further"; _skip.Left = _corner != null ? 224 : 14; _skip.Invalidate();
        }
        void Put()
        {
            double s = EditPane.Metres(_km.Text); if (s < 0) { _err = "Type the kilometres from the start, like 0.35"; Hint(); return; } if (EditPane.Km(At_) == _km.Text) s = At_; // what is shown is rounded
            string bad; var n = Ed.Write(s, _call.Text, out bad); if (n == null) { _err = bad; Hint(); _call.Focus(); return; } _call.Text = ""; Written(n); Next(n.End); _call.Focus();
        }
        /// <summary>For the checks.</summary>
        internal string Type(string km, string call) { if (km != null) { _km.Focus(); _km.Text = km; } _call.Text = call; Put(); return _err; }
        internal string Place { get { return _km.Text; } }
    }

    class DarkMenu : ProfessionalColorTable
    {
        static readonly Color Back = Color.FromArgb(40, 44, 51), Hot = Color.FromArgb(66, 72, 84);
        public override Color ToolStripDropDownBackground { get { return Back; } } public override Color MenuItemSelected { get { return Hot; } } public override Color MenuItemSelectedGradientBegin { get { return Hot; } } public override Color MenuItemSelectedGradientEnd { get { return Hot; } }
        public override Color MenuItemBorder { get { return Hot; } } public override Color MenuBorder { get { return Look.Line; } } public override Color ImageMarginGradientBegin { get { return Back; } } public override Color ImageMarginGradientMiddle { get { return Back; } } public override Color ImageMarginGradientEnd { get { return Back; } }
        public override Color SeparatorDark { get { return Look.Line; } } public override Color SeparatorLight { get { return Back; } }
    }
}
