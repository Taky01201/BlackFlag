// BlackFlag main window. Two rooms, switched in the top bar:
//   ACADEMY = chapters and missions (AcademyView), LAB = the docking workspace where you take files apart
//   (DockPanelSuite: drag panels by their tab to dock / split / float). Panels unlock as you solve missions.
// Starts locked (passphrase), then the skull laughs while it loads.
using WeifenLuo.WinFormsUI.Docking;

namespace BlackFlag;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        T.InitScale();
        Store.Load();
        Academy.Load();
        Application.Run(new MainForm(args.FirstOrDefault(File.Exists)));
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
    readonly AcademyView academy = new();
    readonly Panel top = new() { Dock = DockStyle.Top, BackColor = T.Bar };
    readonly FlowLayoutPanel tabs = new() { Dock = DockStyle.Fill, WrapContents = false, BackColor = T.Bar, AutoScroll = false };
    readonly FlowLayoutPanel right = new() { Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = T.Bar, AutoSize = true };
    readonly Button academyBtn = T.B("ACADEMY"), labBtn = T.B("LAB");
    readonly Button open = T.B("+ OPEN FILE"), add = T.B("+ PANEL ▾", true), layout = T.B("LAYOUT ▾"), tourBtn = T.B("📖 TOUR");
    Button? lockBtn;
    readonly Label rank = T.L("", 11, T.Sub);
    readonly Label clock = T.L("", 11, T.Label);
    readonly LockView lockView = new();
    readonly UnlockView unlockView = new() { Visible = false };
    readonly Dictionary<string, BfPanel> panels = new();
    readonly List<Case> cases = new();
    readonly HashSet<string> unlocked = new();
    Case? current;
    bool inLab;
    readonly string? startFile;
    TourOverlay? tour;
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
        foreach (var p in new BfPanel[] { new MissionPanel(), new OverviewPanel(), new EntropyPanel(), new StringsPanel(), new ImportsPanel(),
                     new TransformPanel(), new CodePanel(), new AssemblyPanel(), new HexPanel(), new LearnPanel(), new NotesPanel() })
            panels[p.Id] = p;
        foreach (var id in panels.Keys.Where(Academy.ToolUnlocked)) unlocked.Add(id);

        BuildTopBar();
        Controls.Add(dock);
        Controls.Add(academy);
        Controls.Add(top);
        Controls.Add(unlockView);
        Controls.Add(lockView);
        lockView.BringToFront();
        top.Visible = false;   // nothing shows while locked

        Bus.Open += p => BeginInvoke(() => Open(p));
        lockView.Unlocked += StartUnlock;
        unlockView.Finished += () => { unlockView.Visible = false; top.Visible = true; Bus.Learn(Explain.Welcome); };
        academy.Start += StartMission;
        MissionPanel.GoNext += StartMission;
        MissionPanel.Restart += m => { Reopen(Academy.TargetPath(m)); };
        MissionPanel.TourRequested += m => { ShowLab(); (tour ??= new TourOverlay(this, Locate)).Start(m.Tour); };
        Academy.Changed += () => BeginInvoke(OnProgress);
        foreach (var c in new Control[] { this, dock })
        {
            c.DragEnter += (_, e) => { if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
            c.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) { ShowLab(); foreach (var f in files) Open(f); } };
        }
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) => clock.Text = DateTime.Now.ToString("HH:mm");
        t.Start();
        clock.Text = DateTime.Now.ToString("HH:mm");
        UpdateRank();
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
        foreach (var b in new[] { academyBtn, labBtn }) { b.Margin = new Padding(0, T.Sc(-1), T.Sc(4), 0); left.Controls.Add(b); }
        academyBtn.Click += (_, _) => ShowAcademy();
        labBtn.Click += (_, _) => ShowLab();
        tabs.Padding = new Padding(T.Sc(12), T.Sc(6), 0, 0);
        right.Padding = new Padding(0, T.Sc(7), T.Sc(10), 0);

        lockBtn = T.B("🔒 LOCK");
        lockBtn.Click += (_, _) => LockNow();
        tourBtn.Click += (_, _) => { ShowLab(); (tour ??= new TourOverlay(this, Locate)).Start(AppTour.Steps, "BLACKFLAG TOUR"); };
        layout.Click += (_, _) => { BuildLayoutMenu(); layoutMenu.Show(layout, new Point(0, layout.Height)); };
        add.Click += (_, _) => { BuildPanelMenu(); panelMenu.Show(add, new Point(0, add.Height)); };
        open.Click += (_, _) => PickFile();
        clock.Margin = new Padding(T.Sc(6), T.Sc(8), 0, 0);
        rank.Margin = new Padding(T.Sc(10), T.Sc(8), T.Sc(6), 0);
        foreach (var b in new Control[] { clock, lockBtn, rank, tourBtn, layout, add, open }) { b.Margin = new Padding(T.Sc(6), b.Margin.Top, b.Margin.Right, 0); right.Controls.Add(b); }
        top.Controls.Add(tabs);
        top.Controls.Add(right);
        top.Controls.Add(left);
    }

    static void Mark(Button b, bool on)
    {
        b.BackColor = on ? T.Hi : T.Panel;
        b.ForeColor = on ? T.OnHi : T.Hi;
        b.Font = T.F(12, on ? FontStyle.Bold : FontStyle.Regular);
        b.FlatAppearance.BorderColor = on ? T.Hi : T.Line;
    }

    void ShowAcademy()
    {
        inLab = false;
        academy.Rebuild();
        academy.Visible = true;
        academy.BringToFront();
        foreach (var c in new Control[] { tabs, open, add, layout }) c.Visible = false;
        Mark(academyBtn, true);
        Mark(labBtn, false);
        Text = "BlackFlag · Academy";
    }

    void ShowLab()
    {
        inLab = true;
        academy.Visible = false;
        foreach (var c in new Control[] { tabs, open, add, layout }) c.Visible = true;
        Mark(academyBtn, false);
        Mark(labBtn, true);
        Text = current == null ? "BlackFlag · Lab" : $"BlackFlag · {current.Name}";
    }

    void UpdateRank() => rank.Text = $"{Academy.Rank} · {Academy.Total} pts";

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
            await Task.Delay(300);
            Log($"academy: {Academy.All.Count(Academy.Solved)}/{Academy.All.Length} missions · rank {Academy.Rank}");
            await Task.Delay(300);
            Log(GhidraJob.Available ? "ghidra + java found ........... OK" : "ghidra not found (tools folder) · code panel limited");
            await Task.Delay(300);
            BeginInvoke(() =>
            {
                RestoreLayout();
                unlockView.Log("restoring the lab ............ OK");
                if (startFile != null && cases.Count == 0) { ShowLab(); Open(startFile); }
                else
                {
                    foreach (var p in panels.Values) p.ShowCase(current);
                    if (inLab) ShowLab(); else ShowAcademy();
                }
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
        tour?.Hide();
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
        tour?.Close();
        base.OnFormClosing(e);
    }

    // MARK: missions

    /// Where a tour target is on screen ("strings" or "mission.run"), after bringing that panel to the front.
    Rectangle? Locate(string target)
    {
        foreach (var t in target.Split('|')) if (LocateOne(t) is { } r) return r;
        return null;
    }

    Rectangle? LocateOne(string target)
    {
        if (target.StartsWith("bar."))
        {
            Control? bc = target[4..] switch
            {
                "academy" => academyBtn, "lab" => labBtn, "open" => open, "panel" => add, "layout" => layout, "rank" => rank, "lock" => lockBtn,
                "tabs" => tabs.Controls.Count > 0 ? tabs : null, _ => null,
            };
            return bc is { Visible: true } ? bc.RectangleToScreen(bc.ClientRectangle) : null;
        }
        var parts = target.Split('.', 2);
        if (!panels.TryGetValue(parts[0], out var p) || !Academy.ToolUnlocked(parts[0])) return null;
        if (p.DockPanel == null) p.Show(dock, DockState.Document); else if (p.IsHidden || !p.Visible) p.Show();
        p.Activate();
        Control c = p;
        if (parts.Length > 1 && p.Part(parts[1]) is { } part && part.Visible)
        {
            for (var up = part.Parent; up != null; up = up.Parent)
                if (up is ScrollableControl { AutoScroll: true } sc) { sc.ScrollControlIntoView(part); break; }
            c = part;
        }
        var r = c.RectangleToScreen(c.ClientRectangle);
        return r.Width > 0 && r.Height > 0 ? r : null;
    }

    void StartMission(Mission m)
    {
        bool firstTime = Academy.State(m) == null;
        string path;
        try { path = Academy.Prepare(m); }
        catch (Exception ex) { MessageBox.Show("Couldn't prepare the mission: " + ex.Message, "BlackFlag"); return; }
        MissionPanel.Set(m);
        ShowLab();
        if (panels["mission"].DockPanel == null) panels["mission"].Show(dock, DockState.DockRight); else panels["mission"].Show();
        Reopen(path);
        panels["mission"].Activate();
        if (firstTime) BeginInvoke(() => (tour ??= new TourOverlay(this, Locate)).Start(m.Tour));   // first visit: the tour starts by itself
        Bus.Learn(new Topic($"MISSION {m.Id} · {m.Title}", m.Story + "\n\n" + m.Goal +
            "\n\nThe target is open in the Lab. 📖 TUTORIAL (Mission panel) walks you through the tools, for free." +
            (m.Tools.Length > 0 ? "\n\nNEW TOOL: " + string.Join(", ", m.Tools.Select(t => Academy.ToolNames[t])) + "." : "")));
    }

    /// Opens a file fresh (the target was rewritten with new secrets).
    void Reopen(string path)
    {
        var old = cases.FirstOrDefault(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
        if (old != null) cases.Remove(old);
        if (current == old) current = null;
        Open(path);
    }

    void OnProgress()
    {
        UpdateRank();
        foreach (var id in panels.Keys.Where(id => !unlocked.Contains(id) && Academy.ToolUnlocked(id)).ToList())
        {
            unlocked.Add(id);
            var anchor = panels["learn"].DockPanel != null ? panels["learn"] : null;
            if (anchor?.Pane != null) panels[id].Show(anchor.Pane, null); else panels[id].Show(dock, DockState.Document);
            panels[id].ShowCase(current);
        }
        if (!inLab) academy.Rebuild();
    }

    // MARK: cases

    void PickFile()
    {
        using var dlg = new OpenFileDialog { Title = "Open a file to investigate (BlackFlag only reads it)", Filter = "Any file|*.*" };
        if (dlg.ShowDialog(this) == DialogResult.OK) { ShowLab(); Open(dlg.FileName); }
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
            if (!path.StartsWith(Academy.WorkDir, StringComparison.OrdinalIgnoreCase)) Store.AddRecent(path);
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
        if (inLab) Text = c == null ? "BlackFlag · Lab" : $"BlackFlag · {c.Name}";
        if (c != null) Bus.Learn(new Topic("CASE: " + c.Name, c.Verdict + "\n\n" + c.VerdictMore));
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
                BackColor = sel ? T.Select : T.Bar, ForeColor = sel ? T.Hi : T.Text, Margin = new Padding(0, 0, T.Sc(2), 0), Cursor = Cursors.Hand,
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
            if (!Academy.ToolUnlocked(p.Id))
            {
                panelMenu.Items.Add(new ToolStripMenuItem($"🔒 {p.Text} · unlocks in {Academy.WhereUnlocks(p.Id)}") { ForeColor = T.Dim, Font = T.F(12), Enabled = false });
                continue;
            }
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
        Item("Default", ApplyDefault);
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
        layoutMenu.Items.Add(new ToolStripSeparator());
        Item((Store.Config.AllTools ? "☑" : "☐") + " Every tool open (skip the Academy ladder)", () =>
        {
            Store.Config.AllTools = !Store.Config.AllTools;
            Store.Save();
            if (!Store.Config.AllTools) { unlocked.Clear(); foreach (var id in panels.Keys.Where(Academy.ToolUnlocked)) unlocked.Add(id); ApplyDefault(); }
            else Academy.Touch();
        });
    }

    void DetachAll()
    {
        foreach (var p in panels.Values) p.DockPanel = null;
        foreach (var c in dock.Contents.ToArray()) if (c is DockContent dc) dc.Close();
    }

    /// Left: what the file is. Middle: the bytes / code. Right: the mission + LEARN.
    void ApplyDefault()
    {
        DetachAll();
        bool On(string id) => Academy.ToolUnlocked(id);
        var p = panels;
        dock.DockLeftPortion = 0.26;
        dock.DockRightPortion = 0.3;
        p["hex"].Show(dock, DockState.Document);
        foreach (var id in new[] { "code", "asm" }) if (On(id)) p[id].Show(dock, DockState.Document);
        p["overview"].Show(dock, DockState.DockLeft);
        DockPane? clues = null;
        foreach (var id in new[] { "strings", "imports", "entropy" })
        {
            if (!On(id)) continue;
            if (clues == null) { p[id].Show(p["overview"].Pane, DockAlignment.Bottom, 0.55); clues = p[id].Pane; }
            else p[id].Show(clues, null);
        }
        p["mission"].Show(dock, DockState.DockRight);
        p["learn"].Show(p["mission"].Pane, DockAlignment.Bottom, 0.45);
        foreach (var id in new[] { "transform", "notes" }) if (On(id)) p[id].Show(p["learn"].Pane, null);
        p["learn"].Activate();
        if (On("strings")) p["strings"].Activate();
        p["hex"].Activate();
        p["mission"].Activate();
        Store.Config.Layout = "Default";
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
            dock.LoadFromXml(file, s => panels.TryGetValue(s, out var p) && Academy.ToolUnlocked(s) ? p : null);
            // panels that no longer exist or are still locked come back as empty placeholders: close them
            foreach (var c in dock.Contents.ToArray()) if (c is DockContent dc && dc is not BfPanel) dc.Close();
            if (panels["mission"].DockPanel == null) panels["mission"].Show(dock, DockState.DockRight);
        }
        catch { ApplyDefault(); }
    }

    void RestoreLayout()
    {
        if (dock.Contents.Count > 0) return;   // already set up (locked and unlocked again)
        var last = Path.Combine(Store.Layouts, "_last.xml");
        if (File.Exists(last)) LoadLayoutFile(last); else ApplyDefault();
        if (!dock.Contents.OfType<BfPanel>().Any(p => p.Id == "hex")) ApplyDefault();   // an old or broken layout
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
