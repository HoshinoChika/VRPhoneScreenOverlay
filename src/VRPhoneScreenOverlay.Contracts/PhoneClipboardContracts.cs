namespace VRPhoneScreenOverlay.Contracts;

public interface IPhoneClipboardSink
{
    public void Receive(string text);
    public void SetConnection(bool connected);
}

public sealed record PhoneClipboardEntry(Guid Id, string Text, Uri? Url, DateTimeOffset CopiedAt, string Status = "", bool Busy = false);

public interface IVideoLinkResolver
{
    /// <returns>The playback URL, or null for a link the service does not support.</returns>
    public Task<string?> ResolveAsync(Uri source, CancellationToken cancellationToken);
}
