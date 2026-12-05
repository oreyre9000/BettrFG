using System.Drawing;
using System.Drawing.Drawing2D;

namespace BettrFG.DeluxUI;

public class DeluxWidget
{
    private string text = "";
    private bool visible = true;
    private bool enabled = true;
    private Point location;
    private Size size;

    internal DeluxForm? Owner;

    public Point Location { get => location; set { location = value; Invalidate(); } }
    public Size Size { get => size; set { size = value; Invalidate(); } }
    public Point Origin { get; internal set; }
    public Point Mouse { get; set; }
    public bool Hover { get; set; }
    public bool Down { get; set; }
    public bool Hand { get; set; }
    public string Tip { get; set; } = "";
    public Font Font { get; set; } = DeluxArt.Font(14);
    public object? Tag { get; set; }

    public string Text
    {
        get => text;
        set
        {
            if (text == value) return;
            text = value;
            Invalidate();
        }
    }

    public bool Visible
    {
        get => visible;
        set
        {
            if (visible == value) return;
            visible = value;
            Invalidate();
        }
    }

    public bool Enabled
    {
        get => enabled;
        set
        {
            if (enabled == value) return;
            enabled = value;
            Invalidate();
        }
    }

    public event EventHandler? Click;

    public Rectangle Abs => new(Origin.X + Location.X, Origin.Y + Location.Y, Size.Width, Size.Height);
    public bool Focused => Owner != null && Owner.FocusedWidget == this;
    public virtual bool Focusable => false;
    public virtual bool TracksMouse => false;

    protected void Invalidate() => Owner?.MarkDirty();

    public virtual void Draw(Graphics g) { }
    public virtual bool Update(float dt) => false;
    public virtual void Clicked() => Click?.Invoke(this, EventArgs.Empty);
    public virtual void Wheel(int delta) { }
    public virtual void MouseDown(Point local) { }
    public virtual void MouseMove(Point local) { }
    public virtual void MouseUp(Point local) { }
    public virtual void RightClicked(Point local) { }
    public virtual void KeyDown(Keys key, Keys modifiers) { }
    public virtual void KeyPress(char c) { }
    public virtual void GotFocus() { }
    public virtual void LostFocus() { }
    public void Refresh() => Owner?.RenderNow();
}

public sealed class DeluxLabel : DeluxWidget
{
    public bool Upper { get; set; }
    public bool Dim { get; set; }
    public bool Wrap { get; set; }
    public bool Center { get; set; }
    public int MaxWidth { get; set; } = 1000;

    public override void Draw(Graphics g)
    {
        var color = Dim ? DeluxArt.TextDim : Upper ? DeluxArt.TextTitle : Color.White;
        var r = Abs;
        var text = Upper ? Text.ToUpperInvariant() : Text;
        if (Wrap)
        {
            using var wf = new StringFormat { Alignment = Center ? StringAlignment.Center : StringAlignment.Near, Trimming = StringTrimming.EllipsisWord };
            DeluxArt.Text(g, text, Font, new RectangleF(r.X, r.Y, r.Width, r.Height), wf, color);
            return;
        }
        using var sf = new StringFormat(StringFormatFlags.NoWrap)
        {
            Alignment = Center ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = Center ? StringAlignment.Center : StringAlignment.Near,
            Trimming = StringTrimming.EllipsisCharacter
        };
        var width = Center ? r.Width : MaxWidth;
        var height = Center ? r.Height : 40;
        DeluxArt.Text(g, text, Font, new RectangleF(r.X, r.Y, width, height), sf, color);
    }
}

public enum DeluxGlyph
{
    Icon,
    Minimize,
    Square,
    Close
}

public sealed class DeluxCaption : DeluxWidget
{
    public DeluxGlyph Glyph { get; set; }
    public Image? Picture { get; set; }
    public bool Dead { get; set; }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        if (Glyph == DeluxGlyph.Icon)
        {
            g.DrawImage(Picture!, a);
            return;
        }
        var alpha = Dead ? 70 : Hover ? 255 : 150;
        var color = Glyph == DeluxGlyph.Close && Hover ? Color.FromArgb(255, 0xe8, 0x5a, 0x5a) : Color.FromArgb(alpha, 255, 255, 255);
        using var pen = new Pen(color, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float cx = a.X + a.Width / 2f, cy = a.Y + a.Height / 2f;
        if (Glyph == DeluxGlyph.Minimize)
            g.DrawLine(pen, cx - 5, cy + 4, cx + 5, cy + 4);
        else if (Glyph == DeluxGlyph.Square)
        {
            using var path = new GraphicsPath();
            float x = cx - 5, y = cy - 5, s = 10, d = 5;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + s - d, y, d, d, 270, 90);
            path.AddArc(x + s - d, y + s - d, d, d, 0, 90);
            path.AddArc(x, y + s - d, d, d, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }
        else
        {
            g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
            g.DrawLine(pen, cx - 5, cy + 5, cx + 5, cy - 5);
        }
    }
}

public sealed class DeluxProgress : DeluxWidget
{
    private int value;
    public int Minimum { get; set; }
    public int Maximum { get; set; } = 100;
    public Color FillColor { get; set; } = DeluxArt.Green;

    public int Value
    {
        get => value;
        set
        {
            this.value = value;
            Invalidate();
        }
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Hisha, a, 5);
        var span = Maximum - Minimum;
        var fw = span <= 0 ? 0 : (int)((a.Width - 4) * (value - Minimum) / (float)span);
        if (fw < 11)
            return;
        var r = new Rectangle(a.X + 2, a.Y + 2, fw, a.Height - 4);
        DeluxArt.Slice(g, DeluxArt.Base, r, 5);
        DeluxArt.Slice(g, DeluxArt.Fill, r, 5, FillColor);
        DeluxArt.Slice(g, DeluxArt.Shine, r, 5, Color.White, 0.4f);
    }
}

