using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace Astral.Desktop.Services;

/// <summary>Optional, session-only desktop presence using a caller's Discord application ID.</summary>
public sealed class DiscordPresence : IDisposable
{
    private NamedPipeClientStream? _pipe;
    private string? _last;
    private readonly CancellationTokenSource _lifetime = new();

    public async Task ConnectAsync(string id)
    {
        if (!OperatingSystem.IsWindows()) throw new NotSupportedException("Discord integration requires Windows.");
        if (id.Length is < 16 or > 20 || !id.All(char.IsAsciiDigit))
            throw new InvalidDataException("Enter the numeric application ID from your Discord developer app.");
        for (int i = 0; i < 10; i++)
        {
            _lifetime.Token.ThrowIfCancellationRequested();
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous);
            try { await pipe.ConnectAsync(130, _lifetime.Token); }
            catch (TimeoutException) { pipe.Dispose(); continue; }
            catch { pipe.Dispose(); throw; }
            _pipe = pipe;
            await Exchange(0, new { v = 1, client_id = id });
            return;
        }
        throw new IOException("Start the Discord desktop app and try again.");
    }

    public async Task UpdateAsync(string details)
    {
        if (_last == details) return;
        await Exchange(1, new
        {
            cmd = "SET_ACTIVITY",
            args = new { pid = Environment.ProcessId, activity = new { details } },
            nonce = Guid.NewGuid().ToString("N")
        });
        _last = details;
    }

    private async Task Exchange(int code, object payload)
    {
        var pipe = _pipe ?? throw new IOException("Discord disconnected.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        var ct = timeout.Token;
        var header = new byte[8];
        var body = JsonSerializer.SerializeToUtf8Bytes(payload);
        BinaryPrimitives.WriteInt32LittleEndian(header, code);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), body.Length);
        await pipe.WriteAsync(header, ct);
        await pipe.WriteAsync(body, ct);
        await pipe.ReadExactlyAsync(header, ct);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        if (BinaryPrimitives.ReadInt32LittleEndian(header) != 1 || length is < 2 or > 65536)
            throw new InvalidDataException("Discord rejected the connection.");
        var response = new byte[length];
        await pipe.ReadExactlyAsync(response, ct);
        using var json = JsonDocument.Parse(response);
        if (json.RootElement.TryGetProperty("evt", out var evt) && evt.GetString() == "ERROR")
            throw new InvalidDataException("Discord rejected the application ID or activity.");
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _pipe?.Dispose();
    }
}
