// The dockable panels (drag them anywhere, split, resize, close, add back from + PANEL). Each one shows the active
// case and sends what you click to the Learn panel (Bus.Learn).
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;
using Iced.Intel;
using Label = System.Windows.Forms.Label;
using WeifenLuo.WinFormsUI.Docking;

namespace BlackFlag;

abstract class BfPanel : DockContent
{
    public abstract string Id { get; }
    protected Case? Case { get; private set; }

    protected BfPanel(string title)
    {
        Text = title;
        TabText = title;
        HideOnClose = true;
        BackColor = T.Bg;
        ForeColor = T.Text;
        Font = T.F(13);
        DockAreas = DockAreas.Document | DockAreas.DockLeft | DockAreas.DockRight | DockAreas.DockTop | DockAreas.DockBottom | DockAreas.Float;
    }

    protected override string GetPersistString() => Id;

    /// Named pieces of the panel the guided tour can point at ("search", "find"…).
    protected readonly Dictionary<string, Control> Parts = new();
    public Control? Part(string name) => Parts.GetValueOrDefault(name);

    public void ShowCase(Case? c)
    {
        Case = c;
        OnCase();
    }

    protected abstract void OnCase();

    protected static ListView List(params (string name, int width)[] cols)
    {
        var lv = new ListView
        {
            View = View.Details, FullRowSelect = true, BackColor = Color.FromArgb(12, 12, 12), ForeColor = T.Text, BorderStyle = BorderStyle.None,
            Font = T.F(12), HeaderStyle = ColumnHeaderStyle.Nonclickable, OwnerDraw = true, Dock = DockStyle.Fill, MultiSelect = false,
        };
        foreach (var (n, w) in cols) lv.Columns.Add(n, T.Sc(w));
        lv.DrawColumnHeader += (_, e) =>
        {
            using var b = new SolidBrush(T.Panel2);
            e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", T.F(10), e.Bounds, T.Label, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        lv.DrawItem += (_, e) => e.DrawDefault = false;
        lv.DrawSubItem += (_, e) =>
        {
            bool sel = e.Item?.Selected == true;
            using var b = new SolidBrush(sel ? T.Select : lv.BackColor);
            e.Graphics.FillRectangle(b, e.Bounds);
            var color = e.ColumnIndex == 0 ? T.Label : (e.SubItem?.ForeColor is { } fc && fc != lv.ForeColor ? fc : T.Hi);
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", lv.Font, e.Bounds, color, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        return lv;
    }

    protected static Panel Bar(int height = 44) => new() { Dock = DockStyle.Top, Height = T.Sc(height), BackColor = T.Panel2, Padding = new Padding(T.Sc(6)) };
}

// MARK: Learn

sealed class LearnPanel : BfPanel
{
    public override string Id => "learn";
    readonly Label title = T.L("", 22, T.Hi);
    readonly Label body = T.L("", 13, T.Text);
    readonly SkullPanel host = new() { Dock = DockStyle.Fill, Alpha = 0.06f, AutoScroll = true };

    public LearnPanel() : base("LEARN")
    {
        title.Location = new Point(T.Sc(14), T.Sc(12));
        body.Location = new Point(T.Sc(14), T.Sc(56));
        var tag = T.L("// LEARN", 10, T.Label);
        tag.Location = new Point(T.Sc(14), T.Sc(2));
        title.Top = T.Sc(20);
        body.Top = T.Sc(64);
        host.Controls.Add(tag);
        host.Controls.Add(title);
        host.Controls.Add(body);
        Controls.Add(host);
        Bus.Learned += Show;
        host.Resize += (_, _) => body.MaximumSize = new Size(Math.Max(100, host.ClientSize.Width - T.Sc(28)), 0);
        Show(Explain.Welcome);
    }

    void Show(Topic t)
    {
        title.Text = t.Title.ToUpperInvariant();
        title.MaximumSize = new Size(Math.Max(100, host.ClientSize.Width - T.Sc(28)), 0);
        body.Text = t.Body;
        body.Top = title.Bottom + T.Sc(10);
        body.MaximumSize = new Size(Math.Max(100, host.ClientSize.Width - T.Sc(28)), 0);
    }

    protected override void OnCase() { }
}

// MARK: Overview

sealed class OverviewPanel : BfPanel
{
    public override string Id => "overview";
    readonly SkullPanel host = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly ListView sections = List(("SECTION", 90), ("SIZE", 90), ("ENTROPY", 80), ("MEANING", 400));

    public OverviewPanel() : base("OVERVIEW")
    {
        Controls.Add(host);
        sections.Dock = DockStyle.None;
        sections.SelectedIndexChanged += (_, _) =>
        {
            if (sections.SelectedItems.Count == 0 || Case == null) return;
            var s = Case.Sections[sections.SelectedIndices[0]];
            Bus.Learn("SECTION " + s.Name, $"{s.Meaning}.\n\nIn the file at 0x{s.Offset:X}, {s.Size:N0} bytes, entropy {s.Entropy:0.0} of 8.\n\nA program is split into sections: code, data, resources. Each has a name, a place in the file and a place in memory.");
            Bus.GotoOffset(s.Offset);
        };
    }

    protected override void OnCase()
    {
        host.Controls.Clear();
        var c = Case;
        int x = T.Sc(14), y = T.Sc(10), w = Math.Max(T.Sc(300), host.ClientSize.Width - T.Sc(28));
        Label Add(Label l) { l.Location = new Point(x, y); l.MaximumSize = new Size(w, 0); host.Controls.Add(l); y = l.Bottom + T.Sc(6); return l; }
        if (c == null) { Add(T.L("Open a file: + OPEN FILE (top bar), or drag one onto the window.", 14, T.Sub)); return; }
        Add(T.L("// STEP 01 · IDENTIFY", 10, T.Label));
        Add(T.L(c.Name, 22, T.Hi));
        Add(T.L($"{c.Bytes.Length:N0} bytes · sha256 {c.Sha256[..12]}…", 11, T.Sub));
        y += T.Sc(6);
        Add(T.L("VERDICT", 10, T.Label));
        Add(T.L(c.Verdict, 15, T.Hi));
        if (c.VerdictMore.Length > 0) Add(T.L(c.VerdictMore, 12, T.Sub));
        y += T.Sc(8);
        (string k, string v, Topic t, bool warn)[] tiles =
        {
            ("FORMAT", c.Format, new Topic("FILE FORMAT", "How the file is organised. 'PE' = Windows programs, 'ELF' = Linux/Android, 'raw binary' = no header at all (firmware dumps)."), false),
            ("MADE WITH", c.MadeWith, new Topic("MADE WITH", "BlackFlag guesses the language and tools from the file's structure and the text inside it (runtime names, compiler marks)."), false),
            ("CPU", c.Cpu, new Topic("CPU", "Which processor the code is for. x86-64 = normal PCs. ARM = phones, the Nokia, most gadgets."), false),
            ("ENTROPY", $"{c.Entropy:0.0} / 8", Explain.Entropy, c.Entropy > 7.2),
            ("PACKED?", c.Packed ? "PROBABLY" : "NO", Explain.Entropy, c.Packed),
            ("SIGNED?", c.Kind is FileKind.WindowsNative or FileKind.DotNet ? (c.Signed ? "YES" : "NO") : "-", Explain.Signed, !c.Signed && c.Kind is FileKind.WindowsNative or FileKind.DotNet),
        };
        int tw = (w - T.Sc(20)) / 3, th = T.Sc(64);
        for (int i = 0; i < tiles.Length; i++)
        {
            var (k, v, t, warn) = tiles[i];
            var card = new Panel { BackColor = T.Panel, Location = new Point(x + (i % 3) * (tw + T.Sc(10)), y + (i / 3) * (th + T.Sc(8))), Size = new Size(tw, th), Cursor = Cursors.Hand };
            card.Paint += (_, e) => { using var p = new Pen(T.Line); e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1); };
            var kl = T.L(k, 10, T.Label); kl.Location = new Point(T.Sc(10), T.Sc(8));
            var vl = T.L(v, 15, warn ? T.Warn : T.Hi); vl.Location = new Point(T.Sc(10), T.Sc(28)); vl.AutoSize = false; vl.Size = new Size(tw - T.Sc(16), T.Sc(28)); vl.AutoEllipsis = true;
            foreach (Control ctl in new Control[] { card, kl, vl }) ctl.Click += (_, _) => Bus.Learn(t);
            card.Controls.Add(kl);
            card.Controls.Add(vl);
            host.Controls.Add(card);
        }
        y += 2 * (th + T.Sc(8)) + T.Sc(8);
        if (c.Sections.Count > 0)
        {
            Add(T.L("SECTIONS · click one", 10, T.Label));
            sections.Items.Clear();
            foreach (var s in c.Sections)
            {
                var it = new ListViewItem(new[] { s.Name, $"{s.Size:N0}", $"{s.Entropy:0.0}", s.Meaning });
                if (s.Entropy > 7.2) it.SubItems[2].ForeColor = T.Warn;
                sections.Items.Add(it);
            }
            sections.Location = new Point(x, y);
            sections.Size = new Size(w, T.Sc(28) * (c.Sections.Count + 1) + T.Sc(8));
            host.Controls.Add(sections);
            y = sections.Bottom + T.Sc(12);
        }
        if (c.ElectronAsar != null)
        {
            var b = T.B("OPEN resources/app.asar  (the real code) ▶", true, 13);
            b.Location = new Point(x, y);
            var asar = c.ElectronAsar;
            b.Click += (_, _) => Bus.OpenFile(asar);
            host.Controls.Add(b);
            y = b.Bottom + T.Sc(12);
        }
        Add(T.L($"FINDINGS · keys and secrets left in the file ({c.Findings.Count}) · click one", 10, T.Label));
        if (c.Findings.Count == 0) Add(T.L(c.ElectronAsar != null ? "Open app.asar to check the app's code." : "None of the known key patterns found.", 12, T.Sub));
        foreach (var f in c.Findings.Take(60))
        {
            var l = Add(T.L((f.Danger ? "▲ " : "● ") + f.Kind + "   " + f.Shown + "\n    in " + f.Where, 12, f.Danger ? T.Warn : T.Hi));
            l.Cursor = Cursors.Hand;
            var ff = f;
            l.Click += (_, _) =>
            {
                Bus.Learn(new Topic(ff.Kind, ff.Explain + $"\n\nFound in: {ff.Where}\n\nWHY THIS MATTERS: everything inside an app can be read by anyone who has the app, exactly like BlackFlag just did. Public keys are fine; secret keys are not."));
                if (ff.Offset >= 0) Bus.GotoOffset(ff.Offset);
            };
        }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated && Visible) OnCase(); }
}

