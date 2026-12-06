using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BettrFG.DeluxUI;

public enum DeluxStyle
{
    Default,
    Blue,
    Yellow
}

public class DeluxButton : DeluxWidget
{
    private const float SpotRadius = 70f;
    private const float SpotFeather = 55f;
    private const float SpotGrow = 0.25f;
    private const float SpotShrink = 0.2f;

    private static readonly Font glyphFont = DeluxArt.IconFont(16);

    private bool lastHover;
    private float spotR, spotFrom, spotT;
    private bool spotOver;
    private bool spotRunning;
    private Bitmap? scratch;

    public DeluxStyle Style { get; set; } = DeluxStyle.Default;
    public Image? LeftIcon { get; set; }
    public string IconGlyph { get; set; } = "";
    public ContentAlignment TextAlign { get; set; } = ContentAlignment.MiddleCenter;
    public bool Toggle { get; set; }
    public bool Checked { get; set; }

    public DeluxButton()
    {
        Hand = true;
        Font = DeluxArt.Font(14);
    }

    public override void Clicked()
    {
        if (Toggle)
        {
            Checked = !Checked;
            Invalidate();
        }
        base.Clicked();
    }

    public override bool Update(float dt)
    {
        if (Hover != lastHover)
        {
            lastHover = Hover;
            spotOver = Hover;
            spotFrom = spotR;
            spotT = 0f;
            spotRunning = true;
        }
        if (!spotRunning)
            return false;
        spotT += dt;
        var k = spotOver ? spotT / SpotGrow : spotT / SpotShrink;
        var ease = 1f - (float)Math.Pow(1f - Math.Min(1f, Math.Max(0f, k)), 3);
        spotR = spotOver ? spotFrom + (SpotRadius - spotFrom) * ease : spotFrom * (1f - ease);
        if (k >= 1f)
        {
            if (!spotOver) spotR = 0f;
            spotRunning = false;
        }
        return Visible || spotRunning;
    }

    protected virtual Color BaseColor => Checked ? DeluxArt.Accent : Style switch
    {
        DeluxStyle.Blue => DeluxArt.Accent,
        DeluxStyle.Yellow => DeluxArt.Gold,
        _ => DeluxArt.Dark
    };

    protected virtual int TextRightPad => 16;

