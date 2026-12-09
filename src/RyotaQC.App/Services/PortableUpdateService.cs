using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using RyotaQC.App.Models;

namespace RyotaQC.App.Services;

internal static class PortableUpdateService
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(30) };

    public static async Task PrepareAndStartAsync(AppUpdateInfo update, IProgress<int> progress)
    {
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        if (!WorkspacePathService.IsPortable || !app.Name.Equals("App", StringComparison.OrdinalIgnoreCase) || app.Parent is null)
            throw new InvalidOperationException("Lokasi aplikasi portable tidak valid.");

        var manifest = await Client.GetStringAsync(update.ChecksumsUrl);
        var expected = AppUpdateService.FindChecksumForAsset(manifest, update.DownloadFileName);
        if (expected.Length != 64 || !expected.All(Uri.IsHexDigit))
            throw new InvalidDataException("SHA-256 untuk ZIP portable tidak tersedia di rilis.");

        var id = Guid.NewGuid().ToString("N");
        var work = Directory.CreateDirectory(Path.Combine(app.Parent.FullName, ".ryotaqc-update-" + id));
        try
        {
            var zip = Path.Combine(work.FullName, "package.zip");
            await DownloadAsync(update, zip, expected, progress);
            await Task.Run(() => ExtractAndCheck(zip, work.FullName, update.Version));
            File.Delete(zip);

            var ps = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath()
            };
            foreach (var arg in new[] { "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File",
                       Path.Combine(app.FullName, "PortableMaintenance.ps1"), "-Action", "Update",
                       "-JobId", id, "-ParentId", Environment.ProcessId.ToString() })
                ps.ArgumentList.Add(arg);
            using var helper = Process.Start(ps) ?? throw new IOException("Updater portable gagal dijalankan.");
        }
        catch
        {
            work.Delete(true);
            throw;
        }
    }

    private static async Task DownloadAsync(AppUpdateInfo update, string zip, string expected, IProgress<int> progress)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        using var response = await Client.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var output = new FileStream(zip, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long total = 0;
        int previous = -1, read;
        while ((read = await input.ReadAsync(buffer, timeout.Token)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            hash.AppendData(buffer, 0, read);
            total += read;
            var percent = update.DownloadSizeBytes > 0 ? (int)Math.Min(99, total * 100 / update.DownloadSizeBytes) : 0;
            if (percent != previous) { progress.Report(percent); previous = percent; }
        }
        if ((update.DownloadSizeBytes > 0 && total != update.DownloadSizeBytes) ||
            !Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Verifikasi ZIP portable gagal. Periksa koneksi lalu coba lagi.");
        progress.Report(100);
    }

    private static void ExtractAndCheck(string zip, string directory, Version version)
    {
        using var archive = ZipFile.OpenRead(zip);
        archive.ExtractToDirectory(directory);
        var app = Path.Combine(directory, "App");
        var marker = File.ReadAllText(Path.Combine(app, "RyotaQC.portable")).Trim();
        var binary = FileVersionInfo.GetVersionInfo(Path.Combine(app, "RyotaQC.App.exe"));
        if (!Version.TryParse(marker, out var packagedVersion) || packagedVersion.ToString(3) != version.ToString(3) ||
            new Version(binary.FileMajorPart, binary.FileMinorPart, binary.FileBuildPart).ToString() != version.ToString(3) ||
            !File.Exists(Path.Combine(app, "PortableMaintenance.ps1")) ||
            !File.Exists(Path.Combine(directory, "RyotaQC.exe")) || !File.Exists(Path.Combine(directory, "Uninstall RyotaQC.exe")))
            throw new InvalidDataException("Versi atau isi paket portable tidak sesuai dengan rilis.");
    }
}
