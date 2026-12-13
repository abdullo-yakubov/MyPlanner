using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Extensions.DependencyInjection;
using MyPlanner.Application.Device;
using MyPlanner.Mobile.AndroidPlatform;

namespace MyPlanner.Mobile;

[Activity(
    Name = "com.myplanner.app.MainActivity",
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
// Deep links myplanner://<раздел>: ярлыки, виджеты и уведомления. Принимаются только известные разделы (AppInbox).
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = NotificationPresenter.DeepLinkScheme)]
// «Поделиться» текстом из других приложений: текст попадает на экран проверки, а не сохраняется автоматически.
[IntentFilter(
    new[] { Intent.ActionSend },
    Categories = new[] { Intent.CategoryDefault },
    DataMimeType = "text/plain")]
[MetaData("android.app.shortcuts", Resource = "@xml/shortcuts")]
public class MainActivity : MauiAppCompatActivity
{
    private const string RouteStateKey = "myplanner.route";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var inbox = Inbox();
        if (savedInstanceState is null)
        {
            HandleIntent(Intent);
        }
        else if (savedInstanceState.GetString(RouteStateKey) is { Length: > 0 } route)
        {
            // Процесс был выгружен системой: возвращаем пользователя в раздел, где он остановился.
            inbox?.Open(route);
        }

        BackgroundRefreshJob.Schedule(this);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        HandleIntent(intent);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        AndroidSpeechInput.OnActivityResult(requestCode, resultCode, data);
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        if (Inbox()?.LastRoute is { Length: > 0 } route)
        {
            outState.PutString(RouteStateKey, route);
        }
    }

    private static AppInbox? Inbox() => IPlatformApplication.Current?.Services.GetService<AppInbox>();

    private static void HandleIntent(Intent? intent)
    {
        var inbox = Inbox();
        if (intent is null || inbox is null)
        {
            return;
        }

        try
        {
            if (intent.Action == Intent.ActionView && intent.Data is { } uri
                && string.Equals(uri.Scheme, NotificationPresenter.DeepLinkScheme, StringComparison.Ordinal))
            {
                inbox.Open(uri.Host);
            }
            else if (intent.Action == Intent.ActionSend && intent.Type == "text/plain")
            {
                inbox.Share(intent.GetStringExtra(Intent.ExtraText));
            }
        }
        catch (Java.Lang.RuntimeException)
        {
            // Чужой Intent с повреждёнными данными игнорируется.
        }
    }
}
