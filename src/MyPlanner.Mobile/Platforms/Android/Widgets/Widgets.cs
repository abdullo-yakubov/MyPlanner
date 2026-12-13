using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;
using MyPlanner.Application.Device;
using AndroidApp = Android.App.Application;
using AndroidUri = Android.Net.Uri;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Сохраняет текст виджетов и обновляет их на главном экране.</summary>
public sealed class AndroidWidgetPublisher : IWidgetPublisher
{
    private const string FileName = "myplanner_widgets";

    public void Publish(WidgetSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var context = AndroidApp.Context;
        using (var editor = context.GetSharedPreferences(FileName, FileCreationMode.Private)!.Edit()!)
        {
            editor.PutString(TasksWidget.Key, snapshot.Tasks);
            editor.PutString(PrayerWidget.Key, snapshot.NextPrayer);
            editor.PutString(ScheduleWidget.Key, snapshot.DaySchedule);
            editor.Apply();
        }

        var manager = AppWidgetManager.GetInstance(context);
        if (manager is null)
        {
            return;
        }

        Refresh<TasksWidget>(context, manager);
        Refresh<PrayerWidget>(context, manager);
        Refresh<ScheduleWidget>(context, manager);
    }

    internal static void Render(Context context, AppWidgetManager manager, int[] ids, string key, string title, string route, string empty)
    {
        var text = context.GetSharedPreferences(FileName, FileCreationMode.Private)!.GetString(key, null) ?? empty;
        foreach (var id in ids)
        {
            using var views = new RemoteViews(context.PackageName, Identifier(context, "widget_text", "layout"));
            views.SetTextViewText(Identifier(context, "widget_title", "id"), title);
            views.SetTextViewText(Identifier(context, "widget_body", "id"), text);
            views.SetOnClickPendingIntent(Identifier(context, "widget_root", "id"), NotificationPresenter.OpenIntent(context, route, id));
            manager.UpdateAppWidget(id, views);
        }
    }

    // Идентификаторы ищутся по имени: так код не зависит от сгенерированного класса Resource.
    private static int Identifier(Context context, string name, string type) =>
        context.Resources?.GetIdentifier(name, type, context.PackageName) ?? 0;

    private static void Refresh<T>(Context context, AppWidgetManager manager)
        where T : AppWidgetProvider
    {
        using var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(T)));
        var ids = manager.GetAppWidgetIds(component);
        if (ids is { Length: > 0 })
        {
            using var intent = new Intent(context, typeof(T)).SetAction(AppWidgetManager.ActionAppwidgetUpdate)!
                .PutExtra(AppWidgetManager.ExtraAppwidgetIds, ids);
            context.SendBroadcast(intent);
        }
    }
}

[BroadcastReceiver(Label = "Задачи на сегодня", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData("android.appwidget.provider", Resource = "@xml/widget_tasks_info")]
public sealed class TasksWidget : AppWidgetProvider
{
    internal const string Key = "tasks";

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is not null && appWidgetManager is not null && appWidgetIds is not null)
        {
            AndroidWidgetPublisher.Render(context, appWidgetManager, appWidgetIds, Key, "Задачи", "tasks", "Откройте приложение, чтобы обновить данные");
        }
    }
}

[BroadcastReceiver(Label = "Ближайший намаз", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData("android.appwidget.provider", Resource = "@xml/widget_prayer_info")]
public sealed class PrayerWidget : AppWidgetProvider
{
    internal const string Key = "prayer";

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is not null && appWidgetManager is not null && appWidgetIds is not null)
        {
            AndroidWidgetPublisher.Render(context, appWidgetManager, appWidgetIds, Key, "Намаз", "prayer", "Откройте приложение, чтобы загрузить расписание");
        }
    }
}

[BroadcastReceiver(Label = "Расписание дня", Exported = true)]
[IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
[MetaData("android.appwidget.provider", Resource = "@xml/widget_schedule_info")]
public sealed class ScheduleWidget : AppWidgetProvider
{
    internal const string Key = "schedule";

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is not null && appWidgetManager is not null && appWidgetIds is not null)
        {
            AndroidWidgetPublisher.Render(context, appWidgetManager, appWidgetIds, Key, "Сегодня", "calendar", "Откройте приложение, чтобы обновить данные");
        }
    }
}
