// The ACADEMY: missions = real little programs (missions\src\*.c, built by missions\build.cmd, embedded in BlackFlag).
// Starting a mission copies its .exe into %APPDATA%\BlackFlag\missions\<id>\ and writes FRESH secrets into its slots
// (arrays that begin with a marker like "@@BF:PASS@@"), so every try has its own password and flag.
// Only a SHA-256 of each answer is kept (progress.json), so the answer isn't sitting in a file next to the target.
// Tools (panels) unlock as you go: each mission brings the tool you need for it.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BlackFlag;

sealed record Question(string Text, string[]? Options, string AnswerHash);

sealed record Mission(
    string Id, int Chapter, string Title, string Resource, string Target, string Story, string Goal,
    string[] Tools, string[] Hints, string Debrief, bool Quiz = false);

sealed record Chapter(int No, string Name, string About, bool Built);

sealed class MissionState
{
    public bool Solved { get; set; }
    public int HintsUsed { get; set; }
    public int Tries { get; set; }
    public string FlagHash { get; set; } = "";
    public List<Question> Questions { get; set; } = new();
    public DateTime Started { get; set; }
    public DateTime SolvedAt { get; set; }
}

sealed class Progress
{
    public Dictionary<string, MissionState> Missions { get; set; } = new();
}

static class Academy
{
    /// Panels everyone has from the start.
    public static readonly string[] BaseTools = { "mission", "overview", "hex", "learn", "notes" };

    public static readonly Dictionary<string, string> ToolNames = new()
    {
        ["mission"] = "MISSION", ["overview"] = "OVERVIEW", ["hex"] = "HEX", ["learn"] = "LEARN", ["notes"] = "NOTES",
        ["strings"] = "STRINGS", ["imports"] = "IMPORTS", ["entropy"] = "ENTROPY MAP", ["transform"] = "TRANSFORM",
        ["asm"] = "ASSEMBLY", ["code"] = "CODE (Ghidra decompiler)",
    };

    /// Which chapter brings a panel that no Chapter 1 mission gives yet.
    public static readonly Dictionary<string, int> LaterTools = new() { ["asm"] = 2, ["code"] = 2 };

    public static readonly Chapter[] Chapters =
    {
        new(1, "EYES", "What is inside a file: text, bytes, sections, imports. No code reading yet.", true),
        new(2, "TRANSLATION", "How C turns into assembly. You see a mission's C next to what Ghidra shows.", false),
        new(3, "CRACKING", "if / else, jumps and compares. Patch one byte to open a lock.", false),
        new(4, "LIVE", "Watch a program run: memory and registers, step by step (debugger).", false),
        new(5, "ALGORITHMS", "How keys and licence checks are computed. Work out the logic, build a keygen.", false),
        new(6, "WEB", "A fake web shop runs inside BlackFlag: requests, logins, leaked keys, broken access checks.", false),
        new(7, "MEMORY BUGS", "Overflows and use-after-free on a toy server: crash it, then control it.", false),
        new(8, "REAL-WORLD SIMS", "Fake smart-lock firmware (ARM), a fake Android app, a harmless 'malware' sample.", false),
        new(9, "GRADUATE", "Real legal targets: your own website and devices, CTFs, bug bounty programs.", false),
    };

