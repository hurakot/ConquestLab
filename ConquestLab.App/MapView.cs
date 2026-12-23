using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ConquestLab.Core;

namespace ConquestLab.App;

public sealed class MapView : Control
{
    GameDocument? _doc;
    Bitmap? _picture;
    WriteableBitmap? _overlay;
    byte[]? _image;
    public List<Cell> Draft { get; } = [];
    public int? Selected { get; set; }
    public bool DrawingContour { get; set; }
    public bool FreehandDrawing { get; set; }
    public bool HighlightFreeCells { get; set; }
    bool _dragging;
    Cell? _lastDrawn;
    IPointer? _drawingPointer;
    public event Action<Cell>? Picked;

    public void StopDrawing()
    {
        _dragging = false;
        _lastDrawn = null;
        _drawingPointer?.Capture(null);
        _drawingPointer = null;
    }

    public void Refresh(GameDocument doc)
    {
        _doc = doc;
        if (!ReferenceEquals(_image, doc.Image))
        {
            Bitmap? next = doc.Image.Length == 0 ? null : new Bitmap(new MemoryStream(doc.Image));
            _picture?.Dispose(); _picture = next; _image = doc.Image;
        }
        _overlay?.Dispose(); _overlay = null;
        if (doc.Map is { } m)
        {
            var pixels = new byte[m.Cells.Length * 4];
            var provinces = m.Provinces.ToDictionary(p => p.Id);
            var factions = doc.Factions.ToDictionary(f => f.Id);
            for (int i = 0; i < m.Cells.Length; i++)
            {
                int id = m.Cells[i]; if (id == 0) continue;
                Color color = Color.Parse("#C2C8D0"); byte alpha = 75;
                if (id == -1 && HighlightFreeCells && doc.Phase == Phase.Map)
                {
                    color = Colors.Yellow; alpha = 255;
                }
                if (id > 0)
                {
                    var p = provinces[id];
                    color = Color.Parse(p.Blocked ? p.BlockedColor :
                        p.OwnerId is int f && factions.TryGetValue(f, out var owner) ? owner.Color : "#D4D9C7");
                    alpha = p.Blocked ? (byte)235 : (byte)150;
                    bool edge = i % m.Width == 0 || i % m.Width == m.Width - 1 || i < m.Width ||
                        i >= m.Cells.Length - m.Width || MapEditor.AdjacentCells(m, i).Any(n => m.Cells[n] != id);
                    if (edge) { color = Selected == id ? Colors.White : Colors.Black; alpha = 255; }
                }
                pixels[4 * i] = color.B; pixels[4 * i + 1] = color.G;
                pixels[4 * i + 2] = color.R; pixels[4 * i + 3] = alpha;
            }
            _overlay = new WriteableBitmap(new PixelSize(m.Width, m.Height), new Vector(96, 96),
                PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using var framebuffer = _overlay.Lock();
            for (int y = 0; y < m.Height; y++)
                Marshal.Copy(pixels, y * m.Width * 4, IntPtr.Add(framebuffer.Address, y * framebuffer.RowBytes), m.Width * 4);
        }
        InvalidateVisual();
    }

    Rect MapRect()
    {
        if (_doc?.Map is not { } m || Bounds.Width <= 0 || Bounds.Height <= 0) return default;
        double scale = Math.Min(Bounds.Width / m.Width, Bounds.Height / m.Height);
        return new Rect((Bounds.Width - m.Width * scale) / 2, (Bounds.Height - m.Height * scale) / 2,
            m.Width * scale, m.Height * scale);
    }
    Point Screen(Cell cell, Rect r) => new(r.X + cell.X * r.Width / _doc!.Map!.Width,
        r.Y + cell.Y * r.Height / _doc.Map.Height);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_doc?.Map is not { } m) return;
        var r = MapRect();
        if (r.Width <= 0 || r.Height <= 0) return;
        context.DrawRectangle(Brushes.DarkSlateGray, null, r);
        if (_picture != null) context.DrawImage(_picture, new Rect(_picture.Size), r);
        if (_overlay != null) context.DrawImage(_overlay, new Rect(_overlay.Size), r);
        if (_doc.Phase != Phase.Map)
        {
            // Маркер находится внутри провинции: ближайшая ячейка к её центру масс.
            var cells = m.Cells.Select((id,i) => (id,i)).Where(x => x.id > 0)
                .GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.Select(x => x.i).ToArray());
            foreach (var p in m.Provinces.Where(p => !p.Blocked && p.OwnerId != null))
            {
                var group = cells[p.Id];
                double x = group.Average(i => i % m.Width), y = group.Average(i => i / m.Width);
                int i = group.MinBy(j => Math.Pow(j % m.Width - x, 2) + Math.Pow(j / m.Width - y, 2));
                var cell = Screen(new Cell(i % m.Width, i / m.Width), r);
                var point = new Point(cell.X + r.Width / m.Width / 2, cell.Y + r.Height / m.Height / 2);
                bool capital = _doc.Factions.Any(f => f.CapitalId == p.Id);
                double size = p.Level == 1 ? 8 : 12;
                var square = new Rect(point.X - size / 2, point.Y - size / 2, size, size);
                var pen = new Pen(Brushes.Black, 1.5);
                context.DrawRectangle(capital ? Brushes.Gold : Brushes.White, pen, square);
                if (p.Level == 3)
                    context.DrawEllipse(null, pen, point, size * .6, size * .6);
                if (p.Level == 4)
                {
                    context.DrawLine(pen, square.TopLeft, square.BottomRight);
                    context.DrawLine(pen, square.TopRight, square.BottomLeft);
                }
            }
        }
        for (int i = 0; i < Draft.Count; i++)
        {
            var pos = Screen(Draft[i], r);
            if (i > 0) context.DrawLine(new Pen(Brushes.Gold, 2), Screen(Draft[i - 1], r), pos);
            context.DrawEllipse(Brushes.Gold, new Pen(Brushes.Black, 1), pos, 3, 3);
        }
        if (Draft.Count >= 3)
            context.DrawLine(new Pen(Brushes.White, 1), Screen(Draft[^1], r), Screen(Draft[0], r));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || !TryCell(e.GetPosition(this), out var cell)) return;
        _lastDrawn = null;
        Picked?.Invoke(cell);
        _lastDrawn = cell;
        if (DrawingContour && FreehandDrawing)
        {
            _dragging = true;
            _drawingPointer = e.Pointer;
            e.Pointer.Capture(this);
        }
        e.Handled = true;
    }

    bool TryCell(Point point, out Cell cell)
    {
        cell = default;
        if (_doc?.Map is not { } m) return false;
        var r = MapRect();
        if (r.Width <= 0 || r.Height <= 0 || !r.Contains(point)) return false;
        double x = (point.X - r.X) / r.Width * m.Width;
        double y = (point.Y - r.Y) / r.Height * m.Height;
        cell = DrawingContour ? new Cell((int)Math.Round(x), (int)Math.Round(y)) :
            new Cell(Math.Clamp((int)x, 0, m.Width - 1), Math.Clamp((int)y, 0, m.Height - 1));
        return true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging || !DrawingContour || !FreehandDrawing ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (TryCell(e.GetPosition(this), out var cell) && cell != _lastDrawn)
        {
            Picked?.Invoke(cell);
            _lastDrawn = cell;
        }
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging || e.InitialPressMouseButton != MouseButton.Left) return;
        if (DrawingContour && TryCell(e.GetPosition(this), out var cell) && cell != _lastDrawn)
            Picked?.Invoke(cell);
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
        _lastDrawn = null;
        _drawingPointer = null;
    }
}
