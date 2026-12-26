using System.Text.Json;

namespace VRPhoneScreenOverlay.Network;

/// <summary>Bounds response-body waits after ResponseHeadersRead has completed.</summary>
public static class NetworkResponseBody
{
    public const int MaximumJsonBytes = 256 * 1024;
    /// <summary>Reads a small JSON response with one deadline for the entire body.</summary>
    public static async ValueTask<T?> ReadJsonAsync<T>(
        HttpContent content,
        JsonSerializerOptions options,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            ReadOnlyMemory<byte> body = await new NetworkResponseBuffer(MaximumJsonBytes).ReadAsync(content, deadline.Token).ConfigureAwait(false);
            if (body.Length > MaximumJsonBytes)
            { throw new NetworkException(NetworkReasonCodes.ResponseTooLarge, "服务返回的内容过大，请稍后重试"); }
            deadline.Token.ThrowIfCancellationRequested();
            return JsonSerializer.Deserialize<T>(body.Span, options);
        }
        catch (OperationCanceledException exception) when (
            !cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw BodyTimeout(exception);
        }
        catch (JsonException exception)
        {
            throw new NetworkException(NetworkReasonCodes.ResponseInvalid,
                "服务返回的内容无效，请稍后重试", inner: exception);
        }
    }

    /// <summary>
    /// Opens a caller-owned download stream. Each asynchronous read has an idle deadline,
    /// allowing a progressing large package to take longer than one request timeout.
    /// </summary>
    public static async ValueTask<Stream> OpenDownloadAsync(
        HttpContent content,
        TimeSpan idleTimeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(idleTimeout, TimeSpan.Zero);
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(idleTimeout);
        try
        {
            Stream source = await content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            return new NetworkDownloadStream(source, idleTimeout);
        }
        catch (OperationCanceledException exception) when (
            !cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        {
            throw BodyTimeout(exception);
        }
    }

    internal static NetworkException BodyTimeout(OperationCanceledException exception) => new(
        NetworkReasonCodes.Timeout, "网络数据等待超时，请稍后重试", inner: exception);
}

// A caller may reuse the buffer for sequential responses within one operation.
internal sealed class NetworkResponseBuffer(int maximumBytes)
{
    private byte[] _bytes = [];

    public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(HttpContent content, CancellationToken token)
    {
        await using Stream stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        int capacity = maximumBytes + 1;
        int hint = content.Headers.ContentLength is long size && size >= 0 && size < capacity ? (int)size + 1 : 1024;
        int length = 0;
        while (length < capacity)
        {
            if (length == _bytes.Length)
            {
                int next = Math.Max(hint, length * 2);
                Array.Resize(ref _bytes, next >= maximumBytes ? capacity : Math.Max(1024, next));
            }
            Memory<byte> remaining = _bytes.AsMemory(length);
            int read = await stream.ReadAtLeastAsync(remaining, remaining.Length, throwOnEndOfStream: false, token).ConfigureAwait(false);
            length += read;
            if (read < remaining.Length) { break; }
        }
        return _bytes.AsMemory(0, length);
    }
}