// MARK: Entropy

sealed class EntropyPanel : BfPanel
{
    public override string Id => "entropy";
    readonly Panel graph = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(9, 9, 9) };

    public EntropyPanel() : base("ENTROPY MAP")
    {
        typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(graph, true);
        Controls.Add(graph);
        graph.Paint += Draw;
        graph.Resize += (_, _) => graph.Invalidate();
        graph.MouseClick += (_, e) =>
        {
            if (Case == null || Case.EntropyMap.Count == 0) return;
            int i = Math.Clamp(e.X * Case.EntropyMap.Count / Math.Max(1, graph.Width), 0, Case.EntropyMap.Count - 1);
            long off = (long)i * Case.EntropyBlock;
            Bus.GotoOffset(off);
            Bus.Learn(new Topic($"ENTROPY {Case.EntropyMap[i]:0.0} AT 0x{off:X}", Explain.Entropy.Body + "\n\nThe Hex panel now shows this place."));
        };
    }

    void Draw(object? s, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int W = graph.Width, H = graph.Height, pad = T.Sc(24);
        TextRenderer.DrawText(g, "start of file → end · click a spot to see it in Hex", T.F(10), new Point(T.Sc(8), T.Sc(4)), T.Label);
        if (Case == null || Case.EntropyMap.Count < 2) return;
        float Y(double v) => (float)(H - T.Sc(10) - v / 8.0 * (H - pad - T.Sc(10)));
        using var warn = new Pen(T.Warn) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        g.DrawLine(warn, 0, Y(7.2), W, Y(7.2));
        TextRenderer.DrawText(g, "7.2 = probably compressed / encrypted", T.F(9), new Point(T.Sc(8), (int)Y(7.2) - T.Sc(14)), T.Warn);
        var pts = Case.EntropyMap.Select((v, i) => new PointF(i * (W - 1f) / (Case.EntropyMap.Count - 1), Y(v))).ToArray();
        using var pen = new Pen(T.Hi, T.Sc(2));
        g.DrawLines(pen, pts);
    }

    protected override void OnCase() => graph.Invalidate();
}

