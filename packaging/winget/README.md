# winget manifest

These files describe published WinOrbit releases for the Windows Package Manager, so people can install WinOrbit with:

```powershell
winget install Mahadi-Siraj.WinOrbit
```

**Status (31 December 2026):** the package is in winget. Microsoft merged 2.0.0 on 30 December ([microsoft/winget-pkgs#493810](https://github.com/microsoft/winget-pkgs/pull/493810)), so `winget install` works and installs **2.0.0**. The update to 3.2.0 was sent on 31 December ([microsoft/winget-pkgs#523392](https://github.com/microsoft/winget-pkgs/pull/523392)) and waits for Microsoft. The `1.3.1` folder was never submitted; it is kept for reference.

## Check them locally

```powershell
winget validate --manifest packaging\winget\3.2.0
winget install --manifest packaging\winget\3.2.0     # needs: winget settings --enable LocalManifestFiles (admin, once)
```

## For each new release

Microsoft's `wingetcreate` (installed on the owner's PC) does the whole update and opens the pull request:

```powershell
wingetcreate update Mahadi-Siraj.WinOrbit --version <x.y.z> --urls https://github.com/Mahadi-Siraj/WinOrbit/releases/download/v<x.y.z>/WinOrbit-Setup-<x.y.z>.exe
```

By hand instead: copy the folder to the new version number and change `PackageVersion`, `InstallerUrl`, `InstallerSha256`, `ReleaseDate`, `ReleaseNotesUrl`, then open a pull request to `manifests/m/Mahadi-Siraj/WinOrbit/<version>/`.

* `InstallerSha256` must be the hash of the installer **GitHub Actions published** (from that release's `SHA256SUMS.txt`), not of a local build — local builds differ byte for byte.
* `ProductCode` is Inno Setup's `{AppId}_is1` and never changes.

Notes: the installer is per-user (`Scope: user`, no admin) and needs the .NET 10 Desktop Runtime (`Microsoft.DotNet.DesktopRuntime.10`), declared as a dependency so winget installs it first. Builds are not code-signed.
