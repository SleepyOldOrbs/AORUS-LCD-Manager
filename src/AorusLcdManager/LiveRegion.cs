using System.Windows;
using System.Windows.Automation.Peers;

namespace AorusLcdManager;

/// <summary>Tells screen readers that a polite live-region text has changed.</summary>
internal static class LiveRegion
{
    /// <summary>
    /// Raises LiveRegionChanged for <paramref name="element"/>. The peer is created when needed: FromElement returns
    /// null until an automation client has asked for it, which would drop the first announcement.
    /// </summary>
    internal static void Announce(UIElement element)
    {
        if (!AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
        UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