// MARK: Strings

sealed class StringsPanel : BfPanel
{
    public override string Id => "strings";
    readonly TextBox search = T.Box();
    readonly ComboBox filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat };
    readonly ListView list = List(("OFFSET", 90), ("TAG", 70), ("STRING", 900));
    readonly Label count = T.L("", 11, T.Sub);
    List<FoundString> shown = new();

    public StringsPanel() : base("STRINGS")
    {
        list.VirtualMode = true;
        list.RetrieveVirtualItem += (_, e) =>
        {
            var s = shown[e.ItemIndex];
            var it = new ListViewItem(new[] { s.Offset.ToString("X"), s.Tag, s.Text.Replace('\n', ' ').Replace('\r', ' ') });
            if (s.Tag is "URL" or "REG" or "CMD" or "CRYPTO" or "IP") it.SubItems[1].ForeColor = T.Warn;
            e.Item = it;
        };
        list.SelectedIndexChanged += (_, _) => { if (list.SelectedIndices.Count > 0) { var fs = shown[list.SelectedIndices[0]]; Bus.Learn(Explain.StringTag(fs)); Bus.Pick(fs.Text); } };
        list.DoubleClick += (_, _) => { if (list.SelectedIndices.Count > 0) Bus.GotoOffset(shown[list.SelectedIndices[0]].Offset); };
        filter.Font = T.F(12);
        filter.Items.AddRange(new object[] { "ALL", "URL", "IP", "PATH", "REG", "CMD", "CRYPTO", "EMAIL", "MSG" });
        filter.SelectedIndex = 0;
        search.PlaceholderText = "/ search";
        var bar = Bar();
        search.Width = T.Sc(260);
        search.Location = new Point(T.Sc(6), T.Sc(9));
        filter.Location = new Point(search.Right + T.Sc(8), T.Sc(8));
        filter.Width = T.Sc(110);
        count.Location = new Point(filter.Right + T.Sc(10), T.Sc(13));
        bar.Controls.AddRange(new Control[] { search, filter, count });
        Parts["search"] = bar;
        Controls.Add(list);
        Controls.Add(bar);
        search.TextChanged += (_, _) => Apply();
        filter.SelectedIndexChanged += (_, _) => Apply();
    }

    void Apply()
    {
        if (Case == null) { shown = new(); list.VirtualListSize = 0; count.Text = ""; return; }
        var f = filter.SelectedItem as string ?? "ALL";
        var q = search.Text.Trim();
        shown = Case.Strings.Where(s => (f == "ALL" || s.Tag == f) && (q.Length == 0 || s.Text.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        list.VirtualListSize = shown.Count;
        list.Invalidate();
        count.Text = $"{shown.Count:N0} of {Case.Strings.Count:N0}";
    }

    protected override void OnCase() => Apply();
}

// MARK: Imports

sealed class ImportsPanel : BfPanel
{
    public override string Id => "imports";
    readonly TreeView tree = new()
    {
        Dock = DockStyle.Fill, BackColor = Color.FromArgb(12, 12, 12), ForeColor = T.Text, BorderStyle = BorderStyle.None, LineColor = T.Line,
        Font = T.F(12), HideSelection = false, FullRowSelect = true, ShowLines = false,
    };

    readonly ComboBox group = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat };

    public ImportsPanel() : base("IMPORTS")
    {
        var bar = Bar(40);
        group.Font = T.F(12);
        group.Items.AddRange(new object[] { "GROUP: BY POWER", "GROUP: BY DLL" });
        group.SelectedIndex = 0;
        group.Width = T.Sc(200);
        group.Location = new Point(T.Sc(6), T.Sc(6));
        group.SelectedIndexChanged += (_, _) => OnCase();
        bar.Controls.Add(group);
        Parts["group"] = bar;
        Controls.Add(tree);
        Controls.Add(bar);
        tree.AfterSelect += (_, e) =>
        {
            switch (e.Node?.Tag)
            {
                case Import i: Bus.Learn(Explain.Import(i)); break;
                case string cap: Bus.Learn(cap, Explain.CapabilityText.GetValueOrDefault(cap, "") + "\n\nOpen it to see the functions in this group."); break;
            }
        };
    }

    static readonly string[] Order = { "MEMORY / INJECTION", "ANTI-DEBUG", "SPY: KEYS / SCREEN", "NETWORK", "STARTS PROGRAMS", "REGISTRY", "CRYPTO", "SERVICES / SYSTEM", "FILES", "SYSTEM INFO", "WINDOW / UI", "OTHER" };
    static readonly HashSet<string> Flagged = new() { "MEMORY / INJECTION", "ANTI-DEBUG", "SPY: KEYS / SCREEN", "NETWORK", "STARTS PROGRAMS", "REGISTRY" };

    protected override void OnCase()
    {
        tree.BeginUpdate();
        tree.Nodes.Clear();
        if (Case != null)
        {
            if (Case.Imports.Count == 0) tree.Nodes.Add(Case.Kind == FileKind.Firmware ? "Firmware has no import list: it talks to hardware directly." : "No imports found.");
            if (group.SelectedIndex == 1)
            {
                foreach (var lib in Case.Imports.GroupBy(i => i.Library, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()))
                {
                    var n = tree.Nodes.Add($"{lib.Key}  ({lib.Count()} functions)");
                    n.Tag = lib.First().Capability;
                    n.ForeColor = T.Hi;
                    foreach (var i in lib) n.Nodes.Add(new TreeNode($"{i.Name}   · {i.Capability}") { Tag = i, ForeColor = Flagged.Contains(i.Capability) ? T.Warn : T.Text });
                }
                tree.EndUpdate();
                return;
            }
            foreach (var cap in Order)
            {
                var items = Case.Imports.Where(i => i.Capability == cap).ToList();
                if (items.Count == 0) continue;
                var n = tree.Nodes.Add($"{(Flagged.Contains(cap) ? "▲" : "●")} {cap}  ({items.Count})");
                n.Tag = cap;
                n.ForeColor = Flagged.Contains(cap) ? T.Warn : T.Hi;
                foreach (var lib in items.GroupBy(i => i.Library))
                {
                    var ln = n.Nodes.Add(lib.Key);
                    ln.ForeColor = T.Sub;
                    ln.Tag = cap;
                    foreach (var i in lib) ln.Nodes.Add(new TreeNode(i.Name) { Tag = i, ForeColor = T.Hi });
                }
                if (Flagged.Contains(cap)) n.Expand();
            }
        }
        tree.EndUpdate();
    }
}