    private void ApplySpot(Bitmap bmp, Color fc, Bitmap mask)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var fd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var md = mask.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        var n = Math.Abs(fd.Stride) * rect.Height;
        var fb = new byte[n];
        var mb = new byte[n];
        Marshal.Copy(fd.Scan0, fb, 0, n);
        Marshal.Copy(md.Scan0, mb, 0, n);
        var x0 = Math.Max(0, (int)(Mouse.X - spotR));
        var x1 = Math.Min(rect.Width - 1, (int)(Mouse.X + spotR));
        var y0 = Math.Max(0, (int)(Mouse.Y - spotR));
        var y1 = Math.Min(rect.Height - 1, (int)(Mouse.Y + spotR));
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var d = (float)Math.Sqrt((x - Mouse.X) * (x - Mouse.X) + (y - Mouse.Y) * (y - Mouse.Y));
                if (d >= spotR)
                    continue;
                var i = y * fd.Stride + x * 4;
                var k = (1f - DeluxArt.Smooth(spotR - SpotFeather, spotR, d)) * 0.5f * (mb[i + 3] / 255f);
                fb[i] = (byte)Math.Min(255, fb[i] + fc.B * k);
                fb[i + 1] = (byte)Math.Min(255, fb[i + 1] + fc.G * k);
                fb[i + 2] = (byte)Math.Min(255, fb[i + 2] + fc.R * k);
            }
        Marshal.Copy(fb, 0, fd.Scan0, n);
        bmp.UnlockBits(fd);
        mask.UnlockBits(md);
    }

    protected virtual void DrawContent(Graphics g, int w, int h, Color ink)
    {
        var leftAligned = TextAlign == ContentAlignment.MiddleLeft;
        var leftPad = 16;
        if (leftAligned && LeftIcon != null)
        {
            const int iconBox = 28;
            g.DrawImage(LeftIcon, new Rectangle(16, (h - iconBox) / 2, iconBox, iconBox));
            leftPad = 16 + iconBox + 10;
        }
        if (IconGlyph.Length > 0)
        {
            const int glyphBox = 18;
            var x = leftPad;
            if (!leftAligned)
            {
                var textW = Math.Min(g.MeasureString(Text, Font).Width, w - 32 - glyphBox - 8);
                x = (int)((w - glyphBox - 8 - textW) / 2);
            }
            using var gf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            DeluxArt.Text(g, IconGlyph, glyphFont, new RectangleF(x, 0, glyphBox, h), gf, ink);
            if (!leftAligned)
            {
                using var tf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
                DeluxArt.Text(g, Text, Font, new RectangleF(x + glyphBox + 8, 0, w - x - glyphBox - 8 - TextRightPad, h), tf, ink);
                return;
            }
            leftPad = x + glyphBox + 10;
        }
        using var sf = new StringFormat
        {
            Alignment = leftAligned ? StringAlignment.Near : StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        DeluxArt.Text(g, Text, Font, new RectangleF(leftPad, 0, w - leftPad - TextRightPad, h), sf, ink);
    }

    public override void Draw(Graphics g)
    {
        var r = Abs;
        var w = r.Width;
        var h = r.Height;
        var c = BaseColor;
        var m = Down ? 0.5f : Hover && Enabled ? 0.95f : 0.65f;
        var fc = Color.FromArgb((int)(c.R * m), (int)(c.G * m), (int)(c.B * m));
        var off = Down ? 1.5f : 0f;
        var state = g.Save();
        g.TranslateTransform(r.X, r.Y + off);

        var face = DeluxArt.Face(w, h, fc);
        if (spotR > 0f)
        {
            if (scratch == null || scratch.Width != w || scratch.Height != h)
            {
                scratch?.Dispose();
                scratch = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            }
            using (var sg = Graphics.FromImage(scratch))
            {
                sg.CompositingMode = CompositingMode.SourceCopy;
                sg.DrawImageUnscaled(face, 0, 0);
            }
            ApplySpot(scratch, fc, DeluxArt.Mask(w, h));
            g.DrawImageUnscaled(scratch, 0, 0);
        }
        else
            g.DrawImageUnscaled(face, 0, 0);
        g.DrawImageUnscaled(DeluxArt.ShineLayer(w, h), 0, 0);

        DrawContent(g, w, h, Enabled ? Color.White : DeluxArt.TextDim);
        g.Restore(state);
    }
}

public sealed class DeluxIconButton : DeluxButton
{
    private static readonly Font iconFont = DeluxArt.IconFont(17);

    public string Glyph { get; set; } = "";

    protected override void DrawContent(Graphics g, int w, int h, Color ink)
    {
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        DeluxArt.Text(g, Glyph, iconFont, new RectangleF(0, 0, w, h), sf, ink);
    }
}

public sealed class DeluxCombo : DeluxButton
{
    private const int RowH = 26;
    private const int MaxRows = 8;
    private bool open;
    private float openT;
    private int top;
    private int hoverRow = -1;
    private int selected = -1;

    public List<string> Items { get; } = new();
    public bool MenuMode { get; set; }
    public int ListWidth { get; set; }
    public event EventHandler? SelectedIndexChanged;
    public event EventHandler<int>? ItemChosen;

    public DeluxCombo()
    {
        TextAlign = ContentAlignment.MiddleLeft;
        Font = DeluxArt.Font(13);
    }

    protected override int TextRightPad => 30;

