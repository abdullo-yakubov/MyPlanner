using Android.App;
using Android.Content;
using Android.Speech;
using MyPlanner.Application.Device;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Диктовка через системное окно распознавания (RECORD_AUDIO приложению не нужен).</summary>
public sealed class AndroidSpeechInput : ISpeechInput
{
    private const int RequestCode = 7301;

    private static TaskCompletionSource<string?>? _pending;

    public bool IsSupported =>
        Platform.AppContext.PackageManager is { } packages && CreateIntent(string.Empty).ResolveActivity(packages) is not null;

    public Task<string?> ListenAsync(string prompt, CancellationToken cancellationToken)
    {
        if (Platform.CurrentActivity is not { } activity)
        {
            return Task.FromResult<string?>(null);
        }

        _pending?.TrySetResult(null);
        var pending = _pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            activity.StartActivityForResult(CreateIntent(prompt), RequestCode);
        }
        catch (ActivityNotFoundException)
        {
            pending.TrySetResult(null);
        }

        return pending.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Вызывается из MainActivity.OnActivityResult.</summary>
    public static void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != RequestCode)
        {
            return;
        }

        var text = resultCode == Result.Ok
            ? data?.GetStringArrayListExtra(RecognizerIntent.ExtraResults)?.FirstOrDefault()
            : null;
        _pending?.TrySetResult(text);
        _pending = null;
    }

    private static Intent CreateIntent(string prompt) =>
        new Intent(RecognizerIntent.ActionRecognizeSpeech)
            .PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm)
            .PutExtra(RecognizerIntent.ExtraLanguage, "ru-RU")
            .PutExtra(RecognizerIntent.ExtraPrompt, prompt);
}