// MARK: Hex

sealed class HexPanel : BfPanel
{
    public override string Id => "hex";
    readonly HexView hex = new() { Dock = DockStyle.Fill };
    readonly TextBox go = T.Box(12);
    readonly TextBox find = T.Box(12);

    public HexPanel() : base("HEX")
    {
        var bar = Bar();
        go.PlaceholderText = "go to 0x…";
        go.Width = T.Sc(120);
        go.Location = new Point(T.Sc(6), T.Sc(9));
        find.PlaceholderText = "find bytes (4D 5A) or text";
        find.Width = T.Sc(260);
        find.Location = new Point(go.Right + T.Sc(8), T.Sc(9));
        var copy = T.B("⧉ COPY HEX FROM HERE");
        copy.Location = new Point(find.Right + T.Sc(10), T.Sc(6));
        copy.Click += (_, _) =>
        {
            if (Case == null) return;
            long from = Math.Max(0, lastSelected);
            int n = (int)Math.Min(8192, Case.Bytes.Length - from);
            if (n <= 0) return;
            Clipboard.SetText(string.Join(" ", Case.Bytes.Skip((int)from).Take(n).Select(b => b.ToString("X2"))));
            Bus.Learn("COPIED", $"{n} bytes from offset 0x{from:X} are on the clipboard as hex (\"78 9C 4B …\").\n\nPaste them into TRANSFORM and pick a mode that says HEX input. " +
                "Too many bytes is fine: the transform stops where the data ends.");
        };
        var ro = T.L("read only", 10, T.Label);
        ro.Location = new Point(copy.Right + T.Sc(10), T.Sc(14));
        copy.SizeChanged += (_, _) => ro.Left = copy.Right + T.Sc(10);
        bar.Controls.AddRange(new Control[] { go, find, copy, ro });
        Parts["find"] = find;
        Parts["copy"] = copy;
        Controls.Add(hex);
        Controls.Add(bar);
        go.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            var t = go.Text.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase);
            if (long.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out var off)) hex.GoTo(off);
        };
        find.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (!hex.Find(find.Text)) Bus.Learn("NOT FOUND", $"\"{find.Text}\" isn't in the file after the selected byte.");
        };
        hex.Selected += off =>
        {
            lastSelected = off;
            if (Case == null) return;
            var reg = Case.Regions.LastOrDefault(r => off >= r.Start && off < r.End);
            var t = off < 4 ? Explain.Magic(Case.Bytes, 0) : new Topic(reg != null ? reg.Name.ToUpperInvariant() : $"BYTE 0x{off:X}",
                (reg != null ? reg.Explain + "\n\n" : "") + $"Offset 0x{off:X} = {off:N0}\nValue 0x{Case.Bytes[off]:X2} = {Case.Bytes[off]}" +
                (Case.Bytes[off] is >= 0x20 and < 0x7F ? $" = '{(char)Case.Bytes[off]}'" : "") +
                "\n\nHEX: every byte is two hex digits (00–FF = 0–255). The right column shows the same bytes as letters when they are readable.");
            Bus.Learn(t);
        };
        Bus.Goto += off => { if (Case != null) hex.GoTo(off); };
    }

    long lastSelected;

    protected override void OnCase() { lastSelected = 0; hex.Load(Case); }
}

// MARK: Assembly

sealed class AssemblyPanel : BfPanel
{
    public override string Id => "asm";
    readonly RichTextBox text = T.Code(13);
    readonly Label head = T.L("", 11, T.Sub);
    public static event Action<GFunc>? Show;
    public static void ShowFunction(GFunc f) => Show?.Invoke(f);

    public AssemblyPanel() : base("ASSEMBLY")
    {
        text.Dock = DockStyle.Fill;
        var bar = Bar(32);
        head.Location = new Point(T.Sc(6), T.Sc(7));
        bar.Controls.Add(head);
        Controls.Add(text);
        Controls.Add(bar);
        text.SelectionChanged += (_, _) =>
        {
            int line = text.GetLineFromCharIndex(text.SelectionStart);
            if (line >= 0 && line < text.Lines.Length && text.Lines[line].Trim().Length > 0) Bus.Learn(Explain.Instruction(text.Lines[line].Substring(Math.Min(10, text.Lines[line].Length))));
        };
        Show += f => { head.Text = $"{f.Name} @ {f.Entry} (from Ghidra)"; text.Text = f.Asm; };
    }

