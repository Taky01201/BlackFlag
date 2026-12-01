// The hex view: offset · 16 bytes · ASCII, the file's regions shaded (headers, sections), click a byte to select it.
// Draws only the visible rows, so a 100 MB file is as fast as a small one.
namespace BlackFlag;

sealed class HexView : Control
{
    readonly VScrollBar bar = new() { Dock = DockStyle.Right };
    Case? c;
    long selected = -1;
    public event Action<long>? Selected;

    static readonly Color[] Shades =
    {
        Color.Transparent, Color.FromArgb(150, 150, 150), Color.FromArgb(100, 100, 100), Color.FromArgb(72, 72, 72),
        Color.FromArgb(40, 40, 40), Color.FromArgb(30, 30, 30),
    };

    public HexView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(9, 9, 9);
        ForeColor = T.Text;
        Font = T.F(13);
        Controls.Add(bar);
        bar.Scroll += (_, _) => Invalidate();
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
    }

    int RowH => TextRenderer.MeasureText("0", Font).Height + T.Sc(2);
    int CharW => TextRenderer.MeasureText("00", Font, Size.Empty, TextFormatFlags.NoPadding).Width / 2;
    int Rows => Math.Max(1, ClientSize.Height / RowH);

    public void Load(Case? cs)
    {
        c = cs;
        selected = -1;
        bar.Value = 0;
        UpdateBar();
        Invalidate();
    }

    void UpdateBar()
    {
        long lines = c == null ? 0 : (c.Bytes.Length + 15) / 16;
        bar.Maximum = (int)Math.Max(0, Math.Min(int.MaxValue - 100, lines));
        bar.LargeChange = Math.Max(1, Rows);
        bar.SmallChange = 1;
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateBar(); Invalidate(); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int v = bar.Value - Math.Sign(e.Delta) * 3;
        bar.Value = Math.Clamp(v, 0, Math.Max(0, bar.Maximum - bar.LargeChange + 1));
        Invalidate();
    }

    public void GoTo(long off)
    {
        if (c == null || off < 0 || off >= c.Bytes.Length) return;
        selected = off;
        long row = off / 16;
        if (row < bar.Value || row >= bar.Value + Rows - 1) bar.Value = (int)Math.Clamp(row - 3, 0, Math.Max(0, bar.Maximum - bar.LargeChange + 1));
        Invalidate();
        Selected?.Invoke(off);
    }

    /// Next match after the selection: "4D 5A" (hex bytes) or plain text (ASCII, then UTF-16).
    public bool Find(string what)
    {
        if (c == null || what.Length == 0) return false;
        byte[]? pat = null;
        var hex = what.Replace(" ", "");
        if (hex.Length % 2 == 0 && System.Text.RegularExpressions.Regex.IsMatch(hex, "^[0-9a-fA-F]+$"))
            try { pat = Convert.FromHexString(hex); } catch { }
        foreach (var p in pat != null ? new[] { pat } : new[] { System.Text.Encoding.ASCII.GetBytes(what), System.Text.Encoding.Unicode.GetBytes(what) })
        {
            int i = c.Bytes.AsSpan((int)Math.Max(0, selected + 1)).IndexOf(p);
            if (i >= 0) { GoTo(Math.Max(0, selected + 1) + i); return true; }
        }
        return false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (c == null) return;
        int row = e.Y / RowH - 1;
        if (row < 0) return;
        int col = -1, cw = CharW, x0 = T.Sc(8) + cw * 10;
        if (e.X >= x0 && e.X < x0 + cw * 49) col = (int)((e.X - x0) / (cw * 3.0625));
        int ax = x0 + cw * 50;   // x0 already includes the 10 offset columns: ASCII starts at column 60, like the header
        if (e.X >= ax && e.X < ax + cw * 16) col = (e.X - ax) / cw;
        if (col is < 0 or > 15) return;
        long off = (bar.Value + row) * 16L + col;
        if (off < c.Bytes.Length) { selected = off; Invalidate(); Selected?.Invoke(off); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int rh = RowH, cw = CharW, x0 = T.Sc(8);
        TextRenderer.DrawText(g, "OFFSET    00 01 02 03 04 05 06 07  08 09 0A 0B 0C 0D 0E 0F  ASCII", Font, new Point(x0, 0), T.Label, TextFormatFlags.NoPadding);
        if (c == null) return;
        var b = c.Bytes;
        for (int r = 0; r < Rows - 1; r++)
        {
            long line = bar.Value + r;
            long start = line * 16;
            if (start >= b.Length) break;
            int y = (r + 1) * rh;
            TextRenderer.DrawText(g, start.ToString("X8"), Font, new Point(x0, y), T.Label, TextFormatFlags.NoPadding);
            for (int k = 0; k < 16 && start + k < b.Length; k++)
            {
                long off = start + k;
                int hx = x0 + cw * 10 + k * cw * 3 + (k >= 8 ? cw : 0);
                var reg = c.Regions.LastOrDefault(z => off >= z.Start && off < z.End);
                var fg = T.Text;
                if (reg != null && reg.Shade is >= 1 and <= 3)
                {
                    using var br = new SolidBrush(Shades[reg.Shade]);
                    g.FillRectangle(br, hx - 1, y, cw * 3, rh - 1);
                    fg = reg.Shade == 1 ? T.OnHi : Color.FromArgb(225, 225, 225);
                }
                else if (reg != null) { using var br = new SolidBrush(Shades[reg.Shade]); g.FillRectangle(br, hx - 1, y, cw * 3, rh - 1); }
                if (off == selected) { using var p = new Pen(T.Warn, 2); g.DrawRectangle(p, hx - 1, y, cw * 2 + 2, rh - 2); }
                TextRenderer.DrawText(g, b[off].ToString("X2"), Font, new Point(hx, y), fg, TextFormatFlags.NoPadding);
                char ch = b[off] is >= 0x20 and < 0x7F ? (char)b[off] : '.';
                int ax = x0 + cw * 60 + k * cw;   // under "ASCII" in the header (column 60)
                if (off == selected) { using var p = new Pen(T.Warn, 1); g.DrawRectangle(p, ax - 1, y, cw + 1, rh - 2); }
                TextRenderer.DrawText(g, ch.ToString(), Font, new Point(ax, y), b[off] is >= 0x20 and < 0x7F ? T.Hi : T.Dim, TextFormatFlags.NoPadding);
            }
        }
    }
}
