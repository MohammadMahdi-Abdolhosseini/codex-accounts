# Codex Accounts

An independent Windows GUI for [codex-auth](https://github.com/Loongphy/codex-auth). Switch between saved accounts, see plan and usage details, and optionally restart Codex Desktop after switching.

Download CodexAccounts.exe from Releases. It requires the [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0). The app installs codex-auth automatically if missing. Add accounts through the official Codex sign-in flow using your installed Codex app or CLI.

The app reads saved accounts through codex-auth. It automatically requests live usage from OpenAI using the saved sign-ins. Keep your Codex authentication files private.

## Build from source

On Windows x64, install the .NET 10 SDK and run:

```powershell
./packaging/Build.ps1
```

The Windows launcher is written to artifacts/CodexAccounts.exe.
