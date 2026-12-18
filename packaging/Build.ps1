param([string]$LauncherName = "CodexAccounts.exe")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet publish ../src/CodexAccountSwitcher.csproj -c Release -p:PublishSingleFile=false --self-contained false -o ../artifacts/app
    if ($LASTEXITCODE) { throw 'Application build failed.' }
    Compress-Archive -LiteralPath ../artifacts/app -DestinationPath ../artifacts/payload.zip -Force
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /r:System.IO.Compression.FileSystem.dll /win32icon:switcher.ico /resource:../artifacts/payload.zip,RuntimePayload "/out:../artifacts/$LauncherName" Launcher.cs
    if ($LASTEXITCODE) { throw 'Launcher build failed.' }
} finally { Pop-Location }