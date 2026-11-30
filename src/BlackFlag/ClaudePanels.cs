// Claude inside BlackFlag (0.3.0): a real Claude Code terminal docked in a panel, the work map (octopuses), and the
// steps in plain language. The DEVICE GUARD is a Claude Code PreToolUse hook (BlackFlag.exe --hook-guard) that blocks
// commands writing to a device while the guard is ON. It applies to sessions started from this panel.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Label = System.Windows.Forms.Label;

namespace BlackFlag;

/// The session being watched, shared by the map and the steps panel.
static class Live
{
    public static readonly SessionWatcher Watcher = new();
    public static string? SessionId;            // started from BlackFlag (null = follow the newest session anywhere)
    public static event Action<List<WorkEvent>>? Fresh;
    static readonly System.Windows.Forms.Timer poll = new() { Interval = 500 };
    static DateTime lastPick = DateTime.MinValue;

    static Live()
    {
        Watcher.NewEvents += e => Fresh?.Invoke(e);
        poll.Tick += (_, _) =>
        {
            // pick the file to follow (every 3 s: a new session may have started)
            if (DateTime.Now - lastPick > TimeSpan.FromSeconds(3))
            {
                lastPick = DateTime.Now;
                var f = SessionWatcher.FindSession(SessionId);
                if (f != null && f != Watcher.File) Watcher.Follow(f);
            }
            Watcher.Poll();
        };
        poll.Start();
    }

    public static void Touch() { }

    public static string Meter()
    {
        var w = Watcher;
        if (w.File.Length == 0) return "no session yet";
        string K(long n) => n >= 1_000_000 ? $"{n / 1_000_000.0:0.0}M" : n >= 1000 ? $"{n / 1000.0:0}k" : n.ToString();
        return $"{(w.Model.Length > 0 ? w.Model : "claude")} · since you opened the map\n" +
               $"read {K(w.CacheRead)} cached + {K(w.InTokens + w.CacheWrite)} new · wrote {K(w.OutTokens)}\n" +
               $"≈ ${w.Cost:0.00} at API prices · last step ≈ ${w.LastStepCost:0.000}\n(on a Claude plan: counts toward limits, not billed)";
    }

    // MARK: device guard

    public static string GuardFlag => Path.Combine(Store.Dir, "guard.on");
    public static bool GuardOn
    {
        get => File.Exists(GuardFlag);
        set { if (value) File.WriteAllText(GuardFlag, "on"); else if (File.Exists(GuardFlag)) File.Delete(GuardFlag); }
    }

