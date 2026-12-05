using System.Drawing;
using System.Drawing.Drawing2D;

namespace BettrFG.DeluxUI;

public abstract class DeluxListBase : DeluxWidget
{
    private float scrollY;
    private bool dragBar;
    private float dragGrab;
    private long lastDownTick;
    private int lastDownRow = -1;

    public int RowHeight { get; set; } = 24;

    protected abstract int RowCount { get; }
    protected abstract void DrawRow(Graphics g, int index, Rectangle row, bool hover, bool selected);
    protected abstract bool IsSelected(int index);
    protected virtual void RowPressed(int index, Point local, bool doubleClick) { }
    protected virtual void RowRightPressed(int index, Point local) { }
    protected virtual int RowLeftPad => 0;

    public override bool TracksMouse => true;

    protected Rectangle Inner
    {
        get
        {
            var a = Abs;
            return new Rectangle(a.X + 5, a.Y + 5, a.Width - 10, a.Height - 10);
        }
    }

    protected int ContentHeight => RowCount * RowHeight;
    protected int MaxScroll => Math.Max(0, ContentHeight - Inner.Height);
    protected bool HasBar => ContentHeight > Inner.Height;

    public int FirstVisibleRow => (int)(scrollY / RowHeight);

    public void ResetScroll()
    {
        scrollY = 0;
        Invalidate();
    }

    public void ScrollToRow(int index)
    {
        if (index < 0 || index >= RowCount) return;
        var top = index * RowHeight;
        var view = Inner.Height;
        if (top < scrollY) scrollY = top;
        else if (top + RowHeight > scrollY + view) scrollY = top + RowHeight - view;
        ClampScroll();
        Invalidate();
    }

    public void CenterOnRow(int index)
    {
        if (index < 0 || index >= RowCount) return;
        scrollY = index * RowHeight - Inner.Height / 2 + RowHeight / 2;
        ClampScroll();
        Invalidate();
    }

    private void ClampScroll() => scrollY = Math.Min(Math.Max(0, scrollY), MaxScroll);

    protected int RowAtLocalY(int localY)
    {
        var y = localY - 5 + (int)scrollY;
        if (localY < 5 || y < 0) return -1;
        var i = y / RowHeight;
        return i < RowCount ? i : -1;
    }

    public override void Wheel(int delta)
    {
        scrollY -= Math.Sign(delta) * RowHeight * 3;
        ClampScroll();
        Invalidate();
    }

    private bool OnBar(Point local) => HasBar && local.X >= Size.Width - 16;

    private void DragTo(int localY)
    {
        var view = Inner.Height;
        var th = Math.Max(24f, view * (float)view / ContentHeight);
        var travel = Math.Max(1f, view - th);
        var t = (localY - 5 - dragGrab) / travel;
        scrollY = Math.Min(1f, Math.Max(0f, t)) * MaxScroll;
        Invalidate();
    }

    public override void MouseDown(Point local)
    {
        if (OnBar(local))
        {
            var view = Inner.Height;
            var th = Math.Max(24f, view * (float)view / ContentHeight);
            var thumbTop = 5 + (view - th) * (MaxScroll == 0 ? 0 : scrollY / MaxScroll);
            dragGrab = local.Y >= thumbTop && local.Y <= thumbTop + th ? local.Y - thumbTop : th / 2f;
            dragBar = true;
            DragTo(local.Y);
            return;
        }
        var row = RowAtLocalY(local.Y);
        if (row < 0) return;
        var now = Environment.TickCount64;
        var dbl = row == lastDownRow && now - lastDownTick < 420;
        lastDownRow = dbl ? -1 : row;
        lastDownTick = now;
        RowPressed(row, local, dbl);
    }

    public override void MouseMove(Point local)
    {
        if (dragBar) DragTo(local.Y);
    }

    public override void MouseUp(Point local)
    {
        dragBar = false;
    }

    public override void RightClicked(Point local)
    {
        var row = RowAtLocalY(local.Y);
        if (row >= 0) RowRightPressed(row, local);
    }