    public int SelectedIndex
    {
        get => selected;
        set
        {
            selected = value;
            Text = value >= 0 && value < Items.Count ? Items[value] : "";
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SelectSilently(int index)
    {
        selected = index;
        Text = index >= 0 && index < Items.Count ? Items[index] : "";
        Invalidate();
    }

    private int Rows => Math.Min(Items.Count, MaxRows);

    public Rectangle ListRect
    {
        get
        {
            if (!open) return Rectangle.Empty;
            var a = Abs;
            return new Rectangle(a.X, a.Bottom + 2, Math.Max(a.Width, ListWidth), Rows * RowH + 8);
        }
    }

    public override void Clicked()
    {
        if (Items.Count == 0) return;
        open = true;
        openT = 0f;
        top = 0;
        hoverRow = -1;
        Owner!.OpenCombo = this;
        Invalidate();
    }

    public void Close()
    {
        open = false;
        if (Owner != null && Owner.OpenCombo == this) Owner.OpenCombo = null;
        Invalidate();
    }

    public override bool Update(float dt)
    {
        var anim = base.Update(dt);
        if (open && openT < 0.14f)
        {
            openT += dt;
            anim = true;
        }
        return anim;
    }

    private int RowAt(Point p)
    {
        var r = ListRect;
        var i = (p.Y - r.Y - 4) / RowH + top;
        return p.Y >= r.Y + 4 && i < Items.Count && i < top + MaxRows ? i : -1;
    }

    public void ListMove(Point p)
    {
        var row = ListRect.Contains(p) ? RowAt(p) : -1;
        if (row != hoverRow)
        {
            hoverRow = row;
            Invalidate();
        }
    }

    public void ListPick(Point p)
    {
        var row = RowAt(p);
        if (row < 0) return;
        if (MenuMode) ItemChosen?.Invoke(this, row);
        else SelectedIndex = row;
    }

    public override void Wheel(int delta)
    {
        top = Math.Max(0, Math.Min(Math.Max(0, Items.Count - MaxRows), top - Math.Sign(delta)));
        Invalidate();
    }

    protected override void DrawContent(Graphics g, int w, int h, Color ink)
    {
        base.DrawContent(g, w, h, ink);
        using var arrow = new SolidBrush(ink);
        float ax = w - 18, ay = h / 2f;
        g.FillPolygon(arrow, new[] { new PointF(ax - 5, ay - 2.5f), new PointF(ax + 5, ay - 2.5f), new PointF(ax, ay + 3.5f) });
    }

    public void DrawList(Graphics g)
    {
        var r = ListRect;
        var t = Math.Min(1f, openT / 0.14f);
        var sy = t <= 0.6f ? 1.08f * (t / 0.6f) : 1.08f - 0.08f * ((t - 0.6f) / 0.4f);
        var state = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(1f, sy);
        g.TranslateTransform(-r.X, -r.Y);
        DeluxArt.Slice(g, DeluxArt.Panel, r, 8);
        for (var i = top; i < Math.Min(Items.Count, top + MaxRows); i++)
        {
            var row = new Rectangle(r.X + 5, r.Y + 4 + (i - top) * RowH, r.Width - 10, RowH);
            if (!MenuMode && i == selected)
                DeluxArt.Slice(g, DeluxArt.Fill, row, 5, Color.FromArgb(115, 255, 115), 0.16f);
            else if (i % 2 == 0)
                DeluxArt.Slice(g, DeluxArt.Fill, row, 5, Color.White, 0.03f);
            if (i == hoverRow)
                DeluxArt.Slice(g, DeluxArt.Shine, row, 5, Color.White, 0.4f);
            using var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            DeluxArt.Text(g, Items[i], Font, new RectangleF(row.X + 6, row.Y, row.Width - 30, row.Height), sf, Color.White);
            if (!MenuMode && i == selected)
            {
                using var pen = new Pen(DeluxArt.Gold, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                float tx = row.Right - 16, ty = row.Y + RowH / 2f;
                g.DrawLines(pen, new[] { new PointF(tx - 4, ty), new PointF(tx - 1, ty + 3), new PointF(tx + 4, ty - 3) });
            }
        }
        g.Restore(state);
    }
}
