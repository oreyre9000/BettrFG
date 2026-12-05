using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace BettrFG.DeluxUI;

public static class DeluxArt
{
    private static readonly Assembly asm = typeof(DeluxArt).Assembly;

    public static Bitmap LoadBitmap(string endsWithName) => LoadBitmap(asm, endsWithName);

    public static Bitmap LoadBitmap(Assembly source, string endsWithName)
    {
        var resourceName = source.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith(endsWithName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("missing texture " + endsWithName);
        using var stream = source.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("failed opening texture " + endsWithName);
        return new Bitmap(stream);
    }

    public static Icon LoadIcon(Assembly source, string endsWithName)
    {
        var resourceName = source.GetManifestResourceNames()
            .FirstOrDefault(x => x.EndsWith(endsWithName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("missing icon " + endsWithName);
        using var stream = source.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("failed opening icon " + endsWithName);
        return new Icon(stream);
    }

    public static readonly Bitmap Base = LoadBitmap("assets.delux.base.png");
    public static readonly Bitmap Fill = LoadBitmap("assets.delux.colorfill.png");
    public static readonly Bitmap Shine = LoadBitmap("assets.delux.shineoverlay.png");
    public static readonly Bitmap Panel = LoadBitmap("assets.delux.panel.png");
    public static readonly Bitmap Hisha = LoadBitmap("assets.delux.panel_hisha.png");
    public static readonly Bitmap Outline = LoadBitmap("assets.delux.paneloutline.png");
    public static readonly Bitmap Pop = LoadBitmap("assets.delux.pop.png");

    public static readonly Color Dark = Color.FromArgb(0x33, 0x33, 0x33);
    public static readonly Color Accent = Color.FromArgb(0x38, 0x53, 0x69);
    public static readonly Color Green = Color.FromArgb(0x4d, 0xbf, 0x4d);
    public static readonly Color Gold = Color.FromArgb(0xff, 0xd9, 0x33);
    public static readonly Color TextDim = Color.FromArgb(89, 255, 255, 255);
    public static readonly Color TextTitle = Color.FromArgb(217, 255, 255, 255);

    private static readonly PrivateFontCollection fonts = new();
    private static readonly FontFamily family = LoadFamily();
    private static readonly Dictionary<(int, int, int, int), Bitmap> faces = new();
    private static readonly Dictionary<(int, int), Bitmap> shines = new();
    private static readonly Dictionary<(int, int), Bitmap> masks = new();
    private static readonly Bitmap measureBmp = new(1, 1);
    private static readonly Graphics measureG = Graphics.FromImage(measureBmp);
    private static string? iconFace;

    private static FontFamily LoadFamily()
    {
        var name = Array.Find(asm.GetManifestResourceNames(), x => x.EndsWith("assets.SourceSans3-Medium.ttf", StringComparison.OrdinalIgnoreCase))!;
        using var s = asm.GetManifestResourceStream(name)!;
        var bytes = new byte[s.Length];
        s.ReadExactly(bytes);
        var mem = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, mem, bytes.Length);
        fonts.AddMemoryFont(mem, bytes.Length);
        return fonts.Families[0];
    }

    public static Font Font(float px, bool bold = false) =>
        new Font(family, px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);

    public static Font IconFont(float px)
    {
        if (iconFace == null)
        {
            using var installed = new InstalledFontCollection();
            iconFace = installed.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        }
        return new Font(iconFace, px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static float Smooth(float a, float b, float x)
    {
        var t = Math.Min(1f, Math.Max(0f, (x - a) / (b - a)));
        return t * t * (3f - 2f * t);
    }

    public static void Quality(Graphics g)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
    }

    public static void Slice(Graphics g, Image img, Rectangle r, int cs, Color? tint = null, float alpha = 1f)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return;
        cs = Math.Min(cs, Math.Min(r.Width, r.Height) / 2);
        var t = tint ?? Color.White;
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix(new[]
        {
            new[] { t.R / 255f, 0, 0, 0, 0 },
            new[] { 0, t.G / 255f, 0, 0, 0 },
            new[] { 0, 0, t.B / 255f, 0, 0 },
            new[] { 0, 0, 0, alpha, 0 },
            new[] { 0, 0, 0, 0, 1f }
        }));
        ia.SetWrapMode(WrapMode.TileFlipXY);
        const int s = 16;
        int[] dxs = { r.Left, r.Left + cs, r.Right - cs, r.Right };
        int[] dys = { r.Top, r.Top + cs, r.Bottom - cs, r.Bottom };
        int[] sxs = { 0, s, img.Width - s, img.Width };
        int[] sys = { 0, s, img.Height - s, img.Height };
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                var dest = new Rectangle(dxs[i], dys[j], dxs[i + 1] - dxs[i], dys[j + 1] - dys[j]);
                if (dest.Width <= 0 || dest.Height <= 0)
                    continue;
                g.DrawImage(img, dest, sxs[i], sys[j], sxs[i + 1] - sxs[i], sys[j + 1] - sys[j], GraphicsUnit.Pixel, ia);
            }
    }

    public static void Text(Graphics g, string text, Font font, RectangleF rect, StringFormat sf, Color color)
    {
        using (var shadow = new SolidBrush(Color.FromArgb((int)(204 * color.A / 255f), 0, 0, 0)))
            g.DrawString(text, font, shadow, new RectangleF(rect.X, rect.Y - 1.6f, rect.Width, rect.Height), sf);
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, rect, sf);
    }

    public static float TextWidth(string text, Font font)
    {
        if (text.Length == 0)
            return 0f;
        return measureG.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic).Width;
    }

    public static Bitmap Face(int w, int h, Color fc)
    {
        var key = (w, h, fc.ToArgb(), 0);
        if (faces.TryGetValue(key, out var hit))
            return hit;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Quality(g);
        Slice(g, Base, new Rectangle(0, 0, w, h), 8);
        Slice(g, Fill, new Rectangle(0, 0, w, h), 8, fc);
        return faces[key] = bmp;
    }

    public static Bitmap ShineLayer(int w, int h)
    {
        if (shines.TryGetValue((w, h), out var hit))
            return hit;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Quality(g);
        Slice(g, Shine, new Rectangle(0, 0, w, h), 8, Color.White, 0.4f);
        return shines[(w, h)] = bmp;
    }

    public static Bitmap Mask(int w, int h)
    {
        if (masks.TryGetValue((w, h), out var hit))
            return hit;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Quality(g);
        Slice(g, Fill, new Rectangle(0, 0, w, h), 8);
        return masks[(w, h)] = bmp;
    }
}
