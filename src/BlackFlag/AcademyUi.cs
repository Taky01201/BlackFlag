// What you see of the Academy: the ACADEMY screen (chapters, missions, rank), the MISSION panel in the Lab (goal, run the
// target, answer, hints, debrief + the mission's real C source) and the TRANSFORM tool (reverse / Caesar / XOR / Base64 / hex).
using System.Diagnostics;
using System.Text;
using Label = System.Windows.Forms.Label;

namespace BlackFlag;

// MARK: the Academy screen

sealed class AcademyView : SkullPanel
{
    public event Action<Mission>? Start;
    readonly Panel content = new() { BackColor = Color.Transparent, AutoSize = false };

    public AcademyView()
    {
        Dock = DockStyle.Fill;
        Alpha = 0.07f;
        AutoScroll = true;
        Controls.Add(content);
        Academy.Changed += () => { if (IsHandleCreated) BeginInvoke(Rebuild); };
        Resize += (_, _) => Rebuild();
    }

    public void Rebuild()
    {
        SuspendLayout();
        content.Controls.Clear();
        int w = Math.Min(ClientSize.Width - T.Sc(60), T.Sc(1000)), x = 0, y = T.Sc(10);
        content.Location = new Point(Math.Max(T.Sc(20), (ClientSize.Width - w) / 2) + AutoScrollPosition.X, T.Sc(20) + AutoScrollPosition.Y);
        content.Width = w;
        Label Add(Label l, int dx = 0, int gap = 6) { l.Location = new Point(x + dx, y); l.MaximumSize = new Size(w - dx, 0); content.Controls.Add(l); y = l.Bottom + T.Sc(gap); return l; }

        Add(T.L("// ACADEMY", 10, T.Label));
        Add(T.L($"RANK: {Academy.Rank}", 28, T.Hi), gap: 2);
        Add(T.L($"{Academy.Total} pts · {Academy.NextRank} · {Academy.All.Count(Academy.Solved)} of {Academy.All.Length} missions solved", 12, T.Sub), gap: 4);
        Add(T.L("Each mission is a real program I built for you. Break it in the LAB, paste the flag, get the debrief and the next tool. " +
                "100 pts per mission, −25 per hint. Targets run only on this PC and never touch the internet.", 12, T.Label), gap: 18);

        foreach (var ch in Academy.Chapters)
        {
            var missions = Academy.All.Where(m => m.Chapter == ch.No).ToArray();
            bool done = missions.Length > 0 && missions.All(Academy.Solved);
            Add(T.L($"CHAPTER {ch.No} · {ch.Name}" + (done ? "  ✓" : ""), 18, ch.Built ? T.Hi : T.Dim), gap: 2);
            Add(T.L(ch.About, 12, ch.Built ? T.Sub : T.Dim), gap: 8);
            if (!ch.Built) { Add(T.L("🔒 coming: we build this chapter together when you get here", 11, T.Dim), dx: T.Sc(16), gap: 16); continue; }
            foreach (var m in missions)
            {
                var row = MissionRow(m, w - T.Sc(16));
                row.Location = new Point(x + T.Sc(16), y);
                content.Controls.Add(row);
                y = row.Bottom + T.Sc(6);
            }
            y += T.Sc(14);
        }
        content.Height = y + T.Sc(30);
        ResumeLayout();
    }

