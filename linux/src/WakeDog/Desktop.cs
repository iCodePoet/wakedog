using Tmds.DBus.Protocol;

namespace WakeDog;

/// <summary>What the desktop does for WakeDog over D-Bus, the message system of Linux desktops.</summary>
internal sealed class Desktop : IDisposable
{
    private const string Notifications = "org.freedesktop.Notifications";
    private const string NotificationsPath = "/org/freedesktop/Notifications";

    private readonly DBusConnection _connection;
    private readonly HashSet<uint> _shown = [];

    private Desktop(DBusConnection connection) => _connection = connection;

    /// <summary>Returns null when there is no D-Bus, which some minimal desktops do not have.</summary>
    /// <param name="onClick">Called on the UI thread when the user clicks a notification.</param>
    public static async Task<Desktop?> ConnectAsync(Action onClick)
    {
        if (DBusAddress.Session is not { Length: > 0 } address) return null;
        var connection = new DBusConnection(address);
        try
        {
            await connection.ConnectAsync();
            var desktop = new Desktop(connection);
            void OnClicked(Notification<uint> notification)
            {
                if (notification.HasValue && desktop._shown.Contains(notification.Value)) onClick();
            }
            await connection.WatchSignalAsync(
                Notifications, NotificationsPath, Notifications, "ActionInvoked",
                static (Message message, object? _) => message.GetBodyReader().ReadUInt32(),
                OnClicked, ObserverFlags.None, emitOnCapturedContext: true);
            return desktop;
        }
        catch (Exception error) when (error is DBusExceptionBase or IOException)
        {
            connection.Dispose();
            return null;
        }
    }

    /// <summary>Whether the desktop shows the icon that TrayIcon.cs puts into its panel.</summary>
    public async Task<bool> HasTrayAsync()
    {
        try
        {
            return (await _connection.ListServicesAsync()).Contains("org.kde.StatusNotifierWatcher");
        }
        catch (Exception error) when (error is DBusExceptionBase or IOException)
        {
            return false;
        }
    }

    public async void Notify(string title, string text)
    {
        try
        {
            _shown.Add(await _connection.CallMethodAsync(
                Message(title, text), static (Message message, object? _) => message.GetBodyReader().ReadUInt32()));
        }
        catch (Exception error) when (error is DBusExceptionBase or IOException)
        {
            // The desktop shows no notifications. The window still lists what was heard.
        }
    }

    /// <summary>See https://specifications.freedesktop.org/notification-spec/latest/protocol.html</summary>
    private MessageBuffer Message(string title, string text)
    {
        using var writer = _connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Notifications, NotificationsPath, Notifications, "Notify", "susssasa{sv}i");
        writer.WriteString("WakeDog");
        writer.WriteUInt32(0); // It replaces no other notification.
        writer.WriteString(Path.Combine(AppContext.BaseDirectory, "wakedog.png"));
        writer.WriteString(title);
        writer.WriteString(text);
        writer.WriteArray(new[] { "default", Text.Get("open") }); // "default" is a click on the notification itself.
        writer.WriteDictionary([KeyValuePair.Create("desktop-entry", VariantValue.String("wakedog"))]);
        writer.WriteInt32(-1); // The desktop decides how long it stays.
        return writer.CreateMessage();
    }

    public void Dispose() => _connection.Dispose();
}
