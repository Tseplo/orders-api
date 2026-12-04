using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace OrdersApi.Webhooks;

public static class WebhookSignatureHelper
{
    public const string HeaderName = "X-Webhook-Signature";
    private const string Prefix = "sha256=";

    public static string Sign(ReadOnlySpan<byte> payload, string secret) =>
        Prefix + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), payload));

    public static bool Verify(ReadOnlySpan<byte> payload, string secret, string? signature)
    {
        if (signature is null || signature.Length != Prefix.Length + 64 ||
            !signature.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        Span<byte> provided = stackalloc byte[32];
        return Convert.FromHexString(signature.AsSpan(Prefix.Length), provided, out _, out _) == OperationStatus.Done &&
            CryptographicOperations.FixedTimeEquals(provided, HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), payload));
    }
}
