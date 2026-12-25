// ACR Recce - a ride through the stage: the view from the driver's seat, and its ups and downs.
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
    /// <summary>The stage from the driver's seat, with its ups and downs underneath. Drag along the bottom or press Play to ride through it.</summary>
    class RoadView : Control
    {
        public Engine E; public event Action Moved = delegate { }; public bool Playing { get { return _tick.Enabled; } }
        double _s; Scene _of; readonly Timer _tick = new Timer { Interval = 33 }; readonly Pill _play; DateTime _was; bool _drag; double _lo, _hi; const int Strip = 62; public double Kmh = 80; double _yaw = double.NaN;
        public RoadView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Color.FromArgb(27, 30, 35);
            _play = new Pill("▶  Ride", 92, 34, () => Play(!Playing)) { Left = 12, Top = 12 }; Controls.Add(_play);
            _tick.Tick += (o, e) => { var n = DateTime.Now; double dt = Math.Min(0.2, (n - _was).TotalSeconds); _was = n; if (!Visible || Scene == null || _s >= Scene.Length - 6) { Play(false); return; } Go(_s + Kmh / 3.6 * dt, false); };
        }
        protected override void Dispose(bool d) { if (d) _tick.Dispose(); base.Dispose(d); }
        public Scene Scene { get { var b = E == null ? null : E.Book; if (b == null) return null; if (_of == null || !ReferenceEquals(_ofBook, b)) { _ofBook = b; _of = Of(b); _s = 0; _yaw = double.NaN; if (_of != null) { _lo = _of.Path.Min(q => q.Y); _hi = _of.Path.Max(q => q.Y); } } return _of; } }
        Notebook _ofBook;
        /// <summary>The stage these notes are for, if its metres are the same as in the notes.</summary>
        public static Scene Of(Notebook b)
        {
            if (b == null || b.Path.Count < 9 || b.Hand < 0) return null; var s = Scene.For(b.Stage, b.StageM); if (s == null) return null; var p = b.Path[0]; double off, at = Locate.Find(s.Path, p.X, p.Y, p.Z, 0, 200, out off); return off < 12 && at < 25 ? s : null;
        }
        public double S { get { return _s; } }
        public void Play(bool on) { if (on && Scene == null) return; if (on && _s >= Scene.Length - 8) _s = 0; _was = DateTime.Now; _tick.Enabled = on; _play.Text = on ? "❚❚  Stop" : "▶  Ride"; _play.On = on; }
        public void Go(double s, bool stop = true) { if (Scene == null) return; if (stop && Playing) Play(false); s = Math.Max(0, Math.Min(Scene.Length - 2, s)); if (Math.Abs(s - _s) > 12) _yaw = double.NaN; _s = s; Invalidate(); Moved(); }

        // ---------------------------------------------------------------- mouse
        Rectangle Bar { get { return new Rectangle(14, Height - Strip + 6, Math.Max(10, Width - 28), Strip - 22); } }
        protected override void OnMouseDown(MouseEventArgs e) { if (Scene != null && e.Button == MouseButtons.Left && e.Y > Height - Strip) { _drag = true; Go((e.X - Bar.X) / (double)Bar.Width * Scene.Length); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { Cursor = e.Y > Height - Strip ? Cursors.Hand : Cursors.Default; if (_drag && Scene != null) Go((e.X - Bar.X) / (double)Bar.Width * Scene.Length); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Scene != null) Go(_s + e.Delta / 120.0 * 12); var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true; }

        // ---------------------------------------------------------------- drawing
        static readonly Font Big = Look.F(13, true), Tag = Look.F(9, true);
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; var sc = Scene; if (sc == null) { g.Clear(BackColor); return; } var r = new Rectangle(0, 0, Width, Height - Strip); if (r.Height > 30 && r.Width > 30) { var keep = g.Save(); g.SetClip(r); Seat(g, sc, r); g.Restore(keep); }
            // ups and downs
            var bar = Bar; g.SmoothingMode = SmoothingMode.AntiAlias; double span = Math.Max(30, _hi - _lo); Func<double, float> px = s => (float)(bar.X + s / sc.Length * bar.Width), py = y => (float)(bar.Bottom - 3 - (y - _lo) / span * (bar.Height - 8)); var pts = new List<PointF> { new PointF(bar.X, bar.Bottom) }; for (int x = 0; x <= bar.Width; x += 3) pts.Add(new PointF(bar.X + x, py(Scene.At(sc.Path, x / (double)bar.Width * sc.Length)[1]))); pts.Add(new PointF(pts[pts.Count - 1].X, bar.Bottom));
            using (var b = new SolidBrush(Color.FromArgb(52, 60, 58))) g.FillPolygon(b, pts.ToArray()); using (var p = new Pen(Color.FromArgb(120, 140, 128), 1.6f)) g.DrawLines(p, pts.Skip(1).Take(pts.Count - 2).ToArray());
            foreach (var n in E.Book.Notes) { float x = px(n.S + n.Len / 2); using (var p = new Pen(n.Dir == 0 ? Color.Silver : Look.Side(n.Dir), 2)) g.DrawLine(p, x, bar.Bottom + 2, x, bar.Bottom + 7); }
            float me = px(_s); using (var p = new Pen(Color.White, 2)) g.DrawLine(p, me, bar.Y - 2, me, bar.Bottom + 7); g.FillEllipse(Brushes.White, me - 5, py(Scene.At(sc.Path, _s)[1]) - 5, 10, 10);
            double up = sc.Steep(_s); var t = (_s / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " km     " + (Math.Abs(up) < 1.5 ? "flat" : (up > 0 ? "uphill " : "downhill ") + Math.Abs(up).ToString("0") + " %") + "     " + (sc.Surface == "" ? "" : sc.SurfaceWord + ", " + sc.Width.ToString("0.0", CultureInfo.InvariantCulture) + " m wide"); var size = TextRenderer.MeasureText(t, Look.Small); using (var b = new SolidBrush(Color.FromArgb(150, 14, 15, 18))) using (var p = Pill.Round(new RectangleF(Width - size.Width - 26, 12, size.Width + 14, 24), 10)) g.FillPath(b, p); TextRenderer.DrawText(g, t, Look.Small, new Point(Width - size.Width - 19, 16), Color.White);
        }

        struct Item { public float D; public PointF[] P; public Color C; public byte How; } // 0 flat piece, 1 fir, 2 round tree, 3 sign
        double _cx, _cy, _cz, _sin, _cos, _tan, _f, _mx, _my;
        /// <summary>Right, up, ahead of the eye.</summary>
        double[] Eye(double x, double y, double z) { double dx = x - _cx, dz = z - _cz, f = dx * _cos + dz * _sin, q = -dx * _sin + dz * _cos; return new[] { q, y - _cy - f * _tan, f }; }
        PointF Screen(double[] e) { return new PointF((float)Math.Max(-9000, Math.Min(9000, _mx + e[0] / e[2] * _f)), (float)Math.Max(-9000, Math.Min(9000, _my - e[1] / e[2] * _f))); }
        PointF[] Cut(params double[][] v)
        {
            const double near = 0.8; if (v.All(q => q[2] >= near)) return v.Select(Screen).ToArray(); var o = new List<PointF>();
            for (int i = 0; i < v.Length; i++) { var a = v[i]; var b = v[(i + 1) % v.Length]; if (a[2] >= near) o.Add(Screen(a)); if (a[2] >= near != b[2] >= near) { double t = (near - a[2]) / (b[2] - a[2]); o.Add(Screen(new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, near })); } } return o.Count < 3 ? null : o.ToArray();
        }
        const float Far = 380;
        void Seat(Graphics g, Scene sc, Rectangle r)
        {
            var path = sc.Path; var me = Scene.At(path, _s); var to = Scene.At(path, Math.Min(sc.Length, _s + 9)); if (_s > sc.Length - 9) me = Scene.At(path, sc.Length - 9); double yaw = Math.Atan2(to[2] - me[2], to[0] - me[0]); if (!double.IsNaN(_yaw)) { double d = yaw - _yaw; while (d > Math.PI) d -= 2 * Math.PI; while (d < -Math.PI) d += 2 * Math.PI; yaw = _yaw + d * (Playing ? 0.25 : 1); } _yaw = yaw;
            _cx = me[0]; _cy = me[1] + 1.7; _cz = me[2]; _cos = Math.Cos(yaw); _sin = Math.Sin(yaw); _tan = Math.Max(-0.25, Math.Min(0.25, sc.Steep(_s + 6) / 100)) * 0.8 - 0.02; _f = Math.Min(r.Width * 0.72, r.Height * 1.35); _mx = r.X + r.Width / 2.0; _my = r.Y + r.Height * 0.46;
            var sky = sc.Snowy ? Color.FromArgb(206, 216, 226) : Color.FromArgb(188, 208, 222); var haze = sc.Snowy ? Color.FromArgb(196, 206, 216) : Color.FromArgb(150, 170, 168); var hill = Scene.Mix(haze, sc.Snowy ? Color.FromArgb(120, 134, 140) : Color.FromArgb(70, 100, 74), 0.55); float hor = (float)(_my + _tan * _f);
            g.SmoothingMode = SmoothingMode.None; using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, Math.Max(4, hor - r.Y + 2)), sc.Snowy ? Color.FromArgb(150, 172, 196) : Color.FromArgb(104, 150, 196), sky, 90f)) g.FillRectangle(b, r.X, r.Y, r.Width, Math.Max(1, hor - r.Y)); var soil = sc.GroundAt(_cx - _sin * 9, _cz + _cos * 9); if (hor < r.Bottom) using (var b = new LinearGradientBrush(new RectangleF(r.X, Math.Max(r.Y, hor) - 1, r.Width, Math.Max(4, r.Bottom - Math.Max(r.Y, hor) + 2)), Scene.Mix(hill, soil, 0.25), soil, 90f)) g.FillRectangle(b, r.X, Math.Max(r.Y, hor), r.Width, r.Bottom - Math.Max(r.Y, hor));
            // the hills behind the woods
            float rise = (float)(_f * 0.085); if (hor > r.Y && hor - rise < r.Bottom) { var ridge = new List<PointF> { new PointF(r.X, hor + 2) }; for (int x = 0; x <= r.Width + 24; x += 24) { double an = yaw + Math.Atan((x - r.Width / 2.0) / _f); ridge.Add(new PointF(r.X + x, (float)(hor - rise * (0.72 + 0.2 * Math.Sin(an * 5) + 0.14 * Math.Sin(an * 13 + 1))))); } ridge.Add(new PointF(r.Right + 24, hor + 2)); using (var b = new SolidBrush(hill)) g.FillPolygon(b, ridge.ToArray()); }
            var all = new List<Item>(1200); float ax = (float)(_cx + _cos * Far / 2), az = (float)(_cz + _sin * Far / 2), hw = Far / 2 + 30; double half = Math.Max(1.8, sc.Width / 2); var road = sc.RoadColor;
            foreach (var i in sc.RoadIn(ax - hw, az - hw, ax + hw, az + hw))
            {
                if (i + 1 >= path.Count) continue; var p = path[i]; var m = Eye(p.X, p.Y, p.Z); if (m[2] < -8 || m[2] > Far) continue; int step = m[2] > 160 ? 4 : m[2] > 70 ? 2 : 1; if (i % step != 0) continue; var q = path[Math.Min(path.Count - 1, i + step)]; double l = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z)); if (l < 0.01) continue;
                var q2 = path[Math.Min(path.Count - 1, i + 2 * step)]; double nx = -(q.Z - p.Z) / l, nz = (q.X - p.X) / l, l2 = Math.Sqrt((q2.X - q.X) * (q2.X - q.X) + (q2.Z - q.Z) * (q2.Z - q.Z)), mx = l2 < 0.01 ? nx : -(q2.Z - q.Z) / l2, mz = l2 < 0.01 ? nz : (q2.X - q.X) / l2; double fog = Math.Pow(Math.Max(0, m[2]) / Far, 1.3) * 0.85;
                Action<double, double, double, double, Color, float> piece = (u, v, yu, yv, c, d) => { var w = Cut(Eye(p.X + nx * u, p.Y + yu, p.Z + nz * u), Eye(p.X + nx * v, p.Y + yv, p.Z + nz * v), Eye(q.X + mx * v, q.Y + yv, q.Z + mz * v), Eye(q.X + mx * u, q.Y + yu, q.Z + mz * u)); if (w != null) all.Add(new Item { D = (float)m[2] + d, P = w, C = Scene.Mix(c, haze, fog) }); };
                double sh = (i / step) % 2 == 0 ? 1 : 0.965; for (int k = -1; k <= 1; k += 2) { var c = sc.GroundAt(p.X + nx * k * (half + 5), p.Z + nz * k * (half + 5)); piece(k * (half + 26), k * (half + 5), 0, -0.1, Scene.Times(sc.GroundAt(p.X + nx * k * (half + 14), p.Z + nz * k * (half + 14)), sh), 4.2f); piece(k * (half + 5), k * half, -0.1, 0, Scene.Times(c, 1.12 * sh), 4.1f); }
                piece(-half, half, 0, 0, Scene.Times(road, sh), 4); piece(-half, -half + 0.22, 0.01, 0.01, Scene.Times(road, 1.28), 3.9f); piece(half - 0.22, half, 0.01, 0.01, Scene.Times(road, 1.28), 3.9f);
            }
            foreach (var i in sc.ThingsIn(ax - hw, az - hw, ax + hw, az + hw))
            {
                var t = sc.Things[i]; var m = Eye(t.X, t.Y, t.Z); if (m[2] < 1.5 || m[2] > Far || Math.Abs(m[0]) > m[2] * (r.Width / 2.0) / _f + 12 || t.Kind == 2 && m[2] > 90 || t.H < 0.4f || t.Kind == 6 && t.H > 3) continue; double fog = Math.Pow(m[2] / Far, 1.3) * 0.85; float k = (float)(_f / m[2]); var foot = Screen(m); float h = t.H * k, w = Math.Max(1, t.HX * k); if (h < 2) continue;
                if (t.Kind <= 2) { if (t.Over && m[2] < 6) continue; var c = Scene.Mix(sc.Leaf(t), haze, fog); if (t.Kind == 0) all.Add(new Item { D = (float)m[2], How = 1, C = c, P = new[] { new PointF(foot.X, foot.Y - h), new PointF(foot.X + w * 0.8f, foot.Y - h * 0.1f), new PointF(foot.X - w * 0.8f, foot.Y - h * 0.1f), foot } }); else all.Add(new Item { D = (float)m[2], How = 2, C = c, P = new[] { new PointF(foot.X - w * 0.85f, foot.Y - h), new PointF(foot.X + w * 0.85f, foot.Y - (t.Kind == 2 ? 0 : h * 0.22f)), foot } }); continue; }
                var wall = Scene.Mix(t.Kind == 3 ? Color.FromArgb(196, 184, 162) : t.Kind == 4 ? Color.FromArgb(196, 60, 52) : t.Kind == 7 ? Color.FromArgb(190, 164, 96) : t.Kind == 8 ? Color.FromArgb(176, 40, 44) : Color.FromArgb(150, 152, 156), haze, fog); double ca = Math.Cos(t.Yaw), sa = Math.Sin(t.Yaw), y0 = t.Y, y1 = t.Y + t.H; if (t.Kind == 8) y0 = y1 - Math.Min(1.2, t.H * 0.25); if (t.Kind == 4) { y1 = t.Y + Math.Min(1.1, t.H); y0 = y1 - 0.28; }
                var cor = new[] { new[] { -t.HX, -t.HZ }, new[] { t.HX, -t.HZ }, new[] { t.HX, t.HZ }, new[] { -t.HX, t.HZ } }.Select(c => new[] { t.X + c[0] * ca - c[1] * sa, t.Z + c[0] * sa + c[1] * ca }).ToArray(); var faces = Enumerable.Range(0, 4).Select(n => { var u = cor[n]; var v = cor[(n + 1) % 4]; return new { u, v, d = Eye((u[0] + v[0]) / 2, 0, (u[1] + v[1]) / 2)[2], n }; }).OrderByDescending(q => q.d).Skip(2);
                foreach (var f in faces) { var w4 = Cut(Eye(f.u[0], y0, f.u[1]), Eye(f.v[0], y0, f.v[1]), Eye(f.v[0], y1, f.v[1]), Eye(f.u[0], y1, f.u[1])); if (w4 != null) all.Add(new Item { D = (float)f.d, P = w4, C = Scene.Times(wall, f.n % 2 == 0 ? 1 : 0.8) }); }
            }
            foreach (var n in E.Book.Notes) { if (n.S < _s + 4 || n.S > _s + 230) continue; int i = Scene.Index(path, n.S); var p = path[i]; var q = path[Math.Min(path.Count - 1, i + 1)]; double l = Math.Max(0.01, Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Z - p.Z) * (q.Z - p.Z))), side = (n.Dir < 0 ? 1 : -1) * (half + 1.6); var m = Eye(p.X - (q.Z - p.Z) / l * side, p.Y, p.Z + (q.X - p.X) / l * side); if (m[2] < 2) continue; all.Add(new Item { D = (float)m[2] - 1000, How = 3, C = n.Dir == 0 ? Color.FromArgb(214, 218, 224) : Look.Side(n.Dir), P = new[] { Screen(m), Screen(new[] { m[0], m[1] + 2.3, m[2] }), new PointF((float)Math.Max(11, Math.Min(26, _f / m[2] * 0.95)), E.Book.Notes.IndexOf(n)) } }); }
            all.Sort((u, v) => v.D.CompareTo(u.D)); using (var b = new SolidBrush(Color.Black)) using (var line = new Pen(Color.Black)) foreach (var it in all)
            {
                b.Color = it.C; if (it.How == 0) { g.FillPolygon(b, it.P); continue; }
                if (it.How == 1) { b.Color = Color.FromArgb(it.C.R / 2 + 20, it.C.G / 3 + 16, it.C.B / 3 + 10); float w = Math.Max(1, (it.P[1].X - it.P[2].X) * 0.07f); g.FillRectangle(b, it.P[3].X - w / 2, it.P[1].Y - 1, w, it.P[3].Y - it.P[1].Y + 1); b.Color = it.C; if (it.P[1].X - it.P[2].X < 9) { g.FillPolygon(b, new[] { it.P[0], it.P[1], it.P[2] }); continue; } float h = it.P[1].Y - it.P[0].Y, x = it.P[0].X, hw2 = (it.P[1].X - it.P[2].X) / 2; for (int k = 0; k < 3; k++) { float y1 = it.P[1].Y - h * 0.27f * k, wd = hw2 * (1 - 0.27f * k), y0 = Math.Max(it.P[0].Y, y1 - h * 0.46f); b.Color = Scene.Times(it.C, 0.9 + k * 0.12); g.FillPolygon(b, new[] { new PointF(x, y0), new PointF(x + wd, y1), new PointF(x - wd, y1) }); } }
                else if (it.How == 2) { float w = it.P[1].X - it.P[0].X, h = it.P[1].Y - it.P[0].Y; b.Color = Color.FromArgb(84, 72, 58); g.FillRectangle(b, it.P[2].X - w * 0.04f, it.P[1].Y - h * 0.2f, Math.Max(1, w * 0.08f), it.P[2].Y - it.P[1].Y + h * 0.2f); b.Color = Scene.Times(it.C, 0.86); g.FillEllipse(b, it.P[0].X, it.P[0].Y + h * 0.12f, w, h * 0.88f); if (w > 8) { b.Color = Scene.Times(it.C, 1.08); g.FillEllipse(b, it.P[0].X + w * 0.12f, it.P[0].Y, w * 0.66f, h * 0.62f); } }
                else { g.SmoothingMode = SmoothingMode.AntiAlias; float q = it.P[2].X; line.Color = Color.FromArgb(60, 62, 66); line.Width = Math.Max(1.5f, q / 9); g.DrawLine(line, it.P[0], it.P[1]); g.FillEllipse(b, it.P[1].X - q, it.P[1].Y - q, 2 * q, 2 * q); line.Color = Color.FromArgb(24, 26, 30); line.Width = 2; g.DrawEllipse(line, it.P[1].X - q, it.P[1].Y - q, 2 * q, 2 * q); TextRenderer.DrawText(g, Map.Short(E.Book.Notes[(int)it.P[2].Y]), Tag, new Rectangle((int)it.P[1].X - 24, (int)it.P[1].Y - 12, 49, 24), Color.FromArgb(18, 20, 24), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); g.SmoothingMode = SmoothingMode.None; }
            }
            // what the co-driver would say now
            var next = E.Book.Notes.FirstOrDefault(n => n.End > _s && n.S < _s + 200); if (next == null) return; double away = next.S - _s; var say = Words.Show(next) + (away < 8 ? "   now" : "   " + (Math.Round(away / 10) * 10).ToString("0") + " m"); var z = TextRenderer.MeasureText(say, Big); var bx = new RectangleF(r.X + r.Width / 2f - z.Width / 2f - 14, r.Bottom - 46, z.Width + 28, 36); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Pill.Round(bx, 12)) using (var b = new SolidBrush(Color.FromArgb(205, 14, 15, 18))) g.FillPath(b, p); using (var b = new SolidBrush(next.Dir == 0 ? Color.Silver : Look.Side(next.Dir))) g.FillRectangle(b, bx.X + 6, bx.Y + 8, 4, 20); TextRenderer.DrawText(g, say, Big, Rectangle.Round(bx), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
