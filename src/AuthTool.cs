using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

sealed class AuthTool
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };
    static readonly string Bin = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin");
    static readonly string InstalledPath = Path.Combine(Bin, "codex-auth.exe");

    internal string? Find() => File.Exists(InstalledPath) ? InstalledPath : FindOnPath("codex-auth.exe");
    internal async Task<string> Version() => Find() is { } exe ? await ReadVersion(exe) : "";
    static async Task<string> ReadVersion(string exe)
    {
        var result = await Run(exe, ["--version"]);
        var match = Regex.Match(result.Output.Trim(), @"^codex-auth (\d+\.\d+\.\d+)(?:\s|$)");
        if (result.Exit != 0 || !match.Success) throw new InvalidOperationException("Could not read the codex-auth version.");
        return match.Groups[1].Value;
    }

    internal async Task<Account[]> List(bool live)
    {
        using var doc = await JsonCommand(["list", live ? "--api" : "--skip-api", "--json"]);
        return doc.RootElement.Field("accounts").EnumerateArray().Select(Account.Read).ToArray();
    }

    internal async Task<Account> Switch(Account selected)
    {
        var current = (await List(false)).SingleOrDefault(account => account.Key == selected.Key)
            ?? throw new InvalidOperationException("This account is no longer stored. Refresh the list.");
        if (current.Active) return current;
        using var doc = await JsonCommand(["switch", current.Number.ToString(), "--json"]);
        return Account.Read(doc.RootElement.Field("switched_to"));
    }

    internal async Task Login()
    {
        var exe = Require();
        string? codex = FindOnPath("codex.exe");
        if (codex == null || codex.StartsWith(@"C:\Program Files\WindowsApps\", StringComparison.OrdinalIgnoreCase))
        {
            string? companion = await FindDesktopCli();
            codex = companion ?? codex;
        }
        if (codex == null) throw new InvalidOperationException(
            "Install the Codex Desktop app or official Codex CLI, then try Add account again.");
        var start = StartInfo(exe, ["login"]);
        start.Environment["Path"] = Path.GetDirectoryName(codex) + Path.PathSeparator + start.Environment["Path"];
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start sign-in.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Sign-in did not finish. Check the sign-in window or try again.");
    }

    static async Task<string?> FindDesktopCli()
    {
        string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(powershell)) return null;
        var result = await Run(powershell, ["-NoProfile", "-NonInteractive", "-Command",
            "Get-AppxPackage -Name OpenAI.Codex | Sort-Object Version -Descending | Select-Object -ExpandProperty InstallLocation"]);
        return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(root => Path.Combine(root, "app", "resources", "codex.exe"))
            .FirstOrDefault(File.Exists);
    }

    internal sealed record Release(string Package, string Version, string Integrity)
    {
        internal Uri Archive => new($"https://registry.npmjs.org/@loongphy/{Package}/-/{Package}-{Version}.tgz");
    }

    internal async Task<Release> Latest()
    {
        string arch = RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => throw new PlatformNotSupportedException("The switcher supports x64 and ARM64 Windows.")
        };
        string package = "codex-auth-win32-" + arch;
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(
            $"https://registry.npmjs.org/@loongphy%2F{package}/latest"));
        var root = doc.RootElement;
        string version = root.Field("version").Text();
        string integrity = root.Field("dist").Field("integrity").Text();
        if (root.Field("name").Text() != "@loongphy/" + package ||
            !Regex.IsMatch(version, @"\A\d+\.\d+\.\d+\z") || !integrity.StartsWith("sha512-"))
            throw new InvalidOperationException("The registry did not provide a verified release manifest.");
        return new(package, version, integrity);
    }

    internal async Task Install(Release release)
    {
        byte[] archive = await Http.GetByteArrayAsync(release.Archive);
        string integrity = "sha512-" + Convert.ToBase64String(SHA512.HashData(archive));
        if (integrity != release.Integrity) throw new InvalidOperationException("The download checksum did not match.");

        Directory.CreateDirectory(Bin);
        string staged = Path.Combine(Bin, "codex-auth-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            using var compressed = new GZipStream(new MemoryStream(archive), CompressionMode.Decompress);
            using var tar = new TarReader(compressed);
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.Name != "package/bin/codex-auth.exe" ||
                    entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) ||
                    entry.DataStream is not { } binary) continue;
                using var output = File.Open(staged, FileMode.CreateNew);
                await binary.CopyToAsync(output);
                break;
            }
            if (!File.Exists(staged) || await ReadVersion(staged) != release.Version)
                throw new InvalidOperationException("The downloaded executable failed its version check.");
            File.Move(staged, InstalledPath, overwrite: true);
        }
        finally
        {
            File.Delete(staged);
        }
    }

    async Task<JsonDocument> JsonCommand(string[] args)
    {
        var result = await Run(Require(), args);
        JsonDocument doc;
        try { doc = JsonDocument.Parse(result.Output); }
        catch (JsonException) { throw new InvalidOperationException("codex-auth did not return JSON. Check for an update."); }
        var root = doc.RootElement;
        if (root.Field("schema_version").Text() != "1" || result.Exit != 0)
        {
            string code = root.Field("error").Field("code").Text();
            doc.Dispose();
            throw new InvalidOperationException(code.Length > 0 ? $"codex-auth reported {code}."
                : "This codex-auth response is incompatible with the switcher.");
        }
        return doc;
    }

    string Require() => Find() ?? throw new InvalidOperationException("Use Install codex-auth to get started.");

    static string? FindOnPath(string name) =>
        (Environment.GetEnvironmentVariable("Path") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => directory.Trim().Trim('"'))
            .Where(Path.IsPathFullyQualified)
            .Select(directory => Path.Combine(directory, name))
            .FirstOrDefault(File.Exists);

    static ProcessStartInfo StartInfo(string exe, string[] args)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    static async Task<(int Exit, string Output)> Run(string exe, string[] args)
    {
        var start = StartInfo(exe, args);
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = System.Text.Encoding.UTF8;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + Path.GetFileName(exe));
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            throw new TimeoutException("The command did not finish within 45 seconds.");
        }
        await stderr;
        return (process.ExitCode, await stdout);
    }
}
