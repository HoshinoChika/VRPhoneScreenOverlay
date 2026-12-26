using System.Globalization;
using System.Text.RegularExpressions;

namespace VRPhoneScreenOverlay.Session;

/// <summary>One serial transfer, no in-memory image queue. Unsent files remain in the source album.</summary>
public sealed partial class VrcPhotoSyncService : IAsyncDisposable
{
    private readonly Func<string, CancellationToken, Task> _send;
    private readonly string _directory;
    private readonly Func<DateTime>? _targetSince;
    private CancellationTokenSource? _stop;
    private Task _worker = Task.CompletedTask;
    private readonly object _lifecycle = new();
    private Task _transition = Task.CompletedTask;
    private long _scans;
    internal long Scans => Interlocked.Read(ref _scans);
    private bool _enabled;
    private bool _disposed;
    private string _status = "关闭";
    public string Status => Volatile.Read(ref _status);

    public VrcPhotoSyncService(string directory, Func<string, CancellationToken, Task> send, Func<DateTime>? targetSince = null)
    { _directory = directory; _send = send; _targetSince = targetSince; }

    public Task SetEnabledAsync(bool enabled, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_lifecycle)
        {
            ObjectDisposedException.ThrowIf(_disposed && enabled, this);
            // Capacity one transition: repeated stop/dispose joins it; a new start
            // during shutdown is rejected rather than queued behind stale intent.
            if (!_transition.IsCompleted)
            {
                if (enabled) { throw new InvalidOperationException("PHOTO_SYNC_OPERATION_PENDING"); }
                return _transition.WaitAsync(token);
            }
            if (_enabled == enabled) { return Task.CompletedTask; }
            _enabled = enabled;
            if (enabled)
            {
                _stop = new CancellationTokenSource();
                CancellationToken workerToken = _stop.Token;
                DateTime started = DateTime.Now;
                Volatile.Write(ref _status, "等待新照片");
                _worker = Task.Run(() => RunAsync(started, workerToken), CancellationToken.None);
                return Task.CompletedTask;
            }
            CancellationTokenSource? owner = _stop;
            _stop = null;
            _transition = StopWorkerAsync(owner, _worker);
            _ = _transition.ContinueWith(done => { _ = done.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return _transition.WaitAsync(token);
        }
    }

    private async Task StopWorkerAsync(CancellationTokenSource? owner, Task worker)
    {
        try
        {
            if (owner is not null) { await owner.CancelAsync().ConfigureAwait(false); }
            await worker.ConfigureAwait(false);
        }
        finally { owner?.Dispose(); Volatile.Write(ref _status, "关闭"); }
    }

    internal static bool IsNewPhoto(string path, DateTime started) => ReadCaptureTime(Path.GetFileName(path)) >= started;

    private static DateTime? ReadCaptureTime(string name)
    {
        Match match = PhotoName().Match(name);
        return match.Success && DateTime.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd_HH-mm-ss.fff",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime taken) ? taken : null;
    }

    [GeneratedRegex(@"^VRChat_(?:\d+x\d+_)?(?<date>\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}\.\d{3})(?:_\d+x\d+)?\.png$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PhotoName();

    private async Task RunAsync(DateTime started, CancellationToken token)
    {
        // Deduplication metadata only; file contents and pending transfers are never queued.
        var sent = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        // One coalesced wake-up. Disk remains the source of truth after bursts or watcher overflow.
        FileSystemWatcher? watcher = null;
        int dirty = 1;
        int reset = 0;
        long nextScan = 0;
        void Wake(object sender, FileSystemEventArgs args) => Interlocked.Exchange(ref dirty, 1);
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                try
                {
                    bool exists = Directory.Exists(_directory);
                    if (!exists || Interlocked.Exchange(ref reset, 0) != 0)
                    {
                        watcher?.Dispose();
                        watcher = null;
                        if (!exists) { Volatile.Write(ref _status, "等待 VRChat 照片目录"); continue; }
                    }
                    if (watcher is null)
                    {
                        try
                        {
                            watcher = new FileSystemWatcher(_directory) { IncludeSubdirectories = true };
                            watcher.Created += Wake;
                            watcher.Changed += Wake;
                            watcher.Renamed += Wake;
                            watcher.Error += (_, _) => Interlocked.Exchange(ref reset, 1);
                            watcher.EnableRaisingEvents = true;
                            Interlocked.Exchange(ref dirty, 1);
                        }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                        { watcher?.Dispose(); watcher = null; }
                    }
                    if (watcher is not null && Interlocked.Exchange(ref dirty, 0) == 0 && Environment.TickCount64 < nextScan)
                    { continue; }
                    nextScan = Environment.TickCount64 + 60000;
                    Interlocked.Increment(ref _scans);
                    bool failed = false;
                    var album = new DirectoryInfo(_directory);
                    var newPhotos = album.EnumerateFiles("*.png", SearchOption.AllDirectories).Where(file =>
                    {
                        token.ThrowIfCancellationRequested();
                        return file.LastWriteTime >= started && !sent.Contains(file.FullName) &&
                            ReadCaptureTime(file.Name) is { } taken && taken >= started &&
                            (_targetSince is null || taken >= _targetSince());
                    });
                    foreach (var batch in newPhotos.Select(file => (File: file, Size: file.Length)).Chunk(32))
                    {
                        await Task.Delay(400, token).ConfigureAwait(false);
                        foreach (var (file, size) in batch)
                        {
                            token.ThrowIfCancellationRequested();
                            try
                            {
                                file.Refresh();
                                if (!file.Exists) { continue; }
                                if (size == 0 || file.Length != size) { Interlocked.Exchange(ref dirty, 1); continue; }
                                if (file.LastWriteTime < started || (_targetSince != null && ReadCaptureTime(file.Name) < _targetSince())) { continue; }
                                Volatile.Write(ref _status, "正在同步新照片");
                                string path = Path.IsPathFullyQualified(_directory) ? file.FullName :
                                    Path.Combine(_directory, Path.GetRelativePath(album.FullName, file.FullName));
                                await _send(path, token).ConfigureAwait(false);
                                sent.Add(file.FullName);
                                Volatile.Write(ref _status, "已同步，等待新照片");
                            }
                            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or Android.AndroidConnectionException)
                            {
                                token.ThrowIfCancellationRequested();
                                failed = true;
                                Interlocked.Exchange(ref dirty, 1);
                                Volatile.Write(ref _status, "部分照片待重试，请检查手机连接和文件");
                            }
                        }
                    }
                    Volatile.Write(ref _status, failed ? "部分照片待重试，请检查手机连接和文件" :
                        sent.Count == 0 ? "等待新照片" : "已同步，等待新照片");
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or Android.AndroidConnectionException)
                {
                    if (token.IsCancellationRequested) { break; }
                    Interlocked.Exchange(ref dirty, 1);
                    Volatile.Write(ref _status, "等待重试，请检查手机连接和照片文件");
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { watcher?.Dispose(); }
    }

    public ValueTask DisposeAsync()
    {
        lock (_lifecycle)
        {
            _disposed = true;
            return new(SetEnabledAsync(false, CancellationToken.None));
        }
    }
}
