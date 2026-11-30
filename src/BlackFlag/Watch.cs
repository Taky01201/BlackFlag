// Watching Claude work (0.3.0, Taki: "BlackFlag = a translator between you and me, so as you work I can study").
// Claude Code writes every step of a session into ~/.claude/projects/<project>/<session>.jsonl as it happens. The
// SessionWatcher reads that file as it grows; the Translator turns each step into plain language with a kind (read,
// change, command, device, internet…) that the work map draws. Token counts come from the same file. No extra tokens.
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BlackFlag;

enum WorkKind { You, Say, Think, Read, Search, Write, Command, Device, Web, Agent, Error, Other }

sealed record WorkEvent(DateTime Time, WorkKind Kind, string Target, string Label, string Plain, string Detail, bool Danger, string ToolId);

static class Translator
{
    public static readonly Regex DeviceWords = new(@"NokiaRE|catch\.py|probe\.py|kamakiri|mtkclient|brom\.py|flash_dump|xtool\s+dev|idevice|afcclient|\badb\b|fastboot|\bCOM\d|usbipd|pyusb|libusb|esptool|avrdude|dfu-util", RegexOptions.IgnoreCase);
    /// What looks like WRITING to a device (the guard blocks these when it's on).
    public static readonly Regex DeviceWrite = new(@"\bflash\b|write_flash|\berase\b|--write\b|\bdd\s+if=|\bw\s+0x[0-9a-f]|fastboot\s+(oem|boot)\b|esptool.*\bwrite|avrdude.*-U\s*flash:w|dfu-util\s+-D|\bmtk(\.py)?\s+(w|wf|wl|e|es|wo)\b|\bda\s+(write|patch)|sla\s+bypass", RegexOptions.IgnoreCase);

    static string Short(string s, int n) { s = s.Replace("\r", "").Replace('\n', ' ').Trim(); return s.Length <= n ? s : s[..(n - 1)] + "…"; }
    static string FileName(string p) => Path.GetFileName(p.TrimEnd('\\', '/')) is { Length: > 0 } f ? f : p;
    static string Folder(string p) => Path.GetFileName(Path.GetDirectoryName(p) ?? "") ?? "";

    public static WorkEvent Tool(DateTime t, string name, JsonElement input, string id)
    {
        string S(string k) => input.ValueKind == JsonValueKind.Object && input.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        switch (name)
        {
            case "Read":
            {
                var p = S("file_path");
                return new(t, WorkKind.Read, p, FileName(p), $"Reading {FileName(p)} (in {Folder(p)}) to see what's inside.", p, false, id);
            }
            case "Edit":
            {
                var p = S("file_path");
                int a = S("old_string").Split('\n').Length, b = S("new_string").Split('\n').Length;
                return new(t, WorkKind.Write, p, FileName(p), $"Changing {FileName(p)}: replacing {a} line{(a == 1 ? "" : "s")} with {b}.",
                    "BEFORE:\n" + Short(S("old_string"), 600) + "\n\nAFTER:\n" + Short(S("new_string"), 600), false, id);
            }
            case "Write":
            {
                var p = S("file_path");
                int n = S("content").Split('\n').Length;
                return new(t, WorkKind.Write, p, FileName(p), $"Writing the whole file {FileName(p)} ({n} lines).", Short(S("content"), 800), false, id);
            }
            case "Grep":
                return new(t, WorkKind.Search, S("path") is { Length: > 0 } gp ? gp : "files", "search", $"Searching for \"{Short(S("pattern"), 50)}\" in {FileName(S("path") is { Length: > 0 } x ? x : "the project")}.", S("pattern"), false, id);
            case "Glob":
                return new(t, WorkKind.Search, S("path") is { Length: > 0 } g ? g : "files", "list", $"Looking for files named like {S("pattern")}.", S("pattern"), false, id);
            case "WebSearch":
                return new(t, WorkKind.Web, "web search", "search", $"Searching the internet for: {Short(S("query"), 80)}", S("query"), false, id);
            case "WebFetch":
            {
                var u = S("url");
                var host = Uri.TryCreate(u, UriKind.Absolute, out var uri) ? uri.Host : u;
                return new(t, WorkKind.Web, host, host, $"Reading a web page on {host}.", u, false, id);
            }
            case "Agent":
                return new(t, WorkKind.Agent, "helper", S("description") is { Length: > 0 } d ? d : "helper", $"Starting a helper (another Claude) for: {S("description")}.", Short(S("prompt"), 600), false, id);
            case "Skill":
                return new(t, WorkKind.Read, "know-how", S("skill"), $"Loading built-in know-how: {S("skill")}.", S("args"), false, id);
            case "Artifact":
                return new(t, WorkKind.Web, "claude.ai", "page", "Publishing a page you can open in the browser.", S("title"), false, id);
            case "Bash":
            case "PowerShell":
            {
                var cmd = S("command");
                var desc = S("description");
                bool device = DeviceWords.IsMatch(cmd);
                bool danger = device && DeviceWrite.IsMatch(cmd);
                var plain = desc.Length > 0 ? desc : Explain(cmd);
                var kind = device ? WorkKind.Device : Regex.IsMatch(cmd, @"\b(curl|wget|Invoke-WebRequest|gh\s+api|git\s+(push|pull|fetch|clone))\b", RegexOptions.IgnoreCase) ? WorkKind.Web : WorkKind.Command;
                var target = device ? DeviceName(cmd) : kind == WorkKind.Web ? "internet" : "terminal";
                return new(t, kind, target, Short(desc.Length > 0 ? desc : cmd, 40),
                    (danger ? "⚠ WRITES TO A DEVICE: " : device ? "Talking to a device: " : "Running a command: ") + plain, cmd, danger, id);
            }
            default:
                return new(t, WorkKind.Other, name, name, $"Using the tool {name}.", input.ToString().Length > 400 ? input.ToString()[..400] : input.ToString(), false, id);
        }
    }

