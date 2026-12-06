using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BettrFG.DeluxUI;

public sealed class DeluxModal
{
    public string Title = "";
    public Size Size = new(480, 240);
    public readonly List<DeluxWidget> Widgets = new();
    public Action? Cancelled;
    public Action? Closed;
    internal Rectangle Rect;

    public T Add<T>(T w) where T : DeluxWidget
    {
        Widgets.Add(w);
        return w;
    }
}

public class DeluxForm : Form
{
    [StructLayout(LayoutKind.Sequential)] private struct NPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NSize { public int CX, CY; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct NBlend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NBitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref NSize size, IntPtr hdcSrc, ref NPoint src, uint key, ref NBlend blend, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref NBitmapInfo bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);

    public const int ShellMargin = 36;
    public const int TitleH = 34;
    private const float FadeSeconds = 0.5f;

    private int panelW = 752;
    private int panelH = 526;
    private IntPtr memDC, dib, dibBits;
    private Bitmap? frameBmp, panelBmp, contentBmp;
    private Graphics? frameG, contentG;
    private readonly List<DeluxWidget> shellWidgets = new();
    private readonly List<DeluxWidget> contentWidgets = new();
    private DeluxWidget? hoverW, pressW, focusW;
    private DeluxModal? modal;
    private Point lastMouse;
    private float tipT;
    private float contentAlpha = 1f;
    private bool fading, fadePhase2, dirty = true;
    private float fadeT;
    private Action? fadeAction;
    private float popT = -1f;
    private readonly Stopwatch frameClock = Stopwatch.StartNew();
    private double lastFrame;
    private System.Windows.Forms.Timer? frameTimer;
    private DeluxCaption? capMin, capSquare, capClose;
    private DeluxLabel? capTitle;

    internal DeluxCombo? OpenCombo;

    public int PanelW => panelW;
    public int PanelH => panelH;
    public Size ContentSize => new(panelW, panelH - TitleH);
    public bool Resizable { get; set; }
    public Size MinPanelSize { get; set; } = new(640, 400);
    public DeluxWidget? FocusedWidget => focusW;
    public bool IsModalOpen => modal != null;

    public Size PanelSize
    {
        get => new(panelW, panelH);
        set
        {
            panelW = value.Width;
            panelH = value.Height;
            ClientSize = new Size(panelW + ShellMargin * 2, panelH + ShellMargin * 2);
        }
    }

    public DeluxForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000;
            cp.Style |= 0x00020000;
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    public void MarkDirty() => dirty = true;

    public bool SaveFrame(string path)
    {
        if (frameBmp == null) return false;
        Render();
        frameBmp.Save(path, ImageFormat.Png);
        return true;
    }

    public void RenderNow() => Render();

