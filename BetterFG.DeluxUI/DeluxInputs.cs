using System.Drawing;

namespace BettrFG.DeluxUI;

public sealed class DeluxSlider : DeluxWidget
{
    private float min, max = 1f, value;
    private bool dragging;

    public float Minimum { get => min; set { min = value; Invalidate(); } }
    public float Maximum { get => max; set { max = value; Invalidate(); } }
    public Color FillColor { get; set; } = DeluxArt.Accent;
    public bool ShowFill { get; set; } = true;
    public Action<Graphics, Rectangle>? TrackPainter { get; set; }
    public bool IsDragging => dragging;

    public event EventHandler? ValueChanged;
    public event EventHandler? DragStarted;
    public event EventHandler? DragEnded;

    public DeluxSlider()
    {
        Hand = true;
    }

    public float Value
    {
        get => value;
        set
        {
            var v = Math.Min(Math.Max(value, Math.Min(min, max)), Math.Max(min, max));
            if (v == this.value) return;
            this.value = v;
            Invalidate();
        }
    }

    private float Fraction => max == min ? 0f : (value - min) / (max - min);
    private Rectangle Track
    {
        get
        {
            var a = Abs;
            return new Rectangle(a.X + 9, a.Y + a.Height / 2 - 5, Math.Max(1, a.Width - 18), 10);
        }
    }

    private void SetFromX(int localX)
    {
        var t = Math.Min(1f, Math.Max(0f, (localX - 9) / (float)Math.Max(1, Size.Width - 18)));
        var v = min + (max - min) * t;
        if (v == value) return;
        value = v;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    public override void MouseDown(Point local)
    {
        dragging = true;
        DragStarted?.Invoke(this, EventArgs.Empty);
        SetFromX(local.X);
    }

    public override void MouseMove(Point local)
    {
        if (dragging)
            SetFromX(local.X);
    }

    public override void MouseUp(Point local)
    {
        if (!dragging)
            return;
        dragging = false;
        DragEnded?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        var tr = Track;
        var alive = Enabled ? 1f : 0.45f;
        DeluxArt.Slice(g, DeluxArt.Hisha, tr, 5, Color.White, alive);
        var inner = Rectangle.Inflate(tr, -2, -2);
        if (TrackPainter != null)
        {
            var st = g.Save();
            g.SetClip(inner);
            TrackPainter(g, inner);
            g.Restore(st);
        }
        else if (ShowFill)
        {
            var fw = (int)(inner.Width * Fraction);
            if (fw >= 6)
            {
                var fr = new Rectangle(inner.X, inner.Y, fw, inner.Height);
                DeluxArt.Slice(g, DeluxArt.Fill, fr, 3, FillColor, alive);
            }
        }
        var cx = tr.X + (int)(tr.Width * Fraction);
        var thumb = new Rectangle(cx - 6, a.Y + a.Height / 2 - 11, 12, 22);
        var lit = Hover || dragging;
        DeluxArt.Slice(g, DeluxArt.Base, thumb, 5, Color.White, alive);
        DeluxArt.Slice(g, DeluxArt.Fill, thumb, 5, lit ? Color.FromArgb(235, 235, 235) : Color.FromArgb(190, 190, 190), alive);
        DeluxArt.Slice(g, DeluxArt.Shine, thumb, 5, Color.White, 0.5f * alive);
    }
}

public sealed class DeluxTextBox : DeluxWidget
{
    private int caret;
    private int anchor = -1;
    private float scrollX;
    private double blink;
    private bool lastPhase = true;

    public string Placeholder { get; set; } = "";
    public int MaxLength { get; set; } = 260;
    public Func<char, bool>? Accept { get; set; }
    public event EventHandler? TextEdited;
    public event EventHandler? Submitted;

    public override bool Focusable => true;

    public DeluxTextBox()
    {
        Font = DeluxArt.Font(14);
    }

    private static readonly StringFormat Typo = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };

    private bool HasSelection => anchor >= 0 && anchor != caret;

    public void SelectAll()
    {
        anchor = 0;
        caret = Text.Length;
        Invalidate();
    }

    public void SetTextSilently(string value)
    {
        Text = value;
        caret = Math.Min(caret, value.Length);
        anchor = -1;
    }

    public override void GotFocus()
    {
        blink = 0;
        SelectAll();
    }

    public override void LostFocus()
    {
        anchor = -1;
        Invalidate();
    }

    private float WidthTo(int index) => DeluxArt.TextWidth(Text.Substring(0, Math.Min(index, Text.Length)), Font);

    private int IndexAt(int localX)
    {
        var target = localX - 10 + scrollX;
        var best = 0;
        for (var i = 1; i <= Text.Length; i++)
        {
            var w = WidthTo(i);
            if (w - (w - WidthTo(i - 1)) / 2f > target)
                break;
            best = i;
        }
        return best;
    }

