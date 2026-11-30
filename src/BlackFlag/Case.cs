// One investigation = one file. Everything here only READS the file (never runs or changes it).
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BlackFlag;

enum FileKind { WindowsNative, DotNet, Elf, Archive, Document, Image, Firmware, Asar, Unknown }

sealed record Section(string Name, long Offset, long Size, double Entropy, string Meaning);
sealed record Region(long Start, long End, string Name, string Explain, int Shade);
sealed record FoundString(long Offset, string Text, string Tag, bool Wide);
sealed record Import(string Library, string Name, string Capability);

sealed partial class Case
{
    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public byte[] Bytes { get; }
    public string Sha256 { get; }
    public FileKind Kind { get; private set; } = FileKind.Unknown;
    public string Format { get; private set; } = "?";
    public string MadeWith { get; private set; } = "?";
    public string Cpu { get; private set; } = "?";
    public bool Signed { get; private set; }
    public bool Packed { get; private set; }
    public double Entropy { get; private set; }
    public List<double> EntropyMap { get; } = new();
    public int EntropyBlock { get; private set; }
    public List<Section> Sections { get; } = new();
    public List<Region> Regions { get; } = new();
    public List<FoundString> Strings { get; } = new();
    public List<Import> Imports { get; } = new();
    public string Verdict { get; private set; } = "";
    public string VerdictMore { get; private set; } = "";
    public long EntryOffset { get; private set; } = -1;   // file offset of the entry point (native PE), for the disassembler
    public ulong EntryAddress { get; private set; }
    public bool Is64 { get; private set; }

    public Case(string path)
    {
        Path = path;
        Bytes = File.ReadAllBytes(path);
        Sha256 = Convert.ToHexString(SHA256.HashData(Bytes)).ToLowerInvariant();
        Entropy = Shannon(Bytes, 0, Bytes.Length);
        EntropyBlock = Math.Max(256, Bytes.Length / 400);
        for (int i = 0; i < Bytes.Length; i += EntropyBlock) EntropyMap.Add(Shannon(Bytes, i, Math.Min(EntropyBlock, Bytes.Length - i)));
        Identify();
        FindStrings();
        Hints();
        ScanSecrets();
        MakeVerdict();
    }

    public static double Shannon(byte[] b, int start, int len)
    {
        if (len <= 0) return 0;
        Span<int> counts = stackalloc int[256];
        for (int i = start; i < start + len; i++) counts[b[i]]++;
        double h = 0;
        foreach (var c in counts)
        {
            if (c == 0) continue;
            double p = (double)c / len;
            h -= p * Math.Log2(p);
        }
        return h;
    }

    bool Magic(params byte[] m) => Bytes.Length >= m.Length && Bytes.AsSpan(0, m.Length).SequenceEqual(m);

