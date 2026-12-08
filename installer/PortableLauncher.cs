using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("RyotaQC")]
[assembly: AssemblyProduct("RyotaQC Portable")]

internal static class PortableLauncher
{
    [STAThread]
    private static int Main()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        string lockName;
        using (SHA256 sha = SHA256.Create())
            lockName = @"Local\RyotaQC-USB-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()))).Replace("-", "");
        using (Mutex maintenance = new Mutex(false, lockName))
        {
            try
            {
                try
                {
                    if (!maintenance.WaitOne(0))
                    {
                        MessageBox.Show("Pemeliharaan RyotaQC sedang berlangsung. Tunggu hingga selesai.", "RyotaQC");
                        return 1;
                    }
                }
                catch (AbandonedMutexException) { }
                try { return Start(root + Path.DirectorySeparatorChar); }
                finally { maintenance.ReleaseMutex(); }
            }
            catch (IOException error) { MessageBox.Show(error.Message, "RyotaQC"); return 1; }
            catch (UnauthorizedAccessException error) { MessageBox.Show(error.Message, "RyotaQC"); return 1; }
        }
    }

    private static int Start(string root)
    {
        string appDirectory = Path.Combine(root, "App");
        string previous = Path.Combine(root, ".ryotaqc-previous-app");
        if (!Directory.Exists(appDirectory) && File.Exists(Path.Combine(previous, "RyotaQC.portable")) &&
            File.Exists(Path.Combine(previous, "RyotaQC.App.exe")) && (File.GetAttributes(previous) & FileAttributes.ReparsePoint) == 0)
            Directory.Move(previous, appDirectory);
#if UNINSTALL
        string executable = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        string script = Path.Combine(appDirectory, "PortableMaintenance.ps1");
        if (!File.Exists(script)) { MessageBox.Show("File pemeliharaan portable tidak ditemukan.", "RyotaQC"); return 1; }
#else
        string executable = Path.Combine(appDirectory, "RyotaQC.App.exe");
#endif
        if (!File.Exists(executable))
        {
            MessageBox.Show("Ekstrak seluruh paket portable. Folder App harus berada di sebelah RyotaQC.exe.",
                "RyotaQC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }

        try
        {
            using (Process process = Process.Start(new ProcessStartInfo(executable)
            {
#if UNINSTALL
                Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -File \"" + script + "\" -Action Uninstall -ParentId " + Process.GetCurrentProcess().Id,
                WorkingDirectory = Path.GetTempPath(),
                CreateNoWindow = true,
#else
                WorkingDirectory = appDirectory,
#endif
                UseShellExecute = false
            }))
            {
                return 0;
            }
        }
        catch (Win32Exception error)
        {
            MessageBox.Show("RyotaQC gagal dibuka. " + error.Message,
                "RyotaQC", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
