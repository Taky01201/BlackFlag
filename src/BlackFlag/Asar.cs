// Electron apps (0.2.0, Taki: "TradingBuddy? I just put the .exe?"): an Electron .exe is Google Chrome's engine; the
// app's own code is a JavaScript archive, resources\app.asar. BlackFlag reads ASAR archives (list + read files, unpacked
// ones from app.asar.unpacked), unfolds minified JavaScript, and scans for keys left in the code (FINDINGS).
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BlackFlag;

sealed record AsarEntry(string Path, long Offset, long Size, bool Unpacked);
sealed record Finding(string Kind, string Where, string Shown, bool Danger, string Explain, long Offset);

sealed partial class Case
{
    public List<AsarEntry> AsarFiles { get; } = new();
    public string? ElectronAsar { get; private set; }
    public List<Finding> Findings { get; } = new();

    /// ASAR: [4][header pickle size][pickle: payload size, json length, json "{\"files\":…}"] then the files.
    bool ReadAsar()
    {
        try
        {
            if (Bytes.Length < 16) return false;
            int headerSize = BitConverter.ToInt32(Bytes, 4);
            int jsonLen = BitConverter.ToInt32(Bytes, 12);
            if (headerSize <= 0 || jsonLen <= 0 || 16 + jsonLen > Bytes.Length) return false;
            var json = Encoding.UTF8.GetString(Bytes, 16, jsonLen);
            if (!json.StartsWith("{\"files\"")) return false;
            long baseOffset = 8 + headerSize;
            using var doc = JsonDocument.Parse(json);
            void Walk(JsonElement files, string prefix)
            {
                foreach (var f in files.EnumerateObject())
                {
                    var path = prefix.Length == 0 ? f.Name : prefix + "/" + f.Name;
                    if (f.Value.TryGetProperty("files", out var sub)) { Walk(sub, path); continue; }
                    long size = f.Value.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                    bool unpacked = f.Value.TryGetProperty("unpacked", out var u) && u.ValueKind == JsonValueKind.True;
                    long off = f.Value.TryGetProperty("offset", out var o) && long.TryParse(o.GetString(), out var ov) ? ov : 0;
                    AsarFiles.Add(new AsarEntry(path, baseOffset + off, size, unpacked));
                }
            }
            Walk(doc.RootElement.GetProperty("files"), "");
            Kind = FileKind.Asar;
            Format = "ASAR (Electron app archive)";
            MadeWith = "JavaScript / web app (Electron)";
            Cpu = "none (JavaScript)";
            Regions.Add(new(0, baseOffset, "ASAR header", "A JSON table of contents: every file's name, size and where its bytes are in this archive.", 1));
            return true;
        }
        catch { return false; }
    }

    /// One file's bytes from the archive (unpacked files live next to it in app.asar.unpacked).
    public byte[] AsarRead(AsarEntry e)
    {
        if (e.Unpacked)
        {
            var f = System.IO.Path.Combine(Path + ".unpacked", e.Path.Replace('/', '\\'));
            return File.Exists(f) ? File.ReadAllBytes(f) : Array.Empty<byte>();
        }
        if (e.Offset < 0 || e.Offset + e.Size > Bytes.Length) return Array.Empty<byte>();
        return Bytes.AsSpan((int)e.Offset, (int)e.Size).ToArray();
    }

