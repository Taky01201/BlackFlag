// Where BlackFlag keeps things (%APPDATA%\BlackFlag) and the password.
// The password is never stored: only a salted PBKDF2-SHA256 fingerprint to check it, and a second key derived from it
// that encrypts the case notes (AES-GCM). Forgot it → delete %APPDATA%\BlackFlag\config.json (the notes stay locked).
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BlackFlag;

sealed class Config
{
    public string Salt { get; set; } = "";
    public string Hash { get; set; } = "";
    public string KeySalt { get; set; } = "";
    public int Iterations { get; set; } = 300_000;
    public int Fails { get; set; }
    public DateTime LockedUntil { get; set; }
    public List<string> Recent { get; set; } = new();
    public string Layout { get; set; } = "Study";
    /// Per file (sha256): what Ghidra should use for raw firmware ("ARM:LE:32:v5t" + base address).
    public Dictionary<string, string[]> RawSettings { get; set; } = new();
    /// true = every tool open, skipping the Academy ladder (LAYOUT menu).
    public bool AllTools { get; set; }
}

static class Store
{
    /// BLACKFLAG_HOME (testing only) points everything at another folder.
    public static readonly string Dir = Environment.GetEnvironmentVariable("BLACKFLAG_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BlackFlag");
    public static string Cases => Path.Combine(Dir, "cases");
    public static string Layouts => Path.Combine(Dir, "layouts");
    public static string GhidraWork => Path.Combine(Dir, "ghidra");
    static string ConfigFile => Path.Combine(Dir, "config.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Config Config { get; private set; } = new();
    /// The notes key, only in memory after unlocking.
    static byte[]? key;

    public static void Load()
    {
        foreach (var d in new[] { Dir, Cases, Layouts, GhidraWork }) Directory.CreateDirectory(d);
        try { Config = JsonSerializer.Deserialize<Config>(File.ReadAllText(ConfigFile)) ?? new(); } catch { Config = new(); }
    }

    public static void Save() => File.WriteAllText(ConfigFile, JsonSerializer.Serialize(Config, Json));

    public static bool HasPassword => Config.Hash.Length > 0;

    static byte[] Derive(string pass, string saltB64, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pass), Convert.FromBase64String(saltB64), iterations, HashAlgorithmName.SHA256, 32);

    public static void SetPassword(string pass)
    {
        Config.Salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        Config.KeySalt = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        Config.Hash = Convert.ToBase64String(Derive(pass, Config.Salt, Config.Iterations));
        Config.Fails = 0;
        Save();
        key = Derive(pass, Config.KeySalt, Config.Iterations);
    }

    /// null = unlocked; else the reason (wrong / wait).
    public static string? TryUnlock(string pass)
    {
        if (DateTime.Now < Config.LockedUntil)
            return $"Too many tries. Wait {(int)(Config.LockedUntil - DateTime.Now).TotalSeconds + 1} s.";
        var h = Derive(pass, Config.Salt, Config.Iterations);
        if (!CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(Config.Hash)))
        {
            Config.Fails++;
            if (Config.Fails >= 5) { Config.LockedUntil = DateTime.Now.AddMinutes(1); Config.Fails = 0; }
            Save();
            return Config.LockedUntil > DateTime.Now ? "5 wrong tries: locked for 1 minute." : $"Wrong passphrase. {5 - Config.Fails} tries left.";
        }
        Config.Fails = 0;
        Save();
        key = Derive(pass, Config.KeySalt, Config.Iterations);
        return null;
    }

    public static void Lock() => key = null;

    // MARK: case notes, encrypted (nonce 12 + tag 16 + ciphertext)

    static string NotesFile(string sha) => Path.Combine(Cases, sha + ".notes");

    public static string ReadNotes(string sha)
    {
        var f = NotesFile(sha);
        if (key == null || !File.Exists(f)) return "";
        try
        {
            var all = File.ReadAllBytes(f);
            var plain = new byte[all.Length - 28];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(all.AsSpan(0, 12), all.AsSpan(28), all.AsSpan(12, 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch { return "(these notes were saved with another passphrase and can't be opened)"; }
    }

    public static void WriteNotes(string sha, string text)
    {
        if (key == null) return;
        var plain = Encoding.UTF8.GetBytes(text);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        File.WriteAllBytes(NotesFile(sha), nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public static void AddRecent(string path)
    {
        Config.Recent.Remove(path);
        Config.Recent.Insert(0, path);
        if (Config.Recent.Count > 10) Config.Recent.RemoveAt(10);
        Save();
    }

    /// The tools folder next to the app's source tree (C:\Claude\BlackFlag\tools), found by walking up from the exe.
    public static string? ToolsDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null)
        {
            var t = Path.Combine(d.FullName, "tools");
            if (Directory.Exists(t) && Directory.GetDirectories(t, "ghidra_*").Length > 0) return t;
            d = d.Parent;
        }
        return null;
    }
}
