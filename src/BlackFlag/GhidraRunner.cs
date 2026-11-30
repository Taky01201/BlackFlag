// Ghidra inside BlackFlag: runs Ghidra's headless analyzer (tools\ghidra_*, Java from tools\jdk-*) on the case file
// with GhidraScripts\BlackFlagExport.java, which streams every function (decompiled C + assembly) into a JSON-lines
// file. BlackFlag reads it while it grows. Results + the Ghidra project are kept per file (%APPDATA%\BlackFlag\ghidra\
// <sha256>), so opening the same file again is instant, and "Open in Ghidra" opens the same project in full Ghidra.
using System.Diagnostics;
using System.Text.Json;

namespace BlackFlag;

sealed record GFunc(string Name, string Entry, long Size, string C, string Asm);

sealed class GhidraJob
{
    public Case Case { get; }
    public List<GFunc> Funcs { get; } = new();
    public int Total { get; private set; }
    public string Language { get; private set; } = "";
    public string State { get; private set; } = "not started";
    public bool Running => proc is { HasExited: false };
    public bool Done { get; private set; }
    public event Action? Changed;

    Process? proc;
    long readPos;
    DateTime started;
    readonly System.Windows.Forms.Timer poll = new() { Interval = 700 };
    static readonly List<Process> all = new();

    string Work => Path.Combine(Store.GhidraWork, Case.Sha256);
    string Out => Path.Combine(Work, "functions.jsonl");
    string Log => Path.Combine(Work, "ghidra.log");
    public string ProjectFile => Path.Combine(Work, "proj", "bf.gpr");

    public GhidraJob(Case c)
    {
        Case = c;
        poll.Tick += (_, _) => Poll();
        if (File.Exists(Out))
        {
            ReadNew();
            State = Done ? $"done · {Funcs.Count} functions (saved from last time)" : "stopped before the end · run again to finish";
        }
    }

    public static string? GhidraDir => Store.ToolsDir() is { } t ? Directory.GetDirectories(t, "ghidra_*").FirstOrDefault() : null;
    static string? JavaDir => Store.ToolsDir() is { } t ? Directory.GetDirectories(t, "jdk-*").OrderByDescending(x => x).FirstOrDefault() : null;
    public static bool Available => GhidraDir != null && JavaDir != null;

    /// processor + baseAddr only for raw firmware (no header that says the CPU).
    public void Start(string? processor = null, string? baseAddr = null)
    {
        if (Running) return;
        if (!Available) { State = "Ghidra not found (tools folder)"; Changed?.Invoke(); return; }
        Directory.CreateDirectory(Path.Combine(Work, "proj"));
        try { File.Delete(Out); } catch { }
        Funcs.Clear();
        Done = false;
        readPos = 0;
        var scripts = Path.Combine(AppContext.BaseDirectory, "GhidraScripts");
        var args = new List<string>
        {
            Path.Combine(Work, "proj"), "bf", "-import", Case.Path, "-overwrite", "-scriptPath", scripts,
            "-postScript", "BlackFlagExport.java", Out, "4000",
        };
        if (processor != null)
        {
            args.AddRange(new[] { "-processor", processor, "-loader", "BinaryLoader" });
            if (!string.IsNullOrWhiteSpace(baseAddr)) args.AddRange(new[] { "-loader-baseAddr", baseAddr });
        }
        else args.AddRange(new[] { "-loader-loadLibraries", "false" });

        var psi = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Work,
        };
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add(Path.Combine(GhidraDir!, "support", "analyzeHeadless.bat"));
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["JAVA_HOME"] = JavaDir!;
        var log = new StreamWriter(Log, false) { AutoFlush = true };
        proc = Process.Start(psi)!;
        all.Add(proc);
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (log) log.WriteLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (log) log.WriteLine(e.Data); };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        proc.EnableRaisingEvents = true;
        proc.Exited += (_, _) => { try { lock (log) log.Dispose(); } catch { } };
        started = DateTime.Now;
        State = "Ghidra is analysing… (a few minutes the first time)";
        poll.Start();
        Changed?.Invoke();
    }

    public void Stop()
    {
        if (proc is { HasExited: false }) try { proc.Kill(true); } catch { }
        State = "stopped";
        poll.Stop();
        Changed?.Invoke();
    }

    public static void KillAll()
    {
        foreach (var p in all) try { if (!p.HasExited) p.Kill(true); } catch { }
    }

    void Poll()
    {
        int before = Funcs.Count;
        ReadNew();
        var secs = (int)(DateTime.Now - started).TotalSeconds;
        if (Done) { State = $"done · {Funcs.Count} functions · {secs / 60}:{secs % 60:00}"; poll.Stop(); }
        else if (Funcs.Count > 0 || Total > 0) State = $"decompiling {Funcs.Count} / {Math.Min(Total, 4000)} functions…";
        else if (proc is { HasExited: true })
        {
            State = "Ghidra stopped without results: see " + Log;
            poll.Stop();
        }
        else State = $"Ghidra is analysing… {secs / 60}:{secs % 60:00} (a few minutes the first time)";
        if (Funcs.Count != before || true) Changed?.Invoke();
    }

    void ReadNew()
    {
        if (!File.Exists(Out)) return;
        try
        {
            using var fs = new FileStream(Out, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            fs.Seek(readPos, SeekOrigin.Begin);
            using var sr = new StreamReader(fs);
            string? line;
            while ((line = sr.ReadLine()) != null)
            {
                if (!line.EndsWith('}')) break;   // half-written line: read it next time
                readPos += System.Text.Encoding.UTF8.GetByteCount(line) + 1;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var r = doc.RootElement;
                    switch (r.GetProperty("type").GetString())
                    {
                        case "info":
                            Total = r.GetProperty("total").GetInt32();
                            Language = r.GetProperty("lang").GetString() ?? "";
                            break;
                        case "fn":
                            Funcs.Add(new GFunc(r.GetProperty("name").GetString() ?? "", r.GetProperty("entry").GetString() ?? "",
                                r.GetProperty("size").GetInt64(), r.GetProperty("c").GetString() ?? "", r.GetProperty("asm").GetString() ?? ""));
                            break;
                        case "done":
                            Done = true;
                            break;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    /// The full Ghidra window, on the same project (after the analysis finished).
    public void OpenInGhidra()
    {
        if (!Available) return;
        var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add(Path.Combine(GhidraDir!, "ghidraRun.bat"));
        if (File.Exists(ProjectFile)) psi.ArgumentList.Add(ProjectFile);
        psi.Environment["JAVA_HOME"] = JavaDir!;
        Process.Start(psi);
    }
}