    Control MissionRow(Mission m, int w)
    {
        bool open = Academy.Open(m), solved = Academy.Solved(m), next = Academy.Next == m;
        var st = Academy.State(m);
        var p = new Panel { Size = new Size(w, T.Sc(62)), BackColor = next ? T.Panel2 : T.Panel, Cursor = open ? Cursors.Hand : Cursors.No };
        p.Paint += (_, e) => { using var pen = new Pen(next ? T.Hi : T.Line); e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
        string mark = solved ? "✓" : open ? "▶" : "🔒";
        var title = T.L($"{mark}  {m.Id}  {m.Title}", 15, open ? T.Hi : T.Dim, FontStyle.Bold);
        title.Location = new Point(T.Sc(12), T.Sc(8));
        string tools = m.Tools.Length == 0 ? "" : "  ·  new tool: " + string.Join(", ", m.Tools.Select(t => Academy.ToolNames[t]));
        string status = solved ? $"solved · +{Academy.Points(m)} pts" + (st!.HintsUsed > 0 ? $" ({st.HintsUsed} hints)" : "")
            : open ? (st != null ? $"in progress · {st.HintsUsed} hints used" : "ready") : "solve the mission before it first";
        var sub = T.L(m.Story, 11, open ? T.Sub : T.Dim);
        sub.Location = new Point(T.Sc(12), T.Sc(34));
        sub.MaximumSize = new Size(w - T.Sc(470), T.Sc(20));
        sub.AutoEllipsis = true;
        var right = T.L(status + tools, 10, solved ? T.Label : next ? T.Warn : T.Label);
        right.Location = new Point(w - T.Sc(310), T.Sc(12));
        right.MaximumSize = new Size(T.Sc(300), T.Sc(44));
        p.Controls.AddRange(new Control[] { title, sub, right });
        if (open)
        {
            var go = T.B(solved ? "OPEN" : st != null ? "CONTINUE ▶" : "START ▶", next);
            go.Location = new Point(w - T.Sc(450), T.Sc(14));
            go.Click += (_, _) => Start?.Invoke(m);
            p.Controls.Add(go);
            void Go(object? _, EventArgs __) => Start?.Invoke(m);
            p.Click += Go;
            foreach (Control c in p.Controls) { c.Click += Go; c.Cursor = Cursors.Hand; }
        }
        return p;
    }
}

// MARK: the Mission panel (in the Lab)

sealed class MissionPanel : BfPanel
{
    public override string Id => "mission";
    public static Mission? Current { get; private set; }
    static event Action? CurrentChanged;
    public static event Action<Mission>? Restart;      // MainForm reopens the new target
    public static event Action<Mission>? GoNext;
    public static void Set(Mission? m) { Current = m; CurrentChanged?.Invoke(); }

    readonly SkullPanel host = new() { Dock = DockStyle.Fill, Alpha = 0.05f, AutoScroll = true };
    string resultText = "";
    readonly Dictionary<int, string> draft = new();   // quiz answers typed so far (kept when the panel redraws)
    Color resultColor = T.Sub;

    public MissionPanel() : base("MISSION")
    {
        Controls.Add(host);
        CurrentChanged += () => { resultText = ""; draft.Clear(); Rebuild(); };
        Academy.Changed += () => { if (IsHandleCreated) BeginInvoke(Rebuild); };
        host.Resize += (_, _) => Rebuild();
        Rebuild();
    }

    protected override void OnCase() { }

