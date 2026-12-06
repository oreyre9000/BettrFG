#pragma warning disable CS8981
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using BettrFG.DeluxUI;

namespace BetterFG.Installer;

public sealed class newspage
{
    public string Image = "", Title = "", Text = "", Link = "";
}

public sealed class newscard : DeluxWidget
{
    private static readonly string BaseUrl = Environment.GetEnvironmentVariable("BETTRFG_NEWS_URL") ?? "https://assets.bettrfg.com/";
    private const int CardW = 278;
    private const int CardH = 116;
    private const int ArrowSide = 25;
    private const int ArrowW = 16;
    private const int ArrowH = 30;
    private const int ArrowInset = 3;
    private const int ArrowLift = 8;
    private const int Dot = 6;
    private const float SlideSeconds = 0.16f;
    private const float DismissHoverDelay = 2f;
    private const float DismissFade = 0.25f;
    private const float ShowFade = 0.3f;

    private static readonly Assembly asm = typeof(newscard).Assembly;
    private static Bitmap Sprite(string part) => DeluxArt.LoadBitmap(asm, $"assets.news.news_{part}.png");
    private static readonly Bitmap panelBase = Sprite("panel_base");
    private static readonly Bitmap panelFill = Sprite("panel_fill");
    private static readonly Bitmap panelOutline = Sprite("panel_outline");
    private static readonly Bitmap panelShine = Sprite("panel_shine");
    private static readonly Bitmap[] arrowL = { Sprite("arrowL_base"), Sprite("arrowL_fill"), Sprite("arrowL_shine") };
    private static readonly Bitmap[] arrowR = { Sprite("arrowR_base"), Sprite("arrowR_fill"), Sprite("arrowR_shine") };

    private readonly List<string> titles = new();
    private readonly List<string> images = new();
    private readonly List<List<newspage>> pages = new();
    internal readonly Dictionary<string, Image> Pictures = new(StringComparer.OrdinalIgnoreCase);

    private readonly Font titleFont = DeluxArt.Font(14, true);
    private readonly Font dismissFont = DeluxArt.Font(10, true);
    private Bitmap? mask, layer, frame;

    private int index;
    private int slide, slideDir;
    private float slideT;
    private float hoverTime, dismissA, glowA, showA;
    private bool dismissShown;
    private Point lastMouse;
    private bool wanted = true;
    private bool off = File.Exists(installerstuff.NewsOffStampFile);

    public newsviewer? Viewer { get; set; }

    public newscard()
    {
        Hand = true;
        Visible = false;
    }

    public override bool TracksMouse => true;

    public async Task LoadAsync(HttpClient http)
    {
        try
        {
            var json = await http.GetStringAsync(BaseUrl + "news.json?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
            using var doc = JsonDocument.Parse(json);
            var dates = new List<string>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var t = Str(e, "title");
                if (t.Length == 0)
                    continue;
                titles.Add(t);
                images.Add(Str(e, "image"));
                dates.Add(Str(e, "date"));
                var list = new List<newspage>();
                if (e.TryGetProperty("pages", out var ps) && ps.ValueKind == JsonValueKind.Array)
                    foreach (var p in ps.EnumerateArray())
                        list.Add(new newspage { Image = Str(p, "image"), Title = Str(p, "title"), Text = Str(p, "text"), Link = Str(p, "link") });
                pages.Add(list);
            }
            for (var i = 0; i < dates.Count; i++)
                if (string.CompareOrdinal(dates[i], dates[index]) > 0)
                    index = i;
        }
        catch
        {
            return;
        }

        Apply();
        foreach (var url in images.Concat(pages.SelectMany(l => l.Select(p => p.Image))).Where(u => u.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using var ms = new MemoryStream(await http.GetByteArrayAsync(BaseUrl + url));
                Pictures[url] = Image.FromStream(ms);
                Invalidate();
                Viewer?.Changed();
            }
            catch
            {
            }
        }
    }

    private static string Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public void SetShown(bool on)
    {
        wanted = on;
        Apply();
    }

    private void Apply()
    {
        var show = wanted && !off && titles.Count > 0;
        if (show && !Visible)
            showA = 0f;
        Visible = show;
    }

    private Rectangle CardRect => new(ArrowSide, 0, CardW, CardH);
    private Rectangle ArrowRect(int dir) => dir < 0
        ? new Rectangle(ArrowSide - ArrowInset - ArrowW, (CardH - ArrowH) / 2 - ArrowLift, ArrowW, ArrowH)
        : new Rectangle(ArrowSide + CardW + ArrowInset, (CardH - ArrowH) / 2 - ArrowLift, ArrowW, ArrowH);
    private Rectangle DismissRect => new(ArrowSide + 6, CardH - 4 - 16, 104, 16);
    private bool Openable => index < pages.Count && pages[index].Count > 0;