    static string DeviceName(string cmd) =>
        Regex.IsMatch(cmd, "Nokia|catch|probe|kamakiri|mtk|brom", RegexOptions.IgnoreCase) ? "Nokia (USB)"
        : Regex.IsMatch(cmd, "xtool|idevice|afcclient", RegexOptions.IgnoreCase) ? "iPhone (USB)"
        : Regex.IsMatch(cmd, @"\badb\b|fastboot", RegexOptions.IgnoreCase) ? "Android (USB)" : "USB device";

    /// A plain sentence for common commands (when Claude didn't describe it).
    static string Explain(string c)
    {
        var s = c.Trim();
        (string re, string text)[] known =
        {
            (@"^git\s+commit", "saving a snapshot of the code (git commit)"), (@"^git\s+push", "uploading the code to GitHub"),
            (@"^git\s+(status|diff|log)", "checking what changed in the code"), (@"dotnet\s+build", "building (compiling) the Windows app"),
            (@"xtool\s+dev", "building the iPhone app and installing it on your phone"), (@"taskkill|Stop-Process", "closing a program"),
            (@"^python|\bpython\s", "running a Python script"), (@"^(ls|dir|Get-ChildItem)\b", "listing files in a folder"),
            (@"^(cat|type|Get-Content|head|tail)\b", "printing a file's text"), (@"^(cp|copy|Copy-Item)\b", "copying files"),
            (@"^(mv|move|Move-Item)\b", "moving / renaming files"), (@"^(rm|del|Remove-Item)\b", "deleting files"),
            (@"^(mkdir|New-Item)\b", "creating a folder"), (@"curl|Invoke-WebRequest", "downloading something from the internet"),
            (@"^grep|Select-String", "searching inside files"), (@"^unzip|Expand-Archive", "unpacking a zip file"),
            (@"^sed\b", "editing text in a file"), (@"^gh\s", "talking to GitHub"), (@"tailscale", "checking Tailscale (the private network)"),
        };
        foreach (var (re, text) in known) if (Regex.IsMatch(s, re, RegexOptions.IgnoreCase)) return text + ".";
        return Short(s, 90);
    }