    /// Runs as `BlackFlag.exe --hook-guard` inside Claude Code: tool call JSON on stdin; exit 2 = blocked (stderr goes to Claude).
    public static int HookGuard()
    {
        try
        {
            using var stdin = new StreamReader(Console.OpenStandardInput());
            var json = stdin.ReadToEnd();
            if (!GuardOn) return 0;
            using var doc = JsonDocument.Parse(json);
            var cmd = doc.RootElement.TryGetProperty("tool_input", out var ti) && ti.TryGetProperty("command", out var c) ? c.GetString() ?? "" : "";
            if (Translator.DeviceWords.IsMatch(cmd) && Translator.DeviceWrite.IsMatch(cmd))
            {
                File.AppendAllText(Path.Combine(Store.Dir, "guard.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} BLOCKED: {cmd}{Environment.NewLine}");
                Console.Error.WriteLine("BlackFlag DEVICE GUARD blocked this command: it looks like it WRITES to a device (flash / erase). " +
                                        "Taki has the guard ON. Do not try to get around it; explain what you wanted to do and ask him.");
                return 2;
            }
        }
        catch (Exception ex) { try { File.AppendAllText(Path.Combine(Store.Dir, "guard.log"), $"{DateTime.Now:HH:mm:ss} guard error: {ex.Message}{Environment.NewLine}"); } catch { } }
        return 0;
    }

    public static string SettingsFile()
    {
        var exe = Application.ExecutablePath;
        var settings = new
        {
            hooks = new
            {
                PreToolUse = new[]
                {
                    new { matcher = "Bash|PowerShell", hooks = new[] { new { type = "command", command = $"\"{exe}\" --hook-guard" } } },
                },
            },
        };
        var f = Path.Combine(Store.Dir, "claude-settings.json");
        File.WriteAllText(f, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        return f;
    }
}

// MARK: the terminal

sealed class TerminalPanel : BfPanel
{
    public override string Id => "terminal";
    readonly TerminalView screen = new() { Dock = DockStyle.Fill };
    readonly ComboBox folder = new() { DropDownStyle = ComboBoxStyle.DropDown, BackColor = T.Panel, ForeColor = T.Hi, FlatStyle = FlatStyle.Flat };
    readonly CheckBox skip = new() { Text = "skip permissions", AutoSize = true, ForeColor = T.Text, BackColor = Color.Transparent };
    readonly Button guard = T.B("");
    readonly Button start = T.B("▶ START CLAUDE", true);
    readonly Button stop = T.B("■ STOP");
    readonly Label hint = T.L("", 11, T.Sub);
    ConPty? pty;
    bool running;

    public TerminalPanel() : base("CLAUDE TERMINAL")
    {
        folder.Font = skip.Font = T.F(12);
        folder.Width = T.Sc(280);
        foreach (var d in new[] { @"C:\Claude\NokiaRE", @"C:\Claude\EvenRealitiesG2\GhostOS", @"C:\Claude\BlackFlag", @"C:\Claude" }) if (Directory.Exists(d)) folder.Items.Add(d);
        folder.Text = folder.Items.Count > 0 ? folder.Items[0]!.ToString() : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = T.Panel2, WrapContents = true, Padding = new Padding(T.Sc(6)) };
        bar.Controls.AddRange(new Control[] { start, stop, folder, skip, guard });
        foreach (Control c in bar.Controls) c.Margin = new Padding(0, 0, T.Sc(8), T.Sc(6));
        skip.Margin = new Padding(0, T.Sc(6), T.Sc(8), 0);
        hint.Dock = DockStyle.Bottom;
        hint.AutoSize = false;
        hint.Height = T.Sc(26);
        hint.Padding = new Padding(T.Sc(6), T.Sc(4), 0, 0);
        Controls.Add(screen);
        Controls.Add(hint);
        Controls.Add(bar);
        start.Click += (_, _) => StartClaude();
        stop.Click += (_, _) => StopClaude();
        guard.Click += (_, _) => { Live.GuardOn = !Live.GuardOn; ShowGuard(); };
        skip.CheckedChanged += (_, _) => { if (skip.Checked) Bus.Learn("SKIP PERMISSIONS", "Claude will act without asking you first: read, write, run commands. Faster, but it's on you to watch (the work map shows every step) and to keep the DEVICE GUARD on when a device is plugged in. STOP kills Claude instantly."); };
        screen.SizeChanged2 += (c, r) => pty?.Resize((short)c, (short)r);
        if (!File.Exists(Live.GuardFlag) && !File.Exists(Path.Combine(Store.Dir, "guard.off.chosen"))) Live.GuardOn = true;   // on by default
        ShowGuard();
        hint.Text = "Starts a real Claude Code session in the folder above. The WORK MAP shows what it does.";
    }

    void ShowGuard()
    {
        bool on = Live.GuardOn;
        guard.Text = on ? "🛡 DEVICE GUARD: ON" : "DEVICE GUARD: OFF";
        guard.BackColor = on ? Color.FromArgb(30, 60, 30) : Color.FromArgb(70, 30, 20);
        guard.ForeColor = on ? Color.FromArgb(150, 230, 150) : T.Warn;
        if (!on) File.WriteAllText(Path.Combine(Store.Dir, "guard.off.chosen"), "1"); else File.Delete(Path.Combine(Store.Dir, "guard.off.chosen"));
        Bus.Learn(on ? "DEVICE GUARD ON" : "DEVICE GUARD OFF", on
            ? "Before every command Claude runs (in sessions started here), BlackFlag checks it. Anything that WRITES to a device (flash, erase, write to the chip) is blocked, and Claude is told why. Reading from devices still works."
            : "Claude can now also run commands that write to a device. Only do this on purpose, with a verified backup of the device.");
    }

    void StartClaude()
    {
        if (running) { Bus.Learn("ALREADY RUNNING", "Claude is already running here. STOP first to start a new one."); return; }
        var dir = folder.Text.Trim();
        if (!Directory.Exists(dir)) { Bus.Learn("NO SUCH FOLDER", dir); return; }
        var id = Guid.NewGuid().ToString();
        var settings = Live.SettingsFile();
        var claudeArgs = $"claude --session-id {id} --settings \"{settings}\"" + (skip.Checked ? " --dangerously-skip-permissions" : "");
        // an old ANTHROPIC_API_KEY in the user's environment would override the claude.ai login (it's rejected): drop it
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry kv in Environment.GetEnvironmentVariables())
        {
            var k = (string)kv.Key;
            if (k.StartsWith("ANTHROPIC_API_KEY", StringComparison.OrdinalIgnoreCase) || k.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase)) continue;
            env[k] = (string?)kv.Value ?? "";
        }
        env["TERM"] = "xterm-256color";
        env["COLORTERM"] = "truecolor";
        var (cols, rows) = screen.GridSize;
        try
        {
            pty = new ConPty();
            pty.Output += screen.Feed;
            pty.Exited += () => BeginInvoke(() => { if (running) { running = false; hint.Text = "Claude ended. ▶ START CLAUDE for a new session."; } });
            screen.Pty = pty;
            pty.Start("cmd.exe /k " + claudeArgs, dir, (short)cols, (short)rows, env);
        }
        catch (Exception ex) { Bus.Learn("COULDN'T START", ex.Message); pty = null; return; }
        running = true;
        Live.SessionId = id;
        hint.Text = $"Claude running in {dir} · session {id[..8]}… · guard {(Live.GuardOn ? "ON" : "OFF")}";
        Bus.Learn("CLAUDE STARTED", $"A Claude Code session in {dir}. Click the black terminal and type to Claude. The WORK MAP and STEPS panels follow this session.");
        screen.Focus();
    }

    public void StopClaude()
    {
        running = false;
        pty?.Dispose();
        pty = null;
        screen.Pty = null;
        hint.Text = "Stopped. ▶ START CLAUDE for a new session.";
        Bus.Learn("STOPPED", "Claude was stopped immediately (the whole process). Nothing more runs.");
    }

    protected override void OnCase() { }

}