public sealed class DeluxLog : DeluxWidget
{
    private readonly List<string> lines = new();
    private readonly List<float> heights = new();
    private float scrollUp;

    public DeluxLog()
    {
        Font = DeluxArt.Font(13);
    }

    public void AppendText(string text)
    {
        foreach (var line in text.Replace("\r", "").Split('\n'))
        {
            if (line.Length == 0) continue;
            lines.Add(line);
            heights.Add(-1f);
        }
        Invalidate();
    }

    public override void Wheel(int delta)
    {
        scrollUp = Math.Max(0f, scrollUp + Math.Sign(delta) * 39f);
        Invalidate();
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Base, a, 11);
        DeluxArt.Slice(g, DeluxArt.Fill, Rectangle.Inflate(a, -1, -1), 11, Color.FromArgb(10, 10, 10), 1f);
        DeluxArt.Slice(g, DeluxArt.Outline, a, 11);

        var inner = new RectangleF(a.X + 10, a.Y + 9, a.Width - 28, a.Height - 18);
        var total = 0f;
        for (var i = 0; i < lines.Count; i++)
        {
            if (heights[i] < 0f)
                heights[i] = g.MeasureString(lines[i], Font, (int)inner.Width, StringFormat.GenericDefault).Height + 1f;
            total += heights[i];
        }
        scrollUp = Math.Min(scrollUp, Math.Max(0f, total - inner.Height));

        var state = g.Save();
        g.SetClip(inner);
        var y = inner.Bottom + scrollUp;
        for (var i = lines.Count - 1; i >= 0 && y > inner.Top - 400; i--)
        {
            y -= heights[i];
            if (y < inner.Bottom && y + heights[i] > inner.Top)
                DeluxArt.Text(g, lines[i], Font, new RectangleF(inner.X, y, inner.Width, heights[i] + 2), StringFormat.GenericDefault, Color.White);
        }
        g.Restore(state);

        if (total > inner.Height)
        {
            var th = Math.Max(24f, inner.Height * inner.Height / total);
            var ty = inner.Top + (inner.Height - th) * (1f - scrollUp / (total - inner.Height));
            using var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255));
            g.FillRectangle(b, a.Right - 14, ty, 3, th);
        }
    }
}

public sealed class DeluxPanel : DeluxWidget
{
    public bool Inset { get; set; }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        if (Inset)
        {
            DeluxArt.Slice(g, DeluxArt.Base, a, 8);
            DeluxArt.Slice(g, DeluxArt.Fill, Rectangle.Inflate(a, -1, -1), 8, Color.FromArgb(10, 10, 10), 1f);
            DeluxArt.Slice(g, DeluxArt.Outline, a, 8);
        }
        else
        {
            DeluxArt.Slice(g, DeluxArt.Panel, a, 8);
            DeluxArt.Slice(g, DeluxArt.Outline, a, 8);
        }
    }
}

public sealed class DeluxSwatch : DeluxWidget
{
    public Color Color { get; set; } = Color.White;
    public bool Empty { get; set; }

    public DeluxSwatch()
    {
        Hand = true;
    }

    public void SetColor(Color c)
    {
        if (Color == c && !Empty) return;
        Color = c;
        Empty = false;
        Invalidate();
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Base, a, 6);
        var inner = Rectangle.Inflate(a, -3, -3);
        if (Empty)
        {
            DeluxArt.Slice(g, DeluxArt.Fill, inner, 4, Color.FromArgb(20, 20, 20), 0.6f);
        }
        else
        {
            DeluxArt.Slice(g, DeluxArt.Fill, inner, 4, Color);
            DeluxArt.Slice(g, DeluxArt.Shine, inner, 4, Color.White, Hover ? 0.5f : 0.25f);
        }
        DeluxArt.Slice(g, DeluxArt.Outline, a, 6);
    }
}

public sealed class DeluxViewport : DeluxWidget
{
    public override void Draw(Graphics g)
    {
        var a = Abs;
        using var b = new SolidBrush(Color.FromArgb(255, 14, 14, 16));
        g.FillRectangle(b, a);
    }

    public Rectangle ScreenBounds => Owner == null ? Rectangle.Empty : Owner.RectangleToScreen(Abs);
}

public sealed class DeluxPicture : DeluxWidget
{
    public Image? Image { get; set; }
    public string Caption { get; set; } = "";

    public void SetImage(Image? image)
    {
        Image = image;
        Invalidate();
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Base, a, 8);
        var inner = Rectangle.Inflate(a, -3, -3);
        DeluxArt.Slice(g, DeluxArt.Fill, inner, 6, Color.FromArgb(16, 16, 16), 1f);
        if (Image != null)
        {
            var st = g.Save();
            g.SetClip(inner);
            var k = Math.Min(inner.Width / (float)Image.Width, inner.Height / (float)Image.Height);
            var w = Image.Width * k;
            var h = Image.Height * k;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(Image, new RectangleF(inner.X + (inner.Width - w) / 2f, inner.Y + (inner.Height - h) / 2f, w, h));
            g.Restore(st);
        }
        DeluxArt.Slice(g, DeluxArt.Outline, a, 8);
        if (Caption.Length > 0)
        {
            using var f = DeluxArt.Font(12);
            using var sf = new StringFormat(StringFormatFlags.NoWrap);
            DeluxArt.Text(g, Caption, f, new RectangleF(a.X + 8, a.Y + 5, a.Width - 12, 18), sf, Color.FromArgb(200, 255, 255, 255));
        }
    }
}
