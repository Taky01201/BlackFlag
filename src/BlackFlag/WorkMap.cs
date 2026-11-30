// The work map (0.3.0, Taki: "I'm a visual learner… a lil octopus runs where you read"): Claude is the big octopus in
// the middle; every step sends a little octopus out: it fetches a page from a file (read), carries an amber page into a
// file (change), runs to the terminal (command), the globe (internet), the USB plug (device, red if it writes).
// Files grow with use. Drawn with plain GDI+, ~30 fps.
using System.Drawing.Drawing2D;

namespace BlackFlag;

sealed class WorkMap : Control
{
    sealed class Node
    {
        public string Key = "", Label = "", Sub = "";
        public WorkKind Kind;
        public PointF Pos;
        public int Uses;
        public float Glow;
        public Color GlowColor = Color.White;
        public DateTime Last = DateTime.Now;
        public string Bubble = "";
        public float BubbleLife;
    }

    sealed class Trip
    {
        public Node To = null!;
        public WorkEvent E = null!;
        public float T;          // 0..1 out, 1..2 back
        public bool Carry;       // carrying something back (read / search)
        public bool Deliver;     // carrying something out (write)
        public Color Color;
        public float Delay;
    }

    readonly Dictionary<string, Node> nodes = new();
    readonly List<Trip> trips = new();
    readonly Queue<WorkEvent> queue = new();
    readonly System.Windows.Forms.Timer frame = new() { Interval = 33 };
    float wiggle;
    string headline = "WAITING FOR CLAUDE…", headSub = "Start Claude in the terminal panel, or work with Claude anywhere: the newest session is shown.";
    Color headColor = T.Sub;
    float thinking;
    string say = "";
    float sayLife;
    float envelope = -1;
    public Func<string>? Meter;
    public Func<List<WorkEvent>>? Recent;
    public event Action<WorkEvent>? Picked;
    readonly List<(RectangleF r, WorkEvent e)> chips = new();
    int fileSlot;

    public static Color KindColor(WorkKind k, bool danger = false) => k switch
    {
        WorkKind.Write => T.Warn,
        WorkKind.Command => Color.FromArgb(122, 184, 255),
        WorkKind.Device => danger ? Color.FromArgb(255, 70, 70) : Color.FromArgb(255, 120, 110),
        WorkKind.Web => Color.FromArgb(89, 216, 230),
        WorkKind.Error => Color.FromArgb(255, 70, 70),
        WorkKind.Search => Color.FromArgb(200, 200, 200),
        WorkKind.Agent => Color.FromArgb(190, 160, 255),
        WorkKind.You => Color.White,
        _ => Color.FromArgb(225, 225, 225),
    };

    public WorkMap()
    {
        DoubleBuffered = true;
        BackColor = T.Bg;
        frame.Tick += (_, _) => Step();
        frame.Start();
        MouseClick += (_, e) =>
        {
            foreach (var (r, ev) in chips) if (r.Contains(e.Location)) { Picked?.Invoke(ev); return; }
            foreach (var n in nodes.Values)
                if (Math.Abs(n.Pos.X - e.X) < T.Sc(26) && Math.Abs(n.Pos.Y - e.Y) < T.Sc(26))
                {
                    Bus.Learn(new Topic(n.Label, $"{n.Sub}\nUsed {n.Uses}× in this session, last at {n.Last:HH:mm:ss}."));
                    return;
                }
        };
    }

    public void Clear()
    {
        nodes.Clear();
        trips.Clear();
        queue.Clear();
        fileSlot = 0;
        headline = "WATCHING…";
        headSub = "Waiting for Claude's next step.";
        Invalidate();
    }

    public void Play(IEnumerable<WorkEvent> events)
    {
        foreach (var e in events) queue.Enqueue(e);
    }

    // MARK: layout

    PointF Core => new(Width * 0.5f, Height * 0.46f);