    void Identify()
    {
        if (Magic(0x4D, 0x5A)) { ReadPe(); return; }
        if (Magic(0x04, 0x00, 0x00, 0x00) && ReadAsar()) return;
        if (Magic(0x7F, 0x45, 0x4C, 0x46))
        {
            Kind = FileKind.Elf;
            Format = "ELF";
            Is64 = Bytes.Length > 4 && Bytes[4] == 2;
            ushort machine = Bytes.Length > 0x13 ? BitConverter.ToUInt16(Bytes, 0x12) : (ushort)0;
            Cpu = machine switch { 0x03 => "x86", 0x3E => "x86-64", 0x28 => "ARM", 0xB7 => "ARM64", 0x08 => "MIPS", 0xF3 => "RISC-V", _ => $"machine 0x{machine:X}" };
            MadeWith = "Linux / Android program or library";
            Regions.Add(new(0, Is64 ? 64 : 52, "ELF header", "The ELF header: says 32/64-bit, CPU, and where the program starts.", 2));
            return;
        }
        if (Magic(0x50, 0x4B, 0x03, 0x04)) { Kind = FileKind.Archive; Format = "ZIP"; MadeWith = "ZIP container (also .apk, .jar, .docx)"; Regions.Add(new(0, 30, "ZIP local header", "A ZIP entry header: one per file inside.", 2)); return; }
        if (Magic(0x25, 0x50, 0x44, 0x46)) { Kind = FileKind.Document; Format = "PDF"; MadeWith = "PDF document"; return; }
        if (Magic(0x89, 0x50, 0x4E, 0x47)) { Kind = FileKind.Image; Format = "PNG"; MadeWith = "PNG picture"; return; }
        if (Magic(0xFF, 0xD8, 0xFF)) { Kind = FileKind.Image; Format = "JPEG"; MadeWith = "JPEG picture"; return; }
        // Raw firmware: an ARM vector table starts with branch / LDR PC instructions.
        if (Bytes.Length >= 32)
        {
            // try each byte alignment: dumps sometimes start a few bytes before the table (the Nokia one has FF FF first)
            int arm = 0, at = 0;
            for (int align = 0; align < 4 && arm < 4; align++)
            {
                arm = 0;
                at = align;
                for (int i = align; i + 4 <= Math.Min(64, Bytes.Length); i += 4)
                {
                    uint w = BitConverter.ToUInt32(Bytes, i);
                    if ((w & 0xFF000000) == 0xEA000000 || (w & 0xFFFFF000) == 0xE59FF000) arm++;
                }
            }
            if (arm >= 4) { Kind = FileKind.Firmware; Format = "raw binary"; Cpu = "ARM (32-bit)"; MadeWith = "firmware with an ARM vector table at the start"; Regions.Add(new(at, at + 32, "ARM vector table", "8 jumps the CPU takes on reset, interrupts and errors (E59FF0xx = LDR PC,[PC,#…]). Seeing them at the start means: ARM firmware.", 2)); return; }
        }
        if (System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".bin" or ".img" or ".rom" or ".fw")
        { Kind = FileKind.Firmware; Format = "raw binary"; MadeWith = "raw dump (no file header): tell Ghidra the CPU and base address"; }
    }

    void ReadPe()
    {
        Format = "PE (MZ)";
        int lfanew = Bytes.Length > 0x40 ? BitConverter.ToInt32(Bytes, 0x3C) : 0;
        Regions.Add(new(0, 0x40, "DOS header", "Every Windows .exe starts with 'MZ' (Mark Zbikowski, 1980s). Byte 0x3C points to the real (PE) header.", 1));
        if (lfanew > 0x40 && lfanew < Bytes.Length) Regions.Add(new(0x40, lfanew, "DOS stub", "A tiny old DOS program that only prints \"This program cannot be run in DOS mode\".", 3));
        try
        {
            using var pe = new PEReader(new MemoryStream(Bytes));
            var h = pe.PEHeaders;
            Is64 = h.PEHeader?.Magic == PEMagic.PE32Plus;
            Format = Is64 ? "PE32+ (64-bit)" : "PE32 (32-bit)";
            Cpu = h.CoffHeader.Machine switch
            {
                Machine.Amd64 => "x86-64", Machine.I386 => "x86", Machine.Arm64 => "ARM64", Machine.Arm or Machine.ArmThumb2 or Machine.Thumb => "ARM",
                _ => h.CoffHeader.Machine.ToString(),
            };
            int peEnd = h.PEHeaderStartOffset > 0 ? h.PEHeaderStartOffset + h.CoffHeader.SizeOfOptionalHeader : lfanew + 24;
            Regions.Add(new(lfanew, peEnd, "PE header", "'PE' + the COFF and optional headers: CPU, entry point, how to load it into memory.", 2));
            int secTable = peEnd;
            Regions.Add(new(secTable, secTable + 40 * h.SectionHeaders.Length, "section table", "One 40-byte entry per section: name, where it is in the file and in memory.", 1));
            foreach (var s in h.SectionHeaders)
            {
                long off = s.PointerToRawData, size = s.SizeOfRawData;
                if (off <= 0 || size <= 0 || off >= Bytes.Length) continue;
                size = Math.Min(size, Bytes.Length - off);
                var e = Shannon(Bytes, (int)off, (int)size);
                Sections.Add(new(s.Name, off, size, e, Explain.Section(s.Name)));
                Regions.Add(new(off, off + size, "section " + s.Name, Explain.Section(s.Name), s.Name == ".text" ? 4 : 5));
            }
            var sec = h.PEHeader?.CertificateTableDirectory;
            Signed = sec is { Size: > 0 };
            // packed = a known packer's section, or the CODE section itself looks random (pictures in resources don't count)
            var code = Sections.FirstOrDefault(s => s.Name == ".text") ?? Sections.FirstOrDefault();
            Packed = Sections.Any(s => s.Name.StartsWith("UPX") || s.Name is ".aspack" or ".adata" or ".petite" or ".MPRESS1" or ".themida")
                     || (code != null && code.Entropy > 7.2);
            if (pe.HasMetadata)
            {
                Kind = FileKind.DotNet;
                // .NET keeps its resources (pictures…) inside .text, so entropy says nothing here: only packer / protector marks count
                Packed = Sections.Any(x => x.Name.StartsWith("UPX")) || Bytes.AsSpan().IndexOf("ConfusedByAttribute"u8) >= 0
                         || Bytes.AsSpan().IndexOf(".NET Reactor"u8) >= 0;
                ReadDotNet(pe);
            }
            else
            {
                Kind = FileKind.WindowsNative;
                MadeWith = "native code (C / C++ / Rust / Go…)";
                ReadImports(pe, h);
                int rva = h.PEHeader?.AddressOfEntryPoint ?? 0;
                EntryAddress = (h.PEHeader?.ImageBase ?? 0) + (ulong)rva;
                EntryOffset = RvaToOffset(h, rva);
            }
        }
        catch (Exception ex) { VerdictMore = "The PE header looks broken: " + ex.Message; }
    }