    private void Edited()
    {
        blink = 0;
        TextEdited?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    private void DeleteSelection()
    {
        if (!HasSelection) return;
        var a = Math.Min(anchor, caret);
        var b = Math.Max(anchor, caret);
        Text = Text.Remove(a, b - a);
        caret = a;
        anchor = -1;
    }

    private void Insert(string s)
    {
        DeleteSelection();
        if (Accept != null)
            s = new string(s.Where(Accept).ToArray());
        var room = MaxLength - Text.Length;
        if (room <= 0 || s.Length == 0) return;
        if (s.Length > room) s = s.Substring(0, room);
        Text = Text.Insert(caret, s);
        caret += s.Length;
        Edited();
    }

    public override void KeyPress(char c)
    {
        if (char.IsControl(c)) return;
        Insert(c.ToString());
    }

    private void Move(int to, bool shift)
    {
        to = Math.Min(Math.Max(0, to), Text.Length);
        if (shift) { if (anchor < 0) anchor = caret; }
        else anchor = -1;
        caret = to;
        blink = 0;
        Invalidate();
    }

    public override void KeyDown(Keys key, Keys modifiers)
    {
        var shift = (modifiers & Keys.Shift) != 0;
        var ctrl = (modifiers & Keys.Control) != 0;
        switch (key)
        {
            case Keys.Back:
                if (HasSelection) DeleteSelection();
                else if (caret > 0) { Text = Text.Remove(caret - 1, 1); caret--; }
                Edited();
                break;
            case Keys.Delete:
                if (HasSelection) DeleteSelection();
                else if (caret < Text.Length) Text = Text.Remove(caret, 1);
                Edited();
                break;
            case Keys.Left: Move(caret - 1, shift); break;
            case Keys.Right: Move(caret + 1, shift); break;
            case Keys.Home: Move(0, shift); break;
            case Keys.End: Move(Text.Length, shift); break;
            case Keys.Enter: Submitted?.Invoke(this, EventArgs.Empty); break;
            case Keys.Escape: Owner?.SetFocus(null); break;
            case Keys.A when ctrl: SelectAll(); break;
            case Keys.C when ctrl:
                if (HasSelection) Clipboard.SetText(Text.Substring(Math.Min(anchor, caret), Math.Abs(anchor - caret)));
                break;
            case Keys.X when ctrl:
                if (HasSelection)
                {
                    Clipboard.SetText(Text.Substring(Math.Min(anchor, caret), Math.Abs(anchor - caret)));
                    DeleteSelection();
                    Edited();
                }
                break;
            case Keys.V when ctrl:
                if (Clipboard.ContainsText()) Insert(Clipboard.GetText().Replace("\r", "").Replace("\n", " "));
                break;
        }
    }

    public override void MouseDown(Point local)
    {
        caret = IndexAt(local.X);
        anchor = caret;
        blink = 0;
        Invalidate();
    }

    public override void MouseMove(Point local)
    {
        if (!Down) return;
        caret = IndexAt(local.X);
        Invalidate();
    }

    public override bool Update(float dt)
    {
        if (!Focused)
            return false;
        blink += dt;
        var phase = blink % 1.1 < 0.6;
        if (phase == lastPhase)
            return false;
        lastPhase = phase;
        return true;
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Base, a, 8);
        DeluxArt.Slice(g, DeluxArt.Fill, Rectangle.Inflate(a, -1, -1), 8, Color.FromArgb(10, 10, 10), Enabled ? 1f : 0.5f);
        DeluxArt.Slice(g, DeluxArt.Outline, a, 8, Focused ? DeluxArt.Gold : Color.White);

        caret = Math.Min(caret, Text.Length);
        var inner = new Rectangle(a.X + 8, a.Y + 3, a.Width - 16, a.Height - 6);
        var cx = WidthTo(caret);
        if (cx - scrollX > inner.Width - 4) scrollX = cx - inner.Width + 4;
        if (cx - scrollX < 0) scrollX = cx;
        if (WidthTo(Text.Length) <= inner.Width) scrollX = 0;

        var st = g.Save();
        g.SetClip(inner);
        var x0 = inner.X + 2 - scrollX;
        if (HasSelection)
        {
            var sa = x0 + WidthTo(Math.Min(anchor, caret));
            var sb = x0 + WidthTo(Math.Max(anchor, caret));
            using var sel = new SolidBrush(Color.FromArgb(120, 90, 140, 255));
            g.FillRectangle(sel, sa, inner.Y + 2, sb - sa, inner.Height - 4);
        }
        if (Text.Length == 0 && !Focused)
            DeluxArt.Text(g, Placeholder, Font, new RectangleF(x0, inner.Y, inner.Width, inner.Height), Typo, DeluxArt.TextDim);
        else
            DeluxArt.Text(g, Text, Font, new RectangleF(x0, inner.Y + 1, 4000, inner.Height), Typo, Enabled ? Color.White : DeluxArt.TextDim);
        if (Focused && blink % 1.1 < 0.6)
        {
            using var pen = new Pen(Color.White, 1.5f);
            g.DrawLine(pen, x0 + cx, inner.Y + 3, x0 + cx, inner.Bottom - 3);
        }
        g.Restore(st);
    }
}
