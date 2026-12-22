using Avalonia.Media.Imaging;
using Lumio.Core;

namespace Lumio.Desktop.ViewModels;

// Shared by Home and its game pages on the UI thread. Keep the original encoded
// bytes so each view owns its bitmap and can request a different resolution.
internal sealed class GameArtwork
{
    private const int MaxBytes = 4 * 1024 * 1024, MaxImages = 32;
    private readonly OrderedDictionary<Uri, (byte[] Bytes, long Added)> _images = [];
    private readonly Dictionary<Uri, TaskCompletionSource> _pending = [];
    private int _bytes;

    internal async Task<Bitmap> LoadAsync(IDiscovery service, Uri url, Func<int> width,
        CancellationToken token, bool refresh = false)
    {
        // A card can still be loading when its gallery opens. If the owner
        // cancels or fails, the waiting view can start its own request.
        while (_pending.TryGetValue(url, out var pending))
            await pending.Task.WaitAsync(token);
        token.ThrowIfCancellationRequested();
        Expire(Environment.TickCount64);
        if (refresh) Remove(url);
        if (_images.TryGetValue(url, out var cached))
            return await DecodeAsync(cached.Bytes, width(), token);

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending.Add(url, ready);
        try
        {
            var bytes = await service.DownloadAsync(url, token);
            var image = await DecodeAsync(bytes, width(), token);
            if (!token.IsCancellationRequested && bytes.Length <= MaxBytes)
            {
                while (_images.Count >= MaxImages || _bytes + bytes.Length > MaxBytes)
                    Remove(_images.GetAt(0).Key);
                _images.Add(url, (bytes, Environment.TickCount64));
                _bytes += bytes.Length;
            }
            return image;
        }
        finally
        {
            _pending.Remove(url);
            ready.SetResult();
        }
    }

    private static Task<Bitmap> DecodeAsync(byte[] bytes, int width, CancellationToken token) =>
        Task.Run(() =>
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return Bitmap.DecodeToWidth(stream, width);
        }, token);

    private void Remove(Uri url)
    {
        if (_images.Remove(url, out var entry)) _bytes -= entry.Bytes.Length;
    }

    internal void Expire(long now)
    {
        while (_images.Count > 0 && now - _images.GetAt(0).Value.Added >= 60_000)
            Remove(_images.GetAt(0).Key);
    }

    internal void Clear()
    {
        _images.Clear();
        _bytes = 0;
    }
}
