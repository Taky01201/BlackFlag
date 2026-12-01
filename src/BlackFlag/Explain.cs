// The LEARN knowledge: short, plain explanations of what BlackFlag shows. Every panel sends what you click here
// (Bus.Learn), and the Learn panel shows it.
namespace BlackFlag;

sealed record Topic(string Title, string Body);

static class Bus
{
    public static event Action<Topic>? Learned;
    public static event Action<long>? Goto;          // show this file offset in the Hex panel
    public static event Action<string>? Open;        // open another file as a new case (Electron exe → its app.asar)
    public static void OpenFile(string path) => Open?.Invoke(path);
    public static void Learn(Topic t) => Learned?.Invoke(t);
    public static void Learn(string title, string body) => Learned?.Invoke(new Topic(title, body));
    public static void GotoOffset(long off) => Goto?.Invoke(off);
    public static event Action<string>? Picked;      // a string was picked (STRINGS) → TRANSFORM can use it
    public static void Pick(string s) => Picked?.Invoke(s);
}

static class Explain
{
    public static string Section(string name) => name switch
    {
        ".text" => "the code: the machine instructions (or .NET bytecode)",
        ".data" => "global variables that start with a value",
        ".rdata" => "read-only data: constant text, tables, the import list",
        ".bss" => "global variables that start at zero (takes no space in the file)",
        ".rsrc" => "resources: icon, version info, dialogs, pictures",
        ".reloc" => "addresses to fix if Windows loads it at another place",
        ".pdata" => "info for exception handling (64-bit)",
        ".idata" => "the import table: which DLL functions it uses",
        ".edata" => "the export table: functions it offers to others",
        ".tls" => "thread-local storage (can hide code that runs before main!)",
        ".didat" => "delay-loaded imports",
        _ when name.StartsWith("UPX") => "UPX packer: the real code is compressed and unpacks itself when run",
        _ => "custom section: unusual names can be a sign of a packer or protector",
    };

    public static readonly Dictionary<string, string> CapabilityText = new()
    {
        ["NETWORK"] = "It can talk over the network or internet (download, upload, open a server).",
        ["STARTS PROGRAMS"] = "It can launch other programs or commands.",
        ["FILES"] = "It reads, writes or deletes files.",
        ["REGISTRY"] = "It reads or changes Windows settings in the registry (also used for autostart).",
        ["CRYPTO"] = "It encrypts, decrypts or hashes data.",
        ["MEMORY / INJECTION"] = "It works with the memory of other programs: debuggers do this, and so does malware that injects code.",
        ["SPY: KEYS / SCREEN"] = "It can watch the keyboard, the mouse, the clipboard or take screenshots.",
        ["ANTI-DEBUG"] = "It checks whether it's being debugged: programs that don't want to be reverse engineered do this.",
        ["SERVICES / SYSTEM"] = "It controls Windows services, drivers or the system itself.",
        ["WINDOW / UI"] = "It shows windows, buttons and dialogs: a normal desktop program.",
        ["SYSTEM INFO"] = "It asks about the computer: version, user name, time, hardware.",
        ["OTHER"] = "General helpers (memory, text, math).",
    };