    Node Get(WorkEvent e)
    {
        string key = e.Kind switch
        {
            WorkKind.Command => "terminal",
            WorkKind.Web => "internet",
            WorkKind.Device => "device:" + e.Target,
            WorkKind.Agent => "helper",
            WorkKind.You => "you",
            _ => "file:" + e.Target.ToLowerInvariant(),
        };
        if (nodes.TryGetValue(key, out var n)) return n;
        n = new Node { Key = key, Kind = e.Kind };
        switch (e.Kind)
        {
            case WorkKind.Command: n.Label = "TERMINAL"; n.Sub = "Where commands run (like typing into CMD)."; break;
            case WorkKind.Web: n.Label = "INTERNET"; n.Sub = "Web search, web pages, GitHub."; break;
            case WorkKind.Device: n.Label = e.Target.ToUpperInvariant(); n.Sub = "A device on USB. Reading is safe; writing can brick it."; break;
            case WorkKind.Agent: n.Label = "HELPERS"; n.Sub = "Extra Claudes doing side tasks."; break;
            case WorkKind.You: n.Label = "YOU"; n.Sub = "Your messages."; break;
            default:
                n.Label = Path.GetFileName(e.Target.TrimEnd('\\', '/')) is { Length: > 0 } f ? f : e.Target;
                n.Sub = e.Target;
                n.Kind = WorkKind.Read;
                fileSlot++;
                break;
        }
        nodes[key] = n;
        Place();
        return n;
    }

    void Place()
    {
        var c = Core;
        float rx = Width * 0.36f, ry = Height * 0.36f;
        var files = nodes.Values.Where(n => n.Key.StartsWith("file:")).OrderBy(n => n.Key).ToList();
        // files on the left arc (from top to bottom), grouped by name order
        for (int i = 0; i < files.Count; i++)
        {
            double a = Math.PI * (0.62 + 0.76 * (files.Count == 1 ? 0.5 : (double)i / (files.Count - 1)));
            float ring = files.Count > 14 && i % 2 == 1 ? 0.78f : 1f;
            files[i].Pos = new PointF(c.X + (float)Math.Cos(a) * rx * ring, c.Y - (float)Math.Sin(a) * ry * ring * -1f);
        }
        foreach (var n in nodes.Values)
        {
            if (n.Key == "terminal") n.Pos = new PointF(c.X + rx * 0.85f, c.Y - ry * 0.75f);
            else if (n.Key == "internet") n.Pos = new PointF(c.X + rx * 1.0f, c.Y);
            else if (n.Key == "helper") n.Pos = new PointF(c.X, c.Y - ry * 1.05f);
            else if (n.Key == "you") n.Pos = new PointF(c.X, c.Y + ry * 1.1f);
        }
        var devs = nodes.Values.Where(n => n.Key.StartsWith("device:")).ToList();
        for (int i = 0; i < devs.Count; i++) devs[i].Pos = new PointF(c.X + rx * (0.85f - i * 0.28f), c.Y + ry * 0.8f);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Place(); Invalidate(); }

    // MARK: animation

    void Step()
    {
        wiggle += 0.18f;
        thinking = Math.Max(0, thinking - 0.012f);
        sayLife = Math.Max(0, sayLife - 0.008f);
        if (envelope >= 0) { envelope += 0.04f; if (envelope > 1) envelope = -1; }
        // start the next queued step (up to 4 little octopuses out at once)
        int guard = 0;
        while (queue.Count > 0 && trips.Count < 4 && guard++ < 6)
        {
            var e = queue.Dequeue();
            Start(e);
        }
        foreach (var t in trips.ToList())
        {
            if (t.Delay > 0) { t.Delay -= 0.033f; continue; }
            float before = t.T;
            t.T += 0.03f;
            if (before < 1 && t.T >= 1) Arrive(t);
            if (t.T >= 2) trips.Remove(t);
        }
        foreach (var n in nodes.Values) { n.Glow = Math.Max(0, n.Glow - 0.012f); n.BubbleLife = Math.Max(0, n.BubbleLife - 0.01f); }
        Invalidate();
    }

