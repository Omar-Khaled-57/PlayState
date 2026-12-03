# Deployment

## Build

```bash
dotnet build PlayState.slnx -c Release --no-restore
```

## Artifact

A framework-dependent Windows executable is produced at:

```text
src/PlayState.App/bin/Release/net10.0-windows/PlayState.App.exe
```

It is RID-agnostic (MSIL) and requires the .NET 10 WindowsDesktop runtime on the target machine. No architecture-specific runtime identifier is configured.

## Build the installer

The x64 installer is self-contained and installs per-user, so it does not require a separate .NET runtime or administrator access. It is built with Inno Setup 6:

```powershell
dotnet publish src\PlayState.App\PlayState.App.csproj -c Release -r win-x64 --self-contained true -o artifacts\publish\win-x64
ISCC.exe /DAppVersion=0.1.1 installer\PlayState.iss
```

The installer is written to `artifacts\installer`. It adds Start menu shortcuts, offers an optional desktop shortcut, and leaves `%APPDATA%\PlayState\` user data untouched when uninstalled.

## Packaging state

- The [v0.1.0 release](https://github.com/Omar-Khaled-57/PlayState/releases/tag/v0.1.0) provides a framework-dependent Windows ZIP.
- The [v0.1.1 release](https://github.com/Omar-Khaled-57/PlayState/releases/tag/v0.1.1) adds a self-contained x64 installer.
- The installer is unsigned; Windows SmartScreen may show a warning. No MSIX or auto-update pipeline is configured.
- No CI/CD workflow exists in the repository.
- The multi-resolution icon is generated from source by `tools/build-icon.ps1` and wired through `ApplicationIcon` and `MainWindow.Icon`.

## Distribution notes

The installer is per-user and does not bundle developer workspace or account data. Do not ship `account.json` or `workspace.json` from a developer machine; those files live under `%APPDATA%\PlayState\`. Uninstalling PlayState leaves that user data in place. `account.json` may not exist yet because the sign-in gate is deferred, but it holds a password hash when present.
