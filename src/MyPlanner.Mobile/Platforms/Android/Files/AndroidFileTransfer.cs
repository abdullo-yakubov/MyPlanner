using System.Runtime.Versioning;
using Android.Content;
using Android.Provider;
using MyPlanner.Application.Abstractions;
using MyPlanner.Domain.Common;
using AndroidApp = Android.App.Application;

namespace MyPlanner.Mobile.AndroidPlatform;

/// <summary>Сохранение и выбор файлов для резервных копий и экспорта.</summary>
public sealed class AndroidFileTransfer : IFileTransfer
{
    /// <summary>Резервная копия не должна исчерпывать память при выборе постороннего файла.</summary>
    private const long MaxPickedBytes = 100L * 1024 * 1024;

    private static readonly DomainError SaveFailed = new("file.save_failed", "Не удалось сохранить файл.");
    private static readonly DomainError PickFailed = new("file.pick_failed", "Не удалось открыть выбранный файл.");
    private static readonly DomainError TooLarge = new("file.too_large", "Файл слишком большой для импорта.");

    public async Task<Result> SaveAsync(string fileName, string mimeType, byte[] content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);

        try
        {
            // Имя берётся без каталогов: путь, пришедший снаружи, не должен выводить файл из папки загрузок.
            var safeName = Path.GetFileName(fileName);
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
            {
                await SaveToDownloadsAsync(safeName, mimeType, content, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                // До Android 10 запись в общие папки требует широкого разрешения: файл отдаётся через системное меню «Поделиться».
                var path = Path.Combine(FileSystem.CacheDirectory, safeName);
                await File.WriteAllBytesAsync(path, content, cancellationToken).ConfigureAwait(false);
                await MainThread.InvokeOnMainThreadAsync(() =>
                    Share.Default.RequestAsync(new ShareFileRequest("Сохранить файл", new ShareFile(path, mimeType)))).ConfigureAwait(false);
            }

            return Result.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            return Result.Fail(SaveFailed);
        }
    }

    public async Task<Result<byte[]?>> PickAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var picked = await MainThread.InvokeOnMainThreadAsync(() => FilePicker.Default.PickAsync()).ConfigureAwait(false);
            if (picked is null)
            {
                return Result.Ok<byte[]?>(null);
            }

            await using var stream = await picked.OpenReadAsync().ConfigureAwait(false);
            if (stream.CanSeek && stream.Length > MaxPickedBytes)
            {
                return Result.Fail<byte[]?>(TooLarge);
            }

            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer.Length > MaxPickedBytes ? Result.Fail<byte[]?>(TooLarge) : Result.Ok<byte[]?>(buffer.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            return Result.Fail<byte[]?>(PickFailed);
        }
    }

    [SupportedOSPlatform("android29.0")]
    private static async Task SaveToDownloadsAsync(string name, string mimeType, byte[] content, CancellationToken cancellationToken)
    {
        var resolver = AndroidApp.Context.ContentResolver ?? throw new IOException("ContentResolver недоступен.");
        using var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, name);
        values.Put(MediaStore.IMediaColumns.MimeType, mimeType);
        values.Put(MediaStore.IMediaColumns.RelativePath, $"{Android.OS.Environment.DirectoryDownloads}/MyPlanner");

        var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri!, values) ?? throw new IOException("Не удалось создать файл.");
        await using var output = resolver.OpenOutputStream(uri) ?? throw new IOException("Не удалось открыть файл для записи.");
        await output.WriteAsync(content, cancellationToken).ConfigureAwait(false);
    }
}
