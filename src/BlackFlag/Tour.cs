// The guided tour: a see-through window laid over BlackFlag that draws a floating bubble with an arrow pointing at the
// real panel (or a part of it) it talks about, with BACK / NEXT. Only the bubble and the arrow take clicks: everywhere
// else you can keep using BlackFlag underneath. Esc or ✕ closes it.
namespace BlackFlag;

sealed class TourOverlay : Form
{
    static readonly Color Key = Color.FromArgb(1, 2, 3);   // painted with this = fully transparent and click-through
    readonly Form owner;
    readonly Func<string, Rectangle?> locate;               // target → screen rectangle (null = skip the step)
    readonly Button back = T.B("◀ BACK"), next = T.B("NEXT ▶", true), close = T.B("✕");
    TourStep[] steps = Array.Empty<TourStep>();
    string label = "TUTORIAL";
    int at;
    Rectangle target, bubble;
    readonly Font titleFont = T.F(15, FontStyle.Bold), bodyFont = T.F(13), smallFont = T.F(10);

    public TourOverlay(Form owner, Func<string, Rectangle?> locate)
    {
        this.owner = owner;
        this.locate = locate;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Key;
        TransparencyKey = Key;
        DoubleBuffered = true;
        KeyPreview = true;
        foreach (var b in new[] { back, next, close }) Controls.Add(b);
        back.Click += (_, _) => Go(-1);
        next.Click += (_, _) => { if (at >= steps.Length - 1) Hide(); else Go(+1); };
        close.Click += (_, _) => Hide();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Hide();
            if (e.KeyCode is Keys.Right or Keys.Enter) next.PerformClick();
            if (e.KeyCode == Keys.Left) Go(-1);
        };
        owner.Move += (_, _) => { if (Visible) Place(); };
        owner.Resize += (_, _) => { if (Visible) Place(); };
    }

    public void Start(TourStep[] tour, string label = "TUTORIAL")
    {
        steps = tour;
        this.label = label;
        at = 0;
        if (!Visible) Show(owner);
        Place();
        Go(0);
    }

    void Place()
    {
        Bounds = owner.RectangleToScreen(owner.ClientRectangle);
        if (steps.Length > 0) Layout1();
    }

    void Go(int dir)
    {
        int i = Math.Clamp(at + dir, 0, steps.Length - 1);
        // skip steps whose panel can't be shown (still locked)
        while (i >= 0 && i < steps.Length && locate(steps[i].Target) == null) i += dir == 0 ? 1 : dir;
        if (i < 0 || i >= steps.Length) { if (dir >= 0) Hide(); return; }
        at = i;
        // the panel may need a moment to come to the front and lay itself out
        BeginInvoke(() => { Layout1(); Activate(); });
    }

    void Layout1()
    {
        var r = locate(steps[at].Target);
        if (r == null) return;
        target = RectangleToClient(r.Value);
        target.Intersect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
        // bubble size from its text
        int w = Math.Min(T.Sc(440), ClientSize.Width - T.Sc(40));
        var step = steps[at];
        var tsz = TextRenderer.MeasureText(step.Title, titleFont, new Size(w - T.Sc(32), 0), TextFormatFlags.WordBreak);
        var bsz = TextRenderer.MeasureText(step.Body, bodyFont, new Size(w - T.Sc(32), 0), TextFormatFlags.WordBreak);
        int h = T.Sc(30) + tsz.Height + T.Sc(10) + bsz.Height + T.Sc(64);
        // put it where there is most room around the target
        int gap = T.Sc(70);
        var spots = new[]
        {
            new Rectangle(target.Right + gap, target.Top + target.Height / 2 - h / 2, w, h),
            new Rectangle(target.Left - gap - w, target.Top + target.Height / 2 - h / 2, w, h),
            new Rectangle(target.Left + target.Width / 2 - w / 2, target.Bottom + gap, w, h),
            new Rectangle(target.Left + target.Width / 2 - w / 2, target.Top - gap - h, w, h),
        };
        var area = new Rectangle(T.Sc(10), T.Sc(10), ClientSize.Width - T.Sc(20), ClientSize.Height - T.Sc(20));
        Rectangle Clamp(Rectangle b) => new(Math.Clamp(b.X, area.Left, Math.Max(area.Left, area.Right - b.Width)), Math.Clamp(b.Y, area.Top, Math.Max(area.Top, area.Bottom - b.Height)), b.Width, b.Height);
        bubble = spots.Select(Clamp).OrderBy(b => Overlap(b, target)).ThenBy(b => Dist(b, target)).First();
        // buttons at the bottom of the bubble
        int by = bubble.Bottom - T.Sc(46);
        back.Location = new Point(bubble.Left + T.Sc(16), by);
        next.Location = new Point(bubble.Right - T.Sc(16) - next.Width, by);
        close.Location = new Point(bubble.Right - T.Sc(10) - close.Width, bubble.Top + T.Sc(8));
        back.Enabled = at > 0;
        next.Text = at >= steps.Length - 1 ? "DONE ✓" : "NEXT ▶";
        next.Left = bubble.Right - T.Sc(16) - next.PreferredSize.Width;
        Invalidate();
    }

    static long Overlap(Rectangle a, Rectangle b) { var i = Rectangle.Intersect(a, b); return i.IsEmpty ? 0 : (long)i.Width * i.Height; }
    static double Dist(Rectangle a, Rectangle b)
    {
        double dx = (a.Left + a.Width / 2.0) - (b.Left + b.Width / 2.0), dy = (a.Top + a.Height / 2.0) - (b.Top + b.Height / 2.0);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (steps.Length == 0) return;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;   // no soft edges: they'd blend with the see-through colour
        // the target: an amber frame
        using (var pen = new Pen(T.Warn, T.Sc(3)))
            g.DrawRectangle(pen, Rectangle.Inflate(target, -T.Sc(2), -T.Sc(2)));
        // the arrow: from the bubble's edge to the target's edge
        var from = Edge(bubble, Center(target));
        var to = Edge(target, Center(bubble));
        using (var pen = new Pen(T.Warn, T.Sc(4)) { CustomEndCap = new System.Drawing.Drawing2D.AdjustableArrowCap(4, 4, true) })
            g.DrawLine(pen, from, to);
        // the bubble
        using (var b = new SolidBrush(Color.FromArgb(14, 14, 14))) g.FillRectangle(b, bubble);
        using (var pen = new Pen(T.Warn, T.Sc(2))) g.DrawRectangle(pen, bubble);
        var step = steps[at];
        int x = bubble.Left + T.Sc(16), y = bubble.Top + T.Sc(12), w = bubble.Width - T.Sc(32);
        TextRenderer.DrawText(g, $"{label} {at + 1}/{steps.Length}  ·  free", smallFont, new Point(x, y), T.Label);
        y += T.Sc(18);
        var tr = new Rectangle(x, y, w, 1000);
        var tsz = TextRenderer.MeasureText(step.Title, titleFont, new Size(w, 0), TextFormatFlags.WordBreak);
        TextRenderer.DrawText(g, step.Title, titleFont, tr, T.Warn, TextFormatFlags.WordBreak);
        y += tsz.Height + T.Sc(10);
        TextRenderer.DrawText(g, step.Body, bodyFont, new Rectangle(x, y, w, 1000), T.Hi, TextFormatFlags.WordBreak);
    }

    static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    /// Where the line from r's centre towards p leaves r.
    static Point Edge(Rectangle r, Point p)
    {
        var c = Center(r);
        double dx = p.X - c.X, dy = p.Y - c.Y;
        if (dx == 0 && dy == 0) return c;
        double sx = dx == 0 ? double.MaxValue : (r.Width / 2.0) / Math.Abs(dx);
        double sy = dy == 0 ? double.MaxValue : (r.Height / 2.0) / Math.Abs(dy);
        double s = Math.Min(sx, sy);
        return new Point((int)(c.X + dx * s), (int)(c.Y + dy * s));
    }

    protected override bool ShowWithoutActivation => false;
}