    public void Pop() => popT = 0f;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        panelW = Math.Max(1, ClientSize.Width - ShellMargin * 2);
        panelH = Math.Max(1, ClientSize.Height - ShellMargin * 2);
        if (Resizable)
            MinimumSize = new Size(MinPanelSize.Width + ShellMargin * 2, MinPanelSize.Height + ShellMargin * 2);
        AllocBuffers();
        timeBeginPeriod(1);
        lastFrame = frameClock.Elapsed.TotalSeconds;
        frameTimer = new System.Windows.Forms.Timer { Interval = 8 };
        frameTimer.Tick += (_, _) => Frame();
        frameTimer.Start();
        dirty = true;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        frameTimer?.Stop();
        FreeBuffers();
        base.OnHandleDestroyed(e);
    }

    private void FreeBuffers()
    {
        frameG?.Dispose();
        contentG?.Dispose();
        frameBmp?.Dispose();
        contentBmp?.Dispose();
        panelBmp?.Dispose();
        frameG = contentG = null;
        frameBmp = contentBmp = panelBmp = null;
        if (dib != IntPtr.Zero) DeleteObject(dib);
        if (memDC != IntPtr.Zero) DeleteDC(memDC);
        dib = memDC = IntPtr.Zero;
    }

    private void AllocBuffers()
    {
        FreeBuffers();
        var w = ClientSize.Width;
        var h = ClientSize.Height;
        if (w <= 0 || h <= 0)
            return;
        memDC = CreateCompatibleDC(IntPtr.Zero);
        var bih = new NBitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
        dib = CreateDIBSection(memDC, ref bih, 0, out dibBits, IntPtr.Zero, 0);
        SelectObject(memDC, dib);
        frameBmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, dibBits);
        frameG = Graphics.FromImage(frameBmp);
        contentBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        contentG = Graphics.FromImage(contentBmp);
        panelBmp = new Bitmap(panelW, panelH, PixelFormat.Format32bppPArgb);
        using (var pg = Graphics.FromImage(panelBmp))
        {
            DeluxArt.Quality(pg);
            DeluxArt.Slice(pg, DeluxArt.Panel, new Rectangle(0, 0, panelW, panelH), 8);
            DeluxArt.Slice(pg, DeluxArt.Panel, new Rectangle(0, 0, panelW, panelH), 8);
            DeluxArt.Slice(pg, DeluxArt.Outline, new Rectangle(0, 0, panelW, panelH), 8);
        }
        dirty = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized || ClientSize.Width <= ShellMargin * 2 || ClientSize.Height <= ShellMargin * 2)
            return;
        panelW = ClientSize.Width - ShellMargin * 2;
        panelH = ClientSize.Height - ShellMargin * 2;
        if (IsHandleCreated)
        {
            AllocBuffers();
            LayoutCaption();
            OnPanelResized();
        }
        dirty = true;
    }

    protected virtual void OnPanelResized() { }

    protected virtual void OnFrame(float dt) { }

    protected virtual void OnFrameError(Exception ex) { }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084 && Resizable && WindowState == FormWindowState.Normal)
        {
            var lp = m.LParam.ToInt64();
            var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int l = ShellMargin, t = ShellMargin, r = ShellMargin + panelW, b = ShellMargin + panelH;
            if (pt.X >= l - 3 && pt.X <= r + 3 && pt.Y >= t - 3 && pt.Y <= b + 3)
            {
                var left = pt.X < l + 7;
                var right = pt.X > r - 7;
                var top = pt.Y < t + 3;
                var bottom = pt.Y > b - 7;
                var hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17
                    : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
                if (hit != 0)
                {
                    m.Result = (IntPtr)hit;
                    return;
                }
            }
        }
        base.WndProc(ref m);
    }

    private void DragWindow()
    {
        ReleaseCapture();
        SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
    }

    public T AddShell<T>(T w) where T : DeluxWidget
    {
        w.Origin = new Point(ShellMargin, ShellMargin);
        w.Owner = this;
        shellWidgets.Add(w);
        dirty = true;
        return w;
    }

    public T AddContent<T>(T w) where T : DeluxWidget
    {
        w.Origin = new Point(ShellMargin, ShellMargin + TitleH);
        w.Owner = this;
        contentWidgets.Add(w);
        dirty = true;
        return w;
    }

    public void RemoveContent(DeluxWidget w)
    {
        contentWidgets.Remove(w);
        if (hoverW == w) hoverW = null;
        if (pressW == w) pressW = null;
        if (focusW == w) focusW = null;
        w.Owner = null;
        dirty = true;
    }

    protected void BuildCaption(string title, Icon icon)
    {
        var picture = new Icon(icon, 32, 32).ToBitmap();
        AddShell(new DeluxCaption { Glyph = DeluxGlyph.Icon, Picture = picture, Location = new Point(12, 7), Size = new Size(20, 20) });
        capTitle = AddShell(new DeluxLabel { Text = title, Location = new Point(40, 7), MaxWidth = 700 });
        capMin = AddShell(new DeluxCaption { Glyph = DeluxGlyph.Minimize, Hand = true, Size = new Size(30, 26) });
        capMin.Click += (_, _) => WindowState = FormWindowState.Minimized;
        capSquare = AddShell(new DeluxCaption { Glyph = DeluxGlyph.Square, Dead = true, Enabled = false, Size = new Size(30, 26) });
        capClose = AddShell(new DeluxCaption { Glyph = DeluxGlyph.Close, Hand = true, Size = new Size(30, 26) });
        capClose.Click += (_, _) => Close();
        LayoutCaption();
    }

    public void SetCaptionTitle(string title)
    {
        if (capTitle != null) capTitle.Text = title;
    }

    private void LayoutCaption()
    {
        if (capMin == null || capSquare == null || capClose == null) return;
        capMin.Location = new Point(panelW - 108, 4);
        capSquare.Location = new Point(panelW - 72, 4);
        capClose.Location = new Point(panelW - 36, 4);
    }

    public void SetFocus(DeluxWidget? w)
    {
        if (focusW == w) return;
        var old = focusW;
        focusW = w;
        old?.LostFocus();
        w?.GotFocus();
        dirty = true;
    }

    public void OpenModal(DeluxModal m)
    {
        CloseModal();
        modal = m;
        m.Rect = new Rectangle(ShellMargin + (panelW - m.Size.Width) / 2, ShellMargin + (panelH - m.Size.Height) / 2, m.Size.Width, m.Size.Height);
        foreach (var w in m.Widgets)
        {
            w.Origin = new Point(m.Rect.X, m.Rect.Y + TitleH);
            w.Owner = this;
        }
        if (hoverW != null) hoverW.Hover = false;
        hoverW = null;
        SetFocus(null);
        dirty = true;
    }

    public void CloseModal()
    {
        if (modal == null) return;
        var m = modal;
        modal = null;
        foreach (var w in m.Widgets) w.Owner = null;
        if (hoverW != null) hoverW.Hover = false;
        hoverW = null;
        SetFocus(null);
        dirty = true;
        m.Closed?.Invoke();
    }

    private DeluxWidget? Hit(Point p)
    {
        if (modal != null)
        {
            for (var i = modal.Widgets.Count - 1; i >= 0; i--)
            {
                var w = modal.Widgets[i];
                if (w.Visible && w.Enabled && w.Abs.Contains(p)) return w;
            }
            return null;
        }
        for (var i = contentWidgets.Count - 1; i >= 0; i--)
            if (contentWidgets[i].Visible && contentWidgets[i].Enabled && contentWidgets[i].Abs.Contains(p))
                return contentWidgets[i];
        for (var i = shellWidgets.Count - 1; i >= 0; i--)
            if (shellWidgets[i].Visible && shellWidgets[i].Enabled && shellWidgets[i].Abs.Contains(p))
                return shellWidgets[i];
        return null;
    }

    private void UpdateHover(Point p)
    {
        lastMouse = p;
        var w = fading ? null : OpenCombo != null && OpenCombo.ListRect.Contains(p) ? null : Hit(p);
        if (w != hoverW)
        {
            if (hoverW != null) hoverW.Hover = false;
            hoverW = w;
            if (w != null) w.Hover = true;
            tipT = 0;
            Cursor = w == null ? Cursors.Default : w.Hand ? Cursors.Hand : w is DeluxTextBox ? Cursors.IBeam : Cursors.Default;
            dirty = true;
        }
        if (w != null)
        {
            var np = new Point(p.X - w.Abs.X, p.Y - w.Abs.Y);
            if (np != w.Mouse && w.TracksMouse) dirty = true;
            w.Mouse = np;
        }
        OpenCombo?.ListMove(p);
    }

    private static Point Local(DeluxWidget w, Point p) => new(p.X - w.Abs.X, p.Y - w.Abs.Y);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        UpdateHover(e.Location);
        if (pressW != null)
            pressW.MouseMove(Local(pressW, e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateHover(new Point(-1000, -1000));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (OpenCombo != null)
        {
            OpenCombo.Wheel(e.Delta);
            return;
        }
        var w = Hit(e.Location);
        if (w == null && modal == null)
            foreach (var c in contentWidgets)
                if (c.Visible && c.Abs.Contains(e.Location)) w = c;
        w?.Wheel(e.Delta);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (fading)
            return;
        if (e.Button == MouseButtons.Right)
        {
            if (OpenCombo != null) return;
            UpdateHover(e.Location);
            hoverW?.RightClicked(Local(hoverW, e.Location));
            return;
        }
        if (e.Button != MouseButtons.Left)
            return;
        if (OpenCombo != null)
        {
            var combo = OpenCombo;
            if (combo.ListRect.Contains(e.Location))
                combo.ListPick(e.Location);
            combo.Close();
            return;
        }
        UpdateHover(e.Location);
        var target = hoverW;
        SetFocus(target is { Focusable: true } ? target : null);
        if (target != null)
        {
            pressW = target;
            pressW.Down = true;
            dirty = true;
            pressW.MouseDown(Local(pressW, e.Location));
        }
        else if (modal == null && new Rectangle(ShellMargin, ShellMargin, panelW, TitleH).Contains(e.Location))
            DragWindow();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (pressW == null || e.Button != MouseButtons.Left)
            return;
        var w = pressW;
        pressW = null;
        w.Down = false;
        dirty = true;
        w.MouseUp(Local(w, e.Location));
        if (w == hoverW)
            w.Clicked();
    }

    protected override bool IsInputKey(Keys keyData) => focusW != null || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (focusW != null)
        {
            focusW.KeyDown(e.KeyCode, e.Modifiers);
            e.Handled = true;
            return;
        }
        if (modal != null && e.KeyCode == Keys.Escape)
        {
            var m = modal;
            CloseModal();
            m.Cancelled?.Invoke();
            e.Handled = true;
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (focusW != null)
        {
            focusW.KeyPress(e.KeyChar);
            e.Handled = true;
        }
    }

    public void FadeSwap(Action midpoint)
    {
        if (fading)
        {
            fadeAction = null;
            midpoint();
            return;
        }
        fadeAction = midpoint;
        fadePhase2 = false;
        fadeT = 0f;
        fading = true;
    }

    public void FadeIn()
    {
        fadeAction = null;
        fadePhase2 = true;
        fadeT = 0f;
        contentAlpha = 0f;
        fading = true;
        Pop();
    }

    private void Frame()
    {
        var now = frameClock.Elapsed.TotalSeconds;
        var dt = (float)Math.Min(0.1, now - lastFrame);
        lastFrame = now;
        try { OnFrame(dt); }
        catch (Exception ex) { OnFrameError(ex); }
        var anim = false;
        foreach (var w in shellWidgets) anim |= w.Update(dt);
        foreach (var w in contentWidgets) anim |= w.Update(dt);
        if (modal != null)
            foreach (var w in modal.Widgets) anim |= w.Update(dt);
        anim |= FadeStep(dt);
        if (popT >= 0f)
        {
            popT += dt;
            anim = true;
            if (popT > 0.6f) popT = -1f;
        }
        if (hoverW != null && hoverW.Tip.Length > 0 && tipT < 0.6f)
        {
            tipT += dt;
            anim = true;
        }
        if (anim || dirty)
            Render();
    }

    private bool FadeStep(float dt)
    {
        if (!fading)
            return false;
        fadeT += dt / FadeSeconds;
        if (!fadePhase2)
        {
            contentAlpha = Math.Max(0f, 1f - fadeT);
            if (fadeT >= 1f)
            {
                var act = fadeAction;
                fadeAction = null;
                act?.Invoke();
                fadePhase2 = true;
                fadeT = 0f;
                contentAlpha = 0f;
                Pop();
            }
        }
        else
        {
            contentAlpha = Math.Min(1f, fadeT);
            if (fadeT >= 1f)
            {
                fading = false;
                contentAlpha = 1f;
            }
        }
        return true;
    }

    private void Render()
    {
        if (frameG == null || panelBmp == null || contentG == null || contentBmp == null || WindowState == FormWindowState.Minimized)
            return;
        dirty = false;
        var g = frameG;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(Color.Transparent);
        g.CompositingMode = CompositingMode.SourceOver;
        DeluxArt.Quality(g);
        g.DrawImageUnscaled(panelBmp, ShellMargin, ShellMargin);
        foreach (var w in shellWidgets)
            if (w.Visible) w.Draw(g);

        if (contentAlpha >= 0.999f)
        {
            foreach (var w in contentWidgets)
                if (w.Visible) w.Draw(g);
        }
        else if (contentAlpha > 0f)
        {
            contentG.CompositingMode = CompositingMode.SourceCopy;
            contentG.Clear(Color.Transparent);
            contentG.CompositingMode = CompositingMode.SourceOver;
            DeluxArt.Quality(contentG);
            foreach (var w in contentWidgets)
                if (w.Visible) w.Draw(contentG);
            using var ia = new ImageAttributes();
            ia.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { 1f, 0, 0, 0, 0 },
                new[] { 0, 1f, 0, 0, 0 },
                new[] { 0, 0, 1f, 0, 0 },
                new[] { 0, 0, 0, contentAlpha, 0 },
                new[] { 0, 0, 0, 0, 1f }
            }));
            g.DrawImage(contentBmp, new Rectangle(0, 0, contentBmp.Width, contentBmp.Height), 0, 0, contentBmp.Width, contentBmp.Height, GraphicsUnit.Pixel, ia);
        }

        DrawModal(g);
        OpenCombo?.DrawList(g);
        DrawTip(g);
        DrawPops(g);

        var size = new NSize { CX = frameBmp!.Width, CY = frameBmp.Height };
        var src = new NPoint();
        var blend = new NBlend { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
        if (!UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, memDC, ref src, 0, ref blend, 2))
            LayerError = Marshal.GetLastWin32Error();
        else
            LayerPushes++;
    }

    public int LayerError { get; private set; }
    public int LayerPushes { get; private set; }

    private void DrawModal(Graphics g)
    {
        if (modal == null)
            return;
        using (var dim = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
            g.FillRectangle(dim, ShellMargin + 2, ShellMargin + 2, panelW - 4, panelH - 4);
        var r = modal.Rect;
        DeluxArt.Slice(g, DeluxArt.Panel, r, 8);
        DeluxArt.Slice(g, DeluxArt.Outline, r, 8);
        using (var tf = DeluxArt.Font(16, true))
        using (var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            DeluxArt.Text(g, modal.Title.ToUpperInvariant(), tf, new RectangleF(r.X + 14, r.Y + 8, r.Width - 28, 24), sf, DeluxArt.TextTitle);
        foreach (var w in modal.Widgets)
            if (w.Visible) w.Draw(g);
    }

    private void DrawTip(Graphics g)
    {
        if (hoverW == null || hoverW.Tip.Length == 0 || tipT < 0.6f)
            return;
        using var font = DeluxArt.Font(13);
        var s = g.MeasureString(hoverW.Tip, font);
        var x = lastMouse.X + 14;
        var y = lastMouse.Y + 20;
        if (x + s.Width + 16 > ClientSize.Width) x = (int)(ClientSize.Width - s.Width - 18);
        if (y + s.Height + 10 > ClientSize.Height) y = lastMouse.Y - (int)s.Height - 18;
        var r = new Rectangle(x, y, (int)s.Width + 16, (int)s.Height + 10);
        DeluxArt.Slice(g, DeluxArt.Panel, r, 8);
        DeluxArt.Slice(g, DeluxArt.Outline, r, 8);
        using var sf = new StringFormat(StringFormatFlags.NoWrap);
        DeluxArt.Text(g, hoverW.Tip, font, new RectangleF(r.X + 8, r.Y + 5, s.Width + 4, s.Height), sf, Color.White);
    }

    private static readonly float[] PopOffset = { 0f, 12.82f, 15.93f, 16f, 16f, 16f };
    private static readonly float[] PopScale = { 0.6f, 1.1f, 0.925f, 0.792f, 0.659f, 0.6f };
    private static readonly float[] PopOpacity = { 0.6f, 1f, 1f, 0.4f, 0.4f, 0f };

    private void DrawPops(Graphics g)
    {
        if (popT < 0f)
            return;
        var i = Math.Min(5, (int)(popT / 0.5f * 6f));
        if (PopOpacity[i] <= 0f)
            return;
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix(new[]
        {
            new[] { 1f, 0, 0, 0, 0 },
            new[] { 0, 1f, 0, 0, 0 },
            new[] { 0, 0, 1f, 0, 0 },
            new[] { 0, 0, 0, PopOpacity[i], 0 },
            new[] { 0, 0, 0, 0, 1f }
        }));
        var corners = new[]
        {
            (ShellMargin + 2, ShellMargin + 2, 1f, 1f),
            (ShellMargin + panelW - 2, ShellMargin + 2, -1f, 1f),
            (ShellMargin + 2, ShellMargin + panelH - 2, 1f, -1f),
            (ShellMargin + panelW - 2, ShellMargin + panelH - 2, -1f, -1f)
        };
        foreach (var (px, py, fx, fy) in corners)
        {
            var st = g.Save();
            g.TranslateTransform(px, py);
            g.ScaleTransform(fx, fy);
            g.TranslateTransform(-PopOffset[i], -PopOffset[i]);
            g.ScaleTransform(PopScale[i], PopScale[i]);
            g.DrawImage(DeluxArt.Pop, new Rectangle(-15, -15, 20, 20), 0, 0, DeluxArt.Pop.Width, DeluxArt.Pop.Height, GraphicsUnit.Pixel, ia);
            g.Restore(st);
        }
    }
}