    void Rebuild()
    {
        host.SuspendLayout();
        host.Controls.Clear();
        int x = T.Sc(14), y = T.Sc(8) + host.AutoScrollPosition.Y, w = Math.Max(T.Sc(260), host.ClientSize.Width - T.Sc(36));
        Label Add(Label l, int gap = 6) { l.Location = new Point(x, y); l.MaximumSize = new Size(w, 0); host.Controls.Add(l); y = l.Bottom + T.Sc(gap); return l; }
        void Put(Control c, int gap = 8)
        {
            c.Location = new Point(x, y);
            host.Controls.Add(c);
            if (c is FlowLayoutPanel) c.Size = c.GetPreferredSize(new Size(w, 0));   // layout is suspended: size it now
            y = c.Bottom + T.Sc(gap);
        }
        FlowLayoutPanel Row() => new() { AutoSize = true, WrapContents = true, MaximumSize = new Size(w, 0), BackColor = Color.Transparent, Margin = Padding.Empty };

        var m = Current;
        if (m == null)
        {
            Add(T.L("// MISSION", 10, T.Label));
            Add(T.L("No mission running. Pick one in the ACADEMY (top bar).", 13, T.Sub));
            host.ResumeLayout();
            return;
        }
        var st = Academy.State(m);
        var chapter = Academy.Chapters.First(c => c.No == m.Chapter);
        Add(T.L($"// MISSION {m.Id} · CHAPTER {chapter.No} {chapter.Name}", 10, T.Label), 2);
        Add(T.L(m.Title + (st?.Solved == true ? "  ✓" : ""), 24, T.Hi), 4);
        Add(T.L(m.Story, 12, T.Sub));
        Add(T.L("GOAL", 10, T.Label), 2);
        Add(T.L(m.Goal, 13, T.Hi), 10);

        var buttons = Row();
        var run = T.B("▶ RUN TARGET", true);
        run.Click += (_, _) => RunTarget(m);
        var fresh = T.B("↻ NEW SECRETS");
        fresh.Click += (_, _) =>
        {
            if (MessageBox.Show("Make a new copy of the target with a new password and flag?\nHints used stay counted.", "BlackFlag", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            Academy.Prepare(m, fresh: true);
            Restart?.Invoke(m);
        };
        var folder = T.B("📂 FOLDER");
        folder.Click += (_, _) => Process.Start("explorer.exe", "/select,\"" + Academy.TargetPath(m) + "\"");
        foreach (var b in new[] { run, fresh, folder }) { b.Margin = new Padding(0, 0, T.Sc(6), T.Sc(6)); buttons.Controls.Add(b); }
        Put(buttons, 10);

        // answer
        if (st != null && !st.Solved)
        {
            if (m.Quiz) QuizUi(m, st, Add, Put, w);
            else
            {
                Add(T.L("FLAG", 10, T.Label), 2);
                var box = T.Box(14);
                box.PlaceholderText = "BF{…}";
                box.Width = Math.Min(w - T.Sc(110), T.Sc(380));
                var submit = T.B("SUBMIT", true);
                var row = Row();
                box.Margin = new Padding(0, 0, T.Sc(6), 0);
                row.Controls.Add(box);
                row.Controls.Add(submit);
                void Check()
                {
                    if (box.Text.Trim().Length == 0) return;
                    bool ok = Academy.SubmitFlag(m, box.Text);
                    resultText = ok ? "" : "✗ Not the flag. (Is it the one this copy printed? ↻ NEW SECRETS changes it.)";
                    resultColor = T.Warn;
                    Rebuild();
                }
                submit.Click += (_, _) => Check();
                box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Check(); } };
                Put(row, 4);
            }
            if (resultText.Length > 0) Add(T.L(resultText, 12, resultColor), 8);
        }

        int used = st?.HintsUsed ?? 0;
        bool solved = st?.Solved == true;
        // hints (after the debrief once solved: the debrief is what matters then)
        void Hints()
        {
            int shown = solved ? m.Hints.Length : used;
            Add(T.L("HINTS" + (solved ? "" : "  (−25 pts each, the first one is a question)"), 10, T.Label), 4);
            for (int i = 0; i < shown; i++) Add(T.L($"{i + 1}. {m.Hints[i]}", 12, T.Text), 6);
            if (!solved && used < m.Hints.Length)
            {
                var h = T.B($"SHOW HINT {used + 1} of {m.Hints.Length}");
                h.Click += (_, _) => Academy.UseHint(m);
                Put(h, 10);
            }
        }
        if (!solved) Hints();

        // debrief
        if (solved)
        {
            y += T.Sc(8);
            Add(T.L($"SOLVED · +{Academy.Points(m)} pts · rank {Academy.Rank}", 15, T.Hi, FontStyle.Bold), 6);
            Add(T.L("DEBRIEF", 10, T.Label), 2);
            Add(T.L(m.Debrief, 12, T.Text), 10);
            var row = Row();
            var src = T.B("SEE THE SOURCE CODE");
            src.Click += (_, _) => ShowSource(m);
            src.Margin = new Padding(0, 0, T.Sc(6), T.Sc(6));
            row.Controls.Add(src);
            int i = Array.IndexOf(Academy.All, m);
            if (i + 1 < Academy.All.Length)
            {
                var next = Academy.All[i + 1];
                var nb = T.B($"NEXT: {next.Id} {next.Title} ▶", true);
                nb.Click += (_, _) => GoNext?.Invoke(next);
                row.Controls.Add(nb);
            }
            else row.Controls.Add(T.L("That's all the missions built so far. Tell Claude you're ready for the next chapter.", 12, T.Warn));
            Put(row);
        }
        if (solved) Hints();
        host.ResumeLayout();
    }

