using System.Text.RegularExpressions;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace FluidDock;

/// <summary>
/// Numbers for the icons. Windows has no list of them, so they come from two places: how many notifications an app has waiting,
/// and the "(3)" that many apps put in front of the title of their window. What the notifications say is never read.
/// </summary>
public static partial class Badges
{
    public readonly record struct Waiting(string AppId, DateTimeOffset Since);

    [GeneratedRegex(@"^\s*\((\d{1,4})\+?\)\s*\S")]
    private static partial Regex Leading();

    public static int InTitle(string title) => Leading().Match(title) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    /// <summary>Whether Windows lets this app count notifications; null when nobody has asked yet.</summary>
    public static bool? Allowed
    {
        get
        {
            try { return UserNotificationListener.Current.GetAccessStatus() switch { UserNotificationListenerAccessStatus.Allowed => true, UserNotificationListenerAccessStatus.Denied => false, _ => null }; }
            catch (Exception) { return false; } // a Windows without it
        }
    }

    public static async Task<IReadOnlyList<Waiting>> ReadAsync()
    {
        try
        {
            if (Allowed != true) return [];
            var found = new List<Waiting>();
            foreach (var one in await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast))
            {
                try { if (one.AppInfo?.AppUserModelId is { Length: > 0 } id) found.Add(new(id, one.CreationTime)); }
                catch (Exception) { } // an app that was removed since
            }
            return found;
        }
        catch (Exception) { return []; } // Windows' notification service can be away for a moment
    }

    public static string Text(int count) => count > 99 ? "99+" : count.ToString();
}
