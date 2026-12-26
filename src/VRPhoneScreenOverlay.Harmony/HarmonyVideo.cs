using System.Buffers.Binary;
using System.Diagnostics;

namespace VRPhoneScreenOverlay.Harmony;

public readonly record struct HarmonyAccessUnit(byte[] Payload, byte[]? Configuration, int Width, int Height, bool KeyFrame, bool HasPicture);

public sealed class HarmonyVideo : IAsyncDisposable
{
    private readonly Process _process;
    private readonly string _work;
    private readonly SemaphoreSlim _input = new(1, 1);
    private HarmonyParameterSets _parameters = new();
    private readonly byte[] _header = new byte[4];
    private readonly byte[] _command = new byte[9];
    private int _disposed;

    private HarmonyVideo(Process process, string work) { _process = process; _work = work; }

    public static HarmonyVideo Start(HarmonyTools tools, string target, int fps, CancellationToken token = default)
    {
        if (!HarmonyTools.SafeTarget(target)) { throw new IOException("HARMONY_INVALID_TARGET"); }
        string bridge = Path.Combine(AppContext.BaseDirectory, "resources/harmony/vrpso-harmony.jar");
        string work = HarmonyJavaPaths.CreateWorkDirectory();
        try
        {
            var start = PrepareBridgeStart(tools, bridge, work, token);
            token.ThrowIfCancellationRequested();
            start.ArgumentList.Add(target);
            start.ArgumentList.Add(Math.Clamp(fps, 1, 120).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return new(Process.Start(start) ?? throw new IOException("HARMONY_BRIDGE_START"), work);
        }
        catch { Directory.Delete(work, true); throw; }
    }

    internal static ProcessStartInfo PrepareBridgeStart(HarmonyTools tools, string bridge, string work, CancellationToken token)
    {
        ProcessStartInfo start = new(HarmonyJavaPaths.Launcher(tools.Java, Path.GetDirectoryName(bridge)!, work, token))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = work,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        };
        string classpath = bridge + Path.PathSeparator + tools.Sdk;
        // The Windows Java 17 launcher decodes argv with the active ANSI code page.
        if (!bridge.All(char.IsAscii) || !tools.Sdk.All(char.IsAscii) || bridge.Contains(';') || tools.Sdk.Contains(';'))
        {
            File.Copy(bridge, Path.Combine(work, "bridge.jar"));
            File.Copy(tools.Sdk, Path.Combine(work, "sdk.jar"));
            classpath = "bridge.jar;sdk.jar";
        }
        start.Environment["VRPSO_HDC_PATH"] = tools.Hdc;
        foreach (string arg in new[] { "-Dfile.encoding=UTF-8", "-cp", classpath, "HarmonyBridge" }) { start.ArgumentList.Add(arg); }
        return start;
    }

    public async ValueTask<HarmonyAccessUnit> ReadAsync(CancellationToken token)
    {
        var stream = _process.StandardOutput.BaseStream;
        await stream.ReadExactlyAsync(_header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32BigEndian(_header);
        if (length == 0) { _parameters = new(); return new([], null, 0, 0, false, false); }
        if (length is < 0 or > 16 * 1024 * 1024) { throw new InvalidDataException("HARMONY_BAD_PACKET"); }
        byte[] packet = GC.AllocateUninitializedArray<byte>(length);
        await stream.ReadExactlyAsync(packet, token).ConfigureAwait(false);
        return _parameters.Parse(packet);
    }

    public async ValueTask WriteAsync(byte command, int x, int y, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        await _input.WaitAsync(deadline.Token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            int length = command is >= 1 and <= 3 ? 9 : 1;
            _command[0] = command;
            if (length == 9)
            {
                BinaryPrimitives.WriteInt32BigEndian(_command.AsSpan(1), x);
                BinaryPrimitives.WriteInt32BigEndian(_command.AsSpan(5), y);
            }
            await _process.StandardInput.BaseStream.WriteAsync(_command.AsMemory(0, length), deadline.Token).ConfigureAwait(false);
            await _process.StandardInput.BaseStream.FlushAsync(deadline.Token).ConfigureAwait(false);
        }
        finally { _input.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        await _input.WaitAsync().ConfigureAwait(false);
        try
        {
            _process.StandardInput.Close();
            // Drain video while the SDK releases capture and the last pressed contact.
            Task drained = _process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(3));
            try { await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { _process.Kill(); } catch (InvalidOperationException) { }
                await _process.WaitForExitAsync().ConfigureAwait(false);
            }
            try { await drained.ConfigureAwait(false); } catch (IOException) { }
        }
        finally
        {
            _process.Dispose();
            _input.Release();
            try { Directory.Delete(_work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
