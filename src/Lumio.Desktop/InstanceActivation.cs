using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lumio.Desktop;

// The legacy mutex remains the authority on ownership. The pipe carries only
// an activation request, never command-line arguments or launch instructions.
internal static class InstanceActivation
{
    private static string PipeName
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return $"Lumio-{Environment.UserName}";
            using var process = Process.GetCurrentProcess();
            return $"Lumio-activate-{process.SessionId}";
        }
    }

    internal static void Request()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(3000);
            // The new process may have foreground rights the background window lacks.
            if (OperatingSystem.IsWindows() && GetNamedPipeServerProcessId(client.SafePipeHandle, out var pid))
                AllowSetForegroundWindow(pid);
            client.WriteByte(1);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // A previous version may own the mutex without listening on this pipe.
            Trace.TraceWarning("Cannot activate existing Lumio window: {0}", ex.Message);
        }
    }

    internal static async Task ListenAsync(Action activate, CancellationToken lifetime)
    {
        try
        {
            using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var request = new byte[1];
            while (!lifetime.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(lifetime).ConfigureAwait(false);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    if (await server.ReadAsync(request, timeout.Token).ConfigureAwait(false) == 1 && request[0] == 1)
                        activate();
                }
                catch (OperationCanceledException) when (!lifetime.IsCancellationRequested) { }
                catch (IOException) { /* Client exited before sending a complete request. */ }
                finally { server.Disconnect(); }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Cannot listen for Lumio activation: {0}", ex.Message);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
