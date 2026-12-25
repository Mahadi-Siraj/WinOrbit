using Windows.Networking.Connectivity;

namespace WinOrbit.Services;

/// <summary>How far this PC gets, as Windows itself sees it: no network, a network with nothing behind it, one that wants a sign-in first, or the internet.</summary>
internal enum NetReach { None, Local, SignIn, Online }

/// <summary>
/// When to say that the internet is gone although the network is still connected, and that it is back. A network that has
/// just connected needs a moment, and a hiccup is no news, so it has to stay gone for a while first.
/// </summary>
internal sealed class ReachNews
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    private bool _told;

    internal static NetReach Of(ConnectionProfile? profile) => profile?.GetNetworkConnectivityLevel() switch
    {
        NetworkConnectivityLevel.InternetAccess => NetReach.Online,
        NetworkConnectivityLevel.ConstrainedInternetAccess => NetReach.SignIn,
        NetworkConnectivityLevel.LocalAccess => NetReach.Local,
        _ => NetReach.None,
    };

    /// <param name="waited">It has been like this for <see cref="Patience"/>.</param>
    /// <returns>Whether to look again after <see cref="Patience"/>, and what to say now, if anything.</returns>
    internal (bool Wait, NetReach? Say) Next(NetReach now, bool waited)
    {
        switch (now)
        {
            case NetReach.None: _told = false; return (false, null);     // "disconnected" has its own card
            case NetReach.Online:
                var back = _told;
                _told = false;
                return (false, back ? now : null);
            default:
                if (_told) return (false, null);
                if (!waited) return (true, null);
                _told = true;
                return (false, now);
        }
    }
}
