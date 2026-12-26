using System.Text.Json;
using VRPhoneScreenOverlay.Contracts;

namespace VRPhoneScreenOverlay.Network;

public sealed class VideoLinkResolver : IVideoLinkResolver, IDisposable
{
    private const string Origin = "https://hoshinochika.top";
    private readonly IAppHttpClient _http;

    public VideoLinkResolver() : this(new AppHttpClient(new NetworkClientOptions("video", TimeSpan.FromSeconds(45))
    {
        UseSystemProxy = false,
        AllowAutoRedirect = false,
    }))
    { }

    internal VideoLinkResolver(IAppHttpClient http) => _http = http;

    public async Task<string?> ResolveAsync(Uri source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.IsAbsoluteUri || source.Scheme is not ("http" or "https") || source.UserInfo.Length != 0)
        { return null; }

        string address = source.GetLeftPart(UriPartial.Query);
        using HttpResponseMessage response = await _http.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, Origin + "/vrpso/v1/resolve")
            {
                Content = new StringContent(address),
            }, NetworkRetryPolicy.None, cancellationToken: cancellationToken).ConfigureAwait(false);
        Reply? reply = await NetworkResponseBody.ReadJsonAsync<Reply>(response.Content,
            JsonSerializerOptions.Web, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        if (reply?.Status == "unsupported") { return null; }
        if (reply?.Status == "busy") { throw new IOException("VIDEO_RESOLVER_BUSY"); }
        if (reply?.Status != "ok" || !Uri.TryCreate(reply.Url, UriKind.Absolute, out Uri? target) ||
            target.GetLeftPart(UriPartial.Authority) != Origin ||
            !target.AbsolutePath.StartsWith("/v/", StringComparison.Ordinal) || target.AbsolutePath.Length <= 3 ||
            target.Query.Length != 0 || target.Fragment.Length != 0)
        { throw new InvalidDataException("VIDEO_UNAVAILABLE"); }

        return target.AbsoluteUri;
    }

    private sealed record Reply(string Status, string? Url);

    public void Dispose() => _http.Dispose();
}
