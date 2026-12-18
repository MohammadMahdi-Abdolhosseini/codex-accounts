using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

static class Launcher
{
    [STAThread]
    static void Main()
    {
        try
        {
            string dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
            string desktop = Path.Combine(Path.GetDirectoryName(dotnet), "shared", "Microsoft.WindowsDesktop.App");
            if (!File.Exists(dotnet) || !Directory.Exists(desktop) || Directory.GetDirectories(desktop, "10.0.*").Length == 0)
            {
                if (MessageBox.Show("Install the Microsoft .NET 10 Desktop Runtime (x64), then reopen the switcher. Open the download page?",
                    "Desktop Runtime required", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/download/dotnet/10.0") { UseShellExecute = true });
                return;
            }

            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("RuntimePayload"))
            using (var hash = SHA256.Create())
            {
                string key = BitConverter.ToString(hash.ComputeHash(payload)).Replace("-", "").Substring(0, 24);
                string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CodexAccountSwitcher", "runtime");
                string target = Path.Combine(baseDir, key);
                using (var gate = new Mutex(false, "Local\\CodexAccountSwitcher-" + key))
                {
                    bool entered;
                    try { entered = gate.WaitOne(TimeSpan.FromMinutes(2)); }
                    catch (AbandonedMutexException) { entered = true; }
                    if (!entered) throw new TimeoutException("Another copy is still preparing the switcher.");
                    try
                    {
                        if (!Directory.Exists(target))
                        {
                            Directory.CreateDirectory(baseDir);
                            string staging = Path.Combine(baseDir, Guid.NewGuid().ToString("N"));
                            Directory.CreateDirectory(staging);
                            try
                            {
                                payload.Position = 0;
                                string archive = Path.Combine(staging, "runtime.zip");
                                using (var file = File.Create(archive)) payload.CopyTo(file);
                                ZipFile.ExtractToDirectory(archive, staging);
                                File.Delete(archive);
                                Directory.Move(staging, target);
                            }
                            finally
                            {
                                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                            }
                        }
                    }
                    finally { gate.ReleaseMutex(); }
                }

                var launch = new ProcessStartInfo(dotnet)
                {
                    Arguments = "exec \"app\\CodexAccountSwitcher.dll\"",
                    WorkingDirectory = target,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                launch.EnvironmentVariables["CODEX_SWITCHER_LAUNCHER"] = Assembly.GetExecutingAssembly().Location;
                using (var child = Process.Start(launch))
                {
                    child.WaitForExit();
                    if (child.ExitCode != 0)
                        throw new InvalidOperationException("The switcher exited with code " + child.ExitCode + ".");
                }
            }
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Codex Account Switcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
