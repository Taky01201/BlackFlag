// The ACADEMY: missions = real little programs (missions\src\*.c, built by missions\build.cmd, embedded in BlackFlag),
// plus targets BlackFlag makes itself (firmware) and real Windows programs (field triage).
// Every chapter climbs TRAINING → EASY → MEDIUM → HARD → EXPERT. Hard and Expert use techniques found in real software.
// Starting a mission copies its target into %APPDATA%\BlackFlag\missions\<id>\ with FRESH secrets written into its slots
// (arrays that begin with a marker like "@@BF:PASS@@"), and often a random variant / decoys, so no two tries look alike.
// Only a SHA-256 of each answer is kept (progress.json). Tools (panels) unlock as you go.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BlackFlag;

enum Tier { Training, Easy, Medium, Hard, Expert }

sealed record Question(string Text, string[]? Options, string AnswerHash);

/// One bubble of the guided tour: `Target` = a panel id ("strings") or a part of one ("mission.run").
sealed record TourStep(string Target, string Title, string Body);

sealed record Mission(
    string Id, int Chapter, Tier Tier, string Title, string Target, string Story, string Brief, string Goal,
    string[] Tools, TourStep[] Tour, string[] Hints, string Debrief, int Version = 1, bool Quiz = false);

sealed record Chapter(int No, string Name, string About, bool Built);

sealed class MissionState
{
    public bool Solved { get; set; }
    public int HintsUsed { get; set; }
    public int Tries { get; set; }
    public int Version { get; set; } = 1;
    public string FlagHash { get; set; } = "";
    public List<Question> Questions { get; set; } = new();
    public string Variant { get; set; } = "";
    public DateTime Started { get; set; }
    public DateTime SolvedAt { get; set; }
}

sealed class Progress
{
    public Dictionary<string, MissionState> Missions { get; set; } = new();
}

static partial class Academy
{
    /// Panels everyone has from the start.
    public static readonly string[] BaseTools = { "mission", "overview", "hex", "learn", "notes" };

    public static readonly Dictionary<string, string> ToolNames = new()
    {
        ["mission"] = "MISSION", ["overview"] = "OVERVIEW", ["hex"] = "HEX", ["learn"] = "LEARN", ["notes"] = "NOTES",
        ["strings"] = "STRINGS", ["imports"] = "IMPORTS", ["entropy"] = "ENTROPY MAP", ["transform"] = "TRANSFORM",
        ["asm"] = "ASSEMBLY", ["code"] = "CODE (Ghidra decompiler)",
    };

    /// Which chapter brings a panel that no built mission gives yet.
    public static readonly Dictionary<string, int> LaterTools = new() { ["asm"] = 2, ["code"] = 2 };

    public static readonly Chapter[] Chapters =
    {
        new(1, "EYES", "What is inside a file: text, bytes, sections, imports, encodings, firmware. No code reading yet.", true),
        new(2, "TRANSLATION", "How C turns into assembly. You see a mission's C next to what Ghidra shows.", false),
        new(3, "CRACKING", "if / else, jumps and compares. Patch bytes (on a copy) to open a lock.", false),
        new(4, "LIVE", "Watch a program run: memory and registers, step by step (debugger).", false),
        new(5, "ALGORITHMS", "How keys and licence checks are computed. Work out the logic, build a keygen.", false),
        new(6, "WEB", "A fake web shop runs inside BlackFlag: requests, logins, leaked keys, broken access checks.", false),
        new(7, "MEMORY BUGS", "Overflows and use-after-free on a toy server: crash it, then control it.", false),
        new(8, "REAL-WORLD SIMS", "Fake smart-lock firmware (ARM), a fake Android app, a harmless 'malware' sample.", false),
        new(9, "GRADUATE", "Real legal targets: your own website and devices, CTFs, bug bounty programs.", false),
    };

    public static int TierPoints(Tier t) => t switch { Tier.Training => 50, Tier.Easy => 100, Tier.Medium => 150, Tier.Hard => 250, _ => 400 };
    public static int HintCost(Tier t) => TierPoints(t) / 4;
    public static string TierName(Tier t) => t.ToString().ToUpperInvariant();

    static string ProgressFile => Path.Combine(Store.Dir, "progress.json");
    public static string WorkDir => Path.Combine(Store.Dir, "missions");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static Progress P { get; private set; } = new();
    public static event Action? Changed;