    public static Topic LearnFor(WorkEvent e) => new(e.Kind switch
    {
        WorkKind.Read => "READING A FILE",
        WorkKind.Write => "CHANGING A FILE",
        WorkKind.Search => "SEARCHING",
        WorkKind.Command => "RUNNING A COMMAND",
        WorkKind.Device => e.Danger ? "WRITING TO A DEVICE" : "TALKING TO A DEVICE",
        WorkKind.Web => "INTERNET",
        WorkKind.Agent => "A HELPER CLAUDE",
        WorkKind.Think => "THINKING",
        WorkKind.Say => "CLAUDE SAYS",
        WorkKind.You => "YOU SAID",
        WorkKind.Error => "SOMETHING FAILED",
        _ => "A STEP",
    }, e.Plain + "\n\n" + (e.Kind switch
    {
        WorkKind.Read => "Reading never changes anything. Claude reads to understand before it acts, like you reading a manual.",
        WorkKind.Write => "This changes a file on your PC. BEFORE/AFTER below shows exactly what changed.",
        WorkKind.Search => "Searching through many files for a word, to find where something is handled. Like Ctrl+F across a whole folder.",
        WorkKind.Command => "A command is an instruction typed into the terminal, like clicking a button but with text. The exact command is below.",
        WorkKind.Device => e.Danger
            ? "This WRITES to a device (flash / erase). That's how devices get bricked. With the DEVICE GUARD on, BlackFlag blocks this before it runs."
            : "Reading from or asking a plugged-in device something. Reading is safe; writing is what can brick a device.",
        WorkKind.Web => "Claude is using the internet: searching, reading a page, or uploading / downloading.",
        WorkKind.Agent => "Claude started a second Claude for a side task, so the main conversation stays short.",
        WorkKind.Think => "Claude is thinking before it answers (the thinking itself isn't shown).",
        _ => "",
    }) + (e.Detail.Length > 0 ? "\n\n" + e.Detail : ""));
}

sealed class SessionWatcher
{
    public List<WorkEvent> Events { get; } = new();
    public string File { get; private set; } = "";
    public long InTokens, CacheWrite, CacheRead, OutTokens;
    public double Cost;
    public double LastStepCost;
    public string Model = "";
    public event Action<List<WorkEvent>>? NewEvents;   // events that happened after we started watching (to animate)
    long pos;
    readonly HashSet<string> seenMessages = new();
    readonly Dictionary<string, WorkEvent> pending = new();
    readonly DateTime started = DateTime.UtcNow;

