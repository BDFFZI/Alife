using Android.App;
using Android.Content;
using Android.Provider;
using Android.Webkit;
using Alife.Foundation;
using System.Runtime.Versioning;

namespace Alife.Client.Android;

static class AndroidDataUriDownload
{
    public static void Attach(global::Android.Webkit.WebView view, bool localOnly)
    {
        view.SetDownloadListener(new Listener(view, localOnly));
    }

    static async Task SaveAsync(string url, string? contentDisposition, string? mimeType)
    {
        try
        {
            DataUriFile? decoded = await Task.Run(() => {
                DataUriFile parsed;
                if (DataUriFile.TryParse(url, contentDisposition, mimeType, out parsed) == false)
                    return (DataUriFile?)null;
                if (Path.GetExtension(parsed.FileName).Length > 0)
                    return parsed;
                string? extension = MimeTypeMap.Singleton?.GetExtensionFromMimeType(parsed.MimeType);
                return string.IsNullOrWhiteSpace(extension)
                    ? parsed
                    : parsed with { FileName = parsed.FileName + "." + extension.TrimStart('.') };
            });
            if (decoded == null)
                return;

            DataUriFile file = decoded.Value;
            if (OperatingSystem.IsAndroidVersionAtLeast(29))
                await SaveToDownloadsAsync(file);
            else
                await SaveWithPickerAsync(file);
        }
        catch (Exception exception)
        {
            AlifeLog.LogError(exception);
        }
    }

    [SupportedOSPlatform("android29.0")]
    static Task SaveToDownloadsAsync(DataUriFile file) => Task.Run(() => {
        ContentResolver resolver = MainApplication.Instance!.ContentResolver!;
        ContentValues values = new();
        values.Put(MediaStore.IMediaColumns.DisplayName, file.FileName);
        values.Put(MediaStore.IMediaColumns.MimeType, file.MimeType);
        values.Put(MediaStore.IMediaColumns.RelativePath, global::Android.OS.Environment.DirectoryDownloads);
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        global::Android.Net.Uri? uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values);
        if (uri == null)
            throw new IOException("无法创建下载文件。");
        try
        {
            using Stream output = resolver.OpenOutputStream(uri)
                ?? throw new IOException("无法打开下载文件。");
            output.Write(file.Content);
            values.Clear();
            values.Put(MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, values, null, null);
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
    });

    static async Task SaveWithPickerAsync(DataUriFile file)
    {
        Intent intent = new(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType(file.MimeType);
        intent.PutExtra(Intent.ExtraTitle, file.FileName);
        (Result result, Intent? data) = await AndroidActivityResultBroker.RequestAsync(intent);
        if (result != Result.Ok || data?.Data == null)
            return;

        global::Android.Net.Uri uri = data.Data;
        await Task.Run(() => {
            using Stream output = MainApplication.Instance!.ContentResolver!.OpenOutputStream(uri)
                ?? throw new IOException("无法打开另存文件。");
            output.Write(file.Content);
        });
    }

    sealed class Listener(global::Android.Webkit.WebView view, bool localOnly) : Java.Lang.Object, IDownloadListener
    {
        public void OnDownloadStart(string? url, string? userAgent, string? contentDisposition,
            string? mimetype, long contentLength)
        {
            if (url == null || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) == false)
                return;
            // 本地插件窗口允许导航到外部网页，回调时仍须确认当前页面是受信任的本地资源。
            if (localOnly && IsLocalFile(view.Url) == false)
                return;
            _ = SaveAsync(url, contentDisposition, mimetype);
        }

        static bool IsLocalFile(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.IsFile;
    }
}