    public override void Draw(Graphics g)
    {
        var a = Abs;
        DeluxArt.Slice(g, DeluxArt.Base, a, 8);
        DeluxArt.Slice(g, DeluxArt.Fill, Rectangle.Inflate(a, -1, -1), 8, Color.FromArgb(10, 10, 10), 1f);
        DeluxArt.Slice(g, DeluxArt.Outline, a, 8);

        var inner = Inner;
        ClampScroll();
        var st = g.Save();
        g.SetClip(inner);
        var hoverRow = Hover ? RowAtLocalY(Mouse.Y) : -1;
        var first = Math.Max(0, (int)(scrollY / RowHeight));
        var last = Math.Min(RowCount - 1, (int)((scrollY + inner.Height) / RowHeight));
        for (var i = first; i <= last; i++)
        {
            var row = new Rectangle(inner.X, inner.Y + i * RowHeight - (int)scrollY, inner.Width - (HasBar ? 8 : 0), RowHeight);
            DrawRow(g, i, row, i == hoverRow && !(HasBar && Mouse.X >= Size.Width - 16), IsSelected(i));
        }
        g.Restore(st);

        if (HasBar)
        {
            var view = inner.Height;
            var th = Math.Max(24f, view * (float)view / ContentHeight);
            var ty = inner.Top + (view - th) * (MaxScroll == 0 ? 0 : scrollY / MaxScroll);
            using var b = new SolidBrush(Color.FromArgb(dragBar || (Hover && Mouse.X >= Size.Width - 16) ? 120 : 70, 255, 255, 255));
            g.FillRectangle(b, a.Right - 12, ty, 4, th);
        }
    }

    protected static void DrawCaption(Graphics g, string text, Font font, Rectangle r, Color color, StringAlignment align = StringAlignment.Near)
    {
        using var sf = new StringFormat
        {
            Alignment = align,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        DeluxArt.Text(g, text, font, r, sf, color);
    }

    protected static void SelectionBand(Graphics g, Rectangle row, bool hover, bool selected, int stripe)
    {
        if (selected)
            DeluxArt.Slice(g, DeluxArt.Fill, row, 5, Color.FromArgb(115, 255, 115), 0.16f);
        else if (stripe % 2 == 0)
            DeluxArt.Slice(g, DeluxArt.Fill, row, 5, Color.White, 0.03f);
        if (hover)
            DeluxArt.Slice(g, DeluxArt.Shine, row, 5, Color.White, 0.35f);
    }
}

public sealed class DeluxTreeNode
{
    public string Text = "";
    public object? Tag;
    public DeluxTreeNode? Parent;
    public readonly List<DeluxTreeNode> Children = new();
    public bool Expanded;
    public int Depth;

    public DeluxTreeNode Add(string text, object? tag = null)
    {
        var n = new DeluxTreeNode { Text = text, Tag = tag, Parent = this, Depth = Depth + 1 };
        Children.Add(n);
        return n;
    }

    public string Path()
    {
        var parts = new List<string>();
        for (var n = this; n != null; n = n.Parent)
            parts.Add(n.Text.Length == 0 ? "(unnamed)" : n.Text);
        parts.Reverse();
        return string.Join(" / ", parts);
    }
}

public sealed class DeluxTree : DeluxListBase
{
    private readonly List<DeluxTreeNode> roots = new();
    private readonly List<DeluxTreeNode> rows = new();
    private DeluxTreeNode? selected;
    private int hoverShown = -2;

    public DeluxTreeNode? Selected => selected;
    public IReadOnlyList<DeluxTreeNode> Roots => roots;

    public event EventHandler? SelectionChanged;

    public DeluxTree()
    {
        RowHeight = 22;
        Font = DeluxArt.Font(13);
    }

    protected override int RowCount => rows.Count;
    protected override bool IsSelected(int index) => rows[index] == selected;

    public DeluxTreeNode AddRoot(string text, object? tag = null)
    {
        var n = new DeluxTreeNode { Text = text, Tag = tag, Depth = 0 };
        roots.Add(n);
        return n;
    }

    public void Clear()
    {
        roots.Clear();
        rows.Clear();
        selected = null;
        ResetScroll();
    }

