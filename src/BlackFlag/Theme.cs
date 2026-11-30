// BlackFlag look = Ghost's (dark grey, monospace, square 1 px borders, scanlines, amber = warnings), with the binary
// skull in the middle of the background. Every size goes through T.Sc() so it follows Windows' scaling (150% etc).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BlackFlag;

static class T
{
    public static readonly Color Bg = Color.FromArgb(5, 5, 5);
    public static readonly Color Bar = Color.FromArgb(8, 8, 8);
    public static readonly Color Panel = Color.FromArgb(16, 16, 16);
    public static readonly Color Panel2 = Color.FromArgb(24, 24, 24);
    public static readonly Color Line = Color.FromArgb(58, 58, 58);
    public static readonly Color Line2 = Color.FromArgb(38, 38, 38);
    public static readonly Color Text = Color.FromArgb(181, 181, 181);
    public static readonly Color Hi = Color.FromArgb(189, 189, 189);
    public static readonly Color Label = Color.FromArgb(124, 124, 124);
    public static readonly Color Sub = Color.FromArgb(148, 148, 148);
    public static readonly Color Dim = Color.FromArgb(119, 119, 119);
    public static readonly Color Warn = Color.FromArgb(255, 181, 71);
    public static readonly Color OnHi = Color.FromArgb(10, 10, 10);
    public static readonly Color Select = Color.FromArgb(52, 52, 52);

    static readonly string Mono = Pick("Cascadia Mono", "Consolas");
    public static float S { get; private set; } = 1f;
    public static int Sc(float v) => (int)Math.Round(v * S);

    public static void InitScale()
    {
        try { using var g = Graphics.FromHwnd(IntPtr.Zero); S = Math.Max(1f, g.DpiX / 96f); } catch { }
    }

    public static Font F(float px, FontStyle style = FontStyle.Regular) => new(Mono, px * S, style, GraphicsUnit.Pixel);

    static string Pick(params string[] names)
    {
        foreach (var n in names)
        {
            using var f = new Font(n, 12);
            if (f.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) return n;
        }
        return FontFamily.GenericMonospace.Name;
    }

    public static Image Res(string name)
    {
        using var s = typeof(T).Assembly.GetManifestResourceStream(name) ?? throw new Exception("missing resource " + name);
        return Image.FromStream(s);
    }

    /// The skull, faint, made once per size.
    static readonly Dictionary<(int, int), Image> faint = new();
    public static Image FaintSkull(int size, float alpha)
    {
        var key = (size, (int)(alpha * 100));
        if (faint.TryGetValue(key, out var img)) return img;
        using var src = Res("skull.png");
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var m = new ColorMatrix { Matrix33 = alpha };
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(m);
        g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        return faint[key] = bmp;
    }

    /// Near black + the skull in the middle + scanlines (any control's background).
    public static void PaintBackground(Graphics g, Rectangle r, float alpha = 0.09f)
    {
        g.Clear(Bg);
        int size = Math.Min(Math.Min(r.Width, r.Height) * 9 / 10, Sc(720));
        if (size > 40) g.DrawImage(FaintSkull(size, alpha), (r.Width - size) / 2, (r.Height - size) / 2, size, size);
        using var scan = new SolidBrush(Color.FromArgb(70, 0, 0, 0));
        for (int y = 2; y < r.Height; y += 3) g.FillRectangle(scan, 0, y, r.Width, 1);
    }

    public static void DarkTitleBar(IntPtr hwnd)
    {
        try { int on = 1; DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); } catch { }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static Label L(string text, float px, Color color, FontStyle style = FontStyle.Regular)
        => new() { Text = text, Font = F(px, style), ForeColor = color, BackColor = Color.Transparent, AutoSize = true };

    public static Button B(string text, bool filled = false, float px = 12)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Font = F(px, filled ? FontStyle.Bold : FontStyle.Regular), AutoSize = true,
            ForeColor = filled ? OnHi : Hi, BackColor = filled ? Hi : Panel, Cursor = Cursors.Hand, Padding = new Padding(Sc(6), Sc(2), Sc(6), Sc(2)),
        };
        b.FlatAppearance.BorderColor = filled ? Hi : Line;
        b.FlatAppearance.MouseOverBackColor = filled ? Color.FromArgb(210, 210, 210) : Color.FromArgb(34, 34, 34);
        return b;
    }

    public static TextBox Box(float px = 13, bool password = false) => new()
    {
        BackColor = Panel, ForeColor = Hi, BorderStyle = BorderStyle.FixedSingle, Font = F(px), UseSystemPasswordChar = password,
    };

    public static RichTextBox Code(float px = 13) => new()
    {
        ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(9, 9, 9), ForeColor = Text, Font = F(px),
        DetectUrls = false, WordWrap = false, ScrollBars = RichTextBoxScrollBars.Both, HideSelection = false,
    };
}

/// A panel that paints the BlackFlag background (skull in the middle + scanlines).
class SkullPanel : Panel
{
    public float Alpha { get; set; } = 0.09f;
    public SkullPanel() { DoubleBuffered = true; BackColor = T.Bg; }
    protected override void OnPaintBackground(PaintEventArgs e) => T.PaintBackground(e.Graphics, ClientRectangle, Alpha);
    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}