    public static void Load()
    {
        try { P = JsonSerializer.Deserialize<Progress>(File.ReadAllText(ProgressFile)) ?? new(); } catch { P = new(); }
        // a mission that was rebuilt (new version) starts over
        foreach (var m in All)
            if (P.Missions.TryGetValue(m.Id, out var st) && st.Version != m.Version) P.Missions.Remove(m.Id);
    }

    static void Save() { File.WriteAllText(ProgressFile, JsonSerializer.Serialize(P, Json)); Changed?.Invoke(); }

    public static MissionState? State(Mission m) => P.Missions.GetValueOrDefault(m.Id);
    public static bool Solved(Mission m) => State(m)?.Solved == true;

    /// A mission opens when the one before it is solved.
    public static bool Open(Mission m)
    {
        int i = Array.IndexOf(All, m);
        return i == 0 || Solved(All[i - 1]);
    }

    public static Mission? Next => All.FirstOrDefault(m => !Solved(m));

    public static bool ToolUnlocked(string id) =>
        Store.Config.AllTools || BaseTools.Contains(id) || All.Any(m => Open(m) && m.Tools.Contains(id));

    public static string WhereUnlocks(string id)
    {
        var m = All.FirstOrDefault(x => x.Tools.Contains(id));
        if (m != null) return $"mission {m.Id} {m.Title}";
        return LaterTools.TryGetValue(id, out var ch) ? $"chapter {ch}" : "a later chapter";
    }

    // MARK: points and rank (pirate ranks: it's BlackFlag)

    public static int Points(Mission m) => Solved(m) ? Math.Max(TierPoints(m.Tier) / 4, TierPoints(m.Tier) - HintCost(m.Tier) * (State(m)?.HintsUsed ?? 0)) : 0;
    public static int Total => All.Sum(Points);

    static readonly (int pts, string name)[] Ranks =
        { (0, "DECKHAND"), (150, "LOOKOUT"), (400, "GUNNER"), (800, "BOATSWAIN"), (1400, "QUARTERMASTER"), (2500, "FIRST MATE"), (4000, "CAPTAIN") };

    public static string Rank => Ranks.Last(r => Total >= r.pts).name;
    public static string NextRank => Ranks.FirstOrDefault(r => r.pts > Total) is { name: not null } n ? $"{n.pts - Total} pts to {n.name}" : "top rank";

    // MARK: starting a mission (fresh copy + fresh secrets)

    public static string TargetPath(Mission m) => Path.Combine(WorkDir, m.Id, m.Target);

