// BlackFlag main window: top bar (case tabs, + OPEN FILE, + PANEL, LAYOUT, lock, clock) over a docking workspace
// (DockPanelSuite: drag panels by their tab to dock / split / float, drag the edges to resize). Starts locked.
using WeifenLuo.WinFormsUI.Docking;

namespace BlackFlag;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // Claude Code calls "BlackFlag.exe --hook-guard" before each command of a session started from BlackFlag
        if (args.Length > 0 && args[0] == "--hook-guard") { Store.Load(); return Live.HookGuard(); }
        ApplicationConfiguration.Initialize();
        T.InitScale();
        Store.Load();
        Application.Run(new MainForm(args.FirstOrDefault(File.Exists)));
        return 0;
    }
}

sealed class DarkColors : ProfessionalColorTable
{
    public override Color MenuItemSelected => T.Select;
    public override Color MenuItemBorder => T.Line;
    public override Color MenuBorder => T.Hi;
    public override Color ToolStripDropDownBackground => Color.FromArgb(12, 12, 12);
    public override Color ImageMarginGradientBegin => Color.FromArgb(12, 12, 12);
    public override Color ImageMarginGradientMiddle => Color.FromArgb(12, 12, 12);
    public override Color ImageMarginGradientEnd => Color.FromArgb(12, 12, 12);
    public override Color SeparatorDark => T.Line;
    public override Color CheckBackground => T.Select;
    public override Color CheckSelectedBackground => T.Select;
}

sealed class MainForm : Form
{
    readonly DockPanel dock = new() { Dock = DockStyle.Fill, DocumentStyle = DocumentStyle.DockingWindow };
    readonly Panel top = new() { Dock = DockStyle.Top, BackColor = T.Bar };
    readonly FlowLayoutPanel tabs = new() { Dock = DockStyle.Fill, WrapContents = false, BackColor = T.Bar, AutoScroll = false };
    readonly FlowLayoutPanel right = new() { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = T.Bar, AutoSize = true };
    readonly Label clock = T.L("", 11, T.Label);
    readonly LockView lockView = new();
    readonly UnlockView unlockView = new() { Visible = false };
    readonly Dictionary<string, BfPanel> panels = new();
    readonly List<Case> cases = new();
    Case? current;
    readonly string? startFile;
    readonly ContextMenuStrip panelMenu = new() { Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };
    readonly ContextMenuStrip layoutMenu = new() { Renderer = new ToolStripProfessionalRenderer(new DarkColors()) };

