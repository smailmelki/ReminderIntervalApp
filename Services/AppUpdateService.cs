using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

#if ANDROID
using Android.Content;
using Android.Provider;
#endif

namespace ReminderIntervalApp.Services;

public sealed record UpdateCheckResult(
    bool HasUpdate,
    string LatestVersion,
    string? ApkDownloadUrl = null,
    string? ReleaseNotes = null,
    string? ErrorMessage = null);

public sealed record UpdateInstallResult(
    bool StartedInstaller,
    bool NeedsInstallPermission = false,
    string? ErrorMessage = null);

public sealed class AppUpdateService
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/smailmelki/ReminderIntervalApp/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ReminderIntervalApp", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public string CurrentVersion => AppInfo.Current.VersionString;

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseUrl, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(false, CurrentVersion);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, CurrentVersion,
                    ErrorMessage: $"تعذر التحقق من التحديثات (رمز {(int)response.StatusCode}).");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";

            string? apkUrl = null;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    string url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                    if (!name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(url))
                        continue;

                    apkUrl = url;
                    if (name.Contains("Signed", StringComparison.OrdinalIgnoreCase))
                        break;
                }
            }

            string cleanLatest = NormalizeVersion(tagName);
            bool isNewer = IsNewerVersion(cleanLatest, CurrentVersion);

            return new UpdateCheckResult(
                HasUpdate: isNewer && !string.IsNullOrWhiteSpace(apkUrl),
                LatestVersion: string.IsNullOrWhiteSpace(cleanLatest) ? CurrentVersion : cleanLatest,
                ApkDownloadUrl: apkUrl,
                ReleaseNotes: body);
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult(false, CurrentVersion, ErrorMessage: "انتهت مهلة الاتصال بالخادم.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, CurrentVersion, ErrorMessage: $"تعذر التحقق من التحديثات: {ex.Message}");
        }
    }

    public bool CanRequestPackageInstalls()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return true;

        var ctx = Android.App.Application.Context;
        return ctx.PackageManager?.CanRequestPackageInstalls() == true;
#else
        return true;
#endif
    }

    public void OpenInstallUnknownAppsSettings()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
            return;

        var ctx = Android.App.Application.Context;
        var intent = new Intent(Settings.ActionManageUnknownAppSources);
        intent.SetData(Android.Net.Uri.Parse("package:" + ctx.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(intent);
#endif
    }

    public async Task<UpdateInstallResult> DownloadAndInstallAsync(
        string apkUrl,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
#if ANDROID
        if (!CanRequestPackageInstalls())
        {
            OpenInstallUnknownAppsSettings();
            return new UpdateInstallResult(
                StartedInstaller: false,
                NeedsInstallPermission: true,
                ErrorMessage: "فعّل خيار «السماح بتثبيت التطبيقات من هذا المصدر»، ثم اضغط تثبيت مجدداً.");
        }

        try
        {
            string destPath = Path.Combine(FileSystem.CacheDirectory, "ReminderIntervalApp-update.apk");
            if (File.Exists(destPath))
                File.Delete(destPath);

            using var response = await Http.GetAsync(apkUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            long totalBytes = response.Content.Headers.ContentLength ?? -1L;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct))
            await using (var localStream = File.Create(destPath))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, ct)) > 0)
                {
                    await localStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    totalRead += read;
                    if (totalBytes > 0)
                        progress?.Report((double)totalRead / totalBytes);
                }
            }

            progress?.Report(1.0);

            var ctx = Android.App.Application.Context;
            var file = new Java.IO.File(destPath);
            var contentUri = AndroidX.Core.Content.FileProvider.GetUriForFile(
                ctx,
                $"{ctx.PackageName}.fileProvider",
                file);

            var installIntent = new Intent(Intent.ActionView);
            installIntent.SetDataAndType(contentUri, "application/vnd.android.package-archive");
            installIntent.AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
            ctx.StartActivity(installIntent);

            return new UpdateInstallResult(StartedInstaller: true);
        }
        catch (Exception ex)
        {
            return new UpdateInstallResult(
                StartedInstaller: false,
                ErrorMessage: $"تعذر تنزيل التحديث: {ex.Message}");
        }
#else
        return await Task.FromResult(new UpdateInstallResult(false, ErrorMessage: "غير مدعوم على هذه المنصة."));
#endif
    }

    private static string NormalizeVersion(string raw)
    {
        string trimmed = raw.Trim().TrimStart('v', 'V');
        int dashIndex = trimmed.IndexOf('-');
        if (dashIndex > 0)
            trimmed = trimmed[..dashIndex];
        return trimmed;
    }

    private static bool IsNewerVersion(string latest, string current)
    {
        if (Version.TryParse(latest, out var latestVer) && Version.TryParse(NormalizeVersion(current), out var currentVer))
            return latestVer > currentVer;

        return !string.IsNullOrWhiteSpace(latest)
               && !string.Equals(latest, NormalizeVersion(current), StringComparison.OrdinalIgnoreCase);
    }
}