    public override bool Update(float dt)
    {
        if (!Visible)
        {
            hoverTime = 0f;
            dismissShown = false;
            return false;
        }

        var anim = false;
        if (showA < 1f)
        {
            showA = Math.Min(1f, showA + dt / ShowFade);
            anim = true;
        }

        var still = Mouse == lastMouse;
        lastMouse = Mouse;
        if (!Hover)
        {
            hoverTime = 0f;
            dismissShown = false;
        }
        else if (!dismissShown)
        {
            hoverTime = still ? hoverTime + dt : 0f;
            dismissShown = hoverTime >= DismissHoverDelay;
            anim = true;
        }

        var want = dismissShown ? 1f : 0f;
        if (dismissA != want)
        {
            dismissA = want > dismissA ? Math.Min(want, dismissA + dt / DismissFade) : Math.Max(want, dismissA - dt / DismissFade);
            anim = true;
        }

        var overCard = Hover && Openable && CardRect.Contains(Mouse) && !(dismissA > 0.9f && DismissRect.Contains(Mouse));
        Tip = overCard ? "Click for more info (full screen)" : "";
        var glow = overCard ? 1f : 0f;
        if (glow != glowA)
        {
            glowA = glow;
            anim = true;
        }

        if (slide != 0)
        {
            slideT += dt / SlideSeconds;
            if (slide == 1 && slideT >= 1f)
            {
                index = (index + slideDir + titles.Count) % titles.Count;
                slide = 2;
                slideT = 0f;
            }
            else if (slide == 2 && slideT >= 1f)
                slide = 0;
            anim = true;
        }

        if (anim)
            Invalidate();
        return anim || Hover;
    }

    public override void Clicked()
    {
        if (dismissA > 0.9f && DismissRect.Contains(Mouse))
        {
            off = true;
            Directory.CreateDirectory(Path.GetDirectoryName(installerstuff.NewsOffStampFile)!);
            File.WriteAllText(installerstuff.NewsOffStampFile, "off");
            Apply();
            return;
        }
        foreach (var dir in new[] { -1, 1 })
            if (titles.Count > 1 && Rectangle.Inflate(ArrowRect(dir), 4, 4).Contains(Mouse))
            {
                if (slide == 0)
                {
                    slideDir = dir;
                    slideT = 0f;
                    slide = 1;
                }
                return;
            }
        if (Openable && CardRect.Contains(Mouse))
            Viewer?.Open(pages[index]);
    }

    private float SlideX()
    {
        if (slide == 0)
            return 0f;
        var e = Math.Min(1f, Math.Max(0f, slideT));
        e = e * e * (3f - 2f * e);
        return slide == 1 ? -slideDir * CardW * e : slideDir * CardW * (1f - e);
    }