    protected override void OnCase()
    {
        text.Clear();
        head.Text = "";
        var c = Case;
        if (c == null) return;
        if (c.Kind == FileKind.WindowsNative && c.EntryOffset >= 0 && c.Cpu is "x86" or "x86-64")
        {
            head.Text = $"entry point @ {c.EntryAddress:X} · first instructions (Iced) · click a line";
            var reader = new ByteArrayCodeReader(c.Bytes, (int)c.EntryOffset, (int)Math.Min(4096, c.Bytes.Length - c.EntryOffset));
            var dec = Iced.Intel.Decoder.Create(c.Is64 ? 64 : 32, reader, c.EntryAddress);
            var fmt = new IntelFormatter();
            var sb = new System.Text.StringBuilder();
            var output = new StringOutput();
            for (int i = 0; i < 160 && reader.CanReadByte; i++)
            {
                var ins = dec.Decode();
                fmt.Format(ins, output);
                sb.AppendLine($"{ins.IP:X}  {output.ToStringAndReset()}");
            }
            text.Text = sb.ToString();
        }
        else if (c.Kind == FileKind.DotNet) text.Text = "This is a .NET program: no machine code to show.\nThe Code panel shows its C# instead (much easier to read).";
        else text.Text = "Run Ghidra in the Code panel, then pick a function: its assembly shows here.";
    }
}

// MARK: Code