    public static bool IsText(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".js" or ".mjs" or ".cjs" or ".json" or ".html" or ".htm" or ".css" or ".ts"
            or ".map" or ".md" or ".txt" or ".yml" or ".yaml" or ".xml" or ".svg" or ".jsx" or ".tsx" or ".vue" or ".cs" or ".sql" or ".env" or "";

    void CheckElectron()
    {
        if (Kind != FileKind.WindowsNative) return;
        var dir = System.IO.Path.GetDirectoryName(Path) ?? "";
        var asar = System.IO.Path.Combine(dir, "resources", "app.asar");
        if (File.Exists(asar) || Strings.Any(s => s.Text.Contains("Electron", StringComparison.Ordinal) && s.Text.Contains("Chrome", StringComparison.Ordinal)))
        {
            MadeWith = "Electron (a website in a Chrome shell)";
            if (File.Exists(asar)) ElectronAsar = asar;
        }
    }

    // MARK: FINDINGS: keys and secrets left in the code

    static readonly (string kind, Regex re)[] SecretPatterns =
    {
        ("JWT", new Regex(@"eyJ[A-Za-z0-9_-]{8,}\.eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}")),
        ("SUPABASE URL", new Regex(@"https://[a-z0-9]{16,24}\.supabase\.co")),
        ("SUPABASE SECRET KEY", new Regex(@"sb_secret_[A-Za-z0-9_-]{20,}")),
        ("SUPABASE PUBLISHABLE KEY", new Regex(@"sb_publishable_[A-Za-z0-9_-]{20,}")),
        ("OPENAI KEY", new Regex(@"sk-(proj-)?[A-Za-z0-9_-]{32,}")),
        ("ANTHROPIC KEY", new Regex(@"sk-ant-[A-Za-z0-9_-]{32,}")),
        ("GOOGLE API KEY", new Regex(@"AIza[0-9A-Za-z_-]{35}")),
        ("GITHUB TOKEN", new Regex(@"gh[pousr]_[A-Za-z0-9]{36,}|github_pat_[A-Za-z0-9_]{40,}")),
        ("STRIPE SECRET KEY", new Regex(@"sk_live_[A-Za-z0-9]{20,}")),
        ("PRIVATE KEY", new Regex(@"-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----")),
        ("DATABASE PASSWORD", new Regex(@"(postgres(ql)?|mysql|mongodb(\+srv)?)://[^:\s""']+:[^@\s""']+@")),
    };

    void ScanSecrets()
    {
        var seen = new HashSet<string>();
        void Scan(string text, string where, long baseOff)
        {
            foreach (var (kind, re) in SecretPatterns)
                foreach (Match m in re.Matches(text))
                {
                    if (!seen.Add(kind + m.Value) || Findings.Count > 300) continue;
                    Findings.Add(Judge(kind, m.Value, where, baseOff + m.Index));
                }
        }
        if (Kind == FileKind.Asar)
        {
            foreach (var e in AsarFiles.Where(e => IsText(e.Path) && e.Size < 30_000_000))
                Scan(Encoding.Latin1.GetString(AsarRead(e)), e.Path, e.Unpacked ? -1 : e.Offset);
        }
        else if (Bytes.Length < 120_000_000) Scan(Encoding.Latin1.GetString(Bytes), Name, 0);
        Findings.Sort((a, b) => b.Danger.CompareTo(a.Danger));
    }

    static string Mask(string s) => s.Length <= 16 ? s : s[..10] + "…" + s[^4..];

    static Finding Judge(string kind, string value, string where, long off)
    {
        switch (kind)
        {
            case "JWT":
                string role = "", iss = "";
                try
                {
                    var p = value.Split('.')[1].Replace('-', '+').Replace('_', '/');
                    p = p.PadRight(p.Length + (4 - p.Length % 4) % 4, '=');
                    using var d = JsonDocument.Parse(Convert.FromBase64String(p));
                    if (d.RootElement.TryGetProperty("role", out var r)) role = r.GetString() ?? "";
                    if (d.RootElement.TryGetProperty("iss", out var i)) iss = i.GetString() ?? "";
                }
                catch { }
                if (role == "service_role")
                    return new("SUPABASE SERVICE_ROLE KEY", where, Mask(value), true,
                        "DANGER. This key skips every security rule of the database (Row Level Security). Anyone who opens this app like you just did can read, change or delete ALL data of ALL users. It must never be inside an app: move it to a server, and make a new one in Supabase (Settings → API) so this one stops working.", off);
                if (role == "anon")
                    return new("SUPABASE ANON KEY", where, Mask(value), false,
                        "Fine. The anon (public) key is MEANT to be inside the app: it only allows what your Row Level Security rules allow. What matters is that RLS is ON for every table, so each user only sees their own rows.", off);
                return new("JWT TOKEN", where, Mask(value), false,
                    $"A signed token (JWT){(role.Length > 0 ? ", role \"" + role + "\"" : "")}{(iss.Length > 0 ? ", from " + iss : "")}. It carries who you are and what you may do. A long-lived token inside an app is worth checking.", off);
            case "SUPABASE URL":
                return new(kind, where, value, false, "The address of the Supabase project (database + login) the app talks to. Normal to find in an app; it's public.", off);
            case "SUPABASE PUBLISHABLE KEY":
                return new(kind, where, Mask(value), false, "Supabase's new public key: like the anon key, it's meant to be in the app (protected by Row Level Security).", off);
            case "SUPABASE SECRET KEY":
                return new(kind, where, Mask(value), true, "DANGER. A Supabase secret key skips all database security. Never inside an app: revoke it in Supabase and use it only on a server.", off);
            case "PRIVATE KEY":
                return new(kind, where, value, true, "A private key inside the file: whoever has the app has the key. Private keys belong on a server or in a secure store, never shipped.", off);
            default:
                return new(kind, where, Mask(value), true,
                    $"DANGER. A secret {kind.ToLowerInvariant()} inside the app. Anyone can pull it out exactly like this and use it on your account (and your bill). Revoke it with the provider and keep it on a server (or ask the user to type their own key).", off);
        }
    }
}

/// Unfolds minified JavaScript so it can be read: new lines after { } ; with indentation. Strings, template literals and
/// comments are left alone. Only for showing; the file is never changed.
static class JsPretty
{
    public static bool LooksMinified(string s)
    {
        int lines = 1;
        foreach (var ch in s) if (ch == '\n') lines++;
        return s.Length / lines > 200;
    }

    public static string Unfold(string s)
    {
        var sb = new StringBuilder(s.Length + s.Length / 8);
        int indent = 0, paren = 0;
        char quote = '\0';
        bool lineComment = false, blockComment = false;
        void NewLine() { sb.Append('\n'); sb.Append(' ', Math.Min(indent, 40) * 2); }
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i], n = i + 1 < s.Length ? s[i + 1] : '\0';
            if (lineComment) { sb.Append(c); if (c == '\n') lineComment = false; continue; }
            if (blockComment) { sb.Append(c); if (c == '*' && n == '/') { sb.Append('/'); i++; blockComment = false; } continue; }
            if (quote != '\0')
            {
                sb.Append(c);
                if (c == '\\' && n != '\0') { sb.Append(n); i++; }
                else if (c == quote) quote = '\0';
                continue;
            }
            switch (c)
            {
                case '"' or '\'' or '`': quote = c; sb.Append(c); break;
                case '/' when n == '/': lineComment = true; sb.Append(c); break;
                case '/' when n == '*': blockComment = true; sb.Append(c); break;
                case '(': paren++; sb.Append(c); break;
                case ')': paren = Math.Max(0, paren - 1); sb.Append(c); break;
                case '{': sb.Append(c); indent++; NewLine(); break;
                case '}': indent = Math.Max(0, indent - 1); NewLine(); sb.Append(c); if (n is not (',' or ';' or ')' or '.')) NewLine(); break;
                case ';': sb.Append(c); if (paren == 0) NewLine(); break;
                case '\n': NewLine(); break;
                case '\r': break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