    /// Makes the target if it isn't there yet (or `fresh`: new secrets; hints and tries stay counted).
    public static string Prepare(Mission m, bool fresh = false)
    {
        var path = TargetPath(m);
        var st = State(m);
        if (!fresh && st != null && File.Exists(path) && (st.FlagHash.Length > 0 || st.Questions.Count > 0)) return path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        st ??= new MissionState();
        st.Version = m.Version;
        st.Started = DateTime.Now;
        st.Questions.Clear();
        st.FlagHash = "";
        var flag = $"BF{{{Word()}-{Word()}-{RandomNumberGenerator.GetInt32(0x1000, 0xFFFF):x4}}}";
        string pass = Word() + Word();
        byte[]? exe = null;
        string? answer = null;   // the thing to submit when it isn't a printed flag
        switch (m.Id)
        {
            case "1.1":
                exe = Resource("m11_welcome.exe");
                Patch(exe, "@@BF:PASS@@", Ascii(pass));
                break;

            case "1.2":
            {
                bool backup = RandomNumberGenerator.GetInt32(2) == 1, x86 = RandomNumberGenerator.GetInt32(2) == 1;
                exe = Resource((backup ? "m12b_backup" : "m12a_weather") + (x86 ? "_x86" : "") + ".exe");
                var url = backup ? $"https://{Word()}{Word()}.example/upload" : $"http://{Word()}{Word()}.example/report";
                Patch(exe, "@@BF:URL@@@", Ascii(url));
                st.Variant = (backup ? "backup" : "weather") + (x86 ? " 32-bit" : " 64-bit");
                var pool = new List<Question>
                {
                    new("Is it a 32-bit or a 64-bit program?", new[] { "32-bit", "64-bit" }, Hash(x86 ? "32-bit" : "64-bit")),
                    new("Which section holds the program's code (the instructions the CPU runs)?", new[] { ".data", ".rdata", ".text", ".reloc" }, Hash(".text")),
                    new(backup ? "Which DLL lets it talk to websites (download / upload over the internet)?" : "Which DLL gives it network powers (raw sockets)?",
                        new[] { "KERNEL32.dll", "WS2_32.dll", "WININET.dll", "ADVAPI32.dll" }, Hash(backup ? "WININET.dll" : "WS2_32.dll")),
                    new(backup ? "Which DLL holds its encryption functions (the ones starting with Crypt…)?" : "Which DLL lets it read the Windows registry (Reg… functions)?",
                        new[] { "KERNEL32.dll", "WS2_32.dll", "WININET.dll", "ADVAPI32.dll" }, Hash("ADVAPI32.dll")),
                    new("Which web address would it send data to? (type it exactly)", null, Hash(url)),
                    new("Which Windows function does it use to print text to its window?", new[] { "ReadFile", "WriteFile", "ExitProcess", "GetStdHandle" }, Hash("WriteFile")),
                };
                st.Questions.AddRange(Shuffle(pool).Take(4));
                break;
            }

            case "1.3":
            {
                exe = Resource("m13_mirror.exe");
                var labels = Shuffle(new List<string> { "current", "expired", "test", "2023" }).ToList();
                for (int i = 0; i < 4; i++)
                {
                    var w = labels[i] == "current" ? pass : Word() + Word();
                    Patch(exe, $"@@BF:KEY{i + 1}@@", Ascii($"vault.key.{labels[i]}=" + Rev(w)));
                }
                break;
            }

            case "1.4":
            {
                exe = Resource("m14_shift.exe");
                int k = RandomNumberGenerator.GetInt32(3, 24);
                Patch(exe, "@@BF:PASS@@", Ascii(new string(pass.Select(c => (char)('a' + (c - 'a' + k) % 26)).ToArray())));
                Patch(exe, "@@BF:SHFT@@", new[] { (byte)k });
                break;
            }

            case "1.5":
            {
                exe = Resource("m15_xor.exe");
                var seed = RandomNumberGenerator.GetBytes(24);
                for (int i = 0; i < seed.Length; i++) if (seed[i] == 0) seed[i] = 0x11;
                byte k = (byte)(seed[3] ^ seed[11]);
                if (k == 0 || pass.Any(c => (c ^ k) == 0)) { seed[11] ^= 0x2A; k = (byte)(seed[3] ^ seed[11]); }
                Patch(exe, "@@BF:XPAS@@", pass.Select(c => (byte)(c ^ k)).ToArray());
                Patch(exe, "@@BF:SEED@@", seed);
                break;
            }

            case "1.6":
            {
                exe = Resource("m16_leaky.exe");
                var token = $"cbx_adm_{Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant()}";
                var blocks = Shuffle(new List<string>
                {
                    $"{{\"ads_id\":\"ca-pub-{RandomNumberGenerator.GetInt32(100000, 999999)}\",\"ads_enabled\":true,\"placement\":\"chat_top\"}}",
                    $"{{\"telemetry\":\"https://t.{Word()}.example/v2\",\"sample_rate\":0.25,\"user_hash\":\"{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}\"}}",
                    $"{{\"role\":\"admin\",\"admin_token\":\"{token}\",\"note\":\"remove before release\"}}",
                }).ToList();
                for (int i = 0; i < 3; i++) Patch(exe, $"@@BF:CFG{i + 1}@@", Ascii(Convert.ToBase64String(Encoding.ASCII.GetBytes(blocks[i]))));
                break;
            }

            case "1.7":
                answer = MakeFirmware(path, out var variant);
                st.Variant = variant;
                break;

            case "1.8":
                FieldTriage(path, st);
                break;
        }
        if (exe != null)
        {
            if (!m.Quiz)
            {
                Patch(exe, "@@BF:FLAG@@", Ascii(flag).Select(b => (byte)(b ^ 0x5A)).ToArray(), fill: 0x5A);
                st.FlagHash = Hash(flag);
            }
            File.WriteAllBytes(path, exe);
        }
        if (answer != null) st.FlagHash = Hash(answer);
        P.Missions[m.Id] = st;
        Save();
        return path;
    }

    /// Overwrites a slot (marker + dots, up to its final 0) with `value`, the rest filled with `fill`.
    static void Patch(byte[] exe, string marker, byte[] value, byte fill = 0)
    {
        var mk = Encoding.ASCII.GetBytes(marker);
        int at = exe.AsSpan().IndexOf(mk);
        if (at < 0) throw new Exception("slot " + marker + " missing in the mission file");
        int len = 0;
        while (exe[at + len] != 0) len++;
        if (value.Length > len) throw new Exception("value too long for " + marker);
        for (int i = 0; i < len; i++) exe[at + i] = i < value.Length ? value[i] : fill;
    }