sealed class CodePanel : BfPanel
{
    public override string Id => "code";
    readonly Panel bar = Bar();
    readonly Label state = T.L("", 11, T.Sub);
    readonly Button run = T.B("▶ RUN GHIDRA", true);
    readonly Button stop = T.B("STOP");
    readonly Button open = T.B("OPEN IN GHIDRA ↗");
    readonly ComboBox cpu = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat, Width = 200 };
    readonly TextBox baseAddr = T.Box(12);
    readonly SplitContainer split = new() { Dock = DockStyle.Fill, BackColor = T.Line, SplitterWidth = 4 };
    readonly TextBox filterBox = T.Box(12);
    readonly ListBox funcs = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(12, 12, 12), ForeColor = T.Text, BorderStyle = BorderStyle.None, IntegralHeight = false };
    readonly TreeView types = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(12, 12, 12), ForeColor = T.Text, BorderStyle = BorderStyle.None, HideSelection = false, ShowLines = false };
    readonly RichTextBox code = T.Code(13);
    GhidraJob? job;
    readonly Dictionary<string, GhidraJob> jobs = new();
    CSharpDecompiler? dec;
    List<GFunc> listed = new();
    // ASAR (Electron) mode
    sealed class AFolder { public SortedDictionary<string, AFolder> Dirs = new(StringComparer.OrdinalIgnoreCase); public List<AsarEntry> Files = new(); }
    List<(AsarEntry e, int hits)> asarHits = new();
    bool asarMode;
    string searchFor = "";
    readonly System.Windows.Forms.Timer searchDelay = new() { Interval = 450 };

    static readonly (string label, string id)[] Cpus =
    {
        ("ARM 32-bit (v5t, Nokia)", "ARM:LE:32:v5t"), ("ARM 32-bit (v7)", "ARM:LE:32:v7"), ("ARM Thumb / Cortex-M", "ARM:LE:32:Cortex"),
        ("x86 32-bit", "x86:LE:32:default"), ("x86 64-bit", "x86:LE:64:default"), ("MIPS 32 LE", "MIPS:LE:32:default"), ("8051", "8051:BE:16:default"),
    };

    public CodePanel() : base("CODE")
    {
        funcs.Font = types.Font = T.F(12);
        code.Dock = DockStyle.Fill;
        cpu.Font = T.F(12);
        cpu.Width = T.Sc(230);
        foreach (var (l, _) in Cpus) cpu.Items.Add(l);
        cpu.SelectedIndex = 0;
        baseAddr.Width = T.Sc(120);
        baseAddr.PlaceholderText = "base 0x…";
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent };
        flow.Controls.AddRange(new Control[] { run, stop, open, cpu, baseAddr, state });
        foreach (Control c in flow.Controls) c.Margin = new Padding(0, 0, T.Sc(8), 0);
        state.Margin = new Padding(0, T.Sc(6), 0, 0);
        bar.Controls.Add(flow);
        filterBox.PlaceholderText = "/ find function";
        filterBox.Dock = DockStyle.Top;
        split.Panel1.Controls.Add(funcs);
        split.Panel1.Controls.Add(types);
        split.Panel1.Controls.Add(filterBox);
        split.Panel2.Controls.Add(code);
        split.Panel1.BackColor = split.Panel2.BackColor = T.Bg;
        Controls.Add(split);
        Controls.Add(bar);
        split.FixedPanel = FixedPanel.Panel1;
        split.SizeChanged += (_, _) => FixLeftWidth();

        run.Click += (_, _) => RunGhidra();
        stop.Click += (_, _) => job?.Stop();
        open.Click += (_, _) => job?.OpenInGhidra();
        filterBox.TextChanged += (_, _) => { if (asarMode) { searchDelay.Stop(); searchDelay.Start(); } else FillFunctions(); };
        searchDelay.Tick += (_, _) => { searchDelay.Stop(); SearchAsar(); };
        types.BeforeExpand += (_, e) => { if (e.Node?.Tag is AFolder f && e.Node.Nodes.Count == 1 && e.Node.Nodes[0].Tag == null) Fill(e.Node.Nodes, f); };
        funcs.SelectedIndexChanged += (_, _) =>
        {
            if (asarMode)
            {
                if (funcs.SelectedIndex >= 0 && funcs.SelectedIndex < asarHits.Count) ShowAsar(asarHits[funcs.SelectedIndex].e, searchFor);
                return;
            }
            if (funcs.SelectedIndex < 0 || funcs.SelectedIndex >= listed.Count) return;
            var f = listed[funcs.SelectedIndex];
            ShowCode(f.C.Length > 0 ? f.C : "/* Ghidra couldn't decompile this one (try OPEN IN GHIDRA). */");
            AssemblyPanel.ShowFunction(f);
            Bus.Learn(new Topic(f.Name, (f.Name.StartsWith("FUN_") ? "FUN_<address> = Ghidra doesn't know this function's real name (the program was compiled without names). Your job: read it, work out what it does, then name it in your notes.\n\n" : "Ghidra knows this name (from imports, exports or symbols).\n\n")
                + $"Starts at {f.Entry}, {f.Size} bytes.\n\nREADING DECOMPILED C: param_1, param_2 = the inputs. local_10 = a local variable. 'undefined4' = 4 bytes Ghidra couldn't type yet. Look for calls to known functions and for strings: they tell you what it's for."));
        };
        types.AfterSelect += async (_, e) =>
        {
            if (e.Node?.Tag is AsarEntry ae) { ShowAsar(ae, null); return; }
            if (e.Node?.Tag is AFolder af) { Bus.Learn(FolderTopic(e.Node.FullPath, af)); return; }
            if (e.Node?.Tag is not string full || dec == null) return;
            ShowCode("// decompiling " + full + "…");
            var d = dec;
            var src = await Task.Run(() => { try { return d.DecompileTypeAsString(new FullTypeName(full)); } catch (Exception ex) { return "// " + ex.Message; } });
            ShowCode(src);
            Bus.Learn(new Topic(e.Node.Text, ".NET programs keep their class and method names, so this is almost the code the programmer wrote (comments and local variable names are lost).\n\nTIP: start with the class that has Main, or the one whose name sounds important (Login, License, Network…)."));
        };
        code.SelectionChanged += (_, _) =>
        {
            int line = code.GetLineFromCharIndex(code.SelectionStart);
            if (line < 0 || line >= code.Lines.Length) return;
            var l = code.Lines[line].Trim();
            if (l.Contains("if (") || l.StartsWith("if(")) Bus.Learn("IF", "A decision: the code below only runs when the condition is true. In security code, the interesting 'if' is often the one that checks a password, licence or signature.");
            else if (l.StartsWith("while") || l.StartsWith("for") || l.StartsWith("do")) Bus.Learn("LOOP", "Repeats the code inside. Loops over bytes are often copying, decrypting (XOR) or checksumming data.");
            else if (l.StartsWith("return")) Bus.Learn("RETURN", "Ends the function and gives back a value. 0 often means OK and -1 or non-zero means error (in C code).");
        };
    }

    bool leftSet;
    void FixLeftWidth()
    {
        if (leftSet || split.Width < T.Sc(500)) return;
        try { split.SplitterDistance = Math.Min(T.Sc(280), split.Width / 3); leftSet = true; } catch { }
    }

    protected override void OnCase()
    {
        FixLeftWidth();
        code.Clear();
        funcs.Items.Clear();
        types.Nodes.Clear();
        dec = null;
        job = null;
        var c = Case;
        bool dotnet = c?.Kind == FileKind.DotNet;
        asarMode = c?.Kind == FileKind.Asar;
        asarHits.Clear();
        types.Visible = dotnet || asarMode;
        funcs.Visible = !dotnet && !asarMode;
        filterBox.Visible = !dotnet;
        filterBox.PlaceholderText = asarMode ? "/ search all files (3+ letters): supabase, fetch, password…" : "/ find function";
        run.Visible = stop.Visible = open.Visible = c != null && !dotnet && !asarMode;
        bool raw = c?.Kind == FileKind.Firmware || c?.Kind == FileKind.Unknown;
        cpu.Visible = baseAddr.Visible = raw;
        if (c == null) { state.Text = ""; return; }
        if (dotnet) { LoadDotNet(c); return; }
        if (asarMode) { LoadAsar(c); return; }

        if (raw && Store.Config.RawSettings.TryGetValue(c.Sha256, out var rs) && rs.Length == 2)
        {
            int i = Array.FindIndex(Cpus, x => x.id == rs[0]);
            if (i >= 0) cpu.SelectedIndex = i;
            baseAddr.Text = rs[1];
        }
        else if (raw && c.Name.Contains("0x10000000")) baseAddr.Text = "0x10000000";
        if (!jobs.TryGetValue(c.Sha256, out job)) { job = new GhidraJob(c); jobs[c.Sha256] = job; job.Changed += () => BeginInvoke(JobChanged); }
        JobChanged();
        if (c.ElectronAsar != null && job.Funcs.Count == 0)
        {
            state.Text = "Electron app: the real code is in resources/app.asar (Overview button)";
            ShowCode("// This .exe is Google Chrome's engine, not the app.\n// Open resources/app.asar (button in Overview): that's the app's own JavaScript.\n// RUN GHIDRA here would decompile Chrome for hours.");
            return;
        }
        if (job.Funcs.Count == 0) ShowCode(GhidraJob.Available
            ? "// Press ▶ RUN GHIDRA: Ghidra analyses the file and turns the machine code back into C-like code.\n// The first time takes a few minutes; the result is kept, so next time it's instant.\n" +
              (raw ? "// Raw firmware: choose the CPU and the base address first (Nokia 130: ARM v5t, 0x10000000).\n" : "")
            : "// Ghidra isn't installed: it belongs in C:\\Claude\\BlackFlag\\tools (ghidra_* + jdk-*).");
    }

    void RunGhidra()
    {
        if (Case == null || job == null) return;
        bool raw = cpu.Visible;
        string? proc = raw ? Cpus[cpu.SelectedIndex].id : null;
        string? b = raw ? baseAddr.Text.Trim() : null;
        if (raw) { Store.Config.RawSettings[Case.Sha256] = new[] { proc!, b ?? "" }; Store.Save(); }
        job.Start(proc, b);
        ShowCode("// Ghidra is working. Functions appear on the left as they are decompiled.");
        Bus.Learn("WHAT GHIDRA DOES NOW", "1. Loads the bytes at the right addresses.\n2. Follows the code from the entry point and finds every function.\n3. Works out types and calls (the 'analysis').\n4. Decompiles each function back into C.\n\nIt is guessing from the machine code, so names are lost (FUN_…) and types are rough (undefined4). That's normal: reverse engineering is filling in what Ghidra can't know.");
    }

    void JobChanged()
    {
        if (job == null) return;
        state.Text = job.State + (job.Language.Length > 0 ? " · " + job.Language : "");
        run.Enabled = !job.Running;
        stop.Enabled = job.Running;
        open.Enabled = File.Exists(job.ProjectFile) && !job.Running;
        if (job.Funcs.Count != listed.Count || filterBox.Text.Length > 0) FillFunctions();
    }

    void FillFunctions()
    {
        if (job == null) return;
        var q = filterBox.Text.Trim();
        var sel = funcs.SelectedIndex >= 0 && funcs.SelectedIndex < listed.Count ? listed[funcs.SelectedIndex] : null;
        listed = job.Funcs.Where(f => q.Length == 0 || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || f.C.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        funcs.BeginUpdate();
        funcs.Items.Clear();
        foreach (var f in listed) funcs.Items.Add(f.Name);
        if (sel != null) funcs.SelectedIndex = listed.IndexOf(sel);
        funcs.EndUpdate();
    }

    async void LoadDotNet(Case c)
    {
        state.Text = "";
        ShowCode("// reading the .NET metadata (ILSpy engine)…");
        try
        {
            var d = await Task.Run(() => new CSharpDecompiler(c.Path, new DecompilerSettings { ThrowOnAssemblyResolveErrors = false }));
            if (Case != c) return;
            dec = d;
            types.BeginUpdate();
            foreach (var ns in d.TypeSystem.MainModule.TypeDefinitions.Where(t => t.DeclaringType == null && !t.Name.StartsWith("<"))
                         .GroupBy(t => t.Namespace).OrderBy(g => g.Key))
            {
                var n = types.Nodes.Add(ns.Key.Length > 0 ? ns.Key : "(no namespace)");
                n.ForeColor = T.Sub;
                foreach (var t in ns.OrderBy(t => t.Name)) n.Nodes.Add(new TreeNode(t.Name) { Tag = t.FullName, ForeColor = T.Hi });
                n.Expand();
            }
            types.EndUpdate();
            ShowCode("// Pick a class on the left to see its C#.");
        }
        catch (Exception ex) { ShowCode("// couldn't read it as .NET: " + ex.Message); }
    }

    // MARK: ASAR (Electron app code)

    void LoadAsar(Case c)
    {
        state.Text = $"{c.AsarFiles.Count:N0} files in the archive";
        var root = new AFolder();
        foreach (var e in c.AsarFiles)
        {
            var parts = e.Path.Split('/');
            var f = root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (!f.Dirs.TryGetValue(parts[i], out var d)) f.Dirs[parts[i]] = d = new AFolder();
                f = d;
            }
            f.Files.Add(e);
        }
        types.BeginUpdate();
        Fill(types.Nodes, root);
        types.EndUpdate();
        var main = c.AsarFiles.FirstOrDefault(e => e.Path == "package.json");
        if (main != null) ShowAsar(main, null);
        else ShowCode("// Pick a file on the left. Start with package.json (it says which file starts the app).");
    }

    static int Count(AFolder f) => f.Files.Count + f.Dirs.Values.Sum(Count);

    void Fill(TreeNodeCollection nodes, AFolder f)
    {
        nodes.Clear();
        foreach (var (name, d) in f.Dirs)
        {
            var n = nodes.Add(name + "/" + (name == "node_modules" ? $"  ({d.Dirs.Count} libraries, not your code)" : $"  ({Count(d)})"));
            n.Tag = d;
            n.ForeColor = name == "node_modules" ? T.Dim : T.Sub;
            n.Nodes.Add(new TreeNode("…"));
        }
        foreach (var e in f.Files.OrderBy(e => e.Path))
            nodes.Add(new TreeNode(System.IO.Path.GetFileName(e.Path) + (e.Size > 1_000_000 ? $"  ({e.Size / 1048576.0:0.0} MB)" : "")) { Tag = e, ForeColor = T.Hi });
    }

    void ShowAsar(AsarEntry e, string? find)
    {
        if (Case == null) return;
        var bytes = Case.AsarRead(e);
        string text;
        if (!Case.IsText(e.Path)) text = $"// {e.Path}: {bytes.Length:N0} bytes, not text (picture, font, binary module…). The Hex panel shows raw bytes of the whole archive.";
        else
        {
            text = System.Text.Encoding.UTF8.GetString(bytes);
            bool unfolded = false;
            if (e.Path.EndsWith(".js") && text.Length < 8_000_000 && JsPretty.LooksMinified(text)) { text = JsPretty.Unfold(text); unfolded = true; }
            if (text.Length > 3_000_000) text = text[..3_000_000] + "\n// … cut at 3 MB";
            if (unfolded) text = "// (minified code: BlackFlag unfolded it into lines so you can read it)\n" + text;
        }
        ShowCode(text);
        if (!string.IsNullOrEmpty(find))
        {
            int i = code.Text.IndexOf(find, StringComparison.OrdinalIgnoreCase);
            if (i >= 0) { code.Select(i, find.Length); code.SelectionBackColor = Color.FromArgb(90, 70, 20); code.ScrollToCaret(); }
        }
        Bus.Learn(FileTopic(e));
    }

    void SearchAsar()
    {
        if (Case == null) return;
        var q = filterBox.Text.Trim();
        searchFor = q;
        if (q.Length < 3) { funcs.Visible = false; types.Visible = true; return; }
        types.Visible = false;
        funcs.Visible = true;
        var hits = new List<(AsarEntry, int)>();
        foreach (var e in Case.AsarFiles.Where(e => Case.IsText(e.Path)).OrderBy(e => e.Path.Contains("node_modules/")))
        {
            int n = 0;
            if (e.Path.Contains(q, StringComparison.OrdinalIgnoreCase)) n++;
            if (e.Size < 20_000_000)
            {
                var t = System.Text.Encoding.Latin1.GetString(Case.AsarRead(e));
                for (int i = t.IndexOf(q, StringComparison.OrdinalIgnoreCase); i >= 0 && n < 9999; i = t.IndexOf(q, i + q.Length, StringComparison.OrdinalIgnoreCase)) n++;
            }
            if (n > 0) hits.Add((e, n));
            if (hits.Count >= 400) break;
        }
        asarHits = hits;
        funcs.BeginUpdate();
        funcs.Items.Clear();
        foreach (var (e, n) in hits) funcs.Items.Add($"{e.Path}   ({n})");
        funcs.EndUpdate();
        state.Text = hits.Count == 0 ? $"\"{q}\": nothing found" : $"\"{q}\": in {hits.Count} files";
    }

    static Topic FolderTopic(string path, AFolder f)
    {
        if (path.StartsWith("node_modules"))
            return new Topic("NODE_MODULES", "Libraries the app uses (React, Supabase's client, charts…), written by other people. Usually not interesting: the app's OWN code is outside this folder (often in dist/, build/, src/ or out/).\n\nA library's name and version can still matter: old versions can have known security holes.");
        return new Topic(path.TrimEnd('/'), $"A folder in the app ({Count(f)} files). Common ones: dist/ or build/ = the bundled app code, assets/ = pictures and fonts, electron/ or main/ = the desktop side.");
    }

    static Topic FileTopic(AsarEntry e)
    {
        var name = System.IO.Path.GetFileName(e.Path).ToLowerInvariant();
        var ext = System.IO.Path.GetExtension(name);
        if (name == "package.json") return new Topic("PACKAGE.JSON", "The app's ID card: its name, version, the libraries it needs, and \"main\": the JavaScript file Electron starts first. Follow \"main\" to find where the app begins.");
        if (ext == ".map") return new Topic("SOURCE MAP (.map)", "A big find: a source map links the bundled code back to the ORIGINAL source files, often including the full original code with names and comments. Developers usually forget to remove them.");
        if (name.Contains("preload")) return new Topic("PRELOAD SCRIPT", "Runs before the web page and decides which desktop powers (files, system) the page may use. In Electron security, this is the bridge to look at.");
        if (e.Path.Contains("node_modules/")) return new Topic(name, "A library file (someone else's code). Interesting mostly for its version.");
        if (ext is ".js" or ".mjs" or ".cjs") return new Topic("JAVASCRIPT · " + name, "The app's code. Build tools bundle all source files into a few big files (\"index-a8f3.js\") and minify them: short names, no spaces. The logic is all still there.\n\nTIP: search (top box) for words like supabase, fetch(, password, token, localStorage to find the important parts fast.");
        if (ext is ".html" or ".htm") return new Topic("HTML · " + name, "The page Electron shows. It loads the bundled JavaScript (look at its <script src=…>).");
        if (ext == ".json") return new Topic("JSON · " + name, "Settings or data. Config files sometimes hold addresses and keys.");
        return new Topic(name, $"{e.Size:N0} bytes{(e.Unpacked ? " · stored outside the archive (app.asar.unpacked), usually native modules" : "")}.");
    }

    static readonly System.Text.RegularExpressions.Regex Kw = new(@"\b(if|else|while|for|do|return|switch|case|break|void|int|uint|long|char|byte|bool|undefined\d?|public|private|internal|static|class|new|var|string|async|await|using|namespace|try|catch|throw|null|true|false)\b");
    static readonly System.Text.RegularExpressions.Regex Str = new("\"(?:[^\"\\\\]|\\\\.)*\"");
    static readonly System.Text.RegularExpressions.Regex Cmt = new(@"//[^\n]*|/\*[\s\S]*?\*/");

    void ShowCode(string src)
    {
        code.SuspendLayout();
        code.Text = src.Length > 400_000 ? src[..400_000] + "\n// … cut" : src;
        if (code.TextLength < 120_000)
        {
            foreach (System.Text.RegularExpressions.Match m in Kw.Matches(code.Text)) { code.Select(m.Index, m.Length); code.SelectionColor = Color.FromArgb(220, 220, 220); }
            foreach (System.Text.RegularExpressions.Match m in Str.Matches(code.Text)) { code.Select(m.Index, m.Length); code.SelectionColor = T.Warn; }
            foreach (System.Text.RegularExpressions.Match m in Cmt.Matches(code.Text)) { code.Select(m.Index, m.Length); code.SelectionColor = T.Label; }
        }
        code.Select(0, 0);
        code.ResumeLayout();
    }
}