    static long RvaToOffset(PEHeaders h, int rva)
    {
        foreach (var s in h.SectionHeaders)
            if (rva >= s.VirtualAddress && rva < s.VirtualAddress + Math.Max(s.VirtualSize, s.SizeOfRawData))
                return s.PointerToRawData + (rva - s.VirtualAddress);
        return -1;
    }

    void ReadImports(PEReader pe, PEHeaders h)
    {
        var dir = h.PEHeader?.ImportTableDirectory;
        if (dir is not { Size: > 0 }) return;
        long d = RvaToOffset(h, dir.Value.RelativeVirtualAddress);
        if (d < 0) return;
        for (int n = 0; n < 512 && d + 20 <= Bytes.Length; n++, d += 20)
        {
            int oft = BitConverter.ToInt32(Bytes, (int)d), nameRva = BitConverter.ToInt32(Bytes, (int)d + 12), ft = BitConverter.ToInt32(Bytes, (int)d + 16);
            if (nameRva == 0) break;
            var lib = CString(RvaToOffset(h, nameRva));
            long t = RvaToOffset(h, oft != 0 ? oft : ft);
            if (t < 0) continue;
            int step = Is64 ? 8 : 4;
            for (int k = 0; k < 4096 && t + step <= Bytes.Length; k++, t += step)
            {
                ulong v = Is64 ? BitConverter.ToUInt64(Bytes, (int)t) : BitConverter.ToUInt32(Bytes, (int)t);
                if (v == 0) break;
                bool ordinal = Is64 ? (v & 0x8000000000000000) != 0 : (v & 0x80000000) != 0;
                string name = ordinal ? $"#{v & 0xFFFF}" : CString(RvaToOffset(h, (int)(v & 0x7FFFFFFF)) + 2);
                Imports.Add(new(lib, name, Explain.Capability(lib, name)));
            }
        }
    }