    public static string Capability(string lib, string name)
    {
        string s = (lib + "!" + name).ToLowerInvariant();
        bool A(params string[] k) => k.Any(s.Contains);
        if (A("isdebuggerpresent", "checkremotedebugger", "ntqueryinformationprocess", "outputdebugstring")) return "ANTI-DEBUG";
        if (A("writeprocessmemory", "virtualallocex", "createremotethread", "readprocessmemory", "openprocess", "ntmapviewofsection", "queueuserapc")) return "MEMORY / INJECTION";
        if (A("setwindowshookex", "getasynckeystate", "getkeystate", "bitblt", "getclipboard", "keyboard", "screen", "registerrawinput")) return "SPY: KEYS / SCREEN";
        if (A("ws2_32", "wininet", "winhttp", "urlmon", "socket", "connect", "internetopen", "httpsend", "system.net", "httpclient", "kestrel", "aspnetcore", "dns")) return "NETWORK";
        if (A("createprocess", "shellexecute", "winexec", "system.diagnostics.process", "process::start", "createprocessw")) return "STARTS PROGRAMS";
        if (A("regopen", "regset", "regcreate", "regquery", "regdelete", "microsoft.win32.registry", "registrykey")) return "REGISTRY";
        if (A("crypt", "bcrypt", "ncrypt", "system.security.cryptography", "aes", "rsa", "sha256", "hash")) return "CRYPTO";
        if (A("openscmanager", "createservice", "startservice", "advapi32!control", "deviceiocontrol", "ntloaddriver", "adjusttokenprivileges")) return "SERVICES / SYSTEM";
        if (A("createfile", "readfile", "writefile", "deletefile", "copyfile", "movefile", "findfirstfile", "system.io.file", "system.io.directory", "filestream")) return "FILES";
        if (A("user32", "gdi32", "comctl32", "system.windows.forms", "createwindow", "messagebox", "dialogbox", "system.drawing")) return "WINDOW / UI";
        if (A("getcomputername", "getusername", "getversion", "getsysteminfo", "getsystemtime", "environment::", "gettickcount")) return "SYSTEM INFO";
        return "OTHER";
    }

