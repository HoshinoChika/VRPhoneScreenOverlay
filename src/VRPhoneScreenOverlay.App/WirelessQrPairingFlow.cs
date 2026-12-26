using VRPhoneScreenOverlay.Android;

namespace VRPhoneScreenOverlay.App;

// One pairing transaction at a time. An open page renews after expiry or a successful pairing.
internal static class WirelessQrPairingFlow
{
    public static async Task<AndroidOperationResult> RunContinuousAsync(IAndroidWirelessConnectionService service,
        Action<WirelessPairingQr, bool> showQr, Func<bool> isActive, Action<AndroidOperationResult> reportResult,
        CancellationToken cancellationToken)
    {
        bool refreshed = false;
        while (isActive())
        {
            cancellationToken.ThrowIfCancellationRequested();
            WirelessPairingQr qr = new();
            showQr(qr, refreshed);
            AndroidOperationResult result = await service.ExecuteWirelessAsync(
                WirelessAdbOperation.PairQr, qr.ServiceName, qr.Password, cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            if (result.ReasonCode != "WIRELESS_QR_EXPIRED")
            {
                reportResult(result);
                if (!result.Succeeded) { return result; }
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(true);
            }
            // Also yield if a faulty service reports expiry immediately.
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
            refreshed = true;
        }
        return new(false, "WIRELESS_CANCELLED", "无线连接操作已取消");
    }
}
