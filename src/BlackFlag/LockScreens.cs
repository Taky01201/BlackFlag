// The lock screen (set / enter the passphrase) and the unlock screen: the skull laughs in 4 choppy steps
// (closed, little, medium, max, and back) while bobbing up and down, with a loading bar and log lines.
namespace BlackFlag;

sealed class LockView : SkullPanel
{
    readonly Label title = T.L("", 30, T.Hi);
    readonly TextBox pass = T.Box(18, password: true);
    readonly TextBox confirm = T.Box(18, password: true);
    readonly Button go = T.B("UNLOCK ▶", true, 14);
    readonly Label msg = T.L("", 12, T.Label);
    readonly Label brand = T.L("BLACKFLAG", 22, T.Hi);
    readonly PictureBox icon = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
    readonly System.Windows.Forms.Timer blink = new() { Interval = 530 };
    bool cursor = true;
    bool setting;
    public event Action? Unlocked;

    public LockView()
    {
        Alpha = 0.22f;
        Dock = DockStyle.Fill;
        icon.Image = T.Res("icon96.png");
        icon.Size = new Size(T.Sc(34), T.Sc(34));
        icon.Location = new Point(T.Sc(18), T.Sc(14));
        brand.Location = new Point(T.Sc(58), T.Sc(16));
        confirm.PlaceholderText = "type it again";
        pass.PlaceholderText = "passphrase";
        Controls.AddRange(new Control[] { icon, brand, title, pass, confirm, go, msg });
        go.Click += (_, _) => Submit();
        pass.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (setting) confirm.Focus(); else Submit(); } };
        confirm.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Submit(); } };
        blink.Tick += (_, _) => { cursor = !cursor; UpdateTitle(); };
        blink.Start();
        Reset();
        HandleCreated += (_, _) => BeginInvoke(() => pass.Focus());
    }

    public void Reset()
    {
        setting = !Store.HasPassword;
        pass.Clear();
        confirm.Clear();
        confirm.Visible = setting;
        go.Text = setting ? "SET ▶" : "UNLOCK ▶";
        msg.Text = setting
            ? "First start: choose a passphrase. It locks BlackFlag and encrypts your case notes.\nIt is never stored, only a fingerprint of it. Forget it = notes are gone."
            : "Enter = unlock · 5 wrong tries = wait 1 minute";
        msg.ForeColor = T.Label;
        UpdateTitle();
        Relayout();
        if (IsHandleCreated) BeginInvoke(() => pass.Focus());
    }

    void UpdateTitle() => title.Text = (setting ? "SET A PASSPHRASE" : "ENTER PASSPHRASE") + (cursor ? "_" : " ");

    void Submit()
    {
        if (setting)
        {
            if (pass.Text.Length < 4) { Error("At least 4 characters."); return; }
            if (pass.Text != confirm.Text) { Error("The two don't match."); return; }
            Store.SetPassword(pass.Text);
            Unlocked?.Invoke();
            return;
        }
        var err = Store.TryUnlock(pass.Text);
        if (err != null) { Error(err); pass.SelectAll(); return; }
        Unlocked?.Invoke();
    }

    void Error(string s) { msg.Text = s; msg.ForeColor = T.Warn; }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

    void Relayout()
    {
        if (title == null) return;
        int w = T.Sc(460), x = (Width - w) / 2;
        int y = Math.Max(T.Sc(120), Height * 64 / 100);
        title.Location = new Point((Width - title.PreferredWidth) / 2, y);
        y = title.Bottom + T.Sc(12);
        pass.SetBounds(x, y, w - T.Sc(150), T.Sc(40));
        go.SetBounds(x + w - T.Sc(140), y, T.Sc(140), pass.Height + 2);
        go.AutoSize = false;
        y = pass.Bottom + T.Sc(8);
        confirm.SetBounds(x, y, w - T.Sc(150), T.Sc(40));
        if (setting) y = confirm.Bottom + T.Sc(8);
        msg.MaximumSize = new Size(w, 0);
        msg.Location = new Point(x, y);
    }
}

sealed class UnlockView : Control
{
    readonly Image[] frames = Enumerable.Range(0, 4).Select(i => T.Res($"bf_mouth{i}.png")).ToArray();
    static readonly int[] Seq = { 0, 1, 2, 3, 2, 1 };
    static readonly int[] Bob = { 0, -4, -8, -12, -8, -4 };
    readonly System.Windows.Forms.Timer tick = new() { Interval = 130 };
    int step;
    double progress;
    DateTime start;
    readonly List<string> lines = new();
    Func<bool>? ready;
    public event Action? Finished;

    public UnlockView()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        BackColor = T.Bg;
        tick.Tick += (_, _) => Tick();
    }

    /// Plays at least 2 s, and until `isReady` says the work is done.
    public void Play(Func<bool> isReady)
    {
        ready = isReady;
        lines.Clear();
        progress = 0;
        step = 0;
        start = DateTime.Now;
        tick.Start();
    }

    public void Log(string s) { lines.Add(s); if (lines.Count > 4) lines.RemoveAt(0); Invalidate(); }

    void Tick()
    {
        step++;
        double t = (DateTime.Now - start).TotalSeconds;
        bool done = ready?.Invoke() ?? true;
        progress = Math.Min(done ? 1.0 : 0.9, t / 2.0);
        Invalidate();
        if (done && t >= 2.0 && progress >= 1.0)
        {
            tick.Stop();
            Finished?.Invoke();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(T.Bg);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        int size = Math.Min(Height * 62 / 100, T.Sc(520));
        int i = step % Seq.Length;
        int x = (Width - size) / 2, y = Height * 5 / 100 + T.Sc(Bob[i]) + T.Sc(12);
        var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.85f };
        using (var ia = new System.Drawing.Imaging.ImageAttributes())
        {
            ia.SetColorMatrix(cm);
            var img = frames[Seq[i]];
            g.DrawImage(img, new Rectangle(x, y, size, size), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        }
        int w = T.Sc(560), bx = (Width - w) / 2, by = Height * 5 / 100 + size + T.Sc(40);
        using var big = T.F(40);
        string granted = "ACCESS GRANTED";
        var sz = TextRenderer.MeasureText(granted, big);
        if (step % 12 < 6) TextRenderer.DrawText(g, granted, big, new Point((Width - sz.Width) / 2 + T.Sc(2), by), Color.FromArgb(90, 90, 90));
        TextRenderer.DrawText(g, granted, big, new Point((Width - sz.Width) / 2, by), T.Hi);
        by += sz.Height + T.Sc(8);
        using (var p = new Pen(Color.FromArgb(158, 158, 158))) g.DrawRectangle(p, bx, by, w, T.Sc(18));
        int fill = (int)((w - 4) * progress);
        using (var b = new SolidBrush(T.Hi))
            for (int k = 0; k < fill; k += T.Sc(12)) g.FillRectangle(b, bx + 2 + k, by + 2, Math.Min(T.Sc(10), fill - k), T.Sc(18) - 3);
        by += T.Sc(28);
        using var small = T.F(11);
        foreach (var l in lines) { TextRenderer.DrawText(g, "> " + l, small, new Point(bx, by), T.Label); by += T.Sc(18); }
        using var scan = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
        for (int yy = 2; yy < Height; yy += 3) g.FillRectangle(scan, 0, yy, Width, 1);
    }
}