// MARK: Notes

sealed class NotesPanel : BfPanel
{
    public override string Id => "notes";
    readonly TextBox text = new()
    {
        Multiline = true, Dock = DockStyle.Fill, BackColor = Color.FromArgb(10, 10, 10), ForeColor = T.Hi, BorderStyle = BorderStyle.None,
        ScrollBars = ScrollBars.Vertical, AcceptsTab = true,
    };
    readonly System.Windows.Forms.Timer save = new() { Interval = 1000 };
    readonly Label head = T.L("", 10, T.Label);
    bool loading;

    public NotesPanel() : base("NOTES")
    {
        text.Font = T.F(14);
        var bar = Bar(30);
        head.Location = new Point(T.Sc(6), T.Sc(7));
        bar.Controls.Add(head);
        Controls.Add(text);
        Controls.Add(bar);
        text.TextChanged += (_, _) => { if (!loading) { save.Stop(); save.Start(); head.Text = "saving…"; } };
        save.Tick += (_, _) => { save.Stop(); Flush(); };
    }

    public void Flush()
    {
        if (Case == null) return;
        Store.WriteNotes(Case.Sha256, text.Text);
        head.Text = $"CASE NOTES · {Case.Name} · saved {DateTime.Now:HH:mm:ss} · encrypted with your passphrase";
    }

    protected override void OnCase()
    {
        save.Stop();
        loading = true;
        text.Text = Case == null ? "" : Store.ReadNotes(Case.Sha256);
        loading = false;
        text.ReadOnly = Case == null;
        head.Text = Case == null ? "open a file to take notes" : $"CASE NOTES · {Case.Name} · encrypted with your passphrase";
    }
}