    public static readonly Mission[] All =
    {
        new("1.1", 1, "WELCOME MAT", "m11_welcome", "vault01.exe",
            "A tiny vault program asks for a password. Whoever wrote it was in a hurry.",
            "Get the vault to open and print its flag. Paste the flag below.",
            new[] { "strings" },
            new[]
            {
                "A program can only compare your password with something it already has. Where would that something be?",
                "Open STRINGS. It lists every readable piece of text in the file. Look near the vault's own messages, and for anything that doesn't look like a message.",
                "One string is a strange, made-up looking word that the program never prints. Press ▶ RUN TARGET and type exactly that.",
            },
            "The password sat in the file as plain text, so anyone with a strings tool reads it in seconds.\n\n" +
            "HOW REAL PROGRAMS DO IT RIGHT: they never keep the password itself. They keep a HASH (a one-way fingerprint, like the one " +
            "BlackFlag's own passphrase uses), hash what you type, and compare the fingerprints. Even if you find the hash, you can't turn it back.\n\n" +
            "This exact bug is still found in real routers, apps and games: \"hardcoded credentials\"."),

        new("1.2", 1, "ANATOMY", "m12_anatomy", "weather.exe",
            "A 'weather station' program. Nothing to crack: a doctor's check-up. Read the file's anatomy.",
            "Answer the 4 questions about the file. Everything is visible without running it.",
            new[] { "imports", "entropy" },
            new[]
            {
                "OVERVIEW tells you the format and the CPU. SECTIONS are the file's rooms: one holds the code, others hold data.",
                "IMPORTS shows which Windows libraries (DLLs) the program asks for. Each DLL is a set of powers: files, network, registry…",
                "Web addresses are text. STRINGS has a URL filter.",
            },
            "You just did TRIAGE: the first 5 minutes of every real investigation. Without reading a line of code you know it's a 64-bit " +
            "Windows program, it wants network powers (WS2_32 = Windows Sockets) and the registry (ADVAPI32), and which server it talks to.\n\n" +
            "Malware analysts do exactly this first: imports + strings often tell you 80% of what a program does.\n\n" +
            "TRICK IN THIS ONE: the program imports the network but only uses it in a branch that can never run. Imports show what a " +
            "program CAN do, not what it WILL do. To know that, you read the code (chapter 2).", Quiz: true),

        new("1.3", 1, "MIRROR", "m13_mirror", "vault02.exe",
            "Vault 01's author got told off. The new vault 'hides' the password.",
            "Open the vault and paste the flag.",
            Array.Empty<string>(),
            new[]
            {
                "Strings again. Is there a word that looks like a password, just… wrong?",
                "Read it from right to left.",
                "Type the reversed word into the running vault.",
            },
            "The program flips what you type and compares it with a flipped password. That is OBFUSCATION: making something harder to " +
            "read, not impossible. Anything a program can undo by itself, you can undo too, because the recipe is in the program.\n\n" +
            "Rule to remember: hiding ≠ protecting. Real protection needs a secret the program does NOT have (a hash, or a server that checks)."),

        new("1.4", 1, "CAESAR", "m14_shift", "vault03.exe",
            "Vault 03 moves every letter of its password forward in the alphabet by a secret number.",
            "Find the real password, open the vault, paste the flag.",
            new[] { "transform" },
            new[]
            {
                "Find the gibberish word in STRINGS. Only letters, no spaces: that's the shifted password.",
                "There are only 25 possible shifts. Paste the word into TRANSFORM → Caesar: it shows all 25 at once.",
                "One line of the 25 is two English words. That's the password. (The shift number is also in the file, as a single byte right after… look in HEX.)",
            },
            "A Caesar shift has only 25 keys, so trying them all (BRUTE FORCE) takes a second. Real encryption has so many keys that " +
            "trying them all would take longer than the universe has existed. That's the whole difference.\n\n" +
            "You also used the program's own hint (\"two English words\"): in real reversing, the program's messages are clues too.\n\n" +
            "CHAPTER 1 DONE: you can read a file's anatomy, find text, and undo simple hiding. Next: reading the CODE itself."),
    };

    static string ProgressFile => Path.Combine(Store.Dir, "progress.json");
    public static string WorkDir => Path.Combine(Store.Dir, "missions");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static Progress P { get; private set; } = new();
    public static event Action? Changed;

