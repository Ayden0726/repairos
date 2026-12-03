using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace WorkshopOS.Client.Services;

/// <summary>
/// Protects the session access token at rest using Windows DPAPI (CurrentUser).
/// Falls back to in-memory only if protection is unavailable (non-Windows / CI).
/// </summary>
public static class SecureTokenStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("WorkshopOS.Client.v3.token");

    public static string? Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return null;
        try
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                return "plain:" + plain;
            var bytes = Encoding.UTF8.GetBytes(plain);
            var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(protectedBytes);
        }
        catch
        {
            return "plain:" + plain;
        }
    }

    public static string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try
        {
            if (stored.StartsWith("dpapi:", StringComparison.Ordinal))
            {
                var protectedBytes = Convert.FromBase64String(stored["dpapi:".Length..]);
                var bytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            if (stored.StartsWith("plain:", StringComparison.Ordinal))
                return stored["plain:".Length..];
            // Legacy plaintext token from pre-3.0 settings
            return stored;
        }
        catch
        {
            return null;
        }
    }
}