// MARK: the work map

sealed class MapPanel : BfPanel
{
    public override string Id => "map";
    readonly WorkMap map = new() { Dock = DockStyle.Fill };

    public MapPanel() : base("WORK MAP")
    {
        Controls.Add(map);
        map.Meter = Live.Meter;
        map.Recent = () => Live.Watcher.Events;
        map.Picked += e => Bus.Learn(Translator.LearnFor(e));
        string lastFile = "";
        Live.Fresh += events =>
        {
            if (Live.Watcher.File != lastFile) { lastFile = Live.Watcher.File; map.Clear(); }
            map.Play(events);
        };
        Live.Touch();
    }

    protected override void OnCase() { }
}

// MARK: steps in plain language

sealed class StepsPanel : BfPanel
{
    public override string Id => "steps";
    readonly ListView list = List(("TIME", 70), ("WHAT", 900));

    public StepsPanel() : base("STEPS")
    {
        Controls.Add(list);
        list.SelectedIndexChanged += (_, _) => { if (list.SelectedItems.Count > 0 && list.SelectedItems[0].Tag is WorkEvent e) Bus.Learn(Translator.LearnFor(e)); };
        Live.Fresh += _ => Fill();
        Live.Touch();
    }

    void Fill()
    {
        var events = Live.Watcher.Events.Where(e => e.Kind != WorkKind.Think).TakeLast(300).ToList();
        if (list.Items.Count > 0 && list.Items[^1].Tag == (object?)events.LastOrDefault()) return;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var e in events)
        {
            var it = new ListViewItem(new[] { e.Time.ToLocalTime().ToString("HH:mm:ss"), e.Plain }) { Tag = e };
            it.SubItems[1].ForeColor = WorkMap.KindColor(e.Kind, e.Danger);
            list.Items.Add(it);
        }
        list.EndUpdate();
        if (list.Items.Count > 0) list.EnsureVisible(list.Items.Count - 1);
    }

    protected override void OnCase() { }
}