    void QuizUi(Mission m, MissionState st, Func<Label, int, Label> add, Action<Control, int> put, int w)
    {
        var inputs = new List<Control>();
        for (int i = 0; i < st.Questions.Count; i++)
        {
            var q = st.Questions[i];
            add(T.L($"{i + 1}. {q.Text}", 12, T.Hi), 3);
            Control input;
            if (q.Options != null)
            {
                var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat, Font = T.F(12), Width = T.Sc(220) };
                cb.Items.Add("(pick one)");
                cb.Items.AddRange(q.Options);
                cb.SelectedIndex = Math.Max(0, cb.Items.IndexOf(draft.GetValueOrDefault(i, "")));
                int qi = i;
                cb.SelectedIndexChanged += (_, _) => draft[qi] = cb.SelectedItem as string ?? "";
                input = cb;
            }
            else
            {
                var tb = T.Box(12);
                tb.Width = Math.Min(w, T.Sc(380));
                tb.Text = draft.GetValueOrDefault(i, "");
                int qi = i;
                tb.TextChanged += (_, _) => draft[qi] = tb.Text;
                input = tb;
            }
            inputs.Add(input);
            put(input, 8);
        }
        var check = T.B("CHECK ANSWERS", true);
        check.Click += (_, _) =>
        {
            var answers = inputs.Select(c => c is ComboBox cb ? cb.SelectedItem as string ?? "" : c.Text).ToArray();
            var right = Academy.SubmitQuiz(m, answers);
            if (right.All(r => r)) return;   // solved: Changed rebuilds
            resultText = "Right: " + string.Join("  ", right.Select((r, i) => $"{i + 1} {(r ? "✓" : "✗")}"));
            resultColor = T.Warn;
            Rebuild();
        };
        put(check, 6);
    }

    static void RunTarget(Mission m)
    {
        var path = Academy.Prepare(m);
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path)! }); }
        catch (Exception ex) { MessageBox.Show("Couldn't start it: " + ex.Message, "BlackFlag"); }
    }

    void ShowSource(Mission m)
    {
        var f = new Form
        {
            Text = $"BlackFlag · source of {m.Target} (mission {m.Id})", BackColor = T.Bg, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(T.Sc(900), T.Sc(640)), Icon = FindForm()?.Icon,
        };
        var head = T.L("This is the C code I wrote for this target. Compare it with what you saw: the strings, the slots (@@BF:…@@ were " +
                       "overwritten with your secrets), the imports. bf.h is the tiny helper every mission uses.", 12, T.Sub);
        head.Dock = DockStyle.Top;
        head.Padding = new Padding(T.Sc(10));
        head.MaximumSize = new Size(T.Sc(880), 0);
        var code = T.Code(13);
        code.Dock = DockStyle.Fill;
        code.Text = Academy.Source(m) + "\n\n/* ===================== bf.h ===================== */\n\n" + Encoding.UTF8.GetString(Academy.Resource("bf.h"));
        CodeColor(code);
        f.Controls.Add(code);
        f.Controls.Add(head);
        f.HandleCreated += (_, _) => T.DarkTitleBar(f.Handle);
        f.Show(FindForm());
    }

    static readonly System.Text.RegularExpressions.Regex Cmt = new(@"/\*[\s\S]*?\*/|//[^\n]*");
    static readonly System.Text.RegularExpressions.Regex Str = new("\"(?:[^\"\\\\\\n]|\\\\.)*\"");
    static readonly System.Text.RegularExpressions.Regex Kw = new(@"\b(if|else|for|while|return|static|void|int|char|unsigned|volatile|const|include|define|pragma)\b");

    static void CodeColor(RichTextBox code)
    {
        foreach (System.Text.RegularExpressions.Match x in Kw.Matches(code.Text)) { code.Select(x.Index, x.Length); code.SelectionColor = T.Hi; }
        foreach (System.Text.RegularExpressions.Match x in Str.Matches(code.Text)) { code.Select(x.Index, x.Length); code.SelectionColor = T.Warn; }
        foreach (System.Text.RegularExpressions.Match x in Cmt.Matches(code.Text)) { code.Select(x.Index, x.Length); code.SelectionColor = T.Label; }
        code.Select(0, 0);
    }
}

// MARK: Transform