    static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
    static string Rev(string s) => new(s.Reverse().ToArray());
    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.Trim().ToLowerInvariant())));
    static IEnumerable<T> Shuffle<T>(IEnumerable<T> items) => items.OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue));

    static readonly string[] Words =
    {
        "golden", "kraken", "rusty", "anchor", "silent", "parrot", "stormy", "cannon", "salty", "compass", "hidden", "lagoon",
        "black", "pearl", "iron", "hook", "crimson", "tide", "ghost", "ship", "coral", "reef", "thunder", "cove", "midnight",
        "harbor", "copper", "lantern", "shadow", "barrel", "frozen", "island", "wild", "monkey", "lucky", "sabre", "velvet", "rum",
    };
    static string Word() => Words[RandomNumberGenerator.GetInt32(Words.Length)];

    public static byte[] Resource(string name)
    {
        using var s = typeof(Academy).Assembly.GetManifestResourceStream(name) ?? throw new Exception("missing resource " + name);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// The C source shown in the debrief (null for targets BlackFlag makes itself).
    public static string? Source(Mission m)
    {
        var name = m.Id switch
        {
            "1.1" => "m11_welcome.c", "1.2" => (State(m)?.Variant.StartsWith("backup") == true ? "m12b_backup.c" : "m12a_weather.c"),
            "1.3" => "m13_mirror.c", "1.4" => "m14_shift.c", "1.5" => "m15_xor.c", "1.6" => "m16_leaky.c", _ => null,
        };
        return name == null ? null : Encoding.UTF8.GetString(Resource(name));
    }

    // MARK: 1.7 smart-lock firmware (made here: a realistic layout, not a real device's code)

    static string MakeFirmware(string path, out string variant)
    {
        const int size = 0x10000;
        var fw = Enumerable.Repeat((byte)0xFF, size).ToArray();   // erased flash reads FF
        void Put(int at, byte[] b) => Array.Copy(b, 0, fw, at, b.Length);
        void PutS(int at, string s) => Put(at, Encoding.ASCII.GetBytes(s + "\0"));

        // header
        PutS(0, "SLKFW");
        fw[5] = 2; fw[6] = 4; fw[7] = 1;
        PutS(0x10, "SL-200 SMARTLOCK");
        PutS(0x30, "fw 2.4.1 build 2026-09-14");
        // code: Thumb-like 16-bit words from a small set → medium entropy, like real code
        ushort[] ops = { 0xB580, 0xB510, 0xBD80, 0xBD10, 0x4770, 0x2000, 0x2001, 0x6800, 0x6008, 0x4601, 0x4618, 0xF000, 0xF800, 0x2800, 0xD001, 0xD1FA, 0x3001, 0x1C40, 0x4B02, 0x681B };
        for (int a = 0x100; a < 0x5000; a += 2)
        {
            var w = ops[RandomNumberGenerator.GetInt32(ops.Length)];
            if (RandomNumberGenerator.GetInt32(4) == 0) w = (ushort)(w ^ RandomNumberGenerator.GetInt32(0x100));
            fw[a] = (byte)w; fw[a + 1] = (byte)(w >> 8);
        }
        // log / UI strings
        int sa = 0x5000;
        foreach (var s in new[]
        {
            "SL-200 boot ok", "motor: init", "motor: lock", "motor: unlock", "keypad: scan", "pin: verify", "pin: wrong (%d tries left)",
            "lockout: 60 s", "ble: advertising", "ble: paired with %s", "ota: verifying signature", "ota: signature BAD, update refused",
            "service mode: enter service pin", "service_pin=000000 (factory default, disabled since fw 2.0)", "debug_uart=off",
            "cfg: loading config block CFG0", "cfg: inflate", "cfg: json ok",
        }) { PutS(sa, s); sa += s.Length + 1 + RandomNumberGenerator.GetInt32(1, 6); }

        // two blocks at random places: the real config (zlib) and an encrypted OTA blob (pure random: can't be undone)
        int cfgAt = 0x6000 + RandomNumberGenerator.GetInt32(0, 0x30) * 0x100;
        int otaAt = 0xA000 + RandomNumberGenerator.GetInt32(0, 0x30) * 0x100;
        if (RandomNumberGenerator.GetInt32(2) == 1) (cfgAt, otaAt) = (otaAt, cfgAt);
        var pin = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        var json = $"{{\"device\":\"SL-200\",\"owner\":\"{Word()}_{Word()}\",\"wifi_ssid\":\"{Word().ToUpperInvariant()}-{RandomNumberGenerator.GetInt32(10, 99)}\"," +
                   $"\"wifi_pass\":\"{Word()}{RandomNumberGenerator.GetInt32(100, 999)}\",\"service_pin\":\"{pin}\",\"auto_lock_s\":30,\"log_level\":2," +
                   // an access log makes the block big enough to stand out on the entropy map, like a real config + history
                   "\"access_log\":[" + string.Join(",", Enumerable.Range(0, 90).Select(_ =>
                       $"{{\"t\":{RandomNumberGenerator.GetInt32(1_700_000_000, 1_790_000_000)},\"user\":\"{Word()}\",\"via\":\"{(RandomNumberGenerator.GetInt32(3) switch { 0 => "pin", 1 => "ble", _ => "key" })}\",\"ok\":{(RandomNumberGenerator.GetInt32(6) > 0 ? "true" : "false")}}}")) + "]}";
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(Encoding.ASCII.GetBytes(json));
        var cfg = ms.ToArray();
        PutS(cfgAt - 8, "CFG0");
        BitConverter.GetBytes(cfg.Length).CopyTo(fw, cfgAt - 4);
        Put(cfgAt, cfg);
        PutS(otaAt - 8, "OTA1");
        Put(otaAt, RandomNumberGenerator.GetBytes(0x1000));
        File.WriteAllBytes(path, fw);
        variant = $"config at 0x{cfgAt:X}";
        return pin;
    }

    // MARK: 1.8 field triage: a REAL Windows program, questions computed from BlackFlag's own analysis

    static void FieldTriage(string path, MissionState st)
    {
        var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var pick = new[] { "curl.exe", "tar.exe", "ftp.exe", "ping.exe", "whoami.exe", "hostname.exe" }
            .Select(n => Path.Combine(sys, n)).Where(File.Exists).ToList();
        if (pick.Count == 0) throw new Exception("no suitable program found in " + sys);
        var src = pick[RandomNumberGenerator.GetInt32(pick.Count)];
        File.Copy(src, path, true);
        st.Variant = Path.GetFileName(src);
        var c = new Case(path);
        var libs = c.Imports.GroupBy(i => i.Library, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ToList();
        var top = libs.First().Key;
        var libOptions = Shuffle(libs.Take(4).Select(g => g.Key)).ToArray();
        var hot = c.Sections.OrderByDescending(s => s.Entropy).First().Name;
        bool net = c.Imports.Any(i => i.Library.StartsWith("WS2_32", StringComparison.OrdinalIgnoreCase) || i.Library.StartsWith("WININET", StringComparison.OrdinalIgnoreCase) || i.Library.StartsWith("WINHTTP", StringComparison.OrdinalIgnoreCase));
        var pool = new List<Question>
        {
            new($"Is {st.Variant} a 32-bit or a 64-bit program?", new[] { "32-bit", "64-bit" }, Hash(c.Is64 ? "64-bit" : "32-bit")),
            new("How many sections does it have?", null, Hash(c.Sections.Count.ToString())),
            new("Which DLL does it import the MOST functions from?", libOptions, Hash(top)),
            new("Which section has the highest entropy (most random-looking bytes)?", Shuffle(c.Sections.Select(s => s.Name).Distinct()).ToArray(), Hash(hot)),
            new("Does it import a networking DLL (WS2_32 / WININET / WINHTTP)?", new[] { "yes", "no" }, Hash(net ? "yes" : "no")),
        };
        st.Questions.AddRange(pool);
    }

    // MARK: answers

    public static bool SubmitFlag(Mission m, string flag)
    {
        var st = State(m);
        if (st == null || st.Solved) return st?.Solved == true;
        st.Tries++;
        bool ok = st.FlagHash.Length > 0 && Hash(flag) == st.FlagHash;
        if (ok) { st.Solved = true; st.SolvedAt = DateTime.Now; }
        Save();
        return ok;
    }

    public static bool[] SubmitQuiz(Mission m, string[] answers)
    {
        var st = State(m)!;
        st.Tries++;
        var right = st.Questions.Select((q, i) => i < answers.Length && Hash(answers[i]).Equals(q.AnswerHash)).ToArray();
        if (right.All(x => x) && !st.Solved) { st.Solved = true; st.SolvedAt = DateTime.Now; }
        Save();
        return right;
    }

    public static void UseHint(Mission m)
    {
        var st = State(m);
        if (st == null || st.HintsUsed >= m.Hints.Length) return;
        if (!st.Solved) st.HintsUsed++;
        Save();
    }

    public static void Touch() => Changed?.Invoke();
}