    static readonly Dictionary<string, string> Apis = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CreateProcessW"] = "Starts another program. The first text argument is the program and its command line.",
        ["CreateProcessA"] = "Starts another program (old 'A' = ANSI text version).",
        ["ShellExecuteW"] = "Opens a file, website or program like a double-click would.",
        ["WinExec"] = "Very old way to run a command.",
        ["VirtualAlloc"] = "Asks Windows for a block of memory. With PAGE_EXECUTE rights it can be used to run code built at run time (unpackers do this).",
        ["VirtualAllocEx"] = "Memory INSIDE ANOTHER program. Together with WriteProcessMemory + CreateRemoteThread: classic code injection.",
        ["WriteProcessMemory"] = "Writes into another program's memory.",
        ["CreateRemoteThread"] = "Starts a thread inside another program.",
        ["IsDebuggerPresent"] = "Returns true if a debugger is attached. Programs use it to act differently when you watch them.",
        ["GetProcAddress"] = "Finds a function by name at run time. Lots of it = the program hides which functions it really uses.",
        ["LoadLibraryW"] = "Loads a DLL at run time.",
        ["LoadLibraryA"] = "Loads a DLL at run time.",
        ["RegSetValueExW"] = "Writes a registry value (settings, or autostart under ...\\CurrentVersion\\Run).",
        ["RegOpenKeyExW"] = "Opens a registry key to read or change it.",
        ["InternetOpenW"] = "Starts using the internet functions (WinINet).",
        ["InternetOpenUrlW"] = "Downloads from a web address.",
        ["URLDownloadToFileW"] = "Downloads a file from the internet straight to disk.",
        ["socket"] = "Creates a network connection end point (Winsock).",
        ["connect"] = "Connects to another computer.",
        ["send"] = "Sends data over a network connection.",
        ["recv"] = "Receives data from a network connection.",
        ["SetWindowsHookExW"] = "Hooks into Windows events: with WH_KEYBOARD_LL it sees every key you press (keyloggers).",
        ["GetAsyncKeyState"] = "Checks if a key is pressed right now (games, hotkeys, or keyloggers).",
        ["BitBlt"] = "Copies pixels: used for drawing, and for screenshots.",
        ["CreateFileW"] = "Opens or creates a file (also devices, like a COM port).",
        ["ReadFile"] = "Reads from a file or device.",
        ["WriteFile"] = "Writes to a file or device.",
        ["DeleteFileW"] = "Deletes a file.",
        ["MessageBoxW"] = "Shows a simple popup message.",
        ["ExitProcess"] = "Ends the program.",
        ["GetModuleHandleW"] = "Gets the address of an already loaded DLL (or the program itself).",
        ["CryptEncrypt"] = "Encrypts data (old Windows CryptoAPI).",
        ["BCryptEncrypt"] = "Encrypts data (modern Windows crypto).",
        ["Sleep"] = "Waits. Very long sleeps can be a trick to outwait automatic malware scanners.",
        ["GetTickCount"] = "Milliseconds since Windows started. Also used to detect being slowed down by a debugger.",
    };

    public static Topic Import(Import i)
    {
        Apis.TryGetValue(i.Name, out var api);
        var cap = CapabilityText.GetValueOrDefault(i.Capability, "");
        return new Topic(i.Name, (api ?? $"A function from {i.Library}.") + "\n\nGROUP: " + i.Capability + "\n" + cap +
            "\n\nWHY IMPORTS MATTER: a program asks the system for abilities by name. The list of names tells you what it CAN do, before reading any code.");
    }

    public static Topic StringTag(FoundString s) => new(s.Tag.Length > 0 ? "STRING · " + s.Tag : "STRING",
        (s.Tag switch
        {
            "URL" => "A web address. Where does it connect? Update servers, APIs, or a 'command and control' server for malware.",
            "IP" => "Looks like an IP address (or a version number like 1.2.3.4).",
            "REG" => "A registry path: Windows settings. '...\\CurrentVersion\\Run' = start with Windows.",
            "PATH" => "A file path or file name it uses.",
            "CMD" => "A command line or shell: it may run commands.",
            "CRYPTO" => "Something about encryption, keys or signatures.",
            "EMAIL" => "An e-mail address.",
            "MSG" => "A message for people: error texts and labels are great clues to what this part of the code does.",
            _ => "Readable text inside the file.",
        }) + $"\n\nAt offset 0x{s.Offset:X} ({(s.Wide ? "UTF-16, Windows-style text" : "ASCII")}). Double-click: show it in Hex. In the Code panel, search for it to find the code that uses it.");

    static readonly Dictionary<string, string> Ops = new(StringComparer.OrdinalIgnoreCase)
    {
        // x86
        ["mov"] = "Copy a value: mov dst, src. The most common instruction.",
        ["lea"] = "Compute an address (and store it) without reading memory. Often used for math too.",
        ["push"] = "Put a value on the stack.",
        ["pop"] = "Take a value off the stack.",
        ["call"] = "Call a function (it returns to the next line).",
        ["ret"] = "Return from the function.",
        ["jmp"] = "Jump: continue somewhere else.",
        ["cmp"] = "Compare two values (sets flags for the next jump).",
        ["test"] = "Compare by AND-ing (test eax,eax = is it zero?).",
        ["je"] = "Jump if equal (the last compare was equal / result zero).",
        ["jz"] = "Jump if zero.",
        ["jne"] = "Jump if not equal.",
        ["jnz"] = "Jump if not zero.",
        ["jg"] = "Jump if greater (signed).",
        ["jl"] = "Jump if less (signed).",
        ["ja"] = "Jump if above (unsigned).",
        ["jb"] = "Jump if below (unsigned).",
        ["add"] = "Add.", ["sub"] = "Subtract.", ["xor"] = "Exclusive or. xor eax,eax = set to 0.", ["and"] = "Bitwise AND.", ["or"] = "Bitwise OR.",
        ["shl"] = "Shift bits left (= multiply by 2^n).", ["shr"] = "Shift bits right (= divide by 2^n).",
        ["imul"] = "Multiply (signed).", ["nop"] = "Do nothing (padding).", ["int3"] = "Breakpoint (debuggers use it; also padding between functions).",
        ["syscall"] = "Ask the operating system kernel directly.",
        // ARM
        ["bl"] = "ARM: call a function (branch with link).",
        ["b"] = "ARM: jump (branch).",
        ["bx"] = "ARM: jump to an address in a register (bx lr = return).",
        ["blx"] = "ARM: call, and maybe switch ARM/Thumb mode.",
        ["ldr"] = "ARM: load a value from memory into a register.",
        ["str"] = "ARM: store a register into memory.",
        ["ldm"] = "ARM: load several registers at once.",
        ["stm"] = "ARM: store several registers at once.",
        ["bne"] = "ARM: jump if not equal.",
        ["beq"] = "ARM: jump if equal.",
        ["movs"] = "ARM: move and update the flags.",
        ["cpy"] = "ARM: copy a register.",
    };

    public static Topic Instruction(string line)
    {
        var parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        string op = parts.FirstOrDefault(p => !p.Contains(':') && !System.Text.RegularExpressions.Regex.IsMatch(p, "^[0-9a-fA-F]{6,}$")) ?? "";
        op = op.ToLowerInvariant();
        string baseOp = op.TrimEnd('s');
        var text = Ops.GetValueOrDefault(op) ?? Ops.GetValueOrDefault(baseOp)
                   ?? (op.StartsWith("j") ? "A conditional jump: goes somewhere else only if the last compare matched." : null)
                   ?? (op.StartsWith("b") ? "ARM: a branch (jump), maybe conditional (eq/ne/gt/lt…)." : null)
                   ?? "An instruction. Hover the common ones: mov, call, cmp, jmp (x86) or ldr, str, bl, b (ARM).";
        return new Topic(op.Length > 0 ? op.ToUpperInvariant() : "ASSEMBLY", text +
            "\n\nREADING ASSEMBLY: 90% is three ideas. Move data (mov/ldr/str), call functions (call/bl), and compare + jump (cmp + je/bne).");
    }

    public static Topic Magic(byte[] b, long off)
    {
        if (off != 0 || b.Length < 4) return new Topic("BYTE", $"Offset 0x{off:X}: value 0x{b[Math.Min(off, b.Length - 1)]:X2} = {b[Math.Min(off, b.Length - 1)]}.");
        string m = Convert.ToHexString(b, 0, 4);
        string what = m switch
        {
            _ when m.StartsWith("4D5A") => "4D 5A = \"MZ\": a Windows .exe / .dll. The initials of Mark Zbikowski, who designed the format.",
            "7F454C46" => "7F 'E' 'L' 'F': a Linux / Android program.",
            "504B0304" => "'PK': a ZIP file (also .apk, .jar, .docx). PK = Phil Katz, who invented ZIP.",
            "25504446" => "'%PDF': a PDF document.",
            "89504E47" => "PNG picture.",
            _ => "No well-known magic number here. Firmware dumps often start straight with code (an ARM vector table).",
        };
        return new Topic("MAGIC NUMBER", what + "\n\nThe first bytes of a file usually say what it is. That's how tools (and BlackFlag) recognise files without the extension.");
    }

    public static readonly Topic Entropy = new("WHAT IS ENTROPY?",
        "How random the bytes look, from 0 to 8.\nText and code: about 4–6.\nCompressed or encrypted data: close to 8.\n\nIf most of a program is near 8, it is probably PACKED: the real code is hidden and only unpacks itself in memory when it runs. Malware loves that, but so do some games and protected programs.");
    public static readonly Topic Signed = new("DIGITAL SIGNATURE",
        "A signature proves who made the file and that nobody changed it. Big companies sign their programs. Unsigned is normal for hobby tools (like your own Ghost PC), but suspicious for something that claims to be from Microsoft.");
    public static readonly Topic Welcome = new("WELCOME TO BLACKFLAG",
        "Two rooms:\n\nACADEMY: missions. Each one is a real little program built for you to break. Solve it, paste the flag, get the debrief and your next tool.\n\nLAB: where you work. Open any file (top bar or drag & drop): your mission targets, or your own files. Panels unlock as you climb the Academy.\n\nClick anything in any panel and this LEARN panel explains it.\n\nOnly your own files and devices, and targets made for practice.");
}
