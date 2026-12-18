using System.Runtime.InteropServices;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Astral.Desktop.Views;

public sealed class AvatarStage : Control
{
    private AvatarViewModel? _model;
    private WriteableBitmap? _frame;
    private float _yaw = -.32f, _pitch = .13f, _zoom = 1;
    private Point? _origin;
    private bool _pending, _drawing;
    public AvatarStage()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Loaded += (_, _) => Attach();
        DataContextChanged += (_, _) => Attach();
        PropertyChanged += (_, args) => { if (args.Property == IsVisibleProperty) Attach(); };
        Unloaded += (_, _) => Detach();
    }

    private void Attach()
    {
        Detach();
        if (!IsLoaded || !IsVisible || DataContext is not AvatarViewModel model) return;
        _model = model;
        _model.Changed += Draw;
        Draw();
    }

    private void Detach()
    {
        if (_model != null) _model.Changed -= Draw;
        _model = null;
        _frame?.Dispose();
        _frame = null;
    }

    // Coalesce input while rasterising. Only the latest rotation is queued.
    private async void Draw()
    {
        _pending = true;
        if (_drawing) return;
        _drawing = true;
        try
        {
            while (_pending && _model is { } model)
            {
                _pending = false;
                var mesh = model.Mesh;
                var edits = model.Edits.ToDictionary();
                var (yaw,pitch,zoom) = (_yaw,_pitch,_zoom);
                const int size = 576;
                var pixels = await Task.Run(() => mesh.Render(size, yaw, pitch, zoom, edits));
                if (_model != model) continue;
                var image = new WriteableBitmap(new PixelSize(size,size), new Vector(96,96), PixelFormat.Bgra8888, AlphaFormat.Premul);
                using (var buffer = image.Lock())
                    for (int y=0; y<size; y++) Marshal.Copy(pixels, y*size, buffer.Address + y*buffer.RowBytes, size);
                _frame?.Dispose();
                _frame = image;
                InvalidateVisual();
            }
        }
        finally { _drawing = false; }
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var side = Math.Min(Bounds.Width, Bounds.Height);
        context.DrawEllipse(Brush.Parse("#40000000"), null, new Point(Bounds.Width/2,Bounds.Height/2 + side*.403),
            .235*side, .037*side);
        if (_frame != null) context.DrawImage(_frame,new Rect((Bounds.Width-side)/2,(Bounds.Height-side)/2,side,side));
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _origin = e.GetPosition(this);
        e.Pointer.Capture(this);
        Focus();
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_origin is not { } start) return;
        var point = e.GetPosition(this);
        _yaw += (float)(point.X-start.X)*.014f;
        _pitch = Math.Clamp(_pitch-(float)(point.Y-start.Y)*.009f,-.7f,.7f);
        _origin = point;
        Draw();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _origin = null;
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        _yaw += e.Key == Key.Left ? -.22f : .22f;
        e.Handled = true;
        Draw();
    }
    public void Zoom(float delta)
    {
        if (delta == 0) (_yaw,_pitch,_zoom) = (-.32f,.13f,1);
        else _zoom = Math.Clamp(_zoom+delta,.6f,2);
        Draw();
    }
}