    public void Rebuild()
    {
        rows.Clear();
        var stack = new Stack<DeluxTreeNode>();
        for (var i = roots.Count - 1; i >= 0; i--) stack.Push(roots[i]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            rows.Add(n);
            if (n.Expanded)
                for (var i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
        Invalidate();
    }

    public void Select(DeluxTreeNode? node, bool reveal)
    {
        if (node == selected) return;
        selected = node;
        if (node != null && reveal)
        {
            for (var p = node.Parent; p != null; p = p.Parent) p.Expanded = true;
            Rebuild();
            CenterOnRow(rows.IndexOf(node));
        }
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void RowPressed(int index, Point local, bool doubleClick)
    {
        var n = rows[index];
        var arrowX = 5 + 4 + n.Depth * 16;
        if (n.Children.Count > 0 && (doubleClick || (local.X >= arrowX - 2 && local.X <= arrowX + 14)))
        {
            n.Expanded = !n.Expanded;
            Rebuild();
            if (local.X >= arrowX - 2 && local.X <= arrowX + 14 && !doubleClick) return;
        }
        Select(n, false);
    }

    public override void MouseMove(Point local)
    {
        base.MouseMove(local);
    }

    public override bool Update(float dt)
    {
        var row = Hover ? RowAtLocalY(Mouse.Y) : -1;
        if (row != hoverShown)
        {
            hoverShown = row;
            Tip = row >= 0 && row < rows.Count && DeluxArt.TextWidth(rows[row].Text, Font) + rows[row].Depth * 16 + 30 > Size.Width - 24 ? rows[row].Path() : "";
        }
        return false;
    }

    protected override void DrawRow(Graphics g, int index, Rectangle row, bool hover, bool selectedRow)
    {
        var n = rows[index];
        SelectionBand(g, row, hover, selectedRow, 1);
        var x = row.X + 4 + n.Depth * 16;
        if (n.Children.Count > 0)
        {
            using var b = new SolidBrush(Color.FromArgb(170, 255, 255, 255));
            float cx = x + 5, cy = row.Y + row.Height / 2f;
            if (n.Expanded)
                g.FillPolygon(b, new[] { new PointF(cx - 4, cy - 2), new PointF(cx + 4, cy - 2), new PointF(cx, cy + 3) });
            else
                g.FillPolygon(b, new[] { new PointF(cx - 2, cy - 4), new PointF(cx - 2, cy + 4), new PointF(cx + 3, cy) });
        }
        var tr = new Rectangle(x + 14, row.Y, row.Right - x - 16, row.Height);
        DrawCaption(g, n.Text.Length == 0 ? "(unnamed)" : n.Text, Font, tr, n.Text.Length == 0 ? DeluxArt.TextDim : Color.White);
    }
}

public sealed class DeluxRow
{
    public bool IsHeader;
    public string HeaderText = "";
    public string[] Cells = Array.Empty<string>();
    public object? Tag;
    public Action<Graphics, Rectangle, DeluxRow, bool>? PaintCell;
}

public sealed class DeluxTable : DeluxListBase
{
    private readonly List<DeluxRow> rows = new();
    private int selected = -1;

    public List<(string Title, int Width)> Columns { get; } = new();
    public int SelectedIndex => selected;
    public DeluxRow? SelectedRow => selected >= 0 && selected < rows.Count ? rows[selected] : null;
    public IReadOnlyList<DeluxRow> Rows => rows;
    public bool ShowHeader { get; set; }

    public event EventHandler? SelectionChanged;
    public event EventHandler<int>? RowActivated;
    public event EventHandler<int>? RowRightClicked;

    public DeluxTable()
    {
        RowHeight = 28;
        Font = DeluxArt.Font(13);
    }

    protected override int RowCount => rows.Count;
    protected override bool IsSelected(int index) => index == selected;

    public void SetRows(IEnumerable<DeluxRow> items, bool keepScroll = false)
    {
        rows.Clear();
        rows.AddRange(items);
        selected = -1;
        if (!keepScroll) ResetScroll();
        Invalidate();
    }

    public DeluxRow AddRow(DeluxRow row)
    {
        rows.Add(row);
        Invalidate();
        return row;
    }

    public void Clear()
    {
        rows.Clear();
        selected = -1;
        ResetScroll();
    }

    public void Select(int index, bool scroll)
    {
        if (index == selected) return;
        selected = index;
        if (scroll) ScrollToRow(index);
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void RowPressed(int index, Point local, bool doubleClick)
    {
        if (rows[index].IsHeader) return;
        Select(index, false);
        if (doubleClick) RowActivated?.Invoke(this, index);
    }

    protected override void RowRightPressed(int index, Point local)
    {
        if (rows[index].IsHeader) return;
        Select(index, false);
        RowRightClicked?.Invoke(this, index);
    }

    protected override void DrawRow(Graphics g, int index, Rectangle row, bool hover, bool selectedRow)
    {
        var r = rows[index];
        if (r.IsHeader)
        {
            DeluxArt.Slice(g, DeluxArt.Fill, row, 5, DeluxArt.Accent, 0.55f);
            var hf = DeluxArt.Font(13, true);
            DrawCaption(g, r.HeaderText, hf, new Rectangle(row.X + 8, row.Y, row.Width - 12, row.Height), Color.White);
            hf.Dispose();
            return;
        }
        SelectionBand(g, row, hover, selectedRow, index);
        var x = row.X + 6;
        for (var c = 0; c < Columns.Count; c++)
        {
            var w = c == Columns.Count - 1 ? row.Right - x - 4 : Columns[c].Width;
            var cell = new Rectangle(x, row.Y, Math.Max(1, w), row.Height);
            if (c == 1 && r.PaintCell != null)
                r.PaintCell(g, cell, r, selectedRow);
            else if (c < r.Cells.Length)
                DrawCaption(g, r.Cells[c], Font, cell, c == 0 ? Color.White : Color.FromArgb(215, 255, 255, 255));
            x += Columns[c].Width + 4;
        }
    }
}
