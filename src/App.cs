// ACR Recce - the windows: main window, in-game overlay, button setup.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AcrRecce
{
    static class Look
    {
        public static readonly Color Back = Color.FromArgb(22, 24, 28), Panel = Color.FromArgb(32, 35, 41), Line = Color.FromArgb(58, 63, 72),
            Text = Color.FromArgb(236, 238, 241), Dim = Color.FromArgb(150, 157, 168), Red = Color.FromArgb(226, 58, 62), Left = Color.FromArgb(255, 176, 59), Right = Color.FromArgb(86, 180, 255);
        public static Font F(float size, bool bold = false) { return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular); }
        public static Button Btn(string text, EventHandler click, int w = 0)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Panel, ForeColor = Text, Font = F(9.5f), Height = 34, AutoSize = w == 0, Margin = new Padding(0, 0, 8, 8), Padding = new Padding(6, 0, 6, 0) };
            if (w > 0) b.Width = w; b.FlatAppearance.BorderColor = Line; b.Click += click; return b;
        }
        public static readonly Font Small = F(8.75f);
        public static Color Side(int dir) { return dir < 0 ? Left : dir > 0 ? Right : Look.Text; }
    }

    // ------------------------------------------------------------------ overlay
    class Overlay : Form
    {
        readonly Main _m; bool _moving; Point _grab;
        public Overlay(Main m)
        {
            _m = m; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Size = new Size(620, 212);
            BackColor = Color.FromArgb(12, 13, 16); Opacity = 0.86; DoubleBuffered = true; Text = "ACR Recce overlay";
            var s = Screen.PrimaryScreen.Bounds; var x = m.Set.OverlayX < 0 ? s.X + (s.Width - Width) / 2 : m.Set.OverlayX; var p = new Point(x, m.Set.OverlayY);
            Location = Screen.AllScreens.Any(q => q.Bounds.IntersectsWith(new Rectangle(p, Size))) ? p : new Point(s.X + (s.Width - Width) / 2, 30);
            MouseDown += (o, e) => { _grab = e.Location; };
            MouseMove += (o, e) => { if (_moving && e.Button == MouseButtons.Left) Location = new Point(Left + e.X - _grab.X, Top + e.Y - _grab.Y); };
            MouseUp += (o, e) => { _m.Set.OverlayX = Left; _m.Set.OverlayY = Top; };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x20; return c; } } // never takes focus, clicks go through
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        public void Movable(bool on) { _moving = on; int s = GetWindowLong(Handle, -20); SetWindowLong(Handle, -20, on ? s & ~0x20 : s | 0x20); Invalidate(); }

        static readonly Font Huge = Look.F(46, true), Big = Look.F(23, true), Mid = Look.F(14), Small = Look.F(10.5f), Cell = Look.F(10.5f, true);
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; var e = _m.Engine;
            using (var pen = new Pen(_moving ? Look.Right : Look.Line, _moving ? 3 : 1)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            var name = e.Mode == Mode.Recce ? "RECCE" : e.Mode == Mode.Check ? "CHECK" : e.Mode == Mode.Rally ? "RALLY" : "STOPPED";
            g.DrawString(name, Cell, e.Mode == Mode.Recce ? Brushes.IndianRed : Brushes.White, 12, 8);
            var info = e.Asking != null ? _m.AskText() : _moving ? "Drag me where you want me" : _m.Status();
            if (info == "" && e.Book != null) info = (e.Pos / 1000).ToString("0.00") + " km   " + e.Book.Notes.Count + " notes   trip " + (int)e.Trip + " m";
            g.DrawString(info, Small, Brushes.Silver, 90, 8);
            if (e.Mode == Mode.Recce || e.Mode == Mode.Check)
            {
                var mic = _m.MicText(); var w = g.MeasureString(mic, Small).Width;
                g.DrawString(mic, Small, _m.Talking ? Brushes.LimeGreen : Brushes.Gray, Width - w - 10, 8);
            }
            if (e.Mode == Mode.Rally) Read(g, e, 40, 4); else if (e.Mode == Mode.Check) { Read(g, e, 36, 2); Wheel(g, e, 158); } else Writing(g, e);
        }

        void Writing(Graphics g, Engine e)
        {
            int l = e.LiveGrade(); var big = l == 0 ? "–" : (l < 0 ? "L" : "R") + Grade(Math.Abs(l));
            using (var b = new SolidBrush(l == 0 ? Look.Dim : Look.Side(l))) g.DrawString(big, Huge, b, 6, 40);
            g.DrawString("your wheel", Small, Brushes.Gray, 14, 120);
            var notes = e.Book == null ? new List<Note>() : e.Book.Notes.Where(n => n.S <= e.Pos + 200).Reverse().Take(2).ToList();
            float y = 38;
            for (int i = 0; i < notes.Count; i++)
                using (var b = new SolidBrush(i == 0 ? Look.Side(notes[i].Dir) : Look.Dim)) { Fit(g, Words.Show(notes[i]), i == 0 ? Big : Mid, b, 190, y, Width - 200); y += i == 0 ? 44 : 27; }
            if (notes.Count == 0) g.DrawString("Nothing written yet. Hold Talk and call the corner you see.", Small, Brushes.Silver, 192, 50);
            double away; var sg = e.Suggestion(out away);
            if (sg != null) Fit(g, "suggestion: " + Words.Show(sg) + (away > 0 ? "  in " + away.ToString("0") + " m" : "  (just driven)"), Small, Brushes.Gray, 192, 126, Width - 200);
            Wheel(g, e, 158);
        }

        static void Fit(Graphics g, string s, Font f, Brush b, float x, float y, float w)
        {
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(s, f, b, new RectangleF(x, y, w, f.Height + 4), sf);
        }

        void Read(Graphics g, Engine e, float y, int rows)
        {
            var up = e.Upcoming(rows); var target = e.Mode == Mode.Check ? e.Target() : null;
            for (int i = 0; i < up.Count; i++)
            {
                var c = up[i]; bool first = i == 0; var f = first || rows == 2 ? Big : Mid;
                using (var b = new SolidBrush(c.Note == null ? Look.Dim : Look.Side(c.Note.Dir)))
                {
                    g.DrawString(c.S > e.Pos ? (c.S - e.Pos).ToString("0") + " m" : "now", Small, Brushes.Gray, 12, y + (f == Big ? 13 : 4));
                    Fit(g, Words.Show(c) + (target != null && c.Note == target ? "  ◄" : ""), f, b, 80, y, Width - 90);
                }
                y += f == Big ? 50 : 34;
            }
            if (up.Count == 0 && e.Book != null) g.DrawString("No more notes", Mid, Brushes.Gray, 80, y);
        }

        public static string Grade(int g) { return g == 7 ? "F" : g.ToString(); }

        // the wheel as a row of corner grades: which box lights up is the number to call
        void Wheel(Graphics g, Engine e, int y)
        {
            int l = e.LiveGrade(), n = 14, gap = 3; float w = (Width - 24f - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                int d = i < 7 ? -1 : 1, grade = i < 7 ? i + 1 : 14 - i; bool on = l == d * grade; var r = new RectangleF(12 + i * (w + gap), y, w, 40);
                using (var b = new SolidBrush(on ? Look.Side(d) : Look.Panel)) g.FillRectangle(b, r);
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString((d < 0 ? "L" : "R") + Grade(grade), Cell, on ? Brushes.Black : Brushes.Gray, r, sf);
            }
        }
    }

    // ------------------------------------------------------------------ start screen
    /// <summary>One recorded stage: a small map, what is in it, and the two things you can do with it.</summary>
    class StageCard : Panel
    {
        const int Head = 78, Line = 46; readonly Notebook _b; readonly List<Notebook> _all; readonly PointF[] _line; static readonly Font Name_ = Look.F(13, true); public readonly List<SetRow> Rows = new List<SetRow>(); public readonly Pill New;
        public StageCard(List<Notebook> all, Action<Notebook> open, Action<Notebook> use, Action<Notebook, Control> more, Action<Notebook> fresh)
        {
            _all = all; var b = _b = AcrRecce.Engine.Current(all); Height = Head + all.Count * Line + 8; Margin = new Padding(0, 0, 0, 12); SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Look.Panel;
            var road = all.OrderByDescending(q => q.Length).First();
            if (road.Path.Count > 2)
            {
                int up = Road.UpAxis(road.Path); double flip = road.Hand < 0 ? -1 : 1; var p = road.Path.Where((q, i) => i % Math.Max(1, road.Path.Count / 150) == 0).Select(q => { double x, y; Road.Flat(q, up, out x, out y); return new[] { x, y * flip }; }).ToList();
                double x0 = p.Min(q => q[0]), x1 = p.Max(q => q[0]), y0 = p.Min(q => q[1]), y1 = p.Max(q => q[1]), k = Math.Min(96 / Math.Max(1, x1 - x0), 54 / Math.Max(1, y1 - y0)); _line = p.Select(q => new PointF((float)(68 + (q[0] - (x0 + x1) / 2) * k), (float)(40 + (q[1] - (y0 + y1) / 2) * k))).ToArray();
            }
            New = new Pill("+  New notes", 130, 36, () => fresh(b)) { Font = Look.F(10.5f), Top = 20 }; Controls.Add(New); int top = Head;
            foreach (var q in all) { var one = q; var r = new SetRow(q, q == b, all.Count > 1, () => open(one), () => use(one), c => more(one, c)) { Left = 8, Top = top, Height = Line - 4 }; top += Line; Rows.Add(r); Controls.Add(r); }
            Resize += (o, e) => { New.Left = Width - 146; foreach (var r in Rows) r.Width = Width - 16; };
        }
        public static string When(DateTime t) { var c = System.Globalization.CultureInfo.InvariantCulture; return t.Date == DateTime.Today ? "today " + t.ToString("HH:mm") : t.Date == DateTime.Today.AddDays(-1) ? "yesterday " + t.ToString("HH:mm") : t.ToString("d MMM yyyy", c); }
        public static bool Whole(Notebook b) { return b.StageM > 0 && b.Reach >= b.StageM * 0.85 && !b.Late; }
        /// <summary>"24 notes, whole stage": how far a notebook has come.</summary>
        public static string About(Notebook b)
        {
            var ic = System.Globalization.CultureInfo.InvariantCulture; if (b.Notes.Count == 0) return "empty. Drive to write it, or write it by hand";
            return b.Notes.Count + (b.Notes.Count == 1 ? " note" : " notes") + (b.StageM <= 0 ? "" : Whole(b) ? ", whole stage" : b.Late ? ", from " + (b.Notes[0].S / 1000).ToString("0.0", ic) + " km on" : ", first " + (b.Reach / 1000).ToString("0.0", ic) + " of " + (b.StageM / 1000).ToString("0.0", ic) + " km");
        }
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.Clear(Look.Back); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Pill.Round(new RectangleF(0, 0, Width - 1, Height - 1), 16)) using (var b = new SolidBrush(Look.Panel)) g.FillPath(b, p);
            if (_line != null) using (var pen = new Pen(Color.FromArgb(150, 157, 168), 2.5f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, _line);
            const TextFormatFlags f = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix; int w = Width - 140 - 160; double m = _b.StageM > 0 ? _b.StageM : _b.Length;
            TextRenderer.DrawText(g, _b.Name, Name_, new Rectangle(138, 15, w, 26), Look.Text, f);
            TextRenderer.DrawText(g, (m / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km" + (_all.Count > 1 ? ",  " + _all.Count + " sets of notes. Click the one you want to drive with" : ""), Look.F(10), new Rectangle(139, 43, w, 20), Look.Dim, f);
        }
    }

    /// <summary>One set of notes on a stage's card: a dot to drive with it, and its buttons.</summary>
    class SetRow : Panel
    {
        readonly Notebook _b; readonly bool _on, _dot; bool _over; readonly Pill _open, _more; static readonly Font T = Look.F(11, true); static readonly Color Go = Color.FromArgb(90, 190, 125);
        public SetRow(Notebook b, bool on, bool dot, Action open, Action use, Action<Control> more)
        {
            _b = b; _on = on; _dot = dot; SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = on && dot ? Color.FromArgb(42, 50, 50) : Look.Panel; Cursor = Cursors.Hand; Click += (o, e) => { if (_dot && !_on) use(); else open(); };
            _open = new Pill(b.Notes.Count == 0 ? "Write by hand" : "Review and edit", 140, 32, open) { On = on, Font = Look.F(10, true), Top = 5 }; _more = new Pill("...", 40, 32, () => more(_more)) { Top = 5 }; Controls.Add(_open); Controls.Add(_more); Resize += (o, e) => { _more.Left = Width - 48; _open.Left = Width - 196; };
        }
        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.Clear(Look.Panel); g.SmoothingMode = SmoothingMode.AntiAlias; var back = _over ? Color.FromArgb(48, 54, 60) : BackColor; using (var p = Pill.Round(new RectangleF(0, 0, Width - 1, Height - 1), 12)) using (var c = new SolidBrush(back)) g.FillPath(c, p);
            if (_dot) { using (var pen = new Pen(_on ? Go : Look.Dim, 2)) g.DrawEllipse(pen, 13, 12, 17, 17); if (_on) using (var c = new SolidBrush(Go)) g.FillEllipse(c, 17, 16, 9, 9); }
            const TextFormatFlags f = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter; int w = Width - 210, x = _dot ? 42 : 12, n = Math.Min(230, TextRenderer.MeasureText(_b.Title, T).Width + 6);
            TextRenderer.DrawText(g, _b.Title, T, new Rectangle(x, 0, n, Height), Look.Text, f); x += n + 6; if (_on && _dot) { TextRenderer.DrawText(g, "Drive with this", Look.F(10, true), new Rectangle(x, 0, 116, Height), Go, f); x += 116; }
            TextRenderer.DrawText(g, StageCard.About(_b) + (_b.Notes.Count == 0 ? "" : ",  changed " + StageCard.When(File.GetLastWriteTime(_b.File))), Look.F(10), new Rectangle(x, 0, Math.Max(0, w - x), Height), Look.Dim, f);
        }
    }

    /// <summary>What to do, in three steps.</summary>
    class Steps : Panel
    {
        static readonly Font Head = Look.F(13, true), Num = Look.F(12, true), Txt = Look.F(10);
        public Steps() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); BackColor = Look.Panel; }
        protected override void OnPaint(PaintEventArgs a)
        {
            var g = a.Graphics; g.Clear(Look.Back); g.SmoothingMode = SmoothingMode.AntiAlias; using (var p = Pill.Round(new RectangleF(0, 0, Width - 1, Height - 1), 16)) using (var b = new SolidBrush(Look.Panel)) g.FillPath(b, p); int w = Width / 3;
            var h = new[] { "Start the game", "Drive the recce", "Review it here" }; var t = new[] { "Use this button, or Play in Steam or ACR Launcher. The app then starts by itself.", "In the game pick Racing, then Recce. Drive slowly, hold the talk button and say each corner.", "When you stop driving, your notes open here. Fix the words and move notes on the map." };
            for (int i = 0; i < 3; i++)
            {
                int x = i * w + 20; using (var b = new SolidBrush(Look.Red)) g.FillEllipse(b, x, 18, 28, 28); TextRenderer.DrawText(g, (i + 1).ToString(), Num, new Rectangle(x, 18, 29, 28), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                TextRenderer.DrawText(g, h[i], Head, new Point(x + 34, 19), Look.Text); TextRenderer.DrawText(g, t[i], Txt, new Rectangle(x, 54, w - 36, 58), Look.Dim, TextFormatFlags.WordBreak); if (i > 0) using (var pen = new Pen(Look.Line)) g.DrawLine(pen, i * w, 20, i * w, Height - 20);
            }
        }
    }

    // ------------------------------------------------------------------ main window
    class Main : Form
    {
        public Settings Set; public Engine Engine; public bool Talking;
        readonly string _home, _app, _setFile; /* your things, and the files of the app itself: one folder, unless ACR Launcher installed the app */ readonly bool _mute; readonly Speaker _voice; readonly Listener _ears = new Listener(); readonly Buttons _btn = new Buttons();
        readonly GameSource _game = new GameSource(); SimSource _sim; Overlay _over; readonly GameLink _link; bool _linked, _manual; int _stage = -1; Mode _pass = Mode.Off; Notebook _drove; int _over_n; double _fastSince = -1; bool _fast;
        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 15 }; readonly Stopwatch _clock = Stopwatch.StartNew();
        double _last, _paint, _flashUntil, _talkPos, _talkEnd = -99; string _flash = "", _binding; bool _refresh = true, _filling; int _frame;
        readonly Queue<double[]> _trail = new Queue<double[]>();

        readonly Dictionary<Mode, Pill> _modes = new Dictionary<Mode, Pill>(); readonly Dictionary<string, Pill> _bindBtns = new Dictionary<string, Pill>();
        readonly Panel _start = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 6, 20, 14) }, _review = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 14), Visible = false }, _setup = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 0, 20, 12), Visible = false, AutoScroll = true };
        readonly FlowLayoutPanel _cards = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false }; readonly Label _state = new Label { AutoSize = false, Dock = DockStyle.Fill, Font = Look.F(10.5f), ForeColor = Look.Dim, TextAlign = ContentAlignment.MiddleLeft };
        readonly Label _title = new Label { Left = 146, Top = 8, Height = 30, Font = Look.F(16, true), AutoEllipsis = true, UseMnemonic = false }, _sub = new Label { Left = 148, Top = 38, Height = 20, Font = Look.F(9.5f), ForeColor = Look.Dim, AutoEllipsis = true, UseMnemonic = false };
        readonly NoteList _list = new NoteList { Dock = DockStyle.Fill }; readonly EditPane _edit = new EditPane { Dock = DockStyle.Top }; readonly Map _map = new Map { Dock = DockStyle.Fill }; readonly WritePane _write = new WritePane { Dock = DockStyle.Top, Visible = false }; Panel _writeGap; Pill _hand; string _known = ""; Editor _ed; Panel _strip; Pill _undo, _add, _talkBtn; List<Notebook> _found = new List<Notebook>(); List<List<Notebook>> _stages = new List<List<Notebook>>(); int _notes = -1; string _menuFor; bool _menuNew = true;
        Choice _cars; int _clicks = -1, _pageN = Environment.TickCount & 0xFFFFFF; string _pageWas = "", _lastFile; double _menuAt; bool _seenGame; Control _from; bool _hidden, _quit, _byHand; double _handAt = -9; string _asked; NotifyIcon _tray; double _lookAt, _goneAt = -1; int _page = -1; string _said = ""; Pill _with;

        /// <param name="asked">Not null when ACR Launcher or Steam started the game: its arguments. The app then stays out of sight.</param>
        public Main(string home, string app, bool mute, string asked = null, bool hide = false)
        {
            _asked = asked; _hidden = asked != null || hide; _byHand = !_hidden;
            _home = home; _app = app; _mute = mute; _setFile = Path.Combine(home, "settings.json");
            try { Set = File.Exists(_setFile) ? Json.Read<Settings>(_setFile) : new Settings(); } catch (Exception) { Set = new Settings(); }
            foreach (var d in new Settings().Binds) if (!Set.Binds.ContainsKey(d.Key)) Set.Binds[d.Key] = Set.Binds.ContainsValue(d.Value) ? "" : d.Value;
            try { _voice = new Speaker(); _voice.Use(Set); if (mute) _voice.Use(new Settings { Volume = 0, Rate = 10, Voice = Set.Voice }); } catch (Exception) { _voice = null; }
            using (var i = typeof(Main).Assembly.GetManifestResourceStream("icon.ico")) if (i != null) Icon = new Icon(i);
            Text = "ACR Recce"; BackColor = Look.Back; ForeColor = Look.Text; Font = Look.F(9.5f); ClientSize = new Size(1180, 780); MinimumSize = new Size(1040, 700); StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
            _link = new GameLink(home); Scene.Dir = Path.Combine(app, "game", "stages"); Directory.CreateDirectory(Path.Combine(home, "link", "learned")); LearnStages(); NewEngine(); Build(); FillStages();
            _ears.Heard += (t, c, len) => { if (IsHandleCreated) BeginInvoke((Action)(() => HeardCall(t, c, len))); };
            _timer.Tick += (o, e) => { try { Loop(); } catch (Exception ex) { Log(ex); } }; _timer.Start(); if (_hidden) { var h = Handle; Tray(); }
        }

        // ---------------------------------------------------------------- started together with the game: no window, only a small icon by the clock
        protected override void SetVisibleCore(bool on) { base.SetVisibleCore(on && !_hidden); }
        void Tray()
        {
            if (_tray != null) return; var m = new ContextMenuStrip(); m.Items.Add("Open ACR Recce", null, (o, e) => ShowUp()); m.Items.Add("Quit", null, (o, e) => { _quit = true; _link.Show(new Dictionary<string, string> { { "bye", "1" } }); Close(); }); // the game then doesn't open it again
            _tray = new NotifyIcon { Icon = Icon, Text = "ACR Recce: runs with the game", ContextMenuStrip = m, Visible = !_mute }; _tray.DoubleClick += (o, e) => ShowUp();
        }
        void ShowUp()
        {
            Tray(); _hidden = false; Visible = true; if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; TopMost = true; Activate(); BringToFront(); TopMost = false; _refresh = true; if (_start.Visible) FillStages();
        }
        /// <summary>Out of the way, but at work: the game needs it while it runs.</summary>
        void Background() { Engine.Save(); Tray(); _hidden = true; Hide(); }
        /// <summary>Does what ACR Launcher or Steam asked for, and goes away with the game unless there is something to look at.</summary>
        void WithGame(double now)
        {
            if (now - _lookAt < 0.5 || _mute) return; _lookAt = now; if (Starter.Noted(_link.Dir, "show")) ShowUp(); var a = _asked ?? Starter.Asked(_link.Dir); _asked = null;
            if (a != null) { string bad; try { bad = _link.StartGame(_app, a); } catch (Exception ex) { Log(ex); bad = ex.Message; } Starter.Tell(_link.Dir, bad); _goneAt = now + 45; if (bad == "") { if (!_hidden) Background(); } else if (_hidden) { _quit = true; Close(); } return; }
            if (!_hidden || now < _goneAt) return; if (Starter.GameRuns()) { _goneAt = now + 4; return; } if (!_seenGame) { if (_byHand) ShowUp(); else { _quit = true; Close(); } }
        }

        class Silent : ISpeaker { public void Say(string t) { } public void Stop() { } }
        string BookDir { get { return Path.Combine(_home, _sim == null ? "notebooks" : "practice"); } }
        void NewEngine()
        {
            Engine = new Engine(Set, (ISpeaker)_voice ?? new Silent(), BookDir); Engine.Changed += () => { _refresh = true; _menuNew = true; }; _ed = new Editor(Engine); _map.E = Engine; _map.Ed = _edit.Ed = _write.Ed = _ed; _map.Picked = null; _ride.E = Engine; _link.Road = p => Engine.SetRoad(p);
        }
        void Log(Exception ex) { try { File.AppendAllText(Path.Combine(_home, "error.log"), DateTime.Now + " " + ex + "\r\n"); } catch (IOException) { } Flash("Something went wrong, see error.log"); }

        // ---------------------------------------------------------------- the three screens
        void Screen_(Panel p) { foreach (var q in new[] { _start, _review, _setup }) q.Visible = q == p; _binding = null; ShowBinds(); if (p != _review) { SetAdding(false); ByHand(false); _ride.Play(false); } if (p == _start) FillStages(); if (p == _review) _refresh = true; }

        void Build()
        {
            // start
            var head = new Panel { Dock = DockStyle.Top, Height = 58 }; head.Controls.Add(new Label { Text = "ACR Recce", Left = 0, Top = 12, AutoSize = true, Font = Look.F(18, true) }); var opt = new Pill("Settings", 100, 34, () => { _from = _start; Screen_(_setup); }) { Anchor = AnchorStyles.Top | AnchorStyles.Right, Top = 14 }; head.Controls.Add(opt); head.Resize += (o, e) => opt.Left = head.Width - 100;
            var steps = new Steps { Dock = DockStyle.Top, Height = 172 }; _play = new Pill("Start game", 200, 42, Play) { On = true, Font = Look.F(12, true), Top = 114, Left = 20 }; _talkBtn = new Pill("", 250, 42, () => { _binding = _binding == "Talk" ? null : "Talk"; ShowBinds(); }) { Top = 114 }; var last = new Pill("Open my last recce", 200, 42, () => { var b = _found.FirstOrDefault(); if (b != null) OpenStage(b.File); }) { Top = 114 };
            steps.Controls.Add(_play); InGame(); steps.Controls.Add(_talkBtn); steps.Controls.Add(last); steps.Resize += (o, e) => { _talkBtn.Left = steps.Width / 3 + 20; last.Left = steps.Width / 3 * 2 + 20; };
            var line = new Panel { Dock = DockStyle.Top, Height = 40 }; line.Controls.Add(_state); var mine = new Panel { Dock = DockStyle.Top, Height = 44 }; mine.Controls.Add(new Label { Text = "Your stages", Left = 0, Top = 8, AutoSize = true, Font = Look.F(13, true) }); var back = new Pill("Get back deleted", 150, 30, GetBack) { Top = 6 }; mine.Controls.Add(back); _with = new Pill("Mod doesn't start?", 210, 30, AskWith) { Top = 6 }; mine.Controls.Add(_with); var own = new Pill("+  Open any stage", 190, 30, NewByHand) { Top = 6 }; mine.Controls.Add(own); mine.Resize += (o, e) => { back.Left = mine.Width - 150; own.Left = back.Left - 198; _with.Left = own.Left - 218; };
            _cards.Resize += (o, e) => { foreach (Control c in _cards.Controls) c.Width = _cards.ClientSize.Width - 4; }; _start.Controls.Add(_cards); _start.Controls.Add(mine); _start.Controls.Add(line); _start.Controls.Add(steps); _start.Controls.Add(head);

            // review
            var top = new Panel { Dock = DockStyle.Top, Height = 68 }; top.Controls.Add(new Pill("‹  My stages", 122, 38, () => { Screen_(_start); }) { Left = 0, Top = 14 }); top.Controls.Add(_title); top.Controls.Add(_sub);
            _undo = new Pill("Undo", 90, 38, UndoLast) { Top = 14 }; _add = new Pill("+  Add note", 116, 38, () => { if (Engine.Book != null && Engine.Book.NoRoad) ByHand(true); else SetAdding(!_map.Adding); }) { Top = 14 }; _hand = new Pill("Write by hand", 126, 38, () => ByHand(!_map.Marking)) { Top = 14 }; var menu = Menu_(); Pill more = null; more = new Pill("More", 80, 38, () => menu.Show(more, new Point(more.Width - menu.PreferredSize.Width, more.Height + 4))) { Top = 14 }; foreach (var b in new[] { _undo, _hand, _add, more }) top.Controls.Add(b);
            top.Resize += (o, e) => { more.Left = top.Width - 80; _add.Left = more.Left - 124; _hand.Left = _add.Left - 134; _undo.Left = _hand.Left - 98; _title.Width = _sub.Width = _undo.Left - 160; };
            _strip = new Panel { Dock = DockStyle.Top, Height = 50, Visible = false }; int x = 0; foreach (var m in new[] { Mode.Recce, Mode.Check, Mode.Rally }) { var mode = m; var b = new Pill(m == Mode.Recce ? "Write notes" : m == Mode.Check ? "Hear and correct them" : "Co-driver reads", 180, 38, () => { _manual = true; Go(Engine.Mode == mode ? Mode.Off : mode); }) { Left = x }; x += 188; _modes[m] = b; _strip.Controls.Add(b); }
            _strip.Controls.Add(new Pill("Stop practising", 140, 38, Practise) { Left = x + 12, Name = "stop" });
            var right = new Panel { Dock = DockStyle.Right, Width = 384 }; var gap = new Panel { Dock = DockStyle.Top, Height = 10 }; right.Controls.Add(_list); right.Controls.Add(gap); right.Controls.Add(_edit); _writeGap = new Panel { Dock = DockStyle.Top, Height = 10, Visible = false }; right.Controls.Add(_writeGap); right.Controls.Add(_write); var gap2 = new Panel { Dock = DockStyle.Right, Width = 12 };
            var zoom = new[] { new Pill("+", 38, 38, () => _map.Zoom(1.6, new Point(_map.Width / 2, _map.Height / 2))) { Font = Look.F(14, true) }, new Pill("−", 38, 38, () => _map.Zoom(1 / 1.6, new Point(_map.Width / 2, _map.Height / 2))) { Font = Look.F(14, true) }, new Pill("Whole stage", 104, 38, () => _map.Whole()) }; int zx = 12; foreach (var z in zoom) { z.Left = zx; z.Top = 12; zx += z.Width + 6; _map.Controls.Add(z); }
            _rideGap = new Panel { Dock = DockStyle.Bottom, Height = 10 }; _review.Controls.Add(_map); _review.Controls.Add(_rideGap); _review.Controls.Add(_ride); _review.Controls.Add(gap2); _review.Controls.Add(right); _review.Controls.Add(_strip); _review.Controls.Add(top);
            _list.SelectedIndexChanged += (o, e) => { if (!_filling) { Pick((Note)_list.SelectedItem); _map.Show(_map.Picked, false); } };
            _ride.Dock = DockStyle.Bottom; _review.Resize += (o, e) => _ride.Height = Math.Max(210, (int)(_review.Height * 0.42)); _ride.Moved += () => { _map.Car = _ride.S; if (_ride.Playing) _map.Follow(_ride.S); _map.Invalidate(); }; _map.Look_ += s => _ride.Go(s); _map.Pick += n => Pick(n); _map.Moved += () => { _refresh = true; }; _map.AddAt += s => { SetAdding(false); Pick(_ed.Add(s)); _refresh = true; };
            _edit.Hear += () => { if (_map.Picked != null && _voice != null) { _voice.Stop(); _voice.Say(Words.Say(_map.Picked)); } }; _edit.Delete += DeleteNote;
            _write.Shut += () => ByHand(false); _write.Moved += () => { _map.Mark = _write.At_; if (_ride.Visible) _ride.Go(Math.Max(0, _write.At_ - 30)); _map.Invalidate(); }; _write.Written += n => { FillNotes(); Pick(null); int i = _list.Items.IndexOf(n); if (i >= 0) _list.TopIndex = Math.Max(0, i - 3); }; _map.MarkAt += s => { Pick(null); _write.Go(s); };
            BuildSetup(_setup); Controls.Add(_start); Controls.Add(_review); Controls.Add(_setup); ShowBinds();
        }
        ContextMenuStrip Menu_()
        {
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenu()) { RoundedEdges = false }, ShowImageMargin = false, Font = Look.F(10), BackColor = Color.FromArgb(40, 44, 51), ForeColor = Look.Text }; Action<string, Action> add = (t, a) => { var i = new ToolStripMenuItem(t) { ForeColor = Look.Text, Padding = new Padding(0, 4, 0, 4) }; i.Click += (o, e) => a(); m.Items.Add(i); };
            add("Write all the corners for me", FillIn); add("Show or hide the road view", () => { Set.RoadView = !Set.RoadView; RideOn(); }); add("See it as a paper notebook", ShowPages); add("Get back deleted notes...", GetBack); add("Rename these notes...", () => Rename(Engine.Book)); add("Left and right are the wrong way round", () => { if (Engine.Book != null) { Engine.SetHand(Engine.Book.Hand == 0 ? -1 : -Engine.Book.Hand, true); Engine.Save(); } }); add("Use in ACR Launcher...", () => Send(Engine.Book)); m.Items.Add(new ToolStripSeparator());
            add("Make a copy of these notes", () => Another(Engine.Book, true)); add("New empty notes for this stage", () => Another(Engine.Book, false)); add("Copy to another stage...", () => Bring(Engine.Book, true)); add("Get notes from another stage...", () => Bring(Engine.Book, false)); add("Delete these notes...", () => DeleteBook(Engine.Book)); return m;
        }
        Pill _play; bool _inGame = true;
        void InGame() { try { var g = GameLink.FindGame(); _inGame = g == null || GameLink.InGame(g); } catch (IOException) { } _play.Text = _inGame ? "Start game" : "Install and start"; _play.Invalidate(); }
        void Play()
        {
            string bad; try { bad = _link.StartGame(_app); } catch (Exception ex) { Log(ex); bad = "It didn't start: " + ex.Message; }
            if (bad != "") Tell(bad); else { _goneAt = _clock.Elapsed.TotalSeconds + 45; Background(); } InGame();
        }
        readonly RoadView _ride = new RoadView(); Panel _rideGap;
        /// <summary>The road view shows for stages the app has the scenery of, and never while driving.</summary>
        void RideOn()
        {
            bool on = Set.RoadView && !_linked && _sim == null && _ride.Scene != null; if (_ride.Playing && !on) _ride.Play(false); if (_ride.Visible != on || _rideGap.Visible != on) { _ride.Visible = _rideGap.Visible = on; } _map.Car = on ? _ride.S : -1; _ride.Invalidate(); _map.Invalidate();
        }
        void FillIn() { if (Engine.Book == null) return; int n = _ed.FillIn(); FillNotes(); Flash(n == 0 ? "Every corner has its note already" : n + " corners written. Undo takes them away again"); }
        void SetAdding(bool on) { _map.Adding = on; _add.On = on; _add.Text = on ? "Cancel" : "+  Add note"; _map.Invalidate(); }
        /// <summary>The panel for writing without driving. It begins behind the last note.</summary>
        void ByHand(bool on)
        {
            if (on && Engine.Book == null) on = false; if (on) SetAdding(false); _map.Marking = on; _write.Visible = _writeGap.Visible = on; _hand.On = on; _hand.Invalidate(); if (on) { Pick(null); var n = Engine.Book.Notes; _write.Begin(n.Count == 0 ? 0 : n[n.Count - 1].End); } _map.Invalidate();
        }
        /// <summary>Stages the game's menu has shown, and the ones that come with the app: its name, and metres.</summary>
        List<KeyValuePair<string, double>> Known()
        {
            var r = new List<KeyValuePair<string, double>>(); foreach (var f in new[] { Path.Combine(_app, "game", "stages.txt"), Path.Combine(_home, "link", "stages.txt") }) if (File.Exists(f)) foreach (var l in File.ReadAllLines(f)) { int i = l.LastIndexOf('|'); double m; if (i > 0 && double.TryParse(l.Substring(i + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out m) && m > 0 && !r.Any(q => q.Key == l.Substring(0, i) && Math.Abs(q.Value - m) < 60)) r.Add(new KeyValuePair<string, double>(l.Substring(0, i), m)); }
            return r.OrderBy(q => q.Key).ThenBy(q => q.Value).ToList();
        }
        void Remember()
        {
            if (_link.Stage == "" || _link.StageM <= 0) return; var k = _link.Stage + "|" + _link.StageM.ToString("0", System.Globalization.CultureInfo.InvariantCulture); if (k == _known) return; _known = k;
            if (!Known().Any(q => q.Key == _link.Stage && Math.Abs(q.Value - _link.StageM) < 60)) try { File.AppendAllText(Path.Combine(_home, "link", "stages.txt"), k + "\r\n"); } catch (IOException) { _known = ""; }
        }
        static string Plain(string stage) { int i = stage.LastIndexOf('@'); return (i < 0 ? stage : stage.Substring(0, i)).Trim(); }
        Form HandForm(out ListBox list, out TextBox name, out TextBox km)
        {
            var d = new Form { Text = "Open any stage", ClientSize = new Size(500, 520), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font }; var known = Known();
            d.Controls.Add(new Label { Text = "Which stage?", Left = 14, Top = 12, AutoSize = true, Font = Look.F(13, true) }); var l = list = new ListBox { Left = 16, Top = 46, Width = 468, Height = 300, Font = Look.F(11), BackColor = Look.Panel, ForeColor = Look.Text, BorderStyle = BorderStyle.None, IntegralHeight = false };
            foreach (var q in known) l.Items.Add(Plain(q.Key) + ",  " + (q.Value / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km"); l.Tag = known; d.Controls.Add(l);
            d.Controls.Add(new Label { Text = "You don't have to have driven it. Not in the list? Type it here:", Left = 14, Top = 358, Width = 470, Height = 20, ForeColor = Look.Dim }); var n = name = new TextBox { Left = 16, Top = 404, Width = 340, Font = Look.F(11) }; var m = km = new TextBox { Left = 372, Top = 404, Width = 112, Font = Look.F(11) };
            d.Controls.Add(new Label { Text = "Name", Left = 14, Top = 384, AutoSize = true, ForeColor = Look.Dim }); d.Controls.Add(new Label { Text = "Length, km", Left = 370, Top = 384, AutoSize = true, ForeColor = Look.Dim }); d.Controls.Add(n); d.Controls.Add(m); n.TextChanged += (o, e) => { if (n.Text != "") l.SelectedIndex = -1; }; l.SelectedIndexChanged += (o, e) => { if (l.SelectedIndex >= 0) { n.Text = m.Text = ""; } };
            var ok = new Pill("Corners filled in", 160, 38, null) { On = true, DialogResult = DialogResult.OK, Left = 324, Top = 462 }; var bare = new Pill("Empty notes", 130, 38, null) { DialogResult = DialogResult.Yes, Left = 188, Top = 462 }; d.Controls.Add(bare); var no = new Pill("Cancel", 100, 38, null) { DialogResult = DialogResult.Cancel, Left = 16, Top = 462 }; d.Controls.Add(ok); d.Controls.Add(no); d.AcceptButton = ok; d.CancelButton = no; l.DoubleClick += (o, e) => { if (l.SelectedIndex >= 0) d.DialogResult = DialogResult.OK; }; return d;
        }
        void NewByHand()
        {
            if (_linked) { Tell("You are driving a stage right now. Leave it first."); return; } ListBox l; TextBox n, m; string stage; double len; bool fill;
            using (var d = HandForm(out l, out n, out m))
            {
                var how = d.ShowDialog(this); if (how != DialogResult.OK && how != DialogResult.Yes) return; fill = how == DialogResult.OK; if (l.SelectedIndex >= 0) { var q = ((List<KeyValuePair<string, double>>)l.Tag)[l.SelectedIndex]; stage = q.Key; len = q.Value; }
                else { stage = n.Text.Replace("|", " ").Replace("@", " ").Trim(); len = EditPane.Metres(m.Text); if (stage == "") { Tell("Pick a stage from the list, or type a name for it."); return; } if (len < 200) { Tell("Type how long the stage is in kilometres, like 5.3"); return; } }
            }
            StartByHand(stage, len, fill);
        }
        /// <summary>Opens a stage from the list: the notes you have for it, or its first ones, with every corner written already or empty.</summary>
        void StartByHand(string stage, double len, bool fill)
        {
            Read(); var have = AcrRecce.Engine.InMenu(_stages, stage, len); if (have != null && have.Any(b => b.Notes.Count > 0)) { OpenStage(AcrRecce.Engine.Current(have).File); Flash("You have notes for this stage already. Here they are"); return; }
            var n = have != null ? AcrRecce.Engine.Current(have) : Engine.ByHand(stage, len); Read(); OpenStage(n.File); if (fill && _ed.FillIn() > 0) { ByHand(false); FillNotes(); Flash(Engine.Book.Notes.Count + " corners written from the road. Change them as you like"); }
            else if (fill && Engine.Book != null && Engine.Book.NoRoad) Flash("Load this stage once in the game to get its road. Then More > Write all the corners for me");
        }
        void Pick(Note n) { if (n != null && _map.Marking) ByHand(false); _map.Picked = n; _edit.Fill(n); _filling = true; _list.SelectedIndex = n == null ? -1 : _list.Items.IndexOf(n); _filling = false; if (n != null && _ride.Visible && !_ride.Playing) _ride.Go(Math.Max(0, n.S - 45)); _map.Invalidate(); }
        void UndoLast()
        {
            var what = _ed.Undo(); if (what == null) return; Flash("Taken back: " + char.ToLowerInvariant(what[0]) + what.Substring(1));
            FillNotes(); Pick(_ed.Undone); if (_ed.Undone != null) _map.Show(_ed.Undone, false);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys k)
        {
            if (_review.Visible && !_edit.Typing && !_write.Typing)
            {
                if (k == (Keys.Control | Keys.Z)) { UndoLast(); return true; } if (k == Keys.Delete && _map.Picked != null) { DeleteNote(); return true; } if (k == Keys.Escape) { if (_map.Adding) SetAdding(false); else if (_map.Picked != null) Pick(null); else ByHand(false); return true; }
            }
            return base.ProcessCmdKey(ref msg, k);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { var p = _map.PointToClient(Cursor.Position); if (_review.Visible && _map.ClientRectangle.Contains(p)) _map.Zoom(Math.Pow(1.25, e.Delta / 120.0), p); else base.OnMouseWheel(e); }

        // ---------------------------------------------------------------- settings
        void BuildSetup(Panel page)
        {
            var head = new Panel { Dock = DockStyle.Top, Height = 68 }; head.Controls.Add(new Pill("‹  Back", 100, 38, () => Screen_(_from == _review ? _review : _start)) { Left = 0, Top = 14 }); head.Controls.Add(new Label { Text = "Settings", Left = 116, Top = 16, AutoSize = true, Font = Look.F(16, true) });
            Func<TableLayoutPanel> table = () => { var q = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 }; q.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 400)); q.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); return q; }; var g = table(); var basic = g; var rest = table(); rest.Visible = false;
            Action<string, Control> row = (t, c) => { g.Controls.Add(new Label { Text = t, AutoSize = false, Width = 390, Height = 34, TextAlign = ContentAlignment.MiddleLeft, Font = Look.F(10.5f), UseMnemonic = false }); g.Controls.Add(c); };
            Action<Control> tick = c => { g.Controls.Add(c); g.SetColumnSpan(c, 2); }; Action<string> title = t => { var l = new Label { Text = t, AutoSize = true, Font = Look.F(12, true), Margin = new Padding(0, 14, 0, 4) }; g.Controls.Add(l); g.SetColumnSpan(l, 2); };
            Action<string, string> bind = (id, t) => { var b = new Pill("", 230, 34, () => { _binding = id; ShowBinds(); }); _bindBtns[id] = b; row(t, b); };
            bind("Talk", "Talk button: hold it and say the corner");
            var cars = _cars = new Choice(230); cars.Items.AddRange(Cars); cars.Chosen += () => SetTraffic(cars.At); row("Traffic on the stage", cars);
            row("Recce speed limit, km/h (0 for none)", Num(0, 150, Set.SpeedLimit, 5, v => Set.SpeedLimit = (int)v));
            var voices = new Choice(230); if (_voice != null) voices.Items.AddRange(_voice.Voices()); voices.At = voices.Items.Count == 0 ? -1 : Math.Max(0, voices.Items.IndexOf(Set.Voice == "" ? Speaker.One : Set.Voice)); voices.Chosen += () => { Set.Voice = voices.Item; Try(); }; row("Co-driver's voice", voices);
            row("Co-driver's volume", Num(0, 100, Set.Volume, 10, v => { Set.Volume = (int)v; Try(); }));
            tick(Box("Show suggested corners", Set.Suggest, v => { Set.Suggest = v; _map.Invalidate(); })); tick(Box("Co-driver repeats what you said", Set.ReadBack, v => Set.ReadBack = v));
            row("Try it without the game: a pretend car drives", new Pill("Practise", 120, 34, Practise));
            Pill all = null; all = new Pill("Show all settings", 170, 36, () => { rest.Visible = !rest.Visible; all.Text = rest.Visible ? "Show fewer" : "Show all settings"; }) { Margin = new Padding(0, 14, 0, 6) }; tick(all);

            g = rest; title("Buttons while you drive");
            foreach (var w in new[] { "Next=Change between writing, hearing and co-driver", "New=Start a new notebook (at the start of a stage, press twice)", "Delete=Delete a note (asks first)", "Restore=Bring back the last deleted note", "Faster=Corner is faster (+1)", "Tighter=Corner is tighter (−1)", "Caution=Caution on or off", "DontCut=Don't cut on or off", "Crest=Crest here", "Accept=Write the suggested corner", "Zero=Trip meter to zero", "Metres=Write the trip meter's distance" }) { int i = w.IndexOf('='); bind(w.Substring(0, i), w.Substring(i + 1)); }
            title("Writing"); tick(Box("Also write suggested corners I don't call myself", Set.WriteSuggestions, v => Set.WriteSuggestions = v)); tick(Box("Add measured distances, \"into\" and \"and\" for me", Set.Measured, v => { Set.Measured = v; _refresh = true; }));
            tick(Box("Speak calls into the microphone (English)", Set.SpeechInput, v => { Set.SpeechInput = v; Ears(); })); tick(Box("Always listen, no button to hold (headset advised)", Set.AlwaysListen, v => Set.AlwaysListen = v)); tick(Box("Trip meter starts again after each corner you wrote", Set.TripAuto, v => Set.TripAuto = v));
            tick(Box("Notebook in real pacenote signs (off: whole words)", Set.Shorthand, v => Set.Shorthand = v)); tick(Box("Notebook on the left of the screen", Set.PageLeft, v => Set.PageLeft = v));
            title("Co-driver"); row("Calls this many seconds ahead", Num(2, 10, (decimal)Set.LeadSeconds, 0.5m, v => Set.LeadSeconds = (double)v)); row("Talking speed", Num(-2, 8, Set.Rate, 1, v => { Set.Rate = (int)v; Try(); }));
            title("Without the Recce mode in the game"); tick(Box("Show the overlay (game must be borderless or windowed)", Set.Overlay, v => { Set.Overlay = v; ShowOverlay(); })); tick(Box("Unlock the overlay to move it", false, v => { if (_over != null) _over.Movable(v); }));
            row("The Recce mode inside the game", new Pill("Take it out of the game", 200, 34, () => { string t; try { t = GameLink.RemoveFromGame(); } catch (Exception ex) { Log(ex); t = ex.Message; } Tell(t); InGame(); }));
            page.Controls.Add(rest); page.Controls.Add(basic); page.Controls.Add(head); SetTraffic(Set.Traffic);
        }
        static readonly string[] Cars = { "None", "A few cars", "Busy road", "Traffic jam" };
        void SetTraffic(int n) { Set.Traffic = Math.Max(0, Math.Min(Cars.Length - 1, n)); _cars.At = Set.Traffic; }
        void Try() { if (_voice != null && !_mute) { _voice.Use(Set); _voice.Stop(); _voice.Say("right four, don't cut"); } }
        static CheckBox Box(string t, bool on, Action<bool> set) { var c = new CheckBox { Text = t, Checked = on, AutoSize = true, Font = Look.F(10.5f), Margin = new Padding(3, 7, 3, 5) }; c.CheckedChanged += (o, e) => set(c.Checked); return c; }
        static NumericUpDown Num(decimal lo, decimal hi, decimal v, decimal inc, Action<decimal> set) { var n = new NumericUpDown { Minimum = lo, Maximum = hi, DecimalPlaces = inc < 1 ? 1 : 0, Increment = inc, Value = Math.Max(lo, Math.Min(hi, v)), Width = 80, Font = Look.F(10.5f), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 4, 0, 6) }; n.ValueChanged += (o, e) => set(n.Value); return n; }
        static string KeyName(string b) { return b.Length == 0 ? "not set" : b.Replace("Key Add", "Num +").Replace("Key Multiply", "Num *").Replace("Key Decimal", "Num .").Replace("Key NumPad", "Num ").Replace("Key ", ""); }
        void ShowBinds()
        {
            foreach (var b in _bindBtns) { b.Value.Text = _binding == b.Key ? "Press it now... (Esc: none)" : KeyName(Set.Binds[b.Key]); b.Value.On = _binding == b.Key; }
            _talkBtn.Text = _binding == "Talk" ? "Press a key or wheel button now" : "Talk button:  " + KeyName(Set.Binds["Talk"]) + "  (change)"; _talkBtn.On = _binding == "Talk";
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); ShowOverlay(); }
        void ShowOverlay() { if (Set.Overlay && _over == null) _over = new Overlay(this); if (_over != null) _over.Visible = Set.Overlay && !_linked && (Engine.Mode != Mode.Off || _binding == "x"); }

        // ---------------------------------------------------------------- running
        public void Go(Mode m)
        {
            Engine.SetMode(m); foreach (var b in _modes) b.Value.On = b.Key == m; Ears(); ShowOverlay(); _refresh = true;
        }
        void Ears() { if (Set.SpeechInput && !_mute && (Engine.Mode == Mode.Recce || Engine.Mode == Mode.Check)) _ears.Start(); else _ears.Stop(); }

        public void Practise()
        {
            Go(Mode.Off); Engine.Save();
            if (_sim != null) _sim = null;
            else { var st = Launcher.Stages().FirstOrDefault(); _sim = new SimSource(st != null ? st.Road.Points : SimSource.MadeUp(), st != null ? st.Variant : "Practice road", 60, false, 1); }
            NewEngine(); if (_sim != null) { Screen_(_review); Flash("A pretend car drives. Press Write notes, then hold the talk button and say corners"); } else Screen_(_start);
        }

        void Loop()
        {
            double now = _clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - _last); _last = now;
            bool settingUp = _binding != null; _btn.Poll(settingUp, Set.Binds.Values);
            if (settingUp)
            {
                var hit = _btn.Pressed.FirstOrDefault(k => !k.EndsWith("Button")); // not the mouse
                if (hit != null) { Set.Binds[_binding] = hit == "Key Escape" ? "" : hit; _binding = null; ShowBinds(); }
            }
            else
            {
                bool talk = _btn.IsDown(Set.Binds["Talk"]);
                if (talk && !Talking) { _talkPos = Engine.Pos; if (_voice != null) _voice.Stop(); } if (!talk && Talking) _talkEnd = now; Talking = talk;
                foreach (var a in new[] { Act.Faster, Act.Tighter, Act.Caution, Act.DontCut, Act.Crest, Act.Delete, Act.Accept, Act.Restore, Act.Zero, Act.Metres, Act.New }) if (_btn.Pressed.Contains(Set.Binds[a.ToString()])) { var r = Engine.Do(a); if (r != "") Flash(r); }
                _ears.Asking = Engine.Asking != null;
            }
            Sample s;
            if (_sim != null)
            {
                s = _sim.Read(); if (Engine.Mode != Mode.Off) _sim.Move(dt);
                if (!s.Live && Engine.Mode != Mode.Off) { _sim.S = 0; Go(Mode.Off); Flash("End of the practice stage"); }
            }
            else s = _game.Read(); WithGame(now); if (_quit) return;
            Engine.Tick(s, now); if (_sim == null) InGame(s, now);
            _trail.Enqueue(new[] { now, Engine.Pos }); while (_trail.Count > 0 && now - _trail.Peek()[0] > 12) _trail.Dequeue();
            if (now - _paint < 0.05) return; _paint = now; _frame++;
            if (_over != null && _over.Visible) { _over.Invalidate(); if (_frame % 40 == 0) _over.TopMost = true; }
            if (WindowState == FormWindowState.Minimized || _hidden) return;
            bool strip = _sim != null || (_game.Status == "" && !_link.Connected); if (_strip.Visible != strip && _review.Visible) { _strip.Visible = strip; _strip.Controls["stop"].Visible = _sim != null; }
            if (_refresh && _review.Visible) { _refresh = false; FillNotes(); }
            if (_frame % 8 == 0) { if (_start.Visible) Where(); if (_review.Visible) Header(); if (Engine.Mode != Mode.Off && _review.Visible) _map.Invalidate(); }
        }

        bool SameLength() { double r = Scene.Route(_link.Stage); return Math.Abs(_link.StageM - _link.LengthM) < 60 || r > 0 && Math.Abs(r - _link.LengthM) < 90; }
        /// <summary>The Recce mode inside the game runs the app: it starts and stops with the drive, and shows on the game's own screen.</summary>
        void InGame(Sample s, double now)
        {
            _link.Poll(); bool on = _link.Recce && _link.Driving; if (_link.Recce) Remember(); Engine.GameStage = on && (_link.LengthM <= 0 || SameLength()) ? _link.Stage : ""; Engine.GameM = on ? _link.LengthM : 0;
            if (_link.Connected) _seenGame = true; else if (_seenGame && !Starter.GameRuns()) { _seenGame = false; SentAgain(); if (_hidden) { if (!_byHand && (_lastFile == null || !File.Exists(_lastFile))) { _quit = true; Close(); return; } ShowUp(); } if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; if (_lastFile != null && File.Exists(_lastFile)) { OpenStage(_lastFile); Flash("Here is what you recorded. Click a note to change it"); } _lastFile = null; } // the game was closed: straight to what was written
            if (_link.TrafficClicks >= 0 && _link.TrafficClicks != _clicks) { bool first = _clicks < 0; _clicks = _link.TrafficClicks; if (!first && _clicks > 0) SetTraffic(_link.TrafficPick); }
            if (now - _handAt > 2) { _handAt = now; if (LearnStages()) NewStages(); if (!on) HandOver(); } if (_link.Connected && !_link.Driving && now - _menuAt > 0.3) { _menuAt = now; _link.Show(InMenu()); }
            if (_link.PageClicks >= 0 && _link.PageClicks != _page) { bool first = _page < 0; _page = _link.PageClicks; if (!first && _page > 0) PagePicked(_link.PagePick); } // the Recce page shows what is picked
            if (_link.NotesClicks >= 0 && _link.NotesClicks != _notes) { bool first = _notes < 0; _notes = _link.NotesClicks; if (!first && _notes > 0 && !on) PickedInGame(); }
            if (on != _linked)
            {
                if (on) { Read(); }
                _linked = on;
                RideOn(); if (!on) { _pass = Engine.Mode; Go(Mode.Off); }
                else
                {
                    if (_link.Id == _stage && _pass != Mode.Off) Go(_pass); // the same stage after a break: the pass you were on
                    else { _stage = _link.Id; _manual = false; _drove = null; _over_n = 0; Go(Mode.Recce); }
                    Screen_(_review); ByHand(false);
                }
            }
            if (!on) return;
            if (Engine.Book != null && _link.Stage != "" && Engine.Book.Stage != _link.Stage && (_link.LengthM <= 0 || SameLength())) { Engine.Book.Stage = _link.Stage; Engine.Touch(); }
            if (Engine.Book != null && Engine.Book.File != null && _found.All(q => q.File != Engine.Book.File)) Read(); // begun a moment ago
            if (Engine.Book != null && Engine.Book.Title == "") { var me = _found.FirstOrDefault(q => q.File == Engine.Book.File); if (me != null) Engine.Book.Title = me.Title; }
            if (Engine.Book != null) { if (Engine.Book.File != null) _lastFile = Engine.Book.File; if (_link.LengthM > 0 && Math.Abs(Engine.Book.StageM - _link.LengthM) > 1) { Engine.Book.StageM = _link.LengthM; Engine.Touch(); } }
            if (_btn.Pressed.Contains(Set.Binds["Next"])) { _manual = true; Go(Engine.Mode == Mode.Recce ? Mode.Check : Engine.Mode == Mode.Check ? Mode.Rally : Mode.Recce); }
            if (Engine.Book != _drove)
            {
                _drove = Engine.Book; _over_n = 0;
                // a stage written to the end gets its second pass; one half done goes on being written
                if (!_manual && _drove != null) { bool done = _drove.Notes.Count > 0 && _link.LengthM > 0 && _drove.Reach >= _link.LengthM * 0.85 && !_drove.Late; var want = done ? Mode.Check : Mode.Recce; if (Engine.Mode != want) Go(want); }
            }
            bool over = Set.SpeedLimit > 0 && Engine.Mode != Mode.Rally && s.SpeedKmh > Set.SpeedLimit;
            if (!over) { _fastSince = -1; _fast = false; } else if (_fastSince < 0) _fastSince = now; else if (!_fast && now - _fastSince > 1) { _fast = true; _over_n++; }
            if (now - _paint >= 0.05 && _frame % 2 == 0) _link.Show(Page(s, now, over));
        }

        bool LearnStages() { Scene.Names = Path.Combine(_app, "game", "names.txt"); try { return Scene.Learn(Path.Combine(_home, "link", "learned"), Path.Combine(_app, "game", "names.txt")); } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        /// <summary>The mod wrote down a stage the app had no road for. Notes written by hand get their map, and the co-driver can be given the ones picked for him.</summary>
        void NewStages()
        {
            _noTable.Clear(); var calls = Path.Combine(_home, "link", "calls"); if (Directory.Exists(calls)) foreach (var f in Directory.GetFiles(calls, "*.txt")) try { File.Delete(f); } catch (IOException) { }
            foreach (var b in _found.Where(b => b.NoRoad && File.Exists(b.File) && Scene.FileOf(b.Stage) != null).ToList()) { if (Engine.Book != null && Engine.Book.File == b.File) { if (Engine.Mode == Mode.Off) Engine.Open(Engine.Book); } else { var n = Notebook.Load(b.File); if (AcrRecce.Engine.GiveRoad(n)) n.Save(BookDir); } }
            Read(); if (_start.Visible) FillStages(); _refresh = true;
        }
        /// <summary>Rally, Time Attack and Free Practice belong to the game: its own co-driver, his voice and his signs. The sets picked for them only lie ready here, one file per stage,
        /// and the mod puts them into the game's table when the stage loads. Written again whenever the notes change.</summary>
        void HandOver()
        {
            try
            {
                var dir = Path.Combine(_home, "link", "calls"); var have = new Dictionary<string, string>(); if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.txt")) using (var t = new StreamReader(f)) have[f] = t.ReadLine() ?? "";
                var keep = new HashSet<string>(); foreach (var b in _found.Where(b => b.Everywhere && File.Exists(b.File)))
                {
                    var head = "set|" + Path.GetFileName(b.File) + "|" + File.GetLastWriteTimeUtc(b.File).Ticks + "|" + (Set.Measured ? 1 : 0); var there = have.FirstOrDefault(x => x.Value == head).Key; if (there != null) { keep.Add(there); continue; } if (_noTable.Contains(head)) continue;
                    var full = Notebook.Load(b.File); if (full.Title == "") full.Title = b.Title; AcrRecce.Engine.GiveRoad(full); var m = full.Notes.Count == 0 ? null : Match(full); if (m == null) { _noTable.Add(head); continue; } keep.Add(Launcher.HandOver(full, m, Set.Measured, dir, head));
                }
                foreach (var f in have.Keys.Where(f => !keep.Contains(f))) File.Delete(f);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        readonly HashSet<string> _noTable = new HashSet<string>(); // sets of a stage the game's table isn't known for

        /// <summary>The Pacenotes page of the main menu: every stage you have notes for, and its sets.</summary>
        int Library()
        {
            var t = new System.Text.StringBuilder(); Func<string, string> clean = x => (x ?? "").Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ');
            foreach (var g in _stages.Take(60))
            {
                var now = AcrRecce.Engine.Current(g); double m = g.Max(b => b.StageM > 0 ? b.StageM : b.Length); var all = g.OrderByDescending(b => b.LastUse).Take(20).ToList();
                t.Append("stage|" + clean(g[0].Name) + "|" + (m / 1000).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km,  " + g.Count + (g.Count == 1 ? " set of notes" : " sets of notes") + "\n");
                foreach (var b in g.Where(all.Contains)) t.Append("set|" + Path.GetFileName(b.File) + "|" + clean(b.Title) + "|" + (b.Notes.Count == 0 ? "empty" : StageCard.About(b)) + "|" + (b.Everywhere ? 1 : 0) + "|" + (b == now ? 1 : 0) + "\n");
            }
            return _link.Shelf(t.ToString());
        }
        /// <summary>Uses a set everywhere: in Recce, read in the game's other modes, and switched on in ACR Launcher. Returns the line to show for it.</summary>
        string UseEverywhere(string file)
        {
            Read(); var g = _stages.FirstOrDefault(q => q.Any(b => b.File == file)); if (g == null) return "These notes are gone"; var me = g.First(b => b.File == file); Engine.Choose(file); _menuNew = true;
            if (me.Notes.Count == 0) return me.Title + " is empty. Your next Recce on this stage writes it"; Engine.Everywhere(file, g); string name; var bad = ToLauncher(me, q => false, out name);
            HandOver(); if (Scene.FileOf(me.Stage) == null && Match(Fetch(me.File)) == null) return "The game's co-driver gets " + me.Title + " when this stage has loaded once"; if (Match(Fetch(me.File)) == null) return me.Title + " is for Recce only: the table of this stage isn't known, so the game's co-driver can't read it"; return "The game's co-driver reads " + me.Title + " now, in all offline modes" + (bad == "" ? ". Switched on in ACR Launcher too" : bad == NoLauncher ? "" : ". Not in ACR Launcher: it doesn't know this stage");
        }
        void PagePicked(string pick)
        {
            int bar = pick.IndexOf('|'); if (bar < 0) return; var what = pick.Substring(0, bar); var name = pick.Substring(bar + 1); Read(); var me = _found.FirstOrDefault(b => Path.GetFileName(b.File) == name); _menuNew = true;
            if (what == "open") { ShowUp(); if (me != null) OpenStage(me.File); return; } if (me == null) { _said = "These notes are gone"; return; } var g = _stages.First(q => q.Contains(me));
            if (what == "use") _said = UseEverywhere(me.File);
            else if (what == "new") { var n = Engine.Another(AcrRecce.Engine.Current(g), false); Read(); _said = (_found.Where(b => b.File == n.File).Select(b => b.Title).FirstOrDefault() ?? "New notes") + ": your next Recce on this stage writes it"; }
            else if (what == "game") { Engine.Everywhere(null, g); HandOver(); int off = 0; if (Directory.Exists(Launcher.Root)) foreach (var b in g) { var m = Match(b); if (m != null) { off = Launcher.SwitchOff(m.Stage, Sent); break; } } _said = off > 0 && LauncherPak() ? "The game's own notes. Yours are also in the game through ACR Launcher: close the game and press Put in game there once" : "The game's co-driver reads the game's own notes. Recce still opens yours"; }
            if (_start.Visible) FillStages();
        }

        /// <summary>What the game's Recce page shows: the traffic, and the sets of notes for the stage picked there.</summary>
        Dictionary<string, string> InMenu()
        {
            if (_menuNew || _menuFor != _link.Stage) { _menuNew = false; _menuFor = _link.Stage; Read(); if (_start.Visible) FillStages(); }
            var d = new Dictionary<string, string> { { "cars", Set.Traffic.ToString() }, { "setfor", _link.Stage }, { "lib", Library().ToString() }, { "said", _said }, { "saidno", _page.ToString() } }; var g = AcrRecce.Engine.InMenu(_stages, _link.Stage, _link.StageM); if (g == null) { d["sets"] = "0"; return d; }
            var now = AcrRecce.Engine.Current(g); var show = g.OrderBy(b => b == now ? 0 : 1).Take(6).ToList(); show = g.Where(show.Contains).ToList(); d["sets"] = show.Count.ToString(); d["setat"] = (show.IndexOf(now) + 1).ToString(); d["setall"] = g.Count.ToString();
            for (int i = 0; i < show.Count; i++) d["set" + (i + 1)] = Path.GetFileName(show[i].File) + "|" + show[i].Title + "|" + (show[i].Notes.Count == 0 ? "empty" : StageCard.About(show[i])); return d;
        }
        void PickedInGame()
        {
            Read(); var g = AcrRecce.Engine.InMenu(_stages, _link.NotesFor, _link.StageM); if (g == null) return; _menuNew = true;
            if (_link.NotesPick == "new") Engine.Another(AcrRecce.Engine.Current(g), false); else { var b = g.FirstOrDefault(q => Path.GetFileName(q.File) == _link.NotesPick); if (b != null) _said = UseEverywhere(b.File); } if (_start.Visible) FillStages();
        }

        /// <summary>New notes, or old ones being changed: said in the same words everywhere.</summary>
        string Doing { get { var m = Engine.Mode; return m == Mode.Off || Engine.Book == null && m != Mode.Recce ? "" : m == Mode.Rally ? "CO-DRIVER" : Engine.Book == null || Engine.Fresh ? "NEW NOTES" : "EDITING OLD"; } }
        string Hint()
        {
            var m = Engine.Mode; var b = Engine.Book; if (b == null || m == Mode.Off || m == Mode.Rally) return "";
            if (Engine.Fresh && b.Notes.Count == 0) return (b.Title == "" ? "New notes" : b.Title + ", empty") + ". Hold " + KeyName(Set.Binds["Talk"]) + " and say the corner";
            if (!Engine.Fresh && b.Notes.Count > 0 && Engine.Pos < 200) return "Editing " + (b.Title == "" ? "your" : b.Title + ",") + " " + b.Notes.Count + " notes. " + KeyName(Set.Binds["New"]) + ": new notebook"; return "";
        }

        Dictionary<string, string> Page(Sample s, double now, bool over)
        {
            var d = new Dictionary<string, string>(); var m = Engine.Mode; bool ask = Engine.Asking != null, flash = ask || now < _flashUntil; d["cars"] = Set.Traffic.ToString();
            d["pass"] = Doing;
            d["speed"] = m == Mode.Rally ? (int)s.SpeedKmh + " km/h" : (int)s.SpeedKmh + (Set.SpeedLimit > 0 ? " km/h, limit " + Set.SpeedLimit : " km/h") + (_over_n > 0 ? ", over it " + _over_n + "x" : ""); d["fast"] = over ? "1" : "0";
            d["mic"] = m == Mode.Rally ? "" : MicText().Replace("●", "").Trim(); d["wheel"] = Engine.LiveGrade().ToString(); d["flash"] = flash ? "1" : "0";
            double away; var sug = Engine.Suggestion(out away); var status = Status(); if (status == "") status = Hint();
            d["traffic"] = m == Mode.Rally ? "0" : Set.Traffic == 1 ? "3" : Set.Traffic == 2 ? "7" : Set.Traffic == 3 ? "18" : "0"; d["jam"] = Set.Traffic == 3 ? "1" : "0";
            d["trip"] = m == Mode.Rally ? "" : ((int)Engine.Trip).ToString(); d["total"] = (Engine.Total / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); d["tripkeys"] = Key("Zero") + "  zero|" + Key("Metres") + "  write"; d["side"] = Set.PageLeft ? "left" : "right";
            d["say"] = ask ? AskText() : flash ? _flash : status; d["sug"] = sug == null || away < -30 ? "" : string.Join(",", sug) + (away > 5 ? " " + (int)(away / 10) * 10 + " m" : " here"); // drawn with the game's symbols
            var all = Engine.Book == null ? new List<Call>() : Calls.Build(Engine.Book.Notes, Set.Measured);
            // writing: the page fills from the top and scrolls; reading: the next call is on the top line
            var rows = m == Mode.Recce ? all.Where(c => c.S < Engine.Pos + 200).ToList() : all.Where(c => c.S + c.Len > Engine.Pos).Take(7).ToList(); if (rows.Count > 7) rows = rows.Skip(rows.Count - 7).ToList();
            if (m == Mode.Recce && rows.Count < 7) rows.AddRange(all.Skip(rows.Count).Take(7 - rows.Count).ToList()); // back at the start: the notes you have already stay on the page
            for (int i = 0; i < rows.Count; i++) d["row" + (i + 1)] = (rows[i].S / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "|" + (rows[i].Note == null || rows[i].Note.Dir == 0 ? "" : rows[i].Note.Dir < 0 ? "L" : "R") + "|" + Words.Show(rows[i].Tokens);
            // the page itself is a picture, drawn again only when something on it changed
            var asked = Engine.AskList(); var lines = ask ? asked.Select((n, i) => new Paper.Row { Number = i + 1, Tokens = n.Tokens, First = n.NumberFirst, Struck = n == Engine.Asking.Pick }).ToList()
                : rows.Select(c => new Paper.Row { Km = (c.S / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Tokens = c.Tokens, First = c.Note != null && c.Note.NumberFirst }).ToList();
            var head = Engine.Book == null ? "Recce" : Engine.Book.Title != "" && _stages.Any(g => g.Count > 1 && g.Any(q => q.File == Engine.Book.File)) ? Engine.Book.Title : Engine.Book.Name; if (head.Length > 19) head = head.Substring(0, 18) + "."; var now2 = ask ? "DELETE?" : m == Mode.Rally ? "READ" : Engine.Fresh || Engine.Book == null ? "NEW" : "EDIT";
            var key = head + now2 + Set.Shorthand + string.Join("|", lines.Select(l => l.Km + l.Number + l.Struck + l.First + string.Join(",", l.Tokens)));
            if (key != _pageWas)
                try { using (var b = Paper.Page(head, now2, lines, 7, 76, Set.Shorthand, 2)) b.Save(Path.Combine(_link.Dir, "page" + (_pageN + 1) % 4 + ".png"), System.Drawing.Imaging.ImageFormat.Png); _pageN++; _pageWas = key; }
                catch (System.Runtime.InteropServices.ExternalException) { } catch (IOException) { } // still being read: next time
            d["page"] = _pageN.ToString(); return d;
        }

        string Key(string k) { return Set.Binds[k].Length == 0 ? "-" : Set.Binds[k].Replace("Key ", "").Replace("Decimal", "Num .").Replace("Add", "Num +").Replace("NumPad", "Num "); }
        /// <summary>The question on the screen while a note is picked for deleting.</summary>
        public string AskText()
        {
            var a = Engine.Asking; if (a == null) return ""; Func<string, string> key = k => Set.Binds[k].Length == 0 ? "-" : Set.Binds[k].Replace("Key ", "").Replace("Decimal", "NumPad dot").Replace("NumPad4", "NumPad 4").Replace("NumPad8", "8").Replace("NumPad2", "2");
            return "Delete \"" + Words.Show(a.Pick) + "\"?  Say yes, no or a number.  " + key("Delete") + " yes, " + key("Restore") + " no, " + key("Faster") + "/" + key("Tighter") + " up/down";
        }

        void HeardCall(string text, double conf, double seconds)
        {
            double now = _clock.Elapsed.TotalSeconds; bool held = Talking || now - _talkEnd < 1.5; double at = _talkPos;
            if (!held)
            {
                if (!Set.AlwaysListen || conf < 0.55 || (_voice != null && _voice.Talking)) return;
                double began = now - seconds - 0.5; var q = _trail.FirstOrDefault(t => t[0] >= began); at = q == null ? Engine.Pos : q[1];
            }
            else if (text == "") { Flash("Didn't catch that, say it again"); return; }
            var r = Engine.Hear(text, at); if (r != "") Flash(new[] { "Corrected", "Deleted", "Say", "Kept", "Back", "No ", "There", "Nothing", "Trip" }.Any(r.StartsWith) ? r + (r.StartsWith("Deleted") ? "   (say \"bring it back\" to undo)" : "") : "Written: " + r); else if (held && Engine.Asking == null) Flash("Heard \"" + text + "\", nothing to change");
        }

        void Flash(string t) { _flash = t; _flashUntil = _clock.Elapsed.TotalSeconds + 3; }
        public string Status()
        {
            if (_clock.Elapsed.TotalSeconds < _flashUntil) return _flash;
            if (_sim == null && _game.Status != "" && Engine.Mode != Mode.Off) return _game.Status;
            return Engine.Message;
        }
        public string MicText()
        {
            if (!Set.SpeechInput) return ""; if (_ears.Problem != "") return _ears.Problem;
            return Talking ? "● listening" : Set.AlwaysListen ? "mic on" : Set.Binds["Talk"].Length == 0 ? "no talk button set" : "hold " + KeyName(Set.Binds["Talk"]) + " to speak";
        }
        /// <summary>The line on the start screen that says where you are.</summary>
        void Where()
        {
            string t; Color c = Look.Dim; double now = _clock.Elapsed.TotalSeconds;
            if (now < _flashUntil) { t = _flash; c = Look.Left; } else if (_linked) { t = "You are driving " + Engine.Last.Track + " now"; c = Color.FromArgb(90, 190, 125); } else if (_link.Connected) { t = _link.Recce ? "Recce is picked. Choose a stage in the game and drive" : "The game is running. Pacenotes are on its main page, Recce is under Racing"; c = Color.FromArgb(90, 190, 125); }
            else if (_game.Status == "") t = "The game is running, but without Recce mode. Close it and press Start game, or look under \"Mod doesn't start?\""; else t = _inGame ? "The game is not running" : "Recce isn't in the game yet. Press Install and start once. After that, Play in Steam is enough"; if (_state.Text != "●  " + t) _state.Text = "●  " + t; _state.ForeColor = c;
        }
        void Header()
        {
            var b = Engine.Book; var ic = System.Globalization.CultureInfo.InvariantCulture; double now = _clock.Elapsed.TotalSeconds; bool live = Engine.Mode != Mode.Off; string t = b == null ? (live ? "Waiting for you to drive off" : "No stage open") : b.Name + (b.Title == "" ? "" : ":  " + b.Title), s; Color c = Look.Dim;
            if (now < _flashUntil) { s = _flash; c = Look.Left; } else if (live) { s = (Engine.Mode == Mode.Rally ? "Co-driver is reading" : Engine.Fresh || b == null ? "Recording new notes" : "Editing old notes while you drive") + (b == null ? "" : ",  " + (Engine.Pos / 1000).ToString("0.00", ic) + " km"); c = Color.FromArgb(90, 190, 125); }
            else s = b == null ? "" : "Editing saved notes:  " + b.Notes.Count + (b.Notes.Count == 1 ? " note" : " notes") + ",  " + ((b.NoRoad ? b.StageM : b.Length) / 1000).ToString("0.0", ic) + " km.  Every change is saved by itself";
            if (_title.Text != t) _title.Text = t; if (_sub.Text != s) _sub.Text = s; _sub.ForeColor = c; var u = _ed.CanUndo; if (_undo.Enabled != (u != null)) { _undo.Enabled = u != null; _undo.Invalidate(); }
        }

        // ---------------------------------------------------------------- stages and notes
        void FillStages()
        {
            if (_sim != null) return; Read(); _cards.SuspendLayout(); var old = _cards.Controls.Cast<Control>().ToList(); _cards.Controls.Clear(); foreach (var c in old) c.Dispose();
            foreach (var g in _stages) _cards.Controls.Add(new StageCard(g, b => OpenStage(b.File), Use, SetMenu, b => Another(b, false)) { Width = _cards.ClientSize.Width - 4 });
            if (_found.Count == 0) _cards.Controls.Add(new Label { Text = "Nothing recorded yet. Press Start game, drive a stage in Recce, and it shows up here.", AutoSize = false, Width = _cards.ClientSize.Width - 4, Height = 60, Font = Look.F(11), ForeColor = Look.Dim, Padding = new Padding(2, 12, 0, 0) }); _cards.ResumeLayout();
        }
        void Read() { Engine.Save(); _stages = AcrRecce.Engine.Stages(AcrRecce.Engine.Books(BookDir)); _found = _stages.SelectMany(g => g).OrderByDescending(b => b.LastUse).ToList(); }
        /// <summary>The notebook as it is on disk, with the name the list shows for it.</summary>
        Notebook Fetch(string file) { var b = Notebook.Load(file); if (_found.All(q => q.File != file)) Read(); var known = _found.FirstOrDefault(q => q.File == file); if (known != null) b.Title = known.Title; return b; }
        /// <summary>The next drive on this stage uses these notes.</summary>
        void Use(Notebook b) { Engine.Save(); Engine.Choose(b.File); if (_start.Visible) FillStages(); Flash((_linked ? "Restart the stage to drive with " : "You drive with ") + b.Title); }
        /// <summary>Another set of notes for the same stage: a copy, or an empty one.</summary>
        void Another(Notebook b, bool copy)
        {
            if (b == null || _sim != null) return; Engine.Save(); var n = Engine.Another(b, copy); if (_start.Visible) FillStages(); else { Read(); if (copy && !_linked) OpenStage(n.File); }
            Flash(copy ? n.Title + " is a copy of " + b.Title + ". You drive with the copy now" : n.Title + (_linked ? " is ready. Restart the stage to write it" : " is ready. Drive the stage to write it, or press Write by hand"));
        }
        // ---------------------------------------------------------------- stages over the same road
        /// <summary>One way to copy: from a set, into a set, or into new notes for a stage (Into null).</summary>
        class Way { public Notebook From, Into; public List<Notebook> Stage; public string Key, Name; public double A, B; public int Count { get { return Notes.Count; } } public List<Note> Notes { set { _n = value; if (value.Count > 0) { A = value[0].S; B = value[value.Count - 1].End; } } get { return _n; } } List<Note> _n; public double M; }
        /// <summary>Where these notes can go, or where notes for this stage can come from. unknown: stages of this valley whose road isn't known yet.</summary>
        List<Way> Ways(Notebook me, bool to, out List<string> unknown)
        {
            unknown = new List<string>(); var r = new List<Way>(); Read(); var b = Fetch(me.File); AcrRecce.Engine.GiveRoad(b); if (to && b.Notes.Count == 0) return r; Func<Notebook, List<PathPoint>, List<Note>> carry = (n, road) => { var st = Share.Same(n.Path, road); return st == null ? new List<Note>() : Share.Carry(n, road, st); };
            foreach (var g in _stages.Where(g => !g.Any(q => q.File == b.File)))
            {
                foreach (var q in g) AcrRecce.Engine.GiveRoad(q); if (to)
                {
                    var road = g.OrderByDescending(q => q.Length).First(); var n = carry(b, road.Path); if (n.Count == 0) continue; double m = road.StageM > 0 ? road.StageM : road.Length;
                    r.Add(new Way { From = b, Stage = g, Name = road.Name, M = m, Notes = n }); foreach (var q in g.Where(q => q.Notes.Count > 0 && (n = carry(b, q.Path)).Count > 0)) r.Add(new Way { From = b, Into = q, Stage = g, Name = q.Name, M = m, Notes = n });
                }
                else foreach (var q in g.Where(q => q.Notes.Count > 0)) { var n = carry(q, b.Path); if (n.Count > 0) r.Add(new Way { From = q, Into = b, Name = q.Name, M = b.StageM > 0 ? b.StageM : b.Length, Notes = n }); }
            }
            if (to) foreach (var k in Scene.Kin(b.Stage).Where(k => AcrRecce.Engine.InMenu(_stages, k.Key, k.Value) == null))
                {
                    var sc = Scene.For(k.Key, k.Value); if (sc == null) { unknown.Add(Plain(k.Key)); continue; } var n = carry(b, sc.Path); if (n.Count > 0) r.Add(new Way { From = b, Key = k.Key, Name = Plain(k.Key), M = k.Value, Notes = n });
                }
            return r.OrderByDescending(w => w.Count).ThenBy(w => w.Name).ToList(); // new notes come before the sets of the same stage
        }
        Form WaysForm(Notebook b, bool to, List<Way> ways, List<string> unknown, out ListBox list)
        {
            var ic = System.Globalization.CultureInfo.InvariantCulture; Func<double, string> km = m => (m / 1000).ToString("0.0", ic); Func<int, string> notes = n => n + (n == 1 ? " note" : " notes"); var d = new Form { Text = to ? "Copy to another stage" : "Get notes from another stage", ClientSize = new Size(620, 440), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font };
            d.Controls.Add(new Label { Text = to ? "Where should they go?" : "Which notes?", Left = 14, Top = 12, AutoSize = true, Font = Look.F(13, true) }); d.Controls.Add(new Label { Text = to ? b.Name + ", " + b.Title + ". These stages use the same road in the same direction:" : "For " + b.Name + ", " + b.Title + ". These use the same road in the same direction:", Left = 15, Top = 42, Width = 590, Height = 20, ForeColor = Look.Dim, UseMnemonic = false, AutoEllipsis = true });
            var l = list = new ListBox { Left = 16, Top = 70, Width = 588, Height = 210, Font = Look.F(11), BackColor = Look.Panel, ForeColor = Look.Text, BorderStyle = BorderStyle.None, IntegralHeight = false }; foreach (var w in ways) l.Items.Add(to ? w.Name + ",  " + (w.Into == null ? "new notes" : "into " + w.Into.Title + " (" + notes(w.Into.Notes.Count) + ")") : w.Name + ",  " + w.From.Title + "  (" + notes(w.Count) + ")"); d.Controls.Add(l);
            var what = new Label { Left = 15, Top = 290, Width = 590, Height = 62, UseMnemonic = false }; d.Controls.Add(what); if (unknown.Count > 0) d.Controls.Add(new Label { Text = "Not in the list until you load them once in the game: " + string.Join(", ", unknown), Left = 15, Top = 354, Width = 590, Height = 36, ForeColor = Look.Dim, UseMnemonic = false });
            l.SelectedIndexChanged += (o, e) => { if (l.SelectedIndex < 0) return; var w = ways[l.SelectedIndex]; what.Text = notes(w.Count) + (w.Count == 1 ? " goes" : " go") + " to kilometre " + km(w.A) + (km(w.A) == km(w.B) ? "" : " to " + km(w.B)) + ". The stage is " + km(w.M) + " km." + (w.Into != null && w.Into.Notes.Count > 0 ? "\nWhat " + w.Into.Title + " has on that part goes to its deleted notes. The rest of it stays." : "") + "\n" + (to ? "These notes stay as they are." : "The other stage keeps its notes."); }; if (ways.Count > 0) l.SelectedIndex = 0;
            var ok = new Pill("Copy", 130, 38, null) { On = true, DialogResult = DialogResult.OK, Left = 474, Top = 392 }; var no = new Pill("Cancel", 100, 38, null) { DialogResult = DialogResult.Cancel, Left = 366, Top = 392 }; d.Controls.Add(ok); d.Controls.Add(no); d.AcceptButton = ok; d.CancelButton = no; l.DoubleClick += (o, e) => { if (l.SelectedIndex >= 0) d.DialogResult = DialogResult.OK; }; return d;
        }
        void Bring(Notebook me, bool to)
        {
            if (me == null || _sim != null) return; if (_linked) { Tell("You are driving a stage right now. Leave it first."); return; } if (to && me.Notes.Count == 0) { Tell("There are no notes in here to copy yet."); return; }
            List<string> unknown; var ways = Ways(me, to, out unknown); if (ways.Count == 0) { Tell((to ? "None of the stages known so far uses the road these notes are on, in the same direction." : "You have no notes for another stage on this road in the same direction.") + (unknown.Count == 0 ? "" : "\n\nLoad one of these once in the game, then try again: " + string.Join(", ", unknown))); return; }
            Way w; ListBox l; using (var d = WaysForm(Fetch(me.File), to, ways, unknown, out l)) { if (d.ShowDialog(this) != DialogResult.OK || l.SelectedIndex < 0) return; w = ways[l.SelectedIndex]; } Copy(w);
        }
        void Copy(Way w)
        {
            var into = w.Into != null ? Fetch(w.Into.File) : w.Stage != null ? Engine.Another(AcrRecce.Engine.Current(w.Stage), false) : Engine.ByHand(w.Key, w.M); if (Engine.Book != null && Engine.Book.File == into.File) _ed.Keep("Copy notes from another stage");
            int gone, n = Engine.Bring(Fetch(w.From.File), into, out gone); _menuNew = true; Read(); OpenStage(into.File); Flash(n + (n == 1 ? " note" : " notes") + " copied to " + Engine.Book.Name + ", " + Fetch(into.File).Title + (gone == 0 ? "" : ". " + gone + " old " + (gone == 1 ? "one is" : "ones are") + " in More > Get back deleted notes"));
        }
        void SetMenu(Notebook b, Control at)
        {
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenu()) { RoundedEdges = false }, ShowImageMargin = false, Font = Look.F(10), BackColor = Color.FromArgb(40, 44, 51) }; Action<string, Action> add = (t, a) => { var i = new ToolStripMenuItem(t) { ForeColor = Look.Text, Padding = new Padding(0, 4, 0, 4) }; i.Click += (o, e) => BeginInvoke(a); m.Items.Add(i); };
            add("Drive with these", () => Use(b)); add("Rename...", () => Rename(b)); add("Make a copy", () => Another(b, true)); add("Copy to another stage...", () => Bring(b, true)); add("Get notes from another stage...", () => Bring(b, false)); add("Use in ACR Launcher...", () => Send(b)); m.Items.Add(new ToolStripSeparator()); add("Delete...", () => DeleteBook(b)); m.Show(at, new Point(at.Width - m.PreferredSize.Width, at.Height + 4));
        }
        bool Busy(string file) { if (!_linked) return false; if (Engine.Book != null && Engine.Book.File == file) return false; Tell("You are driving a stage right now. Leave it first, then open another one."); return true; }
        void OpenStage(string file)
        {
            if (Busy(file)) return; if (Engine.Book == null || Engine.Book.File != file) { if (Engine.Mode != Mode.Off) Go(Mode.Off); Engine.Open(Fetch(file)); } _map.Picked = null; _map.Whole(); Screen_(_review); RideOn(); FillNotes(); Pick(null); Header(); ByHand(Engine.Book.Notes.Count == 0 && !_linked);
        }
        void FillNotes()
        {
            var notes = Engine.Book == null ? new List<Note>() : Engine.Book.Notes; if (_map.Picked != null && !notes.Contains(_map.Picked)) _map.Picked = null;
            if (_list.Items.Count != notes.Count || !notes.SequenceEqual(_list.Items.Cast<Note>())) { _filling = true; int at = _list.TopIndex; _list.BeginUpdate(); _list.Items.Clear(); _list.Items.AddRange(notes.ToArray()); if (notes.Count > 0) _list.TopIndex = Engine.Mode == Mode.Recce ? notes.Count - 1 : Math.Max(0, Math.Min(at, notes.Count - 1)); _list.EndUpdate(); _filling = false; }
            Pick(_map.Picked); if (_map.Marking) _write.Check_(); _list.Invalidate(); _map.Invalidate(); Header();
        }
        void Rename(Notebook b)
        {
            if (b == null) return; var t = Ask("Name for these notes", b.Title); if (string.IsNullOrWhiteSpace(t)) return; t = t.Replace("|", " ").Trim(); if (t.Length > 40) t = t.Substring(0, 40);
            if (_stages.Any(g => g.Any(q => q.File == b.File) && g.Any(q => q.File != b.File && string.Equals(q.Title, t, StringComparison.OrdinalIgnoreCase)))) { Tell("This stage already has notes with that name."); return; }
            var o = Engine.Book != null && Engine.Book.File == b.File ? Engine.Book : Fetch(b.File); o.Title = t; o.Save(BookDir); _refresh = _menuNew = true; if (_start.Visible) FillStages(); else Read();
        }
        void DeleteBook(Notebook b)
        {
            if (b == null) return; bool open = Engine.Book != null && Engine.Book.File == b.File; if (_linked && open) { Tell("You are driving with these notes right now. Leave the stage first."); return; }
            if (!Sure("Delete " + b.Title + " of " + b.Name + " with " + (b.Notes.Count == 1 ? "its 1 note" : "its " + b.Notes.Count + " notes") + "?\n\n\"Get back deleted\" on the start screen brings it back.", "Delete")) return;
            if (open) { Go(Mode.Off); Engine.PutAway(); } else { Directory.CreateDirectory(Gone); File.Move(b.File, AcrRecce.Engine.Free(Gone, Path.GetFileNameWithoutExtension(b.File))); } Screen_(_start); Flash("Deleted. \"Get back deleted\" brings it back"); _menuNew = true;
        }
        string Gone { get { return Path.Combine(BookDir, "deleted"); } }
        void DeleteNote() { var n = _map.Picked; if (n == null) return; _ed.Remove(n); Pick(null); _refresh = true; Flash("Deleted: " + Words.Show(n) + ".  Undo brings it back"); }

        /// <summary>Deleted notes of this notebook and deleted notebooks: tick what should come back.</summary>
        Form BackForm(out CheckedListBox list, out List<object> what)
        {
            what = new List<object>(); list = new CheckedListBox { Left = 14, Top = 44, Width = 470, Height = 300, CheckOnClick = true, Font = Look.F(10.5f), BackColor = Look.Panel, ForeColor = Look.Text, BorderStyle = BorderStyle.None };
            if (!_start.Visible && Engine.Book != null) foreach (var n in Engine.Book.Deleted.AsEnumerable().Reverse()) { what.Add(n); list.Items.Add(Words.Show(n) + "   at " + (int)n.S + " m, deleted " + n.Gone); }
            if (_start.Visible && Directory.Exists(Gone)) foreach (var f in new DirectoryInfo(Gone).GetFiles("*.json").OrderByDescending(q => q.LastWriteTime)) { int c = 0; var nm = Path.GetFileNameWithoutExtension(f.Name); try { var gone = Notebook.Load(f.FullName); c = gone.Notes.Count; if (gone.Title != "") nm = gone.Name + ", " + gone.Title; } catch (Exception) { } what.Add(f.FullName); list.Items.Add(nm + "   (" + c + " notes, from " + f.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + ")"); }
            var d = new Form { Text = "Get back deleted", ClientSize = new Size(498, 400), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font };
            var ok = Look.Btn("Bring back", null, 120); ok.DialogResult = DialogResult.OK; ok.Left = 364; ok.Top = 354; d.Controls.Add(new Label { Text = what.Count == 0 ? "Nothing was deleted." : "Tick what you want back:", Left = 12, Top = 14, AutoSize = true }); d.Controls.Add(list); d.Controls.Add(ok); d.AcceptButton = ok; return d;
        }
        void GetBack()
        {
            CheckedListBox list; List<object> what;
            using (var d = BackForm(out list, out what))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return; int n = 0; bool kept = false;
                foreach (int i in list.CheckedIndices) { var note = what[i] as Note; if (note != null) { if (!kept) { _ed.Keep("Bring back notes"); kept = true; } Engine.Restore(note); } else { var f = AcrRecce.Engine.Free(BookDir, Path.GetFileNameWithoutExtension((string)what[i])); File.Move((string)what[i], f); _menuNew = true; } n++; }
                if (n == 0) return; if (_start.Visible) FillStages(); Flash(n == 1 ? "It's back" : n + " are back"); _refresh = true;
            }
        }

        /// <summary>The whole notebook as it would look on paper, two sheets at a time.</summary>
        Form PagesForm()
        {
            const int lines = 11; int at = 0; var d = new Form { Text = (Engine.Book == null ? "" : Engine.Book.Name + " - ") + "notebook", ClientSize = new Size(832, 680), StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog, BackColor = Look.Back, ForeColor = Look.Text, Font = Font };
            var all = Engine.Book == null ? new List<Call>() : Calls.Build(Engine.Book.Notes, Set.Measured); int sheets = Math.Max(1, (all.Count + lines - 1) / lines); bool key = false;
            var pic = new PictureBox { Left = 12, Top = 12, Width = 808, Height = 600, SizeMode = PictureBoxSizeMode.Zoom }; d.Controls.Add(pic);
            Action draw = () =>
            {
                var old = pic.Image; if (key) pic.Image = Paper.Key(1); else
                {
                    var two = new Bitmap(808, 572); using (var g = Graphics.FromImage(two)) for (int p = 0; p < 2 && at + p < sheets; p++)
                        using (var b = Paper.Page(Engine.Book == null ? "Recce" : Engine.Book.Name, (at + p + 1) + " / " + sheets, all.Skip((at + p) * lines).Take(lines).Select(c => new Paper.Row { Km = (c.S / 1000).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Tokens = c.Tokens, First = c.Note != null && c.Note.NumberFirst }).ToList(), lines, 8, Set.Shorthand, 1)) g.DrawImage(b, p * 408, 0, b.Width, b.Height);
                    pic.Image = two;
                }
                if (old != null) old.Dispose();
            };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(12, 4, 0, 0) }; Button keyBtn = null;
            bar.Controls.Add(Look.Btn("<  Back", (o, e) => { if (at >= 2) at -= 2; key = false; draw(); }, 110)); bar.Controls.Add(Look.Btn("Next  >", (o, e) => { if (at + 2 < sheets) at += 2; key = false; draw(); }, 110)); keyBtn = Look.Btn("What the signs mean", (o, e) => { key = !key; draw(); }, 190); bar.Controls.Add(keyBtn);
            d.Controls.Add(bar); draw(); return d;
        }
        void ShowPages() { using (var d = PagesForm()) d.ShowDialog(this); }

        /// <summary>Puts a set of notes among ACR Launcher's own pacenotes, under its own name.</summary>
        void Send(Notebook b)
        {
            if (b == null || b.Notes.Count == 0) { Tell("These notes are empty. Write some first."); return; }
            if (_sim != null) { Tell("Practice notes stay here: they come from a pretend drive."); return; }
            string name; Cursor = Cursors.WaitCursor; string bad; try { bad = ToLauncher(b, q => { Cursor = Cursors.Default; return Sure(q.Split('|')[0], q.Split('|')[1]); }, out name); } finally { Cursor = Cursors.Default; } if (bad == "-") return; if (bad != "") { Tell(bad); return; }
            Read(); var g = _stages.FirstOrDefault(q => q.Any(x => x.File == b.File)); if (g != null) { Engine.Everywhere(b.File, g); if (_start.Visible) FillStages(); }
            bool runs = System.Diagnostics.Process.GetProcessesByName("AcrLauncher").Length > 0; var exe = LauncherExe();
            var t = SentText(name);
            if (runs || exe == null) Tell(t); else if (Sure(t, "Open launcher")) try { System.Diagnostics.Process.Start(exe); } catch (Exception ex) { Log(ex); }
        }
        static bool LauncherPak() { var g = GameLink.FindGame(); return g != null && Directory.Exists(Path.GetFullPath(Path.Combine(g, "..", "..", "Content", "Paks", "~mods", "AcrLauncher Pacenotes"))); }
        const string NoLauncher = "ACR Launcher isn't on this PC, or was never opened."; string Sent { get { return Path.Combine(_home, "link", "sent"); } }
        static StageMatch Match(Notebook b)
        {
            var m = Launcher.For(b); if (m != null) return m; var all = Launcher.Find(b, Launcher.Stages()); return all.Count == 1 || all.Count > 1 && all[0].Cover > 0.8 && Math.Abs(all[0].Cover - all[1].Cover) > 0.02 ? all[0] : null; // versions of one stage share their road: better none than the wrong one
        }
        /// <summary>The notes in ACR Launcher's own format, switched on there. sure: asks "question|button"; when nobody can be asked (false), notes changed
        /// in the launcher are left alone and these get a name of their own. Returns "", "-" when the player said no, or what went wrong.</summary>
        string ToLauncher(Notebook b, Func<string, bool> sure, out string name)
        {
            name = Launcher.NameOf(b); if (!Directory.Exists(Launcher.Root)) return NoLauncher; Engine.Save(); var title = b.Title; if (Engine.Book != null && Engine.Book.File == b.File) b = Engine.Book; else { b = Notebook.Load(b.File); AcrRecce.Engine.GiveRoad(b); if (b.Title == "") b.Title = title; }
            var m = Match(b); if (m == null) return "I can't tell which stage of ACR Launcher this is.\n\nFor a stage from a mod: open it once in ACR Launcher under Pacenotes, then try again. The Livigno circuits have no co-driver in the game.";
            bool ask = Visible && !_link.Connected; if (ask && m.Cover < 0.8 && !sure("Your notes cover " + (int)(m.Cover * 100) + "% of " + m.Stage.Variant + ". The co-driver will be silent on the rest. Use them anyway?|Use them")) return "-";
            var first = name; for (int i = 2; Launcher.ChangedThere(m.Stage, name, Sent) && i < 50; i++) { if (ask) { if (!sure("\"" + name + "\" was changed in ACR Launcher since you last sent it. Replace it with the notes from here?|Replace")) return "-"; break; } name = first + " (" + i + ")"; }
            if (!b.HandSure && b == Engine.Book) Engine.SetHand(m.Hand, true); Launcher.Export(b, m, Set.Measured, name, Sent); return "";
        }
        /// <summary>After a drive that changed notes ACR Launcher has too, it gets them again, unless they were changed there or another layout is on.</summary>
        void SentAgain()
        {
            try { if (_lastFile == null || !File.Exists(_lastFile) || !Directory.Exists(Launcher.Root)) return; var b = Fetch(_lastFile); if (b.Notes.Count == 0) return; var m = Match(b); var name = Launcher.NameOf(b); if (m == null || !Launcher.InUse(m.Stage, name, Sent) || Launcher.ChangedThere(m.Stage, name, Sent)) return; ToLauncher(b, q => false, out name); }
            catch (Exception ex) { Log(ex); }
        }

        /// <summary>How to let ACR Launcher's Play button bring the mod along: one line in Steam, set by the player.</summary>
        Form WithForm()
        {
            var opt = Starter.Option(_app); var f = new Form { Text = "Start with ACR Launcher or Steam", ClientSize = new Size(620, 452), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font };
            Func<string, int, int, float, Color, Label> say = (t, y, h, z, c) => { var l = new Label { Text = t, Left = 22, Top = y, Width = 576, Height = h, Font = Look.F(z), ForeColor = c, UseMnemonic = false }; f.Controls.Add(l); return l; };
            bool held = Starter.SteamHeld(); say(held ? "Steam is blocking in-game mods right now. Restarting Steam from its own shortcut often fixes it. If not, do this once:" : "You don't need this now: Play in ACR Launcher or Steam starts the game with Recce. Only if the Pacenotes button is ever missing:", 18, 44, 11, held ? Look.Left : Color.FromArgb(90, 190, 125));
            say("1.  Copy this line", 74, 24, 11, Look.Text); f.Controls.Add(new TextBox { Text = opt, ReadOnly = true, Left = 44, Top = 102, Width = 430, Font = Look.F(10), BackColor = Color.FromArgb(46, 50, 58), ForeColor = Look.Text, BorderStyle = BorderStyle.FixedSingle }); Pill copy = null; copy = new Pill("Copy", 110, 32, () => { try { Clipboard.SetText(opt); copy.Text = "Copied"; copy.Invalidate(); } catch (ExternalException) { } }) { On = true, Left = 486, Top = 98 }; f.Controls.Add(copy);
            say("2.  Open the game's page in Steam and paste it under General, Launch options", 146, 24, 11, Look.Text); f.Controls.Add(new Pill("Open Steam", 130, 32, () => { try { System.Diagnostics.Process.Start("steam://gameproperties/3917090"); } catch (Exception ex) { Log(ex); } }) { Left = 44, Top = 174 });
            say("What it does: Steam sometimes runs with a protection that keeps add-on files, like the game's mod loader, out of what it starts. With this line the game is started by Windows instead, without it. Nothing changes for Steam and your other games. Steam's overlay doesn't show in the game then.", 226, 84, 10, Look.Dim);
            say("Clear the line in Steam before you delete or move ACR Recce, or the game won't start from Steam.", 316, 42, 10.5f, Look.Left);
            var now = Starter.InSteam(); say(now == "" ? "The line is not set (Steam can take a while to save it)" : now.Trim() == opt ? "It's set. Play in ACR Launcher starts the game with Recce" : now.Contains("--game") ? "Steam has this line for another folder. Paste it again" : "You have other launch options in Steam. Put them behind this line", 366, 24, 10.5f, now.Trim() == opt ? Color.FromArgb(90, 190, 125) : Look.Text);
            var ok = new Pill("Close", 110, 36, null) { DialogResult = DialogResult.OK, Left = 486, Top = 402 }; f.Controls.Add(ok); f.AcceptButton = ok; f.CancelButton = ok; f.ActiveControl = copy; return f;
        }
        /// <summary>Once, for whoever hasn't set it up: how to start everything from the launcher.</summary>
        public void OfferWith() { if (Set.AskedWith || LauncherExe() == null || !Starter.SteamHeld()) return; Set.AskedWith = true; Json.Write(_setFile, Set); if (Starter.InSteam().Trim() != Starter.Option(_app)) AskWith(); }
        void AskWith() { using (var f = WithForm()) f.ShowDialog(this); }
        static string SentText(string name) { return "\"" + name + "\" is in ACR Launcher now.\n\nThere, open Pacenotes and this stage. Your notes are switched on already: close the game and press Put in game. After that the game's co-driver reads them, also without ACR Recce.\n\nWhen the game starts with ACR Recce they are read in every mode already."; }
        static string LauncherExe()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var q = k.OpenSubKey(n))
                { if (q == null || (q.GetValue("DisplayName") as string) != "ACR Launcher") continue; var d = q.GetValue("InstallLocation") as string; if (string.IsNullOrEmpty(d)) continue; var f = Path.Combine(d.Trim('"'), "AcrLauncher.exe"); if (File.Exists(f)) return f; }
            return null;
        }
        string ShortcutText() { return "Put a shortcut to ACR Recce on your desktop?\n\nYou can open your notes from there, and start the game with Recce. Your notes are kept in " + _home.TrimEnd('\\') + ", so they stay even if you delete the mod in ACR Launcher."; }
        /// <summary>Installed by ACR Launcher the app sits deep in the game's folder, so it offers a shortcut, once.</summary>
        public void OfferShortcut()
        {
            if (!GameLink.InMods(_app) || Set.AskedShortcut) return; Set.AskedShortcut = true; Json.Write(_setFile, Set);
            if (!Sure(ShortcutText(), "Yes, please")) return;
            try { var exe = Path.Combine(_app, "ACR Recce.exe"); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ACR Recce.lnk")); l.TargetPath = exe; l.WorkingDirectory = _app; l.IconLocation = exe + ",0"; l.Save(); }
            catch (Exception ex) { Log(ex); }
        }

        void Tell(string t) { Sure(t, null); }
        /// <summary>A question with one clear button and Cancel; with no button name just a message.</summary>
        bool Sure(string t, string yes)
        {
            using (var f = SureForm(t, yes)) return f.ShowDialog(this) == DialogResult.OK;
        }
        Form SureForm(string t, string yes)
        {
            var size = TextRenderer.MeasureText(t, Look.F(10.5f), new Size(440, 0), TextFormatFlags.WordBreak); var f = new Form { Text = "ACR Recce", ClientSize = new Size(480, size.Height + 96), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font };
            f.Controls.Add(new Label { Text = t, Left = 18, Top = 18, Width = 446, Height = size.Height + 8, Font = Look.F(10.5f), UseMnemonic = false }); var ok = new Pill(yes ?? "OK", 130, 38, null) { On = true, DialogResult = DialogResult.OK, Left = 332, Top = size.Height + 44 }; f.Controls.Add(ok); f.AcceptButton = ok;
            if (yes != null) { var no = new Pill("Cancel", 100, 38, null) { DialogResult = DialogResult.Cancel, Left = 224, Top = size.Height + 44 }; f.Controls.Add(no); f.CancelButton = no; } else f.CancelButton = ok; return f;
        }
        string Ask(string q, string v)
        {
            using (var f = new Form { Text = "ACR Recce", ClientSize = new Size(470, 120), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Look.Back, ForeColor = Look.Text, Font = Font })
            {
                var t = new TextBox { Text = v, Left = 14, Top = 40, Width = 440, Font = Look.F(11) }; var ok = Look.Btn("OK", null, 90); ok.DialogResult = DialogResult.OK; ok.Left = 364; ok.Top = 78;
                f.Controls.Add(new Label { Text = q, Left = 12, Top = 14, AutoSize = true }); f.Controls.Add(t); f.Controls.Add(ok); f.AcceptButton = ok; return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_quit && !_mute && e.CloseReason == CloseReason.UserClosing && Starter.GameRuns()) { e.Cancel = true; _byHand = false; Background(); return; } // the game still needs it
            _timer.Stop(); if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } try { Engine.SetMode(Mode.Off); Engine.Save(); Json.Write(_setFile, Set); } catch (Exception ex) { Log(ex); }
            _ears.Dispose(); if (_voice != null) _voice.Dispose(); base.OnFormClosing(e);
        }

        // ---------------------------------------------------------------- self-check with pictures: ACR Recce.exe --shots <folder>
        public void Shots(string dir)
        {
            Directory.CreateDirectory(dir); var todo = new Queue<Action>(); Action<string> snap = n => { Application.DoEvents(); Snap(this, dir, n); };
            todo.Enqueue(() => { snap("1start"); if (_found.Count == 1) { Another(_found[0], true); Another(_found.First(q => q.Title == "Notes 1"), false); Use(_found.First(q => q.Title == "Notes 1")); } }); todo.Enqueue(() => snap("1sets")); todo.Enqueue(() => { if (_found.Count > 0) OpenStage(_found[0].File); }); todo.Enqueue(() => { snap("2review"); if (Engine.Book.Notes.Count > 0) { var n = Engine.Book.Notes[Engine.Book.Notes.Count / 2]; Pick(n); _map.Show(n, true); } }); todo.Enqueue(() => { snap("3note"); _edit.Offered("ro"); Snap(this, dir, "3find"); var was = Engine.Book.Notes.IndexOf(_map.Picked); bool stay = _edit.ClickRow(1); File.WriteAllText(Path.Combine(dir, "click.txt"), stay + " " + Words.Show(_map.Picked)); UndoLast(); }); todo.Enqueue(() => { _edit.Offered("handb"); _edit.TakeFirst(); _edit.Offered("ice"); _edit.TakeFirst(); _edit.Offered("rocks out"); _edit.TakeFirst(); }); todo.Enqueue(() => { snap("3signs"); File.WriteAllText(Path.Combine(dir, "signs.txt"), Words.Show(_map.Picked)); UndoLast(); UndoLast(); UndoLast(); SetAdding(true); }); todo.Enqueue(() => { snap("4add"); SetAdding(false); }); todo.Enqueue(() => { File.WriteAllLines(Path.Combine(dir, "checks.txt"), Mouse_()); snap("4moved"); });
            int sures = 0; todo.Enqueue(() => { CheckedListBox l; List<object> w; foreach (var q in new[] { BackForm(out l, out w), PagesForm(), SureForm(ShortcutText(), "Yes, please"), SureForm(SentText("Recce Notes 1"), "Open launcher"), WithForm(), SureForm("Delete Notes 2 of this stage with its 24 notes?\n\n\"Get back deleted\" on the start screen brings it back.", "Delete") }) { q.StartPosition = FormStartPosition.Manual; q.Location = Location; q.Show(this); Application.DoEvents(); Snap(q, dir, q.Text.StartsWith("Start") ? "8with" : q.Text.StartsWith("Get") ? "6back" : q.Text == "ACR Recce" ? "8sure" + (++sures) : "7pages"); q.Close(); } _from = _review; Screen_(_setup); });
            todo.Enqueue(() => { snap("5settings"); foreach (Control c in _setup.Controls) if (c is TableLayoutPanel) c.Visible = true; }); todo.Enqueue(() => { snap("5all"); Practise(); _sim.S = 200; _sim.Kmh = 200; Go(Mode.Recce); }); todo.Enqueue(() => { }); todo.Enqueue(() => { }); todo.Enqueue(() => Flash("Written: " + Engine.Hear("right four don't cut one hundred left six", Engine.Pos))); todo.Enqueue(() => { snap("9practice"); if (_over != null) Snap(_over, dir, "overlay"); });
            todo.Enqueue(() =>
            {
                var r = new List<string>(); Action<bool, string> ok = (y, t2) => r.Add((y ? "PASS  " : "FAIL  ") + t2); if (_sim != null) Practise(); Screen_(_start); ListBox l; TextBox a, b2; var known = Known(); ok(known.Count >= 60, known.Count + " stages to pick from");
                using (var q = HandForm(out l, out a, out b2)) { q.StartPosition = FormStartPosition.Manual; q.Location = Location; q.Show(); if (l.Items.Count > 7) l.SelectedIndex = 7; Snap(q, dir, "6pick"); }
                StartByHand("Wales - Nowhere @ x", 4800, false); ok(_write.Visible && Engine.Book.NoRoad, "a new stage opens ready to write"); ok(_write.Type("0.12", "l4 long 100") == "" && Engine.Book.Notes.Count == 1, "typed: " + Words.Show(Engine.Book.Notes[0])); ok(_write.Place == "0.23" || _write.Place == "0.24", "next place " + _write.Place); _write.Type(null, "right 3 into left 5 crest"); ok(Engine.Book.Notes.Count == 3, "three notes"); ok(_write.Type("0.9", "lft 3") != "", "a typing mistake is told, not written"); snap("6noroad"); _list.SelectedIndex = 1; snap("6norpick");
                Screen_(_start); snap("6cards"); var full = _found.First(q => !q.NoRoad); Another(full, false); Read(); OpenStage(_found.First(q => !q.NoRoad && q.Notes.Count == 0).File); ok(_write.Visible, "an empty set opens ready to write"); snap("6first"); int had = Engine.Book.Notes.Count; _write.Type(null, "left 2 tightens into r4"); ok(Engine.Book.Notes.Count == had + 2, "two more"); var at = _map.At(_write.At_ + 200); SendMessage(_map.Handle, 0x201, (IntPtr)1, (IntPtr)(((int)at.Y << 16) | (int)at.X)); SendMessage(_map.Handle, 0x202, IntPtr.Zero, (IntPtr)(((int)at.Y << 16) | (int)at.X)); double w = _write.At_; ok(w > 100, "a click on the road goes there: " + _write.Place); snap("6hand"); File.WriteAllLines(Path.Combine(dir, "hand.txt"), r);
            });
            var rr = new List<string>(); Action<bool, string> ok2 = (y, t3) => { rr.Add((y ? "PASS  " : "FAIL  ") + t3); File.WriteAllLines(Path.Combine(dir, "real.txt"), rr); }; int shot = 0;
            foreach (var want in new[] { "Luttenbach", "Aghii Theodori - Loutraki", "Gravendal East", "Banc Gwyn - Afon Biga" })
            {
                var w2 = want; int no = ++shot; todo.Enqueue(() => { var q = Known().First(z => z.Key.Contains(w2)); var watch = System.Diagnostics.Stopwatch.StartNew(); StartByHand(q.Key, q.Value, true); Application.DoEvents(); ok2(_ride.Visible && Engine.Book.Notes.Count > 10, w2 + ": " + Engine.Book.Notes.Count + " notes, opened in " + watch.ElapsedMilliseconds + " ms"); snap("R" + no + "whole"); });
                todo.Enqueue(() => { var n = Engine.Book.Notes[Engine.Book.Notes.Count / 3]; Pick(n); _map.Show(n, true); ok2(Math.Abs(_ride.S - Math.Max(0, n.S - 45)) < 1, "picking a note goes there"); snap("R" + no + "note"); double go = n.S + 60; while (Engine.Book.Notes.Any(z => Math.Abs(z.S + z.Len / 2 - go) < 35)) go += 5; var p = Point.Round(_map.At(go)); SendMessage(_map.Handle, 0x201, (IntPtr)1, (IntPtr)((p.Y << 16) | p.X)); SendMessage(_map.Handle, 0x202, IntPtr.Zero, (IntPtr)((p.Y << 16) | p.X)); ok2(Math.Abs(_ride.S - go) < 25, "a click on the road looks there: " + (int)_ride.S + " for " + (int)go); _map.Zoom(4, p); snap("R" + no + "close"); });
                todo.Enqueue(() => { double s0 = _ride.S; _ride.Play(true); var sw = System.Diagnostics.Stopwatch.StartNew(); int f = 0; using (var b = new Bitmap(_ride.Width, _ride.Height)) while (sw.ElapsedMilliseconds < 1000) { _ride.Go(_ride.S + 1, false); _ride.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); f++; } ok2(f >= 20, "the ride draws " + f + " pictures a second"); ok2(_ride.S > s0 + 10, "and moves"); _ride.Play(false); });
            }
            todo.Enqueue(Close);
            var t = new System.Windows.Forms.Timer { Interval = 1200 }; t.Tick += (o, e) => { t.Stop(); try { if (todo.Count > 0) todo.Dequeue()(); if (todo.Count > 0) t.Start(); } catch (Exception x) { File.AppendAllText(Path.Combine(dir, "wrong.txt"), x + "\r\n"); Close(); } }; t.Start();
        }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        /// <summary>Works the review screen with the messages a real mouse sends.</summary>
        List<string> Mouse_()
        {
            var r = new List<string>(); if (Engine.Book == null || Engine.Book.Notes.Count < 3) return r; Action<bool, string> ok = (y, t) => r.Add((y ? "PASS  " : "FAIL  ") + t); Action<int, Point, int> send = (m, p, w) => { SendMessage(_map.Handle, m, (IntPtr)w, (IntPtr)((p.Y << 16) | (p.X & 0xFFFF))); Application.DoEvents(); }; Func<double, Point> at = s => Point.Round(_map.At(s));
            Action<Point, Point> drag = (a, b) => { send(0x201, a, 1); for (int i = 1; i <= 10; i++) send(0x200, new Point(a.X + (b.X - a.X) * i / 10, a.Y + (b.Y - a.Y) * i / 10), 1); send(0x202, b, 0); }; Func<Notebook> disk = () => Notebook.Load(Engine.Book.File);
            var n = _map.Picked; double s0 = n.S; int c0 = Engine.Book.Notes.Count; double mid = n.S + n.Len / 2; drag(at(mid), at(mid + 60)); ok(Math.Abs(n.S - s0 - 60) < 3, "a dot dragged 60 m along the road moved " + (n.S - s0).ToString("0.0") + " m"); ok(disk().Notes.Any(q => Math.Abs(q.S - n.S) < 0.01), "and is saved");
            UndoLast(); ok(Math.Abs(_map.Picked.S - s0) < 0.01 && Engine.Book.Notes.Count == c0, "undo puts it back"); send(0x201, at(mid), 1); send(0x200, new Point(at(mid).X + 2, at(mid).Y), 1); send(0x202, at(mid), 0); ok(Math.Abs(_map.Picked.S - s0) < 0.01, "a click doesn't move it: " + Words.Show(_map.Picked) + " at " + _map.Picked.S.ToString("0.0") + " for " + s0.ToString("0.0"));
            var gap = _map.At(mid + 100); drag(new Point(200, 600), new Point(300, 560)); var g2 = _map.At(mid + 100); ok(Math.Abs(g2.X - gap.X - 100) < 2 && Math.Abs(g2.Y - gap.Y + 40) < 2, "the map can be dragged"); var one = _map.At(mid); double w1 = Math.Abs(_map.At(mid + 100).X - one.X) + Math.Abs(_map.At(mid + 100).Y - one.Y); _map.Zoom(2, Point.Round(one)); var two = _map.At(mid); double w2 = Math.Abs(_map.At(mid + 100).X - two.X) + Math.Abs(_map.At(mid + 100).Y - two.Y); ok(Math.Abs(w2 / w1 - 2) < 0.05 && Math.Abs(two.X - one.X) < 2, "zoom doubles the size and stays under the mouse"); _map.Zoom(0.5, Point.Round(two));
            var free = Engine.Book.Shapes.First(q => !Engine.Book.Notes.Any(z => z.IsTurn && z.S < q.End && z.End > q.S)); _map.Show(free, true); var p2 = at(free.S + free.Len / 2); send(0x200, p2, 0); send(0x203, p2, 1); send(0x202, p2, 0); ok(Engine.Book.Notes.Count == c0 + 1 && _map.Picked.Tokens.SequenceEqual(free.Tokens), "double-click on a suggestion writes it: " + Words.Show(_map.Picked)); DeleteNote(); ok(Engine.Book.Notes.Count == c0, "delete takes it out"); UndoLast(); ok(Engine.Book.Notes.Count == c0 + 1, "undo brings it back"); UndoLast(); ok(Engine.Book.Notes.Count == c0, "and undo again takes the new note away");
            _map.Whole(); FillNotes(); ok(_list.Items.Count == c0 && _undo != null, "the list follows"); _list.SelectedIndex = 1; ok(_map.Picked == Engine.Book.Notes[1], "a line in the list picks the note"); return r;
        }
        static void Snap(Form f, string dir, string name) { using (var b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size)); foreach (var l in f.Controls.OfType<SignList>().Where(q => q.Visible)) { var at = f.PointToScreen(l.Location); l.DrawToBitmap(b, new Rectangle(at.X - f.Left, at.Y - f.Top, l.Width, l.Height)); } b.Save(Path.Combine(dir, name + ".png")); } }
    }

    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread]
        static void Main(string[] args)
        {
            var place = AppDomain.CurrentDomain.BaseDirectory; int go = Array.IndexOf(args, "--game"); if (go >= 0 && go + 1 < args.Length) { Starter.Main_(place, Path.Combine(GameLink.DataFor(place, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), "link"), args.Skip(go + 1).ToArray()); return; }
            int at = Array.IndexOf(args, "--shots"); bool first; bool shots = at >= 0 && at + 1 < args.Length;
            using (new Mutex(true, "AcrRecceApp" + (shots ? "Shots" : ""), out first))
            {
                if (!first) { if (shots) return; var d = Path.Combine(GameLink.DataFor(place, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), "link"); if (!Starter.Noted(d, "hide")) Starter.Note(d, "show"); return; } // it runs in the background already: bring it up
                SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                var home = shots ? Path.Combine(args[at + 1], "home") : AppDomain.CurrentDomain.BaseDirectory; Directory.CreateDirectory(home);
                if (shots && !Directory.Exists(Path.Combine(home, "notebooks"))) { var nb = new Notebook { Track = "Shots", Name = "Shots", Version = 2 }; for (int i = 0; i < 20; i++) nb.Path.Add(new PathPoint { X = i * 2, S = i * 2 }); nb.Save(Path.Combine(home, "notebooks")); }
                var app = shots && GameLink.InMods(AppDomain.CurrentDomain.BaseDirectory) ? AppDomain.CurrentDomain.BaseDirectory : home; if (!shots) home = GameLink.DataFor(app, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); var asked = shots ? null : Starter.Asked(Path.Combine(home, "link")); bool hide = !shots && Starter.Noted(Path.Combine(home, "link"), "hide"); if (!shots) GameLink.Place(app); var m = new Main(home, app, shots, asked, hide); bool told = false; if (!shots && asked == null && !hide) m.Shown += (o, e) => { if (told) return; told = true; m.OfferShortcut(); m.OfferWith(); }; if (shots) m.Shown += (o, e) => m.Shots(args[at + 1]); Application.Run(m);
            }
        }
    }
}