    private static void HSlice(Graphics g, Image img, Rectangle r, Color tint, float alpha = 1f)
    {
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix(new[]
        {
            new[] { tint.R / 255f, 0, 0, 0, 0 },
            new[] { 0, tint.G / 255f, 0, 0, 0 },
            new[] { 0, 0, tint.B / 255f, 0, 0 },
            new[] { 0, 0, 0, alpha, 0 },
            new[] { 0, 0, 0, 0, 1f }
        }));
        ia.SetWrapMode(WrapMode.TileFlipXY);
        const int src = 90;
        var dst = src / 2;
        g.DrawImage(img, new Rectangle(r.X, r.Y, dst, r.Height), 0, 0, src, img.Height, GraphicsUnit.Pixel, ia);
        g.DrawImage(img, new Rectangle(r.X + dst, r.Y, r.Width - dst * 2, r.Height), src, 0, img.Width - src * 2, img.Height, GraphicsUnit.Pixel, ia);
        g.DrawImage(img, new Rectangle(r.Right - dst, r.Y, dst, r.Height), img.Width - src, 0, src, img.Height, GraphicsUnit.Pixel, ia);
    }

    private static void Layers(Graphics g, Image[] parts, Rectangle r, float m)
    {
        var fill = Color.FromArgb((int)(255 * m), (int)(255 * m), (int)(255 * m));
        foreach (var (img, tint) in new[] { (parts[0], Color.White), (parts[1], fill), (parts[2], Color.White) })
        {
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { tint.R / 255f, 0, 0, 0, 0 },
                new[] { 0, tint.G / 255f, 0, 0, 0 },
                new[] { 0, 0, tint.B / 255f, 0, 0 },
                new[] { 0, 0, 0, 1f, 0 },
                new[] { 0, 0, 0, 0, 1f }
            }));
            g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        }
    }

    private Bitmap Mask(int w, int h)
    {
        if (mask != null)
            return mask;
        using var a = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(a)) HSlice(g, panelBase, new Rectangle(0, 0, w, h), Color.White);
        using (var g = Graphics.FromImage(b)) HSlice(g, panelFill, new Rectangle(0, 0, w, h), Color.White);
        mask = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, w, h);
        var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dm = mask.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var n = da.Stride * h;
        var ba = new byte[n];
        var bb = new byte[n];
        Marshal.Copy(da.Scan0, ba, 0, n);
        Marshal.Copy(db.Scan0, bb, 0, n);
        for (var i = 3; i < n; i += 4)
            ba[i] = bb[i] > 0 ? ba[i] : (byte)0;
        Marshal.Copy(ba, 0, dm.Scan0, n);
        a.UnlockBits(da);
        b.UnlockBits(db);
        mask.UnlockBits(dm);
        return mask;
    }

    private static void ApplyMask(Bitmap target, Bitmap m)
    {
        var rect = new Rectangle(0, 0, target.Width, target.Height);
        var dt = target.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var dm = m.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var n = dt.Stride * rect.Height;
        var bt = new byte[n];
        var bm = new byte[n];
        Marshal.Copy(dt.Scan0, bt, 0, n);
        Marshal.Copy(dm.Scan0, bm, 0, n);
        for (var i = 3; i < n; i += 4)
            bt[i] = (byte)(bt[i] * bm[i] / 255);
        Marshal.Copy(bt, 0, dt.Scan0, n);
        target.UnlockBits(dt);
        m.UnlockBits(dm);
    }

    public override void Draw(Graphics g)
    {
        var w = Size.Width;
        var h = Size.Height;
        layer ??= new Bitmap(w, h, PixelFormat.Format32bppArgb);
        frame ??= new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var card = CardRect;
        var x = SlideX();

        using (var lg = Graphics.FromImage(layer))
        {
            DeluxArt.Quality(lg);
            lg.Clear(Color.Transparent);
            lg.SetClip(card);
            Pictures.TryGetValue(images[index], out var pic);
            var area = new RectangleF(card.X + x, 0, CardW, CardH);
            if (pic != null)
            {
                float src = (float)pic.Width / pic.Height, dst = (float)CardW / CardH;
                var crop = src > dst
                    ? new RectangleF(pic.Width * (1f - dst / src) / 2f, 0, pic.Width * dst / src, pic.Height)
                    : new RectangleF(0, pic.Height * (1f - src / dst) / 2f, pic.Width, pic.Height * src / dst);
                lg.DrawImage(pic, area, crop, GraphicsUnit.Pixel);
            }
            using (var black = new SolidBrush(Color.Black))
                lg.FillRectangle(black, area.X, CardH / 2f, CardW, CardH / 2f);
            lg.ResetClip();
            HSlice(lg, panelShine, new Rectangle(0, 0, w, h), Color.White, 0.6f);
            if (glowA > 0f)
                HSlice(lg, panelShine, new Rectangle(0, 0, w, h), Color.White, glowA);
        }
        ApplyMask(layer, Mask(w, h));

        using (var fg = Graphics.FromImage(frame))
        {
            DeluxArt.Quality(fg);
            fg.Clear(Color.Transparent);
            HSlice(fg, panelBase, new Rectangle(0, 0, w, h), Color.FromArgb(10, 10, 10));
            fg.DrawImageUnscaled(layer, 0, 0);
            fg.SetClip(card);
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                DeluxArt.Text(fg, titles[index], titleFont, new RectangleF(card.X + x + 10, CardH / 2f + 4, CardW - 20, 36), sf, Color.White);
            fg.ResetClip();
            HSlice(fg, panelOutline, new Rectangle(0, 0, w, h), Color.White);

            if (titles.Count > 1)
            {
                foreach (var dir in new[] { -1, 1 })
                {
                    var ar = ArrowRect(dir);
                    var over = Hover && Rectangle.Inflate(ar, 4, 4).Contains(Mouse);
                    var m = over && Down ? 0.5f : over ? 0.95f : 0.65f;
                    Layers(fg, dir < 0 ? arrowL : arrowR, ar, m);
                }
                var total = titles.Count * Dot + (titles.Count - 1) * 4;
                var dx = card.X + (CardW - total) / 2;
                for (var i = 0; i < titles.Count; i++)
                    using (var b = new SolidBrush(Color.FromArgb(i == index ? 255 : 77, 255, 255, 255)))
                        fg.FillEllipse(b, dx + i * (Dot + 4), CardH - 5 - Dot, Dot, Dot);
            }

            if (dismissA > 0f)
            {
                var dr = DismissRect;
                var over = Hover && DismissRect.Contains(Mouse);
                var c = Color.FromArgb((int)(204 * (over ? 1f : 0.85f)), (int)(51 * (over ? 1f : 0.85f)), (int)(51 * (over ? 1f : 0.85f)));
                using var btn = new Bitmap(dr.Width, dr.Height, PixelFormat.Format32bppArgb);
                using (var bg = Graphics.FromImage(btn))
                {
                    DeluxArt.Quality(bg);
                    bg.DrawImageUnscaled(DeluxArt.Face(dr.Width, dr.Height, c), 0, 0);
                    bg.DrawImageUnscaled(DeluxArt.ShineLayer(dr.Width, dr.Height), 0, 0);
                    using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                    DeluxArt.Text(bg, "Don't show news feed", dismissFont, new RectangleF(0, 0, dr.Width, dr.Height), sf, Color.White);
                }
                Draw(fg, btn, dr, dismissA);
            }
        }

        Draw(g, frame, Abs, showA);
    }

    private static void Draw(Graphics g, Image img, Rectangle r, float alpha)
    {
        if (alpha >= 0.999f)
        {
            g.DrawImage(img, r);
            return;
        }
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
        g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
    }
}

