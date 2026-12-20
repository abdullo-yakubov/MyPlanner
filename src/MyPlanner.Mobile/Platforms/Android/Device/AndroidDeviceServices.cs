using Android.App;
using Android.Content;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Views;
using MyPlanner.Application.Device;
using AndroidApp = Android.App.Application;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Удержание экрана включённым (режим фокуса).</summary>
public sealed class AndroidDeviceFeatures : IDeviceFeatures
{
    public bool SupportsKeepScreenOn => true;

    public void SetKeepScreenOn(bool keepOn)
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
        {
            return;
        }

        activity.RunOnUiThread(() =>
        {
            if (keepOn)
            {
                activity.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            }
            else
            {
                activity.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
            }
        });
    }
}

/// <summary>
/// Системная биометрия через BiometricPrompt платформы (Android 11+, сильная биометрия).
/// На более старых версиях недоступна: остаётся PIN-код.
/// </summary>
public sealed class AndroidBiometricAuthenticator : IBiometricAuthenticator
{
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            return Task.FromResult(false);
        }

        var manager = (BiometricManager?)AndroidApp.Context.GetSystemService(Context.BiometricService);
        var status = manager?.CanAuthenticate((int)BiometricManagerAuthenticators.BiometricStrong);
        return Task.FromResult(status == (int)BiometricCode.Success);
    }

    public async Task<bool> AuthenticateAsync(string title, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30) || Platform.CurrentActivity is not { } activity)
        {
            return false;
        }

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationSignal();
        await using var registration = cancellationToken.Register(() =>
        {
            cancel.Cancel();
            completion.TrySetResult(false);
        });

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            // Анализатор платформ не переносит внешнюю проверку версии внутрь лямбды.
            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                completion.TrySetResult(false);
                return;
            }

            var executor = activity.MainExecutor!;
            using var builder = new BiometricPrompt.Builder(activity);
            builder.SetTitle(title);
            builder.SetAllowedAuthenticators((int)BiometricManagerAuthenticators.BiometricStrong);
            builder.SetNegativeButton("Отмена", executor, new CancelListener(completion));
            using var prompt = builder.Build();
            prompt.Authenticate(cancel, executor, new PromptCallback(completion));
        }).ConfigureAwait(false);

        return await completion.Task.ConfigureAwait(false);
    }

    private sealed class PromptCallback(TaskCompletionSource<bool> completion) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
            completion.TrySetResult(true);

        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
            completion.TrySetResult(false);
    }

    private sealed class CancelListener(TaskCompletionSource<bool> completion) : Java.Lang.Object, IDialogInterfaceOnClickListener
    {
        public void OnClick(IDialogInterface? dialog, int which) => completion.TrySetResult(false);
    }
}

/// <summary>
/// Тактильный отклик через View.PerformHapticFeedback: не требует разрешения VIBRATE
/// и автоматически отключается, если пользователь выключил вибрацию касаний в системе.
/// </summary>
public sealed class AndroidHapticFeedback : IHapticFeedback
{
    public void Confirm()
    {
        var activity = Platform.CurrentActivity;
        if (activity is null)
        {
            return;
        }

        var kind = FeedbackConstants.VirtualKey;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            kind = FeedbackConstants.Confirm;
        }

        activity.RunOnUiThread(() => activity.Window?.DecorView.PerformHapticFeedback(kind));
    }
}
