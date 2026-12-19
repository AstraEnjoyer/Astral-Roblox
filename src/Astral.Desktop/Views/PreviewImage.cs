using System.Net.Http;
using System.Text.Json;
using Astral.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SkiaSharp;

namespace Astral.Desktop.Views;

// Download only previews that reach the viewport. Each control owns its decoded image.
public sealed class PreviewImage : Image
{
    public static readonly StyledProperty<Uri?> AddressProperty =
        AvaloniaProperty.Register<PreviewImage, Uri?>(nameof(Address));
    public static readonly StyledProperty<string?> PlayerTokenProperty =
        AvaloniaProperty.Register<PreviewImage, string?>(nameof(PlayerToken));
    public Uri? Address { get => GetValue(AddressProperty); set => SetValue(AddressProperty, value); }
    public string? PlayerToken { get => GetValue(PlayerTokenProperty); set => SetValue(PlayerTokenProperty, value); }
    internal static readonly HttpClient DefaultClient = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { MaxResponseContentBufferSize = 4 * 1024 * 1024, Timeout = TimeSpan.FromSeconds(10) };
    private HttpClient Client => (TopLevel.GetTopLevel(this) as MainWindow)?.Previews ?? DefaultClient;
    private static readonly SemaphoreSlim Slots = new(4);
    private static readonly List<PreviewImage> Queue = [];
    private CancellationTokenSource? _request;
    private bool _visible;
    private Uri? _portrait;

    public PreviewImage()
    {
        EffectiveViewportChanged += (_, e) =>
        {
            _visible = e.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            if (_visible) Start();
        };
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => { _visible = false; Reset(); };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AddressProperty || change.Property == PlayerTokenProperty)
        {
            Reset();
            Start();
        }
    }

    private void Reset()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        _portrait = null;
        var old = Source as Bitmap;
        Source = null;
        old?.Dispose();
    }

    private void Start()
    {
        if (!IsLoaded || !_visible || _request != null) return;
        if (Address is { } uri && OnlineTools.IsModPreview(uri)) LoadImage(uri, 320);
        else if (PlayerToken is { Length: > 0 })
        {
            if (_portrait != null) LoadImage(_portrait, 100);
            else if (!Queue.Contains(this))
            {
                Queue.Add(this);
                if (Queue.Count == 1) DispatcherTimer.RunOnce(Flush, TimeSpan.FromMilliseconds(65));
            }
        }
    }

    private static async void Flush()
    {
        var pending = Queue.Where(c => c.IsLoaded && c._visible && c.PlayerToken != null)
            .Select(c => (Control: c, Token: c.PlayerToken!)).ToArray();
        Queue.Clear();
        foreach (var batch in pending.GroupBy(x => x.Control.Client))
        foreach (var group in batch.Chunk(100))
        {
            try
            {
                var urls = await new OnlineTools(batch.Key).PortraitsAsync(group.Select(x => x.Token).ToArray(), default);
                foreach (var (control, token) in group)
                {
                    if (control.IsLoaded && control.PlayerToken == token && urls.TryGetValue(token, out var uri))
                    {
                        control._portrait = uri;
                        control.Start();
                    }
                }
            }
            catch (Exception e) when (Unavailable(e)) { }
        }
    }

    private static bool Unavailable(Exception e) => e is IOException or HttpRequestException or
        JsonException or OperationCanceledException or ArgumentException or InvalidOperationException or InvalidDataException;

    private async void LoadImage(Uri uri, int width)
    {
        _request = new CancellationTokenSource();
        var token = _request.Token;
        try
        {
            await Slots.WaitAsync(token);
            try
            {
                var data = await Client.GetByteArrayAsync(uri, token);
                var image = await Task.Run(() =>
                {
                    using var codec = SKCodec.Create(new MemoryStream(data));
                    if (codec == null || codec.Info.Width * (long)codec.Info.Height > 12000000 ||
                        codec.Info.Height > codec.Info.Width * 5L) throw new InvalidDataException();
                    using var stream = new MemoryStream(data);
                    return Bitmap.DecodeToWidth(stream, Math.Min(width, codec.Info.Width));
                }, token);
                if (token.IsCancellationRequested) image.Dispose();
                else Source = image;
            }
            finally { Slots.Release(); }
        }
        catch (Exception e) when (Unavailable(e)) { }
    }
}
