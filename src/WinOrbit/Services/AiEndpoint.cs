using System.Security.Cryptography;
using System.Text;

namespace WinOrbit.Services;

internal static class AiEndpoint
{
    internal static string? Problem(string provider, string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host))
            return Lang.T("Enter an HTTP or HTTPS service address.");
        if (uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return Lang.T("Remove credentials, query parameters and fragments from the address. Use the key field for secrets.");
        if (!NetworkGate.IsLoopback(uri))
        {
            if (provider == "local") return Lang.T("Choose Another service for an address outside this PC.");
            if (uri.Scheme != "https") return Lang.T("Online services must use https.");
        }
        return null;
    }

    /// <summary>Whether these settings send the chat to a service on the internet (not to a model on this PC).</summary>
    internal static bool IsOnline(Core.AiChatSettings settings) =>
        Uri.TryCreate(AiChat.AddressOf(settings), UriKind.Absolute, out var uri) && !NetworkGate.IsLoopback(uri);

    // Windows credential names are case-insensitive, while URL paths can be case-sensitive.
    // Never fall back to the old shared custom entry, whose intended destination is unknown.
    internal static string? KeyTarget(string provider, string address)
    {
        if (provider is "openai" or "anthropic") return "WinOrbit/AI/" + provider;
        if (provider != "custom" || Problem(provider, address) != null) return null;
        var canonical = new Uri(address).AbsoluteUri.TrimEnd('/');
        return "WinOrbit/AI/custom/" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
