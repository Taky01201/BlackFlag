// BlackFlag's own terminal (0.3.0): runs a program in a Windows pseudo console (ConPTY, the API Windows Terminal is
// built on) and draws its output itself: a small VT/xterm emulator (cursor moves, erase, colours, scroll regions,
// alternate screen, cursor-position replies). Keys are sent back as VT sequences. Enough for Claude Code's screen.
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace BlackFlag;

sealed class ConPty : IDisposable
{
    IntPtr hpc;
    SafeFileHandle? inWrite, outRead;
    FileStream? input;
    public Process2? Proc { get; private set; }
    public event Action<byte[], int>? Output;
    public event Action? Exited;

    public sealed class Process2 { public int Pid; public IntPtr Handle; }

    public void Start(string commandLine, string dir, short cols, short rows, IDictionary<string, string> env)
    {
        if (!CreatePipe(out var inRead, out var inW, IntPtr.Zero, 0) || !CreatePipe(out var outR, out var outWrite, IntPtr.Zero, 0))
            throw new Exception("CreatePipe failed");
        inWrite = inW;
        outRead = outR;
        int hr = CreatePseudoConsole(new COORD { X = cols, Y = rows }, inRead, outWrite, 0, out hpc);
        if (hr != 0) throw new Exception($"CreatePseudoConsole failed (0x{hr:X})");
        inRead.Dispose();
        outWrite.Dispose();

        var si = new STARTUPINFOEX();
        si.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
        IntPtr size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        si.lpAttributeList = Marshal.AllocHGlobal(size);
        if (!InitializeProcThreadAttributeList(si.lpAttributeList, 1, 0, ref size)) throw new Exception("attribute list failed");
        if (!UpdateProcThreadAttribute(si.lpAttributeList, 0, (IntPtr)0x00020016, hpc, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
            throw new Exception("pseudo console attribute failed");

        var block = new StringBuilder();
        foreach (var kv in env.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) block.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        block.Append('\0');
        var envPtr = Marshal.StringToHGlobalUni(block.ToString());
        const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000, CREATE_UNICODE_ENVIRONMENT = 0x00000400;
        if (!CreateProcessW(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT,
                envPtr, dir, ref si, out var pi))
            throw new Exception("CreateProcess failed: " + Marshal.GetLastWin32Error());
        Marshal.FreeHGlobal(envPtr);
        CloseHandle(pi.hThread);
        Proc = new Process2 { Pid = pi.dwProcessId, Handle = pi.hProcess };
        input = new FileStream(inWrite, FileAccess.Write);

        new Thread(() =>
        {
            using var fs = new FileStream(outRead, FileAccess.Read);
            var buf = new byte[16384];
            try { int n; while ((n = fs.Read(buf, 0, buf.Length)) > 0) Output?.Invoke(buf, n); } catch { }
        }) { IsBackground = true, Name = "conpty-out" }.Start();
        new Thread(() => { WaitForSingleObject(pi.hProcess, 0xFFFFFFFF); Exited?.Invoke(); }) { IsBackground = true, Name = "conpty-wait" }.Start();
    }

    public void Write(string s)
    {
        if (input == null) return;
        var b = Encoding.UTF8.GetBytes(s);
        try { input.Write(b, 0, b.Length); input.Flush(); } catch { }
    }

    public void Resize(short cols, short rows) { if (hpc != IntPtr.Zero) ResizePseudoConsole(hpc, new COORD { X = cols, Y = rows }); }

    public void Kill()
    {
        if (Proc != null) try { System.Diagnostics.Process.GetProcessById(Proc.Pid).Kill(true); } catch { }
    }

    public void Dispose()
    {
        Kill();
        try { input?.Dispose(); } catch { }
        if (hpc != IntPtr.Zero) { ClosePseudoConsole(hpc); hpc = IntPtr.Zero; }
    }

    [StructLayout(LayoutKind.Sequential)] struct COORD { public short X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string? lpReserved, lpDesktop, lpTitle; public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags; public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError; }
    [StructLayout(LayoutKind.Sequential)] struct STARTUPINFOEX { public STARTUPINFO StartupInfo; public IntPtr lpAttributeList; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CreatePipe(out SafeFileHandle r, out SafeFileHandle w, IntPtr sa, int size);
    [DllImport("kernel32.dll")] static extern int CreatePseudoConsole(COORD size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr hpc);
    [DllImport("kernel32.dll")] static extern int ResizePseudoConsole(IntPtr hpc, COORD size);
    [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr hpc);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attr, IntPtr value, IntPtr size, IntPtr prev, IntPtr ret);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string? app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFOEX si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
}

/// The screen: a grid of cells + a VT parser feeding it, drawn in BlackFlag's colours.
sealed class TerminalView : Control
{
    struct Cell { public char Ch; public int Fg, Bg; public bool Bold, Inverse; }
    const int DefFg = -1, DefBg = -2;

    Cell[,] main = new Cell[24, 80], alt = new Cell[24, 80];
    Cell[,] buf;
    readonly List<Cell[]> scrollback = new();
    int rows = 24, cols = 80, cx, cy, savedX, savedY, top, bottom = 23, scrollOffset;
    bool wrapPending, cursorVisible = true, altScreen, appCursor, bracketedPaste;
    int curFg = DefFg, curBg = DefBg;
    bool curBold, curInverse;
    readonly Decoder utf8 = Encoding.UTF8.GetDecoder();
    readonly object gate = new();
    enum St { Ground, Esc, Csi, Osc, Charset }
    St state;
    readonly StringBuilder param = new();
    char privateMark;
    int charW = 9, charH = 18;
    public ConPty? Pty;
    public event Action<int, int>? SizeChanged2;
    readonly System.Windows.Forms.Timer blink = new() { Interval = 530 };
    bool blinkOn = true;
    bool dirty;

    static readonly Color[] Ansi =
    {
        Color.FromArgb(12, 12, 12), Color.FromArgb(220, 90, 90), Color.FromArgb(120, 200, 120), Color.FromArgb(220, 190, 100),
        Color.FromArgb(110, 150, 220), Color.FromArgb(190, 120, 200), Color.FromArgb(100, 190, 200), Color.FromArgb(190, 190, 190),
        Color.FromArgb(110, 110, 110), Color.FromArgb(255, 120, 120), Color.FromArgb(150, 230, 150), Color.FromArgb(240, 215, 130),
        Color.FromArgb(140, 180, 255), Color.FromArgb(220, 150, 230), Color.FromArgb(130, 220, 230), Color.FromArgb(235, 235, 235),
    };

    public TerminalView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(6, 6, 6);
        Font = T.F(14);
        buf = main;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        Clear(main);
        Clear(alt);
        blink.Tick += (_, _) => { blinkOn = !blinkOn; Invalidate(); };
        blink.Start();
        var redraw = new System.Windows.Forms.Timer { Interval = 30 };
        redraw.Tick += (_, _) => { if (dirty) { dirty = false; Invalidate(); } };
        redraw.Start();
    }

    public (int cols, int rows) GridSize => (cols, rows);

    void Measure()
    {
        using var g = CreateGraphics();
        var sz = TextRenderer.MeasureText(g, "MMMMMMMMMM", Font, Size.Empty, TextFormatFlags.NoPadding);
        charW = Math.Max(4, sz.Width / 10);
        charH = Math.Max(8, sz.Height);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Measure(); Relayout(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) Relayout(); }

    void Relayout()
    {
        int nc = Math.Max(20, (ClientSize.Width - 8) / charW), nr = Math.Max(5, (ClientSize.Height - 6) / charH);
        if (nc == cols && nr == rows) return;
        lock (gate)
        {
            main = Copy(main, nr, nc);
            alt = Copy(alt, nr, nc);
            buf = altScreen ? alt : main;
            rows = nr; cols = nc;
            top = 0; bottom = rows - 1;
            cx = Math.Min(cx, cols - 1); cy = Math.Min(cy, rows - 1);
        }
        SizeChanged2?.Invoke(cols, rows);
        Invalidate();
    }

    static Cell[,] Copy(Cell[,] src, int nr, int nc)
    {
        var d = new Cell[nr, nc];
        for (int r = 0; r < nr; r++) for (int c = 0; c < nc; c++) d[r, c] = new Cell { Ch = ' ', Fg = DefFg, Bg = DefBg };
        int sr = src.GetLength(0), sc = src.GetLength(1), off = Math.Max(0, sr - nr);
        for (int r = 0; r < Math.Min(sr, nr); r++) for (int c = 0; c < Math.Min(sc, nc); c++) d[r, c] = src[r + off, c];
        return d;
    }

    void Clear(Cell[,] b) { for (int r = 0; r < b.GetLength(0); r++) for (int c = 0; c < b.GetLength(1); c++) b[r, c] = Blank(); }
    Cell Blank() => new() { Ch = ' ', Fg = DefFg, Bg = curInverse ? DefBg : curBg };

    // MARK: input from the program

    public void Feed(byte[] data, int n)
    {
        var chars = new char[n * 2];
        int count = utf8.GetChars(data, 0, n, chars, 0);
        lock (gate) for (int i = 0; i < count; i++) Put(chars[i]);
        dirty = true;
    }

    void Put(char ch)
    {
        switch (state)
        {
            case St.Ground:
                if (ch == '\x1b') { state = St.Esc; return; }
                Control(ch);
                return;
            case St.Esc:
                state = St.Ground;
                switch (ch)
                {
                    case '[': state = St.Csi; param.Clear(); privateMark = '\0'; break;
                    case ']': state = St.Osc; param.Clear(); break;
                    case '(' or ')' or '*' or '+': state = St.Charset; break;
                    case '7': savedX = cx; savedY = cy; break;
                    case '8': cx = savedX; cy = savedY; wrapPending = false; break;
                    case 'M': if (cy == top) ScrollDown(1); else cy = Math.Max(0, cy - 1); break;
                    case 'D': LineFeed(); break;
                    case 'E': cx = 0; LineFeed(); break;
                    case 'c': Reset(); break;
                }
                return;
            case St.Charset: state = St.Ground; return;
            case St.Osc:
                if (ch == '\x07') { state = St.Ground; return; }
                if (ch == '\x1b') { state = St.Esc; return; }   // ESC \ ends it
                return;
            case St.Csi:
                if (ch is '?' or '>' or '<' or '=') { privateMark = ch; return; }
                if ((ch >= '0' && ch <= '9') || ch == ';' || ch == ':') { param.Append(ch); return; }
                if (ch >= 0x20 && ch <= 0x2F) return;   // intermediate bytes
                state = St.Ground;
                Csi(ch);
                return;
        }
    }

    void Control(char ch)
    {
        switch (ch)
        {
            case '\r': cx = 0; wrapPending = false; return;
            case '\n' or '\v' or '\f': LineFeed(); return;
            case '\b': if (cx > 0) cx--; wrapPending = false; return;
            case '\t': cx = Math.Min(cols - 1, (cx / 8 + 1) * 8); return;
            case '\x07': return;
        }
        if (ch < ' ') return;
        if (wrapPending) { cx = 0; LineFeed(); wrapPending = false; }
        buf[cy, cx] = new Cell { Ch = ch, Fg = curFg, Bg = curBg, Bold = curBold, Inverse = curInverse };
        if (cx == cols - 1) wrapPending = true; else cx++;
    }

    void LineFeed()
    {
        if (cy == bottom) ScrollUp(1);
        else if (cy < rows - 1) cy++;
    }

    void ScrollUp(int n)
    {
        for (int k = 0; k < n; k++)
        {
            if (!altScreen && top == 0)
            {
                var line = new Cell[cols];
                for (int c = 0; c < cols; c++) line[c] = buf[top, c];
                scrollback.Add(line);
                if (scrollback.Count > 3000) scrollback.RemoveAt(0);
            }
            for (int r = top; r < bottom; r++) for (int c = 0; c < cols; c++) buf[r, c] = buf[r + 1, c];
            for (int c = 0; c < cols; c++) buf[bottom, c] = Blank();
        }
    }

    void ScrollDown(int n)
    {
        for (int k = 0; k < n; k++)
        {
            for (int r = bottom; r > top; r--) for (int c = 0; c < cols; c++) buf[r, c] = buf[r - 1, c];
            for (int c = 0; c < cols; c++) buf[top, c] = Blank();
        }
    }

    int[] Params(int def)
    {
        if (param.Length == 0) return new[] { def };
        return param.ToString().Split(';').Select(p => int.TryParse(p.Split(':')[0], out var v) ? v : def).ToArray();
    }

    void Csi(char f)
    {
        var p = Params(0);
        int P0(int def = 1) => p.Length > 0 && p[0] > 0 ? p[0] : def;
        if (privateMark == '?' && f is 'h' or 'l') { foreach (var m in p) Mode(m, f == 'h'); return; }
        if (privateMark is '>' or '=' or '<') return;
        switch (f)
        {
            case 'A': cy = Math.Max(cy < top ? 0 : top, cy - P0()); break;
            case 'B': cy = Math.Min(cy > bottom ? rows - 1 : bottom, cy + P0()); break;
            case 'C': cx = Math.Min(cols - 1, cx + P0()); break;
            case 'D': cx = Math.Max(0, cx - P0()); break;
            case 'E': cx = 0; cy = Math.Min(rows - 1, cy + P0()); break;
            case 'F': cx = 0; cy = Math.Max(0, cy - P0()); break;
            case 'G' or '`': cx = Math.Clamp(P0() - 1, 0, cols - 1); break;
            case 'd': cy = Math.Clamp(P0() - 1, 0, rows - 1); break;
            case 'H' or 'f':
                cy = Math.Clamp((p.Length > 0 && p[0] > 0 ? p[0] : 1) - 1, 0, rows - 1);
                cx = Math.Clamp((p.Length > 1 && p[1] > 0 ? p[1] : 1) - 1, 0, cols - 1);
                break;
            case 'J':
            {
                int m = p.Length > 0 ? p[0] : 0;
                if (m == 0) { EraseLine(cy, cx, cols); for (int r = cy + 1; r < rows; r++) EraseLine(r, 0, cols); }
                else if (m == 1) { for (int r = 0; r < cy; r++) EraseLine(r, 0, cols); EraseLine(cy, 0, cx + 1); }
                else { for (int r = 0; r < rows; r++) EraseLine(r, 0, cols); if (m == 3) scrollback.Clear(); }
                break;
            }
            case 'K':
            {
                int m = p.Length > 0 ? p[0] : 0;
                if (m == 0) EraseLine(cy, cx, cols); else if (m == 1) EraseLine(cy, 0, cx + 1); else EraseLine(cy, 0, cols);
                break;
            }
            case 'X': EraseLine(cy, cx, Math.Min(cols, cx + P0())); break;
            case 'P':
            {
                int n = Math.Min(P0(), cols - cx);
                for (int c = cx; c < cols - n; c++) buf[cy, c] = buf[cy, c + n];
                for (int c = cols - n; c < cols; c++) buf[cy, c] = Blank();
                break;
            }
            case '@':
            {
                int n = Math.Min(P0(), cols - cx);
                for (int c = cols - 1; c >= cx + n; c--) buf[cy, c] = buf[cy, c - n];
                for (int c = cx; c < cx + n; c++) buf[cy, c] = Blank();
                break;
            }
            case 'L': if (cy >= top && cy <= bottom) { var t0 = top; top = cy; ScrollDown(P0()); top = t0; } break;
            case 'M': if (cy >= top && cy <= bottom) { var t0 = top; top = cy; ScrollUp(P0()); top = t0; } break;
            case 'S': ScrollUp(P0()); break;
            case 'T': ScrollDown(P0()); break;
            case 'r':
                top = Math.Clamp((p.Length > 0 && p[0] > 0 ? p[0] : 1) - 1, 0, rows - 1);
                bottom = Math.Clamp((p.Length > 1 && p[1] > 0 ? p[1] : rows) - 1, top, rows - 1);
                cx = 0; cy = 0;
                break;
            case 's': savedX = cx; savedY = cy; break;
            case 'u': cx = savedX; cy = savedY; break;
            case 'm': Sgr(p); break;
            case 'n': if (p.Length > 0 && p[0] == 6) Pty?.Write($"\x1b[{cy + 1};{cx + 1}R"); else if (p.Length > 0 && p[0] == 5) Pty?.Write("\x1b[0n"); break;
            case 'c': Pty?.Write("\x1b[?1;2c"); break;
        }
        wrapPending = false;
    }

    void EraseLine(int r, int from, int to)
    {
        for (int c = Math.Max(0, from); c < Math.Min(cols, to); c++) buf[r, c] = Blank();
    }

    void Mode(int m, bool on)
    {
        switch (m)
        {
            case 25: cursorVisible = on; break;
            case 1: appCursor = on; break;
            case 2004: bracketedPaste = on; break;
            case 47 or 1047 or 1049:
                if (on == altScreen) return;
                if (on) { savedX = cx; savedY = cy; altScreen = true; buf = alt; Clear(alt); }
                else { altScreen = false; buf = main; cx = savedX; cy = savedY; }
                break;
        }
    }

    void Sgr(int[] p)
    {
        if (p.Length == 0) p = new[] { 0 };
        for (int i = 0; i < p.Length; i++)
        {
            int v = p[i];
            switch (v)
            {
                case 0: curFg = DefFg; curBg = DefBg; curBold = false; curInverse = false; break;
                case 1: curBold = true; break;
                case 22: curBold = false; break;
                case 7: curInverse = true; break;
                case 27: curInverse = false; break;
                case >= 30 and <= 37: curFg = v - 30; break;
                case >= 90 and <= 97: curFg = v - 90 + 8; break;
                case 39: curFg = DefFg; break;
                case >= 40 and <= 47: curBg = v - 40; break;
                case >= 100 and <= 107: curBg = v - 100 + 8; break;
                case 49: curBg = DefBg; break;
                case 38 or 48:
                {
                    int color = DefFg;
                    if (i + 1 < p.Length && p[i + 1] == 5 && i + 2 < p.Length) { color = Xterm256(p[i + 2]); i += 2; }
                    else if (i + 1 < p.Length && p[i + 1] == 2 && i + 4 < p.Length) { color = 0x1000000 | (p[i + 2] << 16) | (p[i + 3] << 8) | p[i + 4]; i += 4; }
                    if (v == 38) curFg = color; else curBg = color;
                    break;
                }
            }
        }
    }

    static int Xterm256(int n)
    {
        if (n < 16) return n;
        if (n >= 232) { int g = 8 + (n - 232) * 10; return 0x1000000 | (g << 16) | (g << 8) | g; }
        n -= 16;
        int r = n / 36, gg = n / 6 % 6, b = n % 6;
        int C(int x) => x == 0 ? 0 : 55 + x * 40;
        return 0x1000000 | (C(r) << 16) | (C(gg) << 8) | C(b);
    }

    void Reset()
    {
        curFg = DefFg; curBg = DefBg; curBold = curInverse = false;
        Clear(main); Clear(alt); buf = main; altScreen = false; cx = cy = 0; top = 0; bottom = rows - 1;
    }

    Color ColorOf(int c, bool fg, bool bold)
    {
        if (c == DefFg) return bold ? Color.FromArgb(235, 235, 235) : Color.FromArgb(200, 200, 200);
        if (c == DefBg) return BackColor;
        if (c < 16) return Ansi[bold && c < 8 && fg ? c + 8 : c];
        return Color.FromArgb((c >> 16) & 0xFF, (c >> 8) & 0xFF, c & 0xFF);
    }

    // MARK: drawing

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        lock (gate)
        {
            int sb = scrollback.Count, off = Math.Min(scrollOffset, sb);
            for (int r = 0; r < rows; r++)
            {
                int y = 3 + r * charH;
                Cell[]? line = null;
                int src = r - off;
                if (src < 0) line = scrollback[sb + src];
                int c = 0;
                while (c < cols)
                {
                    var cell = line != null ? (c < line.Length ? line[c] : new Cell { Ch = ' ', Fg = DefFg, Bg = DefBg }) : buf[src, c];
                    int start = c;
                    var sbText = new StringBuilder();
                    while (c < cols)
                    {
                        var k = line != null ? (c < line.Length ? line[c] : new Cell { Ch = ' ', Fg = DefFg, Bg = DefBg }) : buf[src, c];
                        if (k.Fg != cell.Fg || k.Bg != cell.Bg || k.Bold != cell.Bold || k.Inverse != cell.Inverse) break;
                        sbText.Append(k.Ch == '\0' ? ' ' : k.Ch);
                        c++;
                    }
                    var fg = ColorOf(cell.Fg, true, cell.Bold);
                    var bg = ColorOf(cell.Bg, false, false);
                    if (cell.Inverse) (fg, bg) = (bg == BackColor ? Color.FromArgb(200, 200, 200) : bg, fg);
                    var rect = new Rectangle(4 + start * charW, y, (c - start) * charW, charH);
                    if (bg != BackColor) { using var b = new SolidBrush(bg); g.FillRectangle(b, rect); }
                    var text = sbText.ToString();
                    if (text.Trim().Length > 0)
                        for (int i = 0; i < text.Length; i++)   // one cell at a time keeps the columns exact
                            if (text[i] != ' ')
                                TextRenderer.DrawText(g, text[i].ToString(), Font, new Point(4 + (start + i) * charW, y), fg, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
            if (cursorVisible && off == 0 && blinkOn && Focused)
            {
                using var cb = new SolidBrush(Color.FromArgb(160, 210, 210, 210));
                g.FillRectangle(cb, 4 + cx * charW, 3 + cy * charH, charW, charH);
            }
            else if (cursorVisible && off == 0)
            {
                using var cp = new Pen(Color.FromArgb(120, 200, 200, 200));
                g.DrawRectangle(cp, 4 + cx * charW, 3 + cy * charH, charW - 1, charH - 1);
            }
        }
        if (!Focused)
            TextRenderer.DrawText(g, "click here to type", T.F(10), new Point(Width - T.Sc(150), Height - T.Sc(18)), T.Label);
    }

    // MARK: keys → program

    protected override bool IsInputKey(Keys keyData) => true;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button == MouseButtons.Right && Clipboard.ContainsText()) Paste(Clipboard.GetText());
        base.OnMouseDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scrollOffset = Math.Clamp(scrollOffset + Math.Sign(e.Delta) * 3, 0, scrollback.Count);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    void Send(string s) { scrollOffset = 0; Pty?.Write(s); }

    void Paste(string text)
    {
        text = text.Replace("\r\n", "\r").Replace('\n', '\r');
        Send(bracketedPaste ? "\x1b[200~" + text + "\x1b[201~" : text);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        string? s = null;
        string cur(char c) => appCursor ? "\x1bO" + c : "\x1b[" + c;
        switch (e.KeyCode)
        {
            case Keys.Up: s = cur('A'); break;
            case Keys.Down: s = cur('B'); break;
            case Keys.Right: s = cur('C'); break;
            case Keys.Left: s = cur('D'); break;
            case Keys.Home: s = "\x1b[H"; break;
            case Keys.End: s = "\x1b[F"; break;
            case Keys.Delete: s = "\x1b[3~"; break;
            case Keys.PageUp: s = "\x1b[5~"; break;
            case Keys.PageDown: s = "\x1b[6~"; break;
            case Keys.Escape: s = "\x1b"; break;
            case Keys.Tab: s = e.Shift ? "\x1b[Z" : "\t"; break;
            case Keys.Enter: s = e.Shift ? "\x1b\r" : "\r"; break;
            case Keys.Back: s = "\x7f"; break;
            case Keys.V when e.Control: if (Clipboard.ContainsText()) Paste(Clipboard.GetText()); e.SuppressKeyPress = true; return;
        }
        if (s == null && e.Control && e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z) s = ((char)(e.KeyCode - Keys.A + 1)).ToString();
        if (s != null) { Send(s); e.SuppressKeyPress = true; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (e.KeyChar >= ' ' && e.KeyChar != '\x7f') { Send(e.KeyChar.ToString()); e.Handled = true; }
        base.OnKeyPress(e);
    }
}
