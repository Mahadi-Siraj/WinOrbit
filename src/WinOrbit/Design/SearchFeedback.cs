using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using WinOrbit.Core;

namespace WinOrbit.Design;

/// <summary>Announce changes to a custom result list while keyboard focus stays in the search box.</summary>
internal static class SearchFeedback
{
    internal static void Announce(UIElement input, string activity, string message)
    {
        try
        {
            if (!AutomationPeer.ListenerExists(AutomationEvents.Notification)) return;
            UIElementAutomationPeer.CreatePeerForElement(input)?.RaiseNotificationEvent(
                AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, message, activity);
        }
        catch (ElementNotAvailableException ex) { Log.WarnOnce("Announcing search results", ex); }
    }
}