    void Start(WorkEvent e)
    {
        headline = e.Kind switch
        {
            WorkKind.Read => "READING  " + e.Label,
            WorkKind.Write => "CHANGING  " + e.Label,
            WorkKind.Search => "SEARCHING  " + e.Label,
            WorkKind.Command => "RUNNING A COMMAND",
            WorkKind.Device => e.Danger ? "⚠ WRITING TO " + e.Target.ToUpperInvariant() : "TALKING TO " + e.Target.ToUpperInvariant(),
            WorkKind.Web => "INTERNET  " + e.Label,
            WorkKind.Agent => "SENDING A HELPER",
            WorkKind.Think => "THINKING…",
            WorkKind.Say => "TALKING",
            WorkKind.You => "YOUR MESSAGE",
            WorkKind.Error => "✕ A STEP FAILED",
            _ => e.Label.ToUpperInvariant(),
        };
        headSub = e.Plain;
        headColor = KindColor(e.Kind, e.Danger);
        switch (e.Kind)
        {
            case WorkKind.Think: thinking = 1; return;
            case WorkKind.Say: say = e.Label; sayLife = 1; return;
            case WorkKind.You: Get(e); envelope = 0; return;
            case WorkKind.Error:
                if (nodes.Values.FirstOrDefault(n => n.Key.EndsWith(e.Target.ToLowerInvariant()) || n.Key == e.Target) is { } bad) { bad.Glow = 1; bad.GlowColor = KindColor(WorkKind.Error); bad.Bubble = "✕"; bad.BubbleLife = 1; }
                return;
        }
        var node = Get(e);
        node.Uses++;
        node.Last = DateTime.Now;
        trips.Add(new Trip
        {
            To = node, E = e, Color = KindColor(e.Kind, e.Danger), Delay = trips.Count * 0.15f,
            Carry = e.Kind is WorkKind.Read or WorkKind.Search, Deliver = e.Kind == WorkKind.Write,
        });
    }

    void Arrive(Trip t)
    {
        t.To.Glow = 1;
        t.To.GlowColor = t.Color;
        if (t.E.Kind is WorkKind.Command or WorkKind.Device or WorkKind.Web or WorkKind.Agent)
        {
            t.To.Bubble = t.E.Kind == WorkKind.Command || t.E.Kind == WorkKind.Device ? "> " + t.E.Label : t.E.Label;
            t.To.BubbleLife = 1;
        }
    }

    // MARK: drawing

