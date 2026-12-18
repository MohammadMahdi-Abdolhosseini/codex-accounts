<p align="center">
  <img src="packaging/app-icon.png" width="88" height="88" alt="Codex Accounts icon">
</p>

# Codex Accounts

Switch Codex accounts on Windows and see what each account has left before you switch. **Codex Accounts** is an independent desktop companion for [codex-auth](https://github.com/Loongphy/codex-auth).

[**Download the Windows app**](https://github.com/MohammadMahdi-Abdolhosseini/codex-accounts/releases/latest/download/CodexAccounts.exe) · [Release notes and all downloads](https://github.com/MohammadMahdi-Abdolhosseini/codex-accounts/releases)

## Get started

1. Download and open **CodexAccounts.exe** on Windows x64. Install the [Microsoft .NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if prompted.
2. Select **+** and finish signing in through Codex. The app installs codex-auth automatically if needed.
3. Pick an account to see its plan expiration, 5-hour and weekly usage, and reset times. Select **Switch account** to activate it.

**Restart Codex** asks the desktop app to close normally. If it stays in the Windows notification area, right-click its tray icon, choose **Quit**, then select **Retry** in Codex Accounts. You can also switch with the restart option off and reopen Codex yourself.

Usage refreshes automatically through codex-auth using your saved sign-ins. Keep your Codex authentication files private.

## Build from source

On Windows x64 with the .NET 10 SDK installed, run:

```powershell
./packaging/Build.ps1
```

The build produces `artifacts/CodexAccounts.exe`.
