using System.Security.Cryptography;
using System.Text;

namespace BrainArena.Infrastructure.Payments;

/// <summary>
/// Verifies Mercado Pago's webhook signature: an HMAC-SHA256 over "id:{data.id};request-id:{x-request-id};ts:{ts};",
/// sent as "ts=...,v1=..." in the x-signature header. Lowercase the data id when it's alphanumeric, as the provider does.
/// </summary>
public static class MercadoPagoSignature
{
    public static bool IsValid(string? signatureHeader, string? requestId, string dataId, string secret)
    {
        if (string.IsNullOrEmpty(signatureHeader) || string.IsNullOrEmpty(requestId) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        string? timestamp = null;
        string? signature = null;
        foreach (var part in signatureHeader.Split(','))
        {
            var pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length != 2)
            {
                continue;
            }

            if (pair[0] == "ts")
            {
                timestamp = pair[1];
            }
            else if (pair[0] == "v1")
            {
                signature = pair[1];
            }
        }

        if (timestamp is null || signature is null)
        {
            return false;
        }

        var id = dataId.All(char.IsLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
        var manifest = $"id:{id};request-id:{requestId};ts:{timestamp};";
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest));

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Convert.ToHexStringLower(expected)),
            Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
    }
}