    void ReadDotNet(PEReader pe)
    {
        var md = pe.GetMetadataReader();
        MadeWith = "C# / .NET (managed code)";
        foreach (var ah in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            try
            {
                var a = md.GetCustomAttribute(ah);
                if (a.Constructor.Kind != HandleKind.MemberReference) continue;
                var mr = md.GetMemberReference((MemberReferenceHandle)a.Constructor);
                var tr = md.GetTypeReference((TypeReferenceHandle)mr.Parent);
                if (md.GetString(tr.Name) != "TargetFrameworkAttribute") continue;
                var blob = md.GetBlobReader(a.Value);
                blob.ReadUInt16();
                var fw = blob.ReadSerializedString() ?? "";
                var m = Regex.Match(fw, @"Version=v([\d.]+)");
                MadeWith = (fw.StartsWith(".NETFramework") ? ".NET Framework " : ".NET ") + (m.Success ? m.Groups[1].Value : "") + " (C#)";
            }
            catch { }
        }
        // what it uses from .NET, as "imports": Namespace.Type::Member
        var seen = new HashSet<string>();
        foreach (var h in md.MemberReferences)
        {
            try
            {
                var mr = md.GetMemberReference(h);
                if (mr.Parent.Kind != HandleKind.TypeReference) continue;
                var tr = md.GetTypeReference((TypeReferenceHandle)mr.Parent);
                var ns = md.GetString(tr.Namespace);
                var full = (ns.Length > 0 ? ns + "." : "") + md.GetString(tr.Name);
                var member = md.GetString(mr.Name);
                if (!seen.Add(full + "::" + member)) continue;
                Imports.Add(new(full, member, Explain.Capability(full, member)));
            }
            catch { }
        }
    }

    string CString(long off)
    {
        if (off < 0 || off >= Bytes.Length) return "?";
        int end = (int)off;
        while (end < Bytes.Length && Bytes[end] != 0 && end - off < 256) end++;
        return Encoding.ASCII.GetString(Bytes, (int)off, end - (int)off);
    }

    // MARK: strings

    static readonly (string tag, Regex re)[] Tags =
    {
        ("URL", new Regex(@"(https?|ftp|wss?)://|www\.", RegexOptions.IgnoreCase)),
        ("IP", new Regex(@"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b")),
        ("REG", new Regex(@"HKEY_|Software\\|SYSTEM\\CurrentControlSet|HKLM|HKCU", RegexOptions.IgnoreCase)),
        ("CRYPTO", new Regex(@"BEGIN [A-Z ]*KEY|\bAES\b|\bRSA\b|\bSHA-?(1|256|512)\b|\bmd5\b|signature", RegexOptions.IgnoreCase)),
        ("CMD", new Regex(@"\b(cmd(\.exe)?|powershell|bash|/bin/sh)\b|\.bat\b|\s--[a-z]", RegexOptions.IgnoreCase)),
        ("PATH", new Regex(@"[A-Za-z]:\\|%[A-Z]+%|\\\\|/usr/|/etc/|/data/|\.(dll|exe|sys|so|json|xml|ini|cfg|log)\b", RegexOptions.IgnoreCase)),
        ("EMAIL", new Regex(@"[\w.+-]+@[\w-]+\.[\w.]+")),
    };

    void FindStrings()
    {
        const int min = 5, max = 150_000;
        var b = Bytes;
        // ASCII
        int start = -1;
        for (int i = 0; i <= b.Length && Strings.Count < max; i++)
        {
            bool p = i < b.Length && b[i] >= 0x20 && b[i] < 0x7F;
            if (p) { if (start < 0) start = i; continue; }
            if (start >= 0 && i - start >= min) Add(start, Encoding.ASCII.GetString(b, start, Math.Min(i - start, 400)), false);
            start = -1;
        }
        // UTF-16 LE (Windows text)
        start = -1;
        for (int i = 0; i + 1 <= b.Length && Strings.Count < max; i += 2)
        {
            bool p = i + 1 < b.Length && b[i] >= 0x20 && b[i] < 0x7F && b[i + 1] == 0;
            if (p) { if (start < 0) start = i; continue; }
            if (start >= 0 && (i - start) / 2 >= min) Add(start, Encoding.Unicode.GetString(b, start, Math.Min(i - start, 800)), true);
            start = -1;
        }
        Strings.Sort((x, y) => x.Offset.CompareTo(y.Offset));
    }

    static readonly Regex Wordy = new(@"[A-Za-z]{3}|\d{3}");

    void Add(long off, string s, bool wide)
    {
        if (!Wordy.IsMatch(s)) return;   // random bytes that happen to be printable ("X )UU")
        if (s.GroupBy(ch => ch).Max(g => g.Count()) > s.Length * 0.6) return;   // filler like "3333333333"
        string tag = "";
        foreach (var (t, re) in Tags) if (re.IsMatch(s)) { tag = t; break; }
        if (tag == "" && s.Contains(' ') && s.Count(char.IsLetter) >= 8) tag = "MSG";
        Strings.Add(new(off, s, tag, wide));
    }