sealed class TransformPanel : BfPanel
{
    public override string Id => "transform";
    readonly TextBox input = T.Box(13);
    readonly ComboBox op = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat };
    readonly RichTextBox output = T.Code(13);
    readonly Button useSel = T.B("◀ SELECTED STRING");
    string picked = "";

    public TransformPanel() : base("TRANSFORM")
    {
        var bar = Bar(80);
        input.PlaceholderText = "text to transform (or pick a string in STRINGS)";
        input.Location = new Point(T.Sc(6), T.Sc(8));
        op.Font = T.F(12);
        op.Items.AddRange(new object[] { "Reverse", "Caesar: all 25 shifts", "XOR one byte: readable results", "Base64 → text", "Hex → text", "Text → hex" });
        op.SelectedIndex = 1;
        op.Location = new Point(T.Sc(6), T.Sc(44));
        op.Width = T.Sc(260);
        useSel.Location = new Point(op.Right + T.Sc(8), T.Sc(42));
        useSel.Click += (_, _) => { if (picked.Length > 0) input.Text = picked; };
        bar.Controls.AddRange(new Control[] { input, op, useSel });
        bar.Resize += (_, _) => input.Width = Math.Max(T.Sc(200), bar.ClientSize.Width - T.Sc(12));
        output.Dock = DockStyle.Fill;
        Controls.Add(output);
        Controls.Add(bar);
        input.TextChanged += (_, _) => Run();
        op.SelectedIndexChanged += (_, _) => { Run(); Bus.Learn(Topic()); };
        Bus.Picked += s => picked = s;
        Run();
    }

    protected override void OnCase() { }

    Topic Topic() => op.SelectedIndex switch
    {
        0 => new("REVERSE", "Writes the text backwards. Programs sometimes store a secret backwards so it doesn't jump out in a strings list."),
        1 => new("CAESAR SHIFT", "Moves every letter forward in the alphabet by the same number (shift 3: a→d, b→e … z→c). Only 25 shifts exist, so we just show all of them: look for the line that makes sense."),
        2 => new("XOR", "XOR mixes each byte with a key byte. Doing it twice with the same key gives the original back, which is why programs love it for hiding text. With a one-byte key there are only 255 keys: we try them all and show the ones that come out readable."),
        3 => new("BASE64", "A way to write any bytes using only letters, digits, + and /. Often ends with = or ==. It is NOT encryption: anyone can turn it back."),
        4 => new("HEX → TEXT", "Turns hex digits (48 65 6C 6C 6F) back into the letters they stand for (Hello)."),
        _ => new("TEXT → HEX", "Shows the byte values of each letter. Handy for searching in the HEX panel."),
    };

    void Run()
    {
        var s = input.Text;
        var sb = new StringBuilder();
        try
        {
            switch (op.SelectedIndex)
            {
                case 0: sb.Append(new string(s.Reverse().ToArray())); break;
                case 1:
                    for (int k = 1; k < 26; k++)
                        sb.AppendLine($"back {k,2}: " + new string(s.Select(c => Shift(c, -k)).ToArray()));
                    break;
                case 2:
                    var bytes = Encoding.Latin1.GetBytes(s);
                    for (int k = 1; k < 256; k++)
                    {
                        var r = bytes.Select(b => (byte)(b ^ k)).ToArray();
                        if (r.All(b => b is >= 0x20 and < 0x7F)) sb.AppendLine($"key 0x{k:X2}: {Encoding.ASCII.GetString(r)}");
                    }
                    if (sb.Length == 0 && s.Length > 0) sb.Append("No key makes it fully readable.");
                    break;
                case 3: sb.Append(Encoding.UTF8.GetString(Convert.FromBase64String(s.Trim()))); break;
                case 4: sb.Append(Encoding.Latin1.GetString(Convert.FromHexString(new string(s.Where(Uri.IsHexDigit).ToArray())))); break;
                default: sb.Append(string.Join(" ", Encoding.UTF8.GetBytes(s).Select(b => b.ToString("X2")))); break;
            }
        }
        catch (Exception ex) { sb.Append("Can't: " + ex.Message); }
        output.Text = sb.ToString();
    }

    static char Shift(char c, int k)
    {
        if (c is >= 'a' and <= 'z') return (char)('a' + ((c - 'a' + k) % 26 + 26) % 26);
        if (c is >= 'A' and <= 'Z') return (char)('A' + ((c - 'A' + k) % 26 + 26) % 26);
        return c;
    }
}