    public static void Load()
    {
        try { P = JsonSerializer.Deserialize<Progress>(File.ReadAllText(ProgressFile)) ?? new(); } catch { P = new(); }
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

    /// Which mission brings a tool (for the lock text).
    public static string WhereUnlocks(string id)
    {
        var m = All.FirstOrDefault(x => x.Tools.Contains(id));
        if (m != null) return $"mission {m.Id} {m.Title}";
        return LaterTools.TryGetValue(id, out var ch) ? $"chapter {ch}" : "a later chapter";
    }

    // MARK: points and rank (pirate ranks: it's BlackFlag)

    public static int Points(Mission m) => Solved(m) ? Math.Max(25, 100 - 25 * (State(m)?.HintsUsed ?? 0)) : 0;
    public static int Total => All.Sum(Points);

    static readonly (int pts, string name)[] Ranks =
        { (0, "DECKHAND"), (150, "LOOKOUT"), (350, "GUNNER"), (700, "BOATSWAIN"), (1200, "QUARTERMASTER"), (2000, "FIRST MATE"), (3200, "CAPTAIN") };

    public static string Rank => Ranks.Last(r => Total >= r.pts).name;
    public static string NextRank => Ranks.FirstOrDefault(r => r.pts > Total) is { name: not null } n ? $"{n.pts - Total} pts to {n.name}" : "top rank";

    // MARK: starting a mission (fresh copy + fresh secrets)

    public static string TargetPath(Mission m) => Path.Combine(WorkDir, m.Id, m.Target);

    /// Makes the target if it isn't there yet (or `fresh`: new secrets, hints and tries stay counted).
    public static string Prepare(Mission m, bool fresh = false)
    {
        var path = TargetPath(m);
        var st = State(m);
        if (!fresh && st != null && File.Exists(path) && (st.FlagHash.Length > 0 || st.Questions.Count > 0)) return path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = Resource($"{m.Resource}.exe");
        st ??= new MissionState();
        st.Started = DateTime.Now;
        st.Questions.Clear();
        st.FlagHash = "";
        var flag = $"BF{{{Word()}-{Word()}-{RandomNumberGenerator.GetInt32(0x1000, 0xFFFF):x4}}}";
        var pass = Word() + Word();
        switch (m.Id)
        {
            case "1.1":
                Patch(bytes, "@@BF:PASS@@", Encoding.ASCII.GetBytes(pass));
                break;
            case "1.3":
                Patch(bytes, "@@BF:PASS@@", Encoding.ASCII.GetBytes(new string(pass.Reverse().ToArray())));
                break;
            case "1.4":
                int k = RandomNumberGenerator.GetInt32(3, 24);
                Patch(bytes, "@@BF:PASS@@", Encoding.ASCII.GetBytes(new string(pass.Select(c => (char)('a' + (c - 'a' + k) % 26)).ToArray())));
                Patch(bytes, "@@BF:SHFT@@", new[] { (byte)k });
                break;
            case "1.2":
                var url = $"http://{Word()}{Word()}.example/report";
                Patch(bytes, "@@BF:URL@@@", Encoding.ASCII.GetBytes(url));
                st.Questions.Add(new("Is it a 32-bit or a 64-bit program?", new[] { "32-bit", "64-bit" }, Hash("64-bit")));
                st.Questions.Add(new("Which section holds the program's code?", new[] { ".data", ".rdata", ".text", ".pdata" }, Hash(".text")));
                st.Questions.Add(new("Which DLL gives it network powers?", new[] { "KERNEL32.dll", "WS2_32.dll", "ADVAPI32.dll" }, Hash("WS2_32.dll")));
                st.Questions.Add(new("Which web address would it report to? (type it)", null, Hash(url)));
                break;
        }
        if (!m.Quiz)
        {
            Patch(bytes, "@@BF:FLAG@@", Encoding.ASCII.GetBytes(flag).Select(b => (byte)(b ^ 0x5A)).ToArray(), fill: 0x5A);
            st.FlagHash = Hash(flag);
        }
        File.WriteAllBytes(path, bytes);
        P.Missions[m.Id] = st;
        Save();
        return path;
    }

    /// Overwrites a 48-byte slot (marker + dots + NUL) with `value`, the rest filled with `fill`.
    static void Patch(byte[] exe, string marker, byte[] value, byte fill = 0)
    {
        var mk = Encoding.ASCII.GetBytes(marker);
        int at = exe.AsSpan().IndexOf(mk);
        if (at < 0) throw new Exception("slot " + marker + " missing in the mission file");
        if (value.Length > 47) throw new Exception("value too long for " + marker);
        for (int i = 0; i < 48; i++) exe[at + i] = i < value.Length ? value[i] : fill;
    }

    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.Trim().ToLowerInvariant())));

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

    public static string Source(Mission m) => Encoding.UTF8.GetString(Resource($"{m.Resource}.c"));

    // MARK: answers

    /// true = solved now.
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

    /// Returns which answers were right; solved when all are.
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