    protected override void OnPaint(PaintEventArgs pe)
    {
        var g = pe.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        T.PaintBackground(g, ClientRectangle, 0.05f);
        var c = Core;
        using var small = T.F(10);
        using var label = T.F(11);

        // threads from Claude to every place it has touched
        foreach (var n in nodes.Values)
        {
            using var p = new Pen(Color.FromArgb(40 + (int)(n.Glow * 150), n.Glow > 0.05 ? n.GlowColor : Color.Gray), 1 + n.Glow * 2) { DashStyle = DashStyle.Dot };
            g.DrawLine(p, c, n.Pos);
        }
        // the places
        foreach (var n in nodes.Values) DrawNode(g, n, label, small);

        // the big octopus (Claude)
        float big = Math.Min(Width, Height) * 0.085f;
        DrawOctopus(g, c, big, Color.FromArgb(205, 205, 205), wiggle, thinking > 0.05f);
        TextRenderer.DrawText(g, "CLAUDE", label, new Point((int)c.X - TextRenderer.MeasureText("CLAUDE", label).Width / 2, (int)(c.Y + big * 1.75f)), T.Hi);
        if (thinking > 0.05f) DrawBubble(g, new PointF(c.X + big * 0.9f, c.Y - big * 1.5f), "…", Color.FromArgb((int)(255 * Math.Min(1, thinking * 2)), 220, 220, 220), label);
        if (sayLife > 0.05f) DrawBubble(g, new PointF(c.X - big * 0.2f, c.Y - big * 1.8f), say, Color.FromArgb((int)(255 * Math.Min(1, sayLife * 2)), 230, 230, 230), label);

        // your message flying in
        if (envelope >= 0 && nodes.TryGetValue("you", out var you))
        {
            var p = Lerp(you.Pos, c, envelope);
            DrawEnvelope(g, p, T.Sc(14));
        }

        // the little octopuses
        foreach (var t in trips)
        {
            if (t.Delay > 0) continue;
            float k = t.T < 1 ? Ease(t.T) : Ease(2 - t.T);
            var p = Lerp(c, t.To.Pos, k);
            float s = big * 0.38f;
            DrawOctopus(g, p, s, t.Color, wiggle * 1.8f, false);
            bool holding = (t.T < 1 && t.Deliver) || (t.T >= 1 && t.Carry);
            if (holding)
            {
                if (t.E.Kind == WorkKind.Search) DrawLens(g, new PointF(p.X + s * 1.1f, p.Y + s * 0.2f), s * 0.6f, t.Color);
                else DrawPage(g, new PointF(p.X + s * 1.1f, p.Y + s * 0.3f), s * 0.8f, t.Color);
            }
        }

        // headline + meter
        using var head = T.F(22);
        TextRenderer.DrawText(g, headline, head, new Point(T.Sc(16), T.Sc(10)), headColor);
        TextRenderer.DrawText(g, headSub, T.F(12), new Rectangle(T.Sc(16), T.Sc(44), Width - T.Sc(32), T.Sc(40)), T.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        if (Meter?.Invoke() is { } m)   // bottom right, above the timeline
            TextRenderer.DrawText(g, m, small, new Rectangle(Width - T.Sc(420), Height - T.Sc(150), T.Sc(406), T.Sc(64)), T.Sub, TextFormatFlags.Right | TextFormatFlags.Bottom | TextFormatFlags.WordBreak);

        // legend
        (string t, WorkKind k)[] legend = { ("read", WorkKind.Read), ("change", WorkKind.Write), ("command", WorkKind.Command), ("internet", WorkKind.Web), ("device", WorkKind.Device), ("helper", WorkKind.Agent) };
        int lx = T.Sc(16), ly = Height - T.Sc(84);
        foreach (var (t, k) in legend)
        {
            using var b = new SolidBrush(KindColor(k));
            g.FillEllipse(b, lx, ly + T.Sc(4), T.Sc(9), T.Sc(9));
            TextRenderer.DrawText(g, t, small, new Point(lx + T.Sc(12), ly), T.Sub);
            lx += T.Sc(12) + TextRenderer.MeasureText(t, small).Width + T.Sc(10);
        }

        // timeline of the last steps (click one)
        chips.Clear();
        var recent = Recent?.Invoke() ?? new();
        float cx = T.Sc(16), cy = Height - T.Sc(56), cw = T.Sc(30), chh = T.Sc(40);
        foreach (var e in recent.Where(e => e.Kind != WorkKind.Think).TakeLast((int)((Width - T.Sc(32)) / (cw + T.Sc(4)))))
        {
            var r = new RectangleF(cx, cy, cw, chh);
            using var b = new SolidBrush(Color.FromArgb(40, KindColor(e.Kind, e.Danger)));
            using var p = new Pen(KindColor(e.Kind, e.Danger));
            g.FillRectangle(b, r);
            g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            string icon = e.Kind switch { WorkKind.Read => "R", WorkKind.Write => "W", WorkKind.Search => "?", WorkKind.Command => ">", WorkKind.Device => "⚡", WorkKind.Web => "@", WorkKind.Agent => "+", WorkKind.You => "Y", WorkKind.Say => "\"", WorkKind.Error => "✕", _ => "·" };
            TextRenderer.DrawText(g, icon, label, Rectangle.Round(r), KindColor(e.Kind, e.Danger), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            chips.Add((r, e));
            cx += cw + T.Sc(4);
        }
    }

    static float Ease(float t) => t < 0.5f ? 2 * t * t : 1 - (float)Math.Pow(-2 * t + 2, 2) / 2;
    static PointF Lerp(PointF a, PointF b, float k) => new(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k);

    void DrawNode(Graphics g, Node n, Font label, Font small)
    {
        float s = T.Sc(16) + Math.Min(n.Uses, 12) * T.Sc(1.2f);
        var p = n.Pos;
        if (n.Glow > 0.02f)
        {
            using var halo = new SolidBrush(Color.FromArgb((int)(n.Glow * 90), n.GlowColor));
            g.FillEllipse(halo, p.X - s * 1.6f, p.Y - s * 1.6f, s * 3.2f, s * 3.2f);
        }
        var col = n.Glow > 0.05f ? n.GlowColor : Color.FromArgb(150, 150, 150);
        using var pen = new Pen(col, T.Sc(2));
        using var fill = new SolidBrush(Color.FromArgb(18, 18, 18));
        switch (n.Key)
        {
            case "terminal":
                g.FillRectangle(fill, p.X - s, p.Y - s * 0.75f, s * 2, s * 1.5f);
                g.DrawRectangle(pen, p.X - s, p.Y - s * 0.75f, s * 2, s * 1.5f);
                TextRenderer.DrawText(g, ">_", label, new Point((int)(p.X - s * 0.7f), (int)(p.Y - s * 0.45f)), col);
                break;
            case "internet":
                g.FillEllipse(fill, p.X - s, p.Y - s, s * 2, s * 2);
                g.DrawEllipse(pen, p.X - s, p.Y - s, s * 2, s * 2);
                g.DrawEllipse(pen, p.X - s * 0.45f, p.Y - s, s * 0.9f, s * 2);
                g.DrawLine(pen, p.X - s, p.Y, p.X + s, p.Y);
                break;
            case "you":
                g.FillEllipse(fill, p.X - s * 0.5f, p.Y - s, s, s);
                g.DrawEllipse(pen, p.X - s * 0.5f, p.Y - s, s, s);
                g.DrawArc(pen, p.X - s, p.Y, s * 2, s * 1.4f, 180, 180);
                break;
            case "helper":
                DrawOctopus(g, p, s * 0.7f, KindColor(WorkKind.Agent), wiggle, false);
                break;
            default:
                if (n.Key.StartsWith("device:"))
                {
                    g.FillRectangle(fill, p.X - s * 0.6f, p.Y - s * 0.4f, s * 1.2f, s * 1.3f);
                    g.DrawRectangle(pen, p.X - s * 0.6f, p.Y - s * 0.4f, s * 1.2f, s * 1.3f);
                    g.DrawLine(pen, p.X - s * 0.3f, p.Y - s * 0.4f, p.X - s * 0.3f, p.Y - s);
                    g.DrawLine(pen, p.X + s * 0.3f, p.Y - s * 0.4f, p.X + s * 0.3f, p.Y - s);
                }
                else DrawPage(g, p, s * 1.4f, col, fill);
                break;
        }
        var text = n.Label.Length > 26 ? n.Label[..25] + "…" : n.Label;
        var sz = TextRenderer.MeasureText(text, small);
        TextRenderer.DrawText(g, text, small, new Point((int)p.X - sz.Width / 2, (int)(p.Y + s * 1.05f)), n.Glow > 0.05 ? n.GlowColor : T.Sub);
        if (n.BubbleLife > 0.05f && n.Bubble.Length > 0)
            DrawBubble(g, new PointF(p.X, p.Y - s * 1.6f), n.Bubble.Length > 34 ? n.Bubble[..33] + "…" : n.Bubble, Color.FromArgb((int)(255 * Math.Min(1, n.BubbleLife * 2)), n.GlowColor), small);
    }

    static void DrawPage(Graphics g, PointF c, float h, Color col, Brush? fill = null)
    {
        float w = h * 0.75f, fold = w * 0.3f;
        var pts = new[] { new PointF(c.X - w / 2, c.Y - h / 2), new PointF(c.X + w / 2 - fold, c.Y - h / 2), new PointF(c.X + w / 2, c.Y - h / 2 + fold), new PointF(c.X + w / 2, c.Y + h / 2), new PointF(c.X - w / 2, c.Y + h / 2) };
        using var b = new SolidBrush(fill == null ? Color.FromArgb(60, col) : Color.FromArgb(18, 18, 18));
        g.FillPolygon(fill ?? b, pts);
        using var p = new Pen(col, 1.6f);
        g.DrawPolygon(p, pts);
        for (int i = 1; i <= 3; i++) g.DrawLine(p, c.X - w * 0.3f, c.Y - h / 2 + h * (0.25f + i * 0.17f), c.X + w * 0.3f, c.Y - h / 2 + h * (0.25f + i * 0.17f));
    }

    static void DrawLens(Graphics g, PointF c, float r, Color col)
    {
        using var p = new Pen(col, 2f);
        g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
        g.DrawLine(p, c.X + r * 0.7f, c.Y + r * 0.7f, c.X + r * 1.6f, c.Y + r * 1.6f);
    }

    static void DrawEnvelope(Graphics g, PointF c, float s)
    {
        using var b = new SolidBrush(Color.FromArgb(30, 30, 30));
        using var p = new Pen(Color.White, 1.6f);
        g.FillRectangle(b, c.X - s, c.Y - s * 0.65f, s * 2, s * 1.3f);
        g.DrawRectangle(p, c.X - s, c.Y - s * 0.65f, s * 2, s * 1.3f);
        g.DrawLines(p, new[] { new PointF(c.X - s, c.Y - s * 0.65f), new PointF(c.X, c.Y + s * 0.1f), new PointF(c.X + s, c.Y - s * 0.65f) });
    }

    static void DrawBubble(Graphics g, PointF tip, string text, Color col, Font f)
    {
        var sz = TextRenderer.MeasureText(text, f);
        var r = new RectangleF(tip.X - sz.Width / 2f - 8, tip.Y - sz.Height - 10, sz.Width + 16, sz.Height + 8);
        using var b = new SolidBrush(Color.FromArgb(Math.Min(230, (int)col.A), 14, 14, 14));
        using var p = new Pen(col, 1.4f);
        g.FillRectangle(b, r);
        g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        TextRenderer.DrawText(g, text, f, new Point((int)r.X + 8, (int)r.Y + 4), col);
    }

    /// An octopus: round head, two eyes, eight wiggling tentacles. `up` = looking up (thinking).
    static void DrawOctopus(Graphics g, PointF c, float r, Color col, float phase, bool up)
    {
        using var pen = new Pen(col, Math.Max(1.5f, r * 0.16f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        for (int i = 0; i < 8; i++)
        {
            float x0 = c.X - r * 0.85f + i * (r * 1.7f / 7);
            var pts = new PointF[6];
            for (int k = 0; k < 6; k++)
            {
                float t = k / 5f;
                float spread = (i - 3.5f) / 3.5f;
                pts[k] = new PointF(x0 + spread * r * 0.6f * t + (float)Math.Sin(phase + i * 0.9f + t * 3) * r * 0.18f * t,
                                    c.Y + r * 0.55f + t * r * 1.05f);
            }
            g.DrawCurve(pen, pts);
        }
        using var head = new SolidBrush(col);
        g.FillEllipse(head, c.X - r, c.Y - r * 1.05f, r * 2, r * 1.8f);
        using var eye = new SolidBrush(Color.FromArgb(10, 10, 10));
        float ey = c.Y - r * (up ? 0.35f : 0.05f), es = r * 0.36f;
        g.FillEllipse(eye, c.X - r * 0.52f, ey, es, es * (up ? 0.8f : 1.1f));
        g.FillEllipse(eye, c.X + r * 0.16f, ey, es, es * (up ? 0.8f : 1.1f));
    }
}