public sealed class newsviewer : DeluxWidget
{
    private const int BarH = 60;
    private const int Btn = 26;
    private const int Edge = 11;
    private const int LinkW = 90;
    private const float SlideSeconds = 0.18f;

    private readonly newscard card;
    private readonly Dictionary<string, Bitmap> blurs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<newspage> pages = new();
    private readonly Font titleFont = DeluxArt.Font(15, true);
    private readonly Font textFont = DeluxArt.Font(12);
    private readonly Font countFont = DeluxArt.Font(11);
    private readonly Font btnFont = DeluxArt.Font(13, true);
    private int i;
    private int slide, slideDir;
    private float slideT;

    public Action<Action>? Fade { get; set; }
    public Action<DeluxWidget?>? SetFocus { get; set; }

    public newsviewer(newscard card)
    {
        this.card = card;
        Visible = false;
        Hand = true;
    }

    public override bool Focusable => true;
    public override bool TracksMouse => true;

    public void Changed() => Invalidate();

    public void Open(List<newspage> list)
    {
        if (Visible || list.Count == 0)
            return;
        pages.Clear();
        pages.AddRange(list);
        i = 0;
        slide = 0;
        Fade?.Invoke(() =>
        {
            Visible = true;
            SetFocus?.Invoke(this);
        });
    }

    public void Close()
    {
        if (!Visible)
            return;
        Fade?.Invoke(() =>
        {
            Visible = false;
            SetFocus?.Invoke(null);
        });
    }

    private void Step(int d)
    {
        if (pages.Count < 2 || slide != 0)
            return;
        slideDir = d;
        slideT = 0f;
        slide = 1;
    }

    public override void KeyDown(Keys key, Keys modifiers)
    {
        if (key == Keys.Escape) Close();
        else if (key == Keys.Right) Step(1);
        else if (key == Keys.Left) Step(-1);
    }

    private Rectangle CloseRect => new(Size.Width - Edge - Btn, Edge, Btn, Btn);
    private Rectangle PrevRect => new(Edge, (Size.Height - Btn) / 2, Btn, Btn);
    private Rectangle NextRect => new(Size.Width - Edge - Btn, (Size.Height - Btn) / 2, Btn, Btn);
    private Rectangle LinkRect => new(Size.Width - Edge * 3 - LinkW, Size.Height - 8 - 18, LinkW, 18);

