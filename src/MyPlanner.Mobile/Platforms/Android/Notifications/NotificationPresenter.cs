using Android.App;
using Android.Content;
using Android.Media;
using Android.OS;
using AndroidX.Core.App;
using MyPlanner.Domain.Notifications;
using AndroidUri = Android.Net.Uri;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Каналы и показ системных уведомлений.</summary>
internal static class NotificationPresenter
{
    public const string DeepLinkScheme = "myplanner";

    private static readonly Dictionary<string, string> GroupTitles = new(StringComparer.Ordinal)
    {
        ["prayer"] = "Намаз и Рамадан",
        ["schedule"] = "События и пары",
        ["tasks"] = "Задачи, цели и платежи",
        ["life"] = "Привычки, сон и дни рождения",
    };

    public static string Group(ReminderCategory category) => category switch
    {
        ReminderCategory.Prayer or ReminderCategory.Ramadan => "prayer",
        ReminderCategory.Event or ReminderCategory.Class or ReminderCategory.Study => "schedule",
        ReminderCategory.Task or ReminderCategory.Goal or ReminderCategory.Career or ReminderCategory.Payment => "tasks",
        _ => "life",
    };

    /// <summary>Параметры звука и вибрации канала Android нельзя менять после создания, поэтому каждая комбинация — свой канал.</summary>
    public static string ChannelId(ReminderCategory category, bool sound, bool vibration) =>
        FormattableString.Invariant($"{Group(category)}_{(sound ? 1 : 0)}{(vibration ? 1 : 0)}");

    public static void Show(Context context, StoredReminder reminder, StoredDisplayPreferences display)
    {
        var sound = display.Sound && !reminder.IsSilent;
        var vibration = display.Vibration && !reminder.IsSilent;
        var channelId = ChannelId(reminder.Category, sound, vibration);
        EnsureChannel(context, reminder.Category, channelId, sound, vibration);

        // Методы Builder в привязке AndroidX помечены как nullable, поэтому вызываются по одному, без цепочки.
        using var style = new NotificationCompat.BigTextStyle();
        style.BigText(reminder.Body);
        using var builder = new NotificationCompat.Builder(context, channelId);
        builder.SetSmallIcon(SmallIcon(context));
        builder.SetContentTitle(reminder.Title);
        builder.SetContentText(reminder.Body);
        builder.SetStyle(style);
        builder.SetAutoCancel(true);
        builder.SetCategory(NotificationCompat.CategoryReminder);
        builder.SetContentIntent(OpenIntent(context, reminder.Route, reminder.Id));

        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            // До Android 8 каналов нет: звук и вибрация задаются у самого уведомления.
            var defaults = 0;
            defaults |= sound ? (int)NotificationDefaults.Sound : 0;
            defaults |= vibration ? (int)NotificationDefaults.Vibrate : 0;
            builder.SetDefaults(defaults);
            builder.SetPriority(sound || vibration ? NotificationCompat.PriorityHigh : NotificationCompat.PriorityLow);
        }

        if (display.HideOnLockScreen)
        {
            // На экране блокировки виден только нейтральный текст; содержимое показывается после разблокировки.
            builder.SetVisibility(NotificationCompat.VisibilityPrivate);
            using var publicBuilder = new NotificationCompat.Builder(context, channelId);
            publicBuilder.SetSmallIcon(SmallIcon(context));
            publicBuilder.SetContentTitle("MyPlanner");
            publicBuilder.SetContentText("Напоминание");
            using var publicVersion = publicBuilder.Build();
            builder.SetPublicVersion(publicVersion);
        }
        else
        {
            builder.SetVisibility(NotificationCompat.VisibilityPublic);
        }

        using var notification = builder.Build()!;
        NotificationManagerCompat.From(context)!.Notify(reminder.Id, notification);
    }

    public static bool NotificationsEnabled(Context context) =>
        NotificationManagerCompat.From(context)!.AreNotificationsEnabled();

    public static PendingIntent OpenIntent(Context context, string route, int requestCode)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(Intent.ActionView)
            .SetData(AndroidUri.Parse($"{DeepLinkScheme}://{route}"))!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        return PendingIntent.GetActivity(context, requestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    private static int SmallIcon(Context context)
    {
        var id = context.Resources?.GetIdentifier("ic_notification", "drawable", context.PackageName) ?? 0;
        return id != 0 ? id : Android.Resource.Drawable.IcDialogInfo;
    }

    private static void EnsureChannel(Context context, ReminderCategory category, string channelId, bool sound, bool vibration)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (manager is null || manager.GetNotificationChannel(channelId) is not null)
        {
            return;
        }

        var group = Group(category);
        var title = FormattableString.Invariant($"{GroupTitles[group]} ({(sound ? "со звуком" : "без звука")}, {(vibration ? "с вибрацией" : "без вибрации")})");
        using var channel = new NotificationChannel(
            channelId,
            title,
            sound || vibration ? NotificationImportance.High : NotificationImportance.Low)
        {
            Description = "Локальные напоминания MyPlanner",
            LockscreenVisibility = NotificationVisibility.Private,
        };
        channel.EnableVibration(vibration);
        if (!sound)
        {
            channel.SetSound(null, null);
        }
        else
        {
            using var attributes = new AudioAttributes.Builder()!
                .SetUsage(AudioUsageKind.Notification)!
                .SetContentType(AudioContentType.Sonification)!
                .Build()!;
            channel.SetSound(RingtoneManager.GetDefaultUri(RingtoneType.Notification), attributes);
        }

        manager.CreateNotificationChannel(channel);
    }
}