    public MainForm(string? file)
    {
        startFile = file;
        Text = "BlackFlag";
        Icon = new Icon(typeof(T).Assembly.GetManifestResourceStream("BlackFlag.ico")!);
        BackColor = T.Bg;
        ClientSize = new Size(T.Sc(1280), T.Sc(780));
        MinimumSize = new Size(T.Sc(900), T.Sc(560));
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        KeyPreview = true;
        AllowDrop = true;

        dock.Theme = new VS2015DarkTheme();
        dock.BackColor = T.Bg;
        dock.AllowDrop = true;
        foreach (var p in new BfPanel[] { new OverviewPanel(), new EntropyPanel(), new StringsPanel(), new ImportsPanel(), new CodePanel(),
                     new AssemblyPanel(), new HexPanel(), new LearnPanel(), new NotesPanel(), new TerminalPanel(), new MapPanel(), new StepsPanel() })
            panels[p.Id] = p;

        BuildTopBar();
        Controls.Add(dock);
        Controls.Add(top);
        Controls.Add(unlockView);
        Controls.Add(lockView);
        lockView.BringToFront();
        top.Visible = false;   // nothing of the workspace shows while locked

        Bus.Open += p => BeginInvoke(() => Open(p));
        lockView.Unlocked += StartUnlock;
        unlockView.Finished += () => { unlockView.Visible = false; top.Visible = true; Bus.Learn(Explain.Welcome); };
        DragEnter += (_, e) => { if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) foreach (var f in files) Open(f); };
        dock.DragEnter += (_, e) => { if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
        dock.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) foreach (var f in files) Open(f); };
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) => clock.Text = DateTime.Now.ToString("HH:mm");
        t.Start();
        clock.Text = DateTime.Now.ToString("HH:mm");
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); T.DarkTitleBar(Handle); }

    void BuildTopBar()
    {
        top.Height = T.Sc(48);
        top.Paint += (_, e) => { using var p = new Pen(T.Line); e.Graphics.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1); };
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = T.Bar, Padding = new Padding(T.Sc(10), T.Sc(8), 0, 0) };
        var icon = new PictureBox { Image = T.Res("icon96.png"), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(T.Sc(30), T.Sc(30)), Margin = new Padding(0, 0, T.Sc(8), 0) };
        var name = T.L("BLACKFLAG█", 20, T.Hi);
        name.Margin = new Padding(0, T.Sc(2), T.Sc(16), 0);
        left.Controls.Add(icon);
        left.Controls.Add(name);
        tabs.Padding = new Padding(0, T.Sc(6), 0, 0);
        right.Padding = new Padding(0, T.Sc(7), T.Sc(10), 0);

        var lockBtn = T.B("🔒 LOCK");
        lockBtn.Click += (_, _) => LockNow();
        var layout = T.B("LAYOUT ▾");
        layout.Click += (_, _) => { BuildLayoutMenu(); layoutMenu.Show(layout, new Point(0, layout.Height)); };
        var add = T.B("+ PANEL ▾", true);
        add.Click += (_, _) => { BuildPanelMenu(); panelMenu.Show(add, new Point(0, add.Height)); };
        var open = T.B("+ OPEN FILE");
        open.Click += (_, _) => PickFile();
        clock.Margin = new Padding(T.Sc(6), T.Sc(8), 0, 0);
        foreach (var b in new Control[] { clock, lockBtn, layout, add, open }) { b.Margin = new Padding(T.Sc(6), 0, 0, 0); right.Controls.Add(b); }
        top.Controls.Add(tabs);
        top.Controls.Add(right);
        top.Controls.Add(left);
    }

    // MARK: lock / unlock

    void StartUnlock()
    {
        lockView.Visible = false;
        unlockView.Visible = true;
        unlockView.BringToFront();
        bool done = false;
        unlockView.Play(() => done);
        Task.Run(async () =>
        {
            void Log(string s) => BeginInvoke(() => unlockView.Log(s));
            Log("decrypting case notes ........ OK");
            await Task.Delay(350);
            Log(GhidraJob.Available ? "ghidra + java found ........... OK" : "ghidra not found (tools folder) · code panel limited");
            await Task.Delay(350);
            BeginInvoke(() =>
            {
                RestoreLayout();
                unlockView.Log("restoring workspace layout ... OK");
                if (startFile != null && cases.Count == 0) Open(startFile);
                else foreach (var p in panels.Values) p.ShowCase(current);
                done = true;
            });
        });
    }

    void LockNow()
    {
        ((NotesPanel)panels["notes"]).Flush();
        SaveLayout("_last");
        Store.Lock();
        panels["notes"].ShowCase(null);
        lockView.Reset();
        top.Visible = false;
        lockView.Visible = true;
        lockView.BringToFront();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.L && !lockView.Visible) { LockNow(); e.Handled = true; }
        if (e.Control && e.KeyCode == Keys.O && !lockView.Visible) { PickFile(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!lockView.Visible && !unlockView.Visible) { ((NotesPanel)panels["notes"]).Flush(); SaveLayout("_last"); }
        GhidraJob.KillAll();
        ((TerminalPanel)panels["terminal"]).StopClaude();
        base.OnFormClosing(e);
    }

    // MARK: cases

    void PickFile()
    {
        using var dlg = new OpenFileDialog { Title = "Open a file to investigate (BlackFlag only reads it)", Filter = "Any file|*.*" };
        if (dlg.ShowDialog(this) == DialogResult.OK) Open(dlg.FileName);
    }

    void Open(string path)
    {
        if (lockView.Visible) return;
        var existing = cases.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { Select(existing); return; }
        try
        {
            Cursor = Cursors.WaitCursor;
            var fi = new FileInfo(path);
            if (fi.Length > 300_000_000) { MessageBox.Show("Files over 300 MB aren't supported yet.", "BlackFlag"); return; }
            var c = new Case(path);
            cases.Add(c);
            Store.AddRecent(path);
            Select(c);
        }
        catch (Exception ex) { MessageBox.Show("Couldn't open it: " + ex.Message, "BlackFlag"); }
        finally { Cursor = Cursors.Default; }
    }

    void Select(Case? c)
    {
        ((NotesPanel)panels["notes"]).Flush();
        current = c;
        foreach (var p in panels.Values) p.ShowCase(c);
        RebuildTabs();
        Text = c == null ? "BlackFlag" : $"BlackFlag · {c.Name}";
        if (c != null) Bus.Learn(new Topic("CASE: " + c.Name, c.Verdict + "\n\n" + c.VerdictMore + "\n\nNext: look at STRINGS and IMPORTS for clues, then CODE."));
    }

    void RebuildTabs()
    {
        tabs.SuspendLayout();
        tabs.Controls.Clear();
        foreach (var c in cases)
        {
            bool sel = c == current;
            var tab = new Button
            {
                Text = c.Name + "  ✕", FlatStyle = FlatStyle.Flat, AutoSize = true, Font = T.F(12, sel ? FontStyle.Bold : FontStyle.Regular),
                BackColor = sel ? T.Hi : T.Bar, ForeColor = sel ? T.OnHi : T.Text, Margin = new Padding(0, 0, T.Sc(2), 0), Cursor = Cursors.Hand,
            };
            tab.FlatAppearance.BorderColor = sel ? T.Hi : T.Line2;
            var cs = c;
            tab.MouseUp += (_, e) =>
            {
                bool onX = e.X > tab.Width - T.Sc(26);
                if (e.Button == MouseButtons.Middle || onX) Close(cs); else Select(cs);
            };
            tabs.Controls.Add(tab);
        }
        tabs.ResumeLayout();
    }

    void Close(Case c)
    {
        int i = cases.IndexOf(c);
        cases.Remove(c);
        if (current == c) Select(cases.Count > 0 ? cases[Math.Max(0, i - 1)] : null); else RebuildTabs();
    }

    // MARK: panels and layouts

    void BuildPanelMenu()
    {
        panelMenu.Items.Clear();
        panelMenu.Items.Add(new ToolStripLabel("ADD A PANEL") { ForeColor = T.Label, Font = T.F(10) });
        foreach (var p in panels.Values)
        {
            bool shown = p.DockPanel != null && !p.IsHidden;
            var it = new ToolStripMenuItem((shown ? "✓ " : "+ ") + p.Text) { ForeColor = shown ? T.Sub : T.Hi, Font = T.F(12) };
            var panel = p;
            it.Click += (_, _) =>
            {
                if (panel.DockPanel == null) panel.Show(dock, DockState.Document);
                else panel.Show();
                panel.Activate();
            };
            panelMenu.Items.Add(it);
        }
    }

    void BuildLayoutMenu()
    {
        layoutMenu.Items.Clear();
        void Item(string text, Action a) { var it = new ToolStripMenuItem(text) { ForeColor = T.Hi, Font = T.F(12) }; it.Click += (_, _) => a(); layoutMenu.Items.Add(it); }
        layoutMenu.Items.Add(new ToolStripLabel("LAYOUTS") { ForeColor = T.Label, Font = T.F(10) });
        Item("Study (default)", () => ApplyBuiltIn("Study"));
        Item("Code focus", () => ApplyBuiltIn("Code"));
        Item("Firmware", () => ApplyBuiltIn("Firmware"));
        Item("Watch Claude (octopus map)", () => ApplyBuiltIn("Watch"));
        foreach (var f in Directory.GetFiles(Store.Layouts, "*.xml").Where(f => !Path.GetFileName(f).StartsWith("_")))
        {
            var name = Path.GetFileNameWithoutExtension(f);
            Item("★ " + name, () => LoadLayoutFile(f));
        }
        layoutMenu.Items.Add(new ToolStripSeparator());
        Item("Save layout as…", () =>
        {
            var name = Ask("Name for this layout:");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
            if (name.Length > 0) SaveLayout(name);
        });
    }

    void DetachAll()
    {
        foreach (var p in panels.Values) p.DockPanel = null;
    }

    void ApplyBuiltIn(string name)
    {
        DetachAll();
        var p = panels;
        switch (name)
        {
            case "Code":
                dock.DockLeftPortion = 0.22; dock.DockRightPortion = 0.28;
                p["code"].Show(dock, DockState.Document);
                p["strings"].Show(dock, DockState.DockLeft);
                p["imports"].Show(p["strings"].Pane, DockAlignment.Bottom, 0.5);
                p["asm"].Show(dock, DockState.DockRight);
                p["learn"].Show(p["asm"].Pane, DockAlignment.Bottom, 0.45);
                break;
            case "Watch":
                dock.DockLeftPortion = 0.34; dock.DockRightPortion = 0.26;
                p["map"].Show(dock, DockState.Document);
                p["terminal"].Show(dock, DockState.DockLeft);
                p["steps"].Show(dock, DockState.DockRight);
                p["learn"].Show(p["steps"].Pane, DockAlignment.Bottom, 0.5);
                break;
            case "Firmware":
                dock.DockLeftPortion = 0.25; dock.DockRightPortion = 0.3; dock.DockBottomPortion = 0.3;
                p["code"].Show(dock, DockState.Document);
                p["overview"].Show(dock, DockState.DockLeft);
                p["entropy"].Show(p["overview"].Pane, DockAlignment.Bottom, 0.4);
                p["hex"].Show(dock, DockState.DockRight);
                p["learn"].Show(p["hex"].Pane, DockAlignment.Bottom, 0.4);
                p["strings"].Show(dock, DockState.DockBottom);
                p["notes"].Show(p["strings"].Pane, null);
                break;
            default:   // Study
                dock.DockLeftPortion = 0.27; dock.DockRightPortion = 0.27;
                p["code"].Show(dock, DockState.Document);
                p["overview"].Show(dock, DockState.DockLeft);
                p["strings"].Show(p["overview"].Pane, DockAlignment.Bottom, 0.5);
                p["imports"].Show(p["strings"].Pane, null);
                p["entropy"].Show(p["overview"].Pane, null);
                p["learn"].Show(dock, DockState.DockRight);
                p["hex"].Show(p["learn"].Pane, DockAlignment.Bottom, 0.55);
                p["asm"].Show(p["hex"].Pane, null);
                p["notes"].Show(p["learn"].Pane, null);
                p["learn"].Activate();
                p["hex"].Activate();
                p["overview"].Activate();
                p["strings"].Activate();
                break;
        }
        Store.Config.Layout = name;
        Store.Save();
    }

    void SaveLayout(string name)
    {
        try { dock.SaveAsXml(Path.Combine(Store.Layouts, name + ".xml")); } catch { }
    }

    void LoadLayoutFile(string file)
    {
        try
        {
            DetachAll();
            dock.LoadFromXml(file, s => panels.GetValueOrDefault(s));
        }
        catch { ApplyBuiltIn("Study"); }
    }

    void RestoreLayout()
    {
        var last = Path.Combine(Store.Layouts, "_last.xml");
        if (dock.Contents.Count > 0) return;   // already set up (locked and unlocked again)
        if (File.Exists(last)) LoadLayoutFile(last); else ApplyBuiltIn(Store.Config.Layout);
        if (dock.Contents.Count == 0) ApplyBuiltIn("Study");   // a broken saved layout
    }

    string? Ask(string question)
    {
        using var f = new Form { Text = "BlackFlag", BackColor = T.Bg, ForeColor = T.Text, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(T.Sc(420), T.Sc(130)), MinimizeBox = false, MaximizeBox = false };
        var l = T.L(question, 13, T.Hi);
        l.Location = new Point(T.Sc(14), T.Sc(14));
        var box = T.Box(14);
        box.SetBounds(T.Sc(14), T.Sc(44), T.Sc(392), T.Sc(30));
        var ok = T.B("SAVE", true);
        ok.Location = new Point(T.Sc(320), T.Sc(84));
        ok.DialogResult = DialogResult.OK;
        f.AcceptButton = ok;
        f.Controls.AddRange(new Control[] { l, box, ok });
        f.HandleCreated += (_, _) => T.DarkTitleBar(f.Handle);
        return f.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }
}