    private static bool SafeLink(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    public override void Clicked()
    {
        if (CloseRect.Contains(Mouse)) Close();
        else if (pages.Count > 1 && PrevRect.Contains(Mouse)) Step(-1);
        else if (pages.Count > 1 && NextRect.Contains(Mouse)) Step(1);
        else if (SafeLink(pages[i].Link) && LinkRect.Contains(Mouse))
            Process.Start(new ProcessStartInfo(pages[i].Link) { UseShellExecute = true });
    }

    public override bool Update(float dt)
    {
        if (!Visible)
            return false;
        if (slide != 0)
        {
            slideT += dt / SlideSeconds;
            if (slide == 1 && slideT >= 1f)
            {
                i = (i + slideDir + pages.Count) % pages.Count;
                slide = 2;
                slideT = 0f;
            }
            else if (slide == 2 && slideT >= 1f)
                slide = 0;
            Invalidate();
            return true;
        }
        if (Hover)
            Invalidate();
        return Hover;
    }

    private Bitmap Blur(string key, Image src)
    {
        if (blurs.TryGetValue(key, out var b))
            return b;
        var w = 48;
        var h = Math.Max(1, (int)Math.Round(48f * src.Height / src.Width));
        b = new Bitmap(w, h);
        using (var g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(src, new Rectangle(0, 0, w, h));
        }
        blurs[key] = b;
        return b;
    }

    private void Button(Graphics g, Rectangle r, string text, Color c, Font font)
    {
        var over = Hover && r.Contains(Mouse);
        var m = over && Down ? 0.5f : over ? 0.95f : 0.75f;
        var fc = Color.FromArgb((int)(c.R * m), (int)(c.G * m), (int)(c.B * m));
        g.DrawImageUnscaled(DeluxArt.Face(r.Width, r.Height, fc), r.X, r.Y);
        g.DrawImageUnscaled(DeluxArt.ShineLayer(r.Width, r.Height), r.X, r.Y);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        DeluxArt.Text(g, text, font, new RectangleF(r.X, r.Y, r.Width, r.Height), sf, Color.White);
    }

    public override void Draw(Graphics g)
    {
        var r = Abs;
        var state = g.Save();
        g.SetClip(r);
        g.FillRectangle(Brushes.Black, r);

        var p = pages[i];
        card.Pictures.TryGetValue(p.Image, out var pic);
        if (pic != null)
        {
            var blur = Blur(p.Image, pic);
            var env = Math.Max((float)r.Width / pic.Width, (float)r.Height / pic.Height);
            var bw = pic.Width * env;
            var bh = pic.Height * env;
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.8f });
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(blur, new Rectangle((int)(r.X + (r.Width - bw) / 2), (int)(r.Y + (r.Height - bh) / 2), (int)bw, (int)bh), 0, 0, blur.Width, blur.Height, GraphicsUnit.Pixel, ia);
        }

        var x = 0f;
        if (slide != 0)
        {
            var e = Math.Min(1f, Math.Max(0f, slideT));
            e = e * e * (3f - 2f * e);
            x = slide == 1 ? -slideDir * r.Width * e : slideDir * r.Width * (1f - e);
        }
        g.TranslateTransform(x, 0);

        if (pic != null)
        {
            var fit = Math.Min((float)r.Width / pic.Width, (float)r.Height / pic.Height);
            var fw = pic.Width * fit;
            var fh = pic.Height * fit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(pic, r.X + (r.Width - fw) / 2, r.Y + (r.Height - fh) / 2, fw, fh);
        }

        var link = SafeLink(p.Link);
        if (p.Title.Length > 0 || p.Text.Length > 0 || pages.Count > 1 || link)
        {
            var bar = new Rectangle(r.X, r.Bottom - BarH, r.Width, BarH);
            using (var bb = new SolidBrush(Color.FromArgb(230, 0, 0, 0)))
                g.FillRectangle(bb, bar);
            using var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord };
            var right = link ? Edge * 4 + LinkW : Edge * 3;
            DeluxArt.Text(g, p.Title, titleFont, new RectangleF(bar.X + Edge * 3, bar.Y + 7, bar.Width - Edge * 3 - 70, 20), sf, Color.White);
            DeluxArt.Text(g, p.Text, textFont, new RectangleF(bar.X + Edge * 3, bar.Y + 28, bar.Width - Edge * 3 - right, 28), sf, Color.FromArgb(209, 255, 255, 255));
            if (pages.Count > 1)
                using (var cf = new StringFormat { Alignment = StringAlignment.Far })
                    DeluxArt.Text(g, $"{i + 1} / {pages.Count}", countFont, new RectangleF(bar.Right - Edge * 3 - 64, bar.Y + 8, 64, 16), cf, Color.FromArgb(179, 255, 255, 255));
        }
        if (link)
        {
            var lr = LinkRect;
            lr.Offset(r.X, r.Y);
            Button(g, lr, "Open link", Color.FromArgb(89, 140, 230), countFont);
        }

        g.TranslateTransform(-x, 0);
        g.TranslateTransform(r.X, r.Y);
        Button(g, CloseRect, "✕", Color.FromArgb(153, 46, 46), btnFont);
        if (pages.Count > 1)
        {
            Button(g, PrevRect, "<", Color.FromArgb(89, 140, 230), btnFont);
            Button(g, NextRect, ">", Color.FromArgb(89, 140, 230), btnFont);
        }
        g.Restore(state);
    }
}
#pragma warning restore CS8981