    void Hints()
    {
        CheckElectron();
        if (Kind != FileKind.WindowsNative && Kind != FileKind.Elf && Kind != FileKind.Firmware) return;
        bool Has(string s) => Strings.Any(x => x.Text.Contains(s, StringComparison.OrdinalIgnoreCase));
        if (Has("Go build ID") || Has("runtime.gopanic")) MadeWith = "Go";
        else if (Has("rustc") || Has("/rustc/")) MadeWith = "Rust";
        else if (Has("_MEIPASS") || Has("PyInstaller")) MadeWith = "Python, packed with PyInstaller";
        else if (Has("Electron") && Has("chrome")) MadeWith = "Electron (a web app in a Chrome shell)";
        else if (Imports.Any(i => i.Library.StartsWith("VCRUNTIME", StringComparison.OrdinalIgnoreCase) || i.Library.StartsWith("MSVCP", StringComparison.OrdinalIgnoreCase)))
            MadeWith = "C / C++ (Microsoft Visual C++)";
        else if (Has("mingw")) MadeWith = "C / C++ (MinGW / GCC)";
        else if (Has("Borland") || Has("Embarcadero")) MadeWith = "Delphi";
        if (Kind == FileKind.Firmware && Has("Nucleus")) MadeWith += " · Nucleus RTOS (feature phones)";
    }

    void MakeVerdict()
    {
        string size = Bytes.Length > 1_048_576 ? $"{Bytes.Length / 1048576.0:0.0} MB" : $"{Bytes.Length / 1024.0:0} KB";
        Verdict = Kind switch
        {
            FileKind.DotNet => $"A Windows program written in C# ({MadeWith.Replace(" (C#)", "")}).{(Packed ? " Looks PACKED." : " Not packed.")}",
            FileKind.WindowsNative => $"A Windows {(Is64 ? "64" : "32")}-bit program, {MadeWith}.{(Packed ? " Looks PACKED (hidden code)." : " Not packed.")}",
            FileKind.Elf => $"A Linux/Android program ({Cpu}, {(Is64 ? "64" : "32")}-bit).",
            FileKind.Firmware => $"Raw firmware ({Cpu}). {MadeWith}.",
            FileKind.Archive => "A ZIP container. Unzip it and look at the files inside.",
            FileKind.Asar => $"An Electron app's code archive (ASAR): {AsarFiles.Count:N0} files, {AsarFiles.Count(f => f.Path.EndsWith(".js"))} JavaScript.",
            FileKind.Document => "A PDF document.",
            FileKind.Image => $"A {Format} picture.",
            _ => "Unknown format: no known header at the start. Look at the strings and the entropy map.",
        } + $" ({size})";
        VerdictMore = Kind switch
        {
            FileKind.DotNet => ".NET keeps names inside the file, so the Code panel shows almost the original C# (ILSpy engine). Native programs go to Ghidra instead.",
            FileKind.WindowsNative => "Machine code: the Code panel sends it to Ghidra, which turns it back into C-like code. The Assembly panel shows the first instructions right away.",
            FileKind.Firmware => "No header tells the CPU or load address: Ghidra needs both (Code panel). For the Nokia dump: ARM, base 0x10000000.",
            FileKind.Elf => "Ghidra can decompile it (Code panel).",
            FileKind.Asar => "Electron apps are websites in a Chrome shell: this archive holds the real code, as JavaScript. Code panel = browse the files (minified code is unfolded). Overview = FINDINGS (keys left in the code).",
            _ => VerdictMore,
        };
        if (ElectronAsar != null)
        {
            Verdict = $"An Electron app: this .exe is Google Chrome's engine (~{Bytes.Length / 1048576} MB), not the app's own code.";
            VerdictMore = "The app's real code (JavaScript) is in resources/app.asar next to it. Open that one (button below). Don't run Ghidra on this .exe: it would decompile Chrome for hours.";
        }
    }
}