    public static string ProjectsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "projects");

    /// The newest session anywhere, or the one with this id.
    public static string? FindSession(string? id = null)
    {
        if (!Directory.Exists(ProjectsDir)) return null;
        var files = Directory.GetDirectories(ProjectsDir).SelectMany(d => Directory.GetFiles(d, "*.jsonl"));
        if (id != null) return files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f) == id);
        return files.Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
    }

    public void Follow(string file)
    {
        if (file == File) return;
        File = file;
        Events.Clear();
        seenMessages.Clear();
        pending.Clear();
        InTokens = CacheWrite = CacheRead = OutTokens = 0;
        Cost = LastStepCost = 0;
        // big transcripts: start near the end (the map is about what happens now)
        var len = new FileInfo(file).Length;
        pos = Math.Max(0, len - 3_000_000);
        Poll(firstRead: true);
    }

    static (double inp, double outp, double read) Price(string model) => model switch
    {
        var m when m.Contains("fable") || m.Contains("mythos") => (8, 40, 0.20),
        var m when m.Contains("sonnet") => (2, 10, 0.10),
        var m when m.Contains("haiku") => (0.10, 0.50, 0.01),
        _ => (4, 20, 0.20),   // Opus 5.5
    };

    public void Poll(bool firstRead = false)
    {
        if (File.Length == 0 || !System.IO.File.Exists(File)) return;
        var fresh = new List<WorkEvent>();
        try
        {
            using var fs = new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < pos) pos = 0;
            fs.Seek(pos, SeekOrigin.Begin);
            using var sr = new StreamReader(fs);
            if (firstRead && pos > 0) { var skip = sr.ReadLine(); pos += System.Text.Encoding.UTF8.GetByteCount(skip ?? "") + 1; }
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                if (!line.EndsWith('}')) break;
                pos += System.Text.Encoding.UTF8.GetByteCount(line) + 1;
                try { Parse(line, fresh); } catch { }
            }
        }
        catch { }
        if (fresh.Count == 0) return;
        Events.AddRange(fresh);
        if (Events.Count > 4000) Events.RemoveRange(0, Events.Count - 4000);
        var live = fresh.Where(e => e.Time >= started.AddSeconds(-5)).ToList();
        if (!firstRead && live.Count > 0) NewEvents?.Invoke(live);
        else NewEvents?.Invoke(new List<WorkEvent>());
    }

    static readonly Regex Tags = new(@"<(system-reminder|command-[a-z]+|local-command-[a-z]+)[\s\S]*?</\1>", RegexOptions.IgnoreCase);

    void Parse(string line, List<WorkEvent> outList)
    {
        using var doc = JsonDocument.Parse(line);
        var r = doc.RootElement;
        var type = r.TryGetProperty("type", out var tt) ? tt.GetString() : null;
        if (type is not ("user" or "assistant")) return;
        var time = r.TryGetProperty("timestamp", out var ts) && DateTime.TryParse(ts.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var tv) ? tv : DateTime.UtcNow;
        if (!r.TryGetProperty("message", out var m)) return;
        var content = m.TryGetProperty("content", out var c) ? c : default;

        if (type == "assistant")
        {
            if (m.TryGetProperty("model", out var mm) && mm.GetString() is { } model) Model = model;
            // count only what happens after the map was opened (older history isn't "since watching")
            if (m.TryGetProperty("id", out var mid) && mid.GetString() is { } id && seenMessages.Add(id) && time >= started && m.TryGetProperty("usage", out var u))
            {
                long L(string k) => u.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
                long cw1h = 0, cw5m = 0;
                if (u.TryGetProperty("cache_creation", out var cc))
                {
                    cw1h = cc.TryGetProperty("ephemeral_1h_input_tokens", out var a) ? a.GetInt64() : 0;
                    cw5m = cc.TryGetProperty("ephemeral_5m_input_tokens", out var b) ? b.GetInt64() : 0;
                }
                long inp = L("input_tokens"), cw = L("cache_creation_input_tokens"), cr = L("cache_read_input_tokens"), outp = L("output_tokens");
                if (cw1h + cw5m == 0) cw5m = cw;
                var (pi, po, pr) = Price(Model);
                LastStepCost = (inp * pi + cw5m * pi * 1.25 + cw1h * pi * 2 + cr * pr + outp * po) / 1_000_000;
                Cost += LastStepCost;
                InTokens += inp; CacheWrite += cw; CacheRead += cr; OutTokens += outp;
            }
            if (content.ValueKind != JsonValueKind.Array) return;
            foreach (var b in content.EnumerateArray())
            {
                var bt = b.TryGetProperty("type", out var x) ? x.GetString() : "";
                if (bt == "thinking") outList.Add(new(time, WorkKind.Think, "core", "thinking", "Claude is thinking.", "", false, ""));
                else if (bt == "text" && b.GetProperty("text").GetString() is { Length: > 0 } txt)
                    outList.Add(new(time, WorkKind.Say, "core", Short(txt, 60), "Claude says: " + Short(txt, 300), txt, false, ""));
                else if (bt == "tool_use")
                {
                    var e = Translator.Tool(time, b.GetProperty("name").GetString() ?? "", b.TryGetProperty("input", out var inp) ? inp : default, b.TryGetProperty("id", out var tid) ? tid.GetString() ?? "" : "");
                    pending[e.ToolId] = e;
                    outList.Add(e);
                }
            }
            return;
        }

        // user: your message, or the result of a tool
        if (content.ValueKind == JsonValueKind.String)
        {
            var text = Tags.Replace(content.GetString() ?? "", "").Trim();
            if (text.Length > 0 && !text.StartsWith("<")) outList.Add(new(time, WorkKind.You, "you", Short(text, 60), "You: " + Short(text, 300), text, false, ""));
            return;
        }
        if (content.ValueKind != JsonValueKind.Array) return;
        foreach (var b in content.EnumerateArray())
        {
            var bt = b.TryGetProperty("type", out var x) ? x.GetString() : "";
            if (bt == "text" && b.GetProperty("text").GetString() is { } t0)
            {
                var text = Tags.Replace(t0, "").Trim();
                if (text.Length > 0 && !text.StartsWith("<") && !text.StartsWith("[Request interrupted"))
                    outList.Add(new(time, WorkKind.You, "you", Short(text, 60), "You: " + Short(text, 300), text, false, ""));
            }
            else if (bt == "tool_result" && b.TryGetProperty("is_error", out var err) && err.ValueKind == JsonValueKind.True)
            {
                var id = b.TryGetProperty("tool_use_id", out var tid) ? tid.GetString() ?? "" : "";
                var target = pending.TryGetValue(id, out var p) ? p.Target : "core";
                outList.Add(new(time, WorkKind.Error, target, "failed", "That step failed (or was blocked).", ResultText(b), false, id));
            }
        }
    }

    static string ResultText(JsonElement b)
    {
        if (!b.TryGetProperty("content", out var c)) return "";
        if (c.ValueKind == JsonValueKind.String) return Short(c.GetString() ?? "", 500);
        if (c.ValueKind == JsonValueKind.Array)
            return Short(string.Join("\n", c.EnumerateArray().Where(x => x.TryGetProperty("text", out _)).Select(x => x.GetProperty("text").GetString())), 500);
        return "";
    }

    static string Short(string s, int n) { s = s.Replace("\r", "").Replace('\n', ' ').Trim(); return s.Length <= n ? s : s[..(n - 1)] + "…"; }
}
