# Builds the Microsoft Store package (MSIX) into .\artifacts\msix:
#   WinOrbit_<ver>_x64.msix         the package (unsigned: the Store signs it after certification)
#   WinOrbit_<ver>.msixupload       what you upload in Partner Center
#   WinOrbit_<ver>_x64.test.msix    only with -Sign: signed with a throwaway certificate, for testing on this PC
#
# The app is published self-contained (the Store has no .NET 10 runtime package), with the same exe as the installer.
# Identity values come from packaging\msix\StoreIdentity.json; the manifest template is packaging\msix\AppxManifest.xml.
# Needs MakeAppx and MakePri from the Windows SDK. Without the SDK, run once with -GetTools: it asks dotnet to download
# Microsoft's "Microsoft.Windows.SDK.BuildTools" package (about 21 MB, Microsoft-signed) into the NuGet cache.
# The app itself still uses no NuGet packages. Steps for Partner Center: docs\STORE.md.
param(
  [string]$Version = "",
  # x64 runs on ARM64 Windows 11 through emulation. arm64 adds a native ARM64 package and makes a bundle (untested on ARM hardware).
  [ValidateSet("x64", "arm64")] [string[]]$Arch = @("x64"),
  # Leave Windows' registry virtualization on and drop the unvirtualizedResources capability. Use this if the Store won't
  # approve that capability: WinOrbit then opens Windows Settings for dark mode, accent colour, taskbar options and night light.
  [switch]$Virtualized,
  # Also write a copy signed with a new throwaway self-signed certificate (removed from the certificate store straight
  # after signing; its public part is saved as WinOrbit-test.cer). Nothing is trusted or installed by this script.
  [switch]$Sign,
  [switch]$GetTools,
  [switch]$SkipTests,
  # Stop after the package folder (artifacts\msix\layout-x64), e.g. to register it with Add-AppxPackage -Register in Developer Mode.
  [switch]$LayoutOnly
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$env:DOTNET_NOLOGO = "1"; $env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$buildToolsVersion = "10.0.28000.2957"

# ---------------------------------------------------------------- tools
function Find-SdkTool([string]$name) {
  $sdk = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
  $nuget = Join-Path ($env:NUGET_PACKAGES ?? (Join-Path $HOME ".nuget\packages")) "microsoft.windows.sdk.buildtools"
  $hits = @()
  foreach ($base in $sdk, $nuget) {
    if (Test-Path $base) { $hits += Get-ChildItem $base -Recurse -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.DirectoryName -match '\\x64$' } }
  }
  # Newest SDK version first (the folder above x64 is named after it).
  $hits | Sort-Object { if ($_.FullName -match '\\(10\.0\.\d+\.\d+)\\x64\\') { [version]$Matches[1] } else { [version]"0.0" } } -Descending |
    Select-Object -First 1 -ExpandProperty FullName
}

if ($GetTools) {
  # PackageDownload puts the package in the NuGet cache without referencing it; dotnet checks its signature on the way.
  $tmp = Join-Path ([System.IO.Path]::GetTempPath()) "winorbit-sdk-tools"
  New-Item -ItemType Directory -Force $tmp | Out-Null
  Set-Content (Join-Path $tmp "tools.csproj") @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageDownload Include="Microsoft.Windows.SDK.BuildTools" Version="[$buildToolsVersion]" /></ItemGroup>
</Project>
"@
  dotnet restore (Join-Path $tmp "tools.csproj") --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw "Couldn't download Microsoft.Windows.SDK.BuildTools" }
  Remove-Item $tmp -Recurse -Force
}

$makeappx = Find-SdkTool "makeappx.exe"
$makepri = Find-SdkTool "makepri.exe"
$signtool = Find-SdkTool "signtool.exe"
if (-not $makeappx -or -not $makepri) {
  throw "MakeAppx/MakePri not found. Install the Windows SDK, or run: .\tools\build-msix.ps1 -GetTools"
}
foreach ($tool in $makeappx, $makepri) {
  $sig = Get-AuthenticodeSignature $tool
  if ($sig.Status -ne "Valid" -or $sig.SignerCertificate.Subject -notmatch "O=Microsoft Corporation") { throw "$tool isn't signed by Microsoft; not using it." }
}
"MakeAppx: $makeappx"

# ---------------------------------------------------------------- identity and version
if (-not $Version) { $Version = (Get-Content (Join-Path $root "VERSION") -Raw).Trim() }
$v = [version]$Version
if ($v.Revision -gt 0) { throw "The Store needs the fourth part of the version to be 0 (got $Version)." }
$msixVersion = "{0}.{1}.{2}.0" -f $v.Major, [Math]::Max(0, $v.Minor), [Math]::Max(0, $v.Build)
$id = Get-Content (Join-Path $root "packaging\msix\StoreIdentity.json") -Raw | ConvertFrom-Json
$placeholder = $id.IdentityName -like "Placeholder*" -or $id.Publisher -like "CN=00000000-*"
if ($placeholder) { Write-Warning "StoreIdentity.json still has placeholder values: fine for testing, but Partner Center will refuse this package. See docs\STORE.md." }

if (-not $SkipTests) {
  dotnet test tests\WinOrbit.Tests\WinOrbit.Tests.csproj -c Release --nologo -v q
  if ($LASTEXITCODE -ne 0) { throw "Tests failed" }
}

$out = Join-Path $root "artifacts\msix"
New-Item -ItemType Directory -Force $out | Out-Null
$template = Get-Content (Join-Path $root "packaging\msix\AppxManifest.xml") -Raw
if ($Virtualized) { $template = [regex]::Replace($template, '(?s)[ \t]*<!-- unvirtualized -->.*?<!-- /unvirtualized -->\r?\n', '') }
$packages = @()

foreach ($a in $Arch) {
  # ------------------------------------------------------------ publish
  $layout = Join-Path $out "layout-$a"
  Remove-Item $layout -Recurse -Force -ErrorAction SilentlyContinue
  dotnet publish src\WinOrbit\WinOrbit.csproj -c Release -r "win-$a" --self-contained true --nologo -v q `
    "-p:Version=$Version" -p:DebugType=none -p:PublishReadyToRun=true -o $layout
  if ($LASTEXITCODE -ne 0) { throw "Publish ($a) failed" }

  # ------------------------------------------------------------ manifest, logos, resources.pri
  $manifest = $template.Replace("{{IdentityName}}", $id.IdentityName).Replace("{{Publisher}}", [System.Security.SecurityElement]::Escape($id.Publisher)).
    Replace("{{PublisherDisplayName}}", [System.Security.SecurityElement]::Escape($id.PublisherDisplayName)).Replace("{{Version}}", $msixVersion).Replace("{{Architecture}}", $a)
  if ($manifest -match "\{\{") { throw "A {{value}} in AppxManifest.xml wasn't filled in." }
  [System.IO.File]::WriteAllText((Join-Path $layout "AppxManifest.xml"), $manifest, [System.Text.UTF8Encoding]::new($false))
  Copy-Item (Join-Path $root "packaging\msix\Assets") (Join-Path $layout "Assets") -Recurse

  # MakePri indexes only the logos and the manifest, in a folder of their own (the app's own files aren't resources).
  $pri = Join-Path $out "pri-$a"
  Remove-Item $pri -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $pri | Out-Null
  Copy-Item (Join-Path $layout "Assets") (Join-Path $pri "Assets") -Recurse
  Copy-Item (Join-Path $layout "AppxManifest.xml") $pri
  $config = Join-Path $out "priconfig.xml"
  & $makepri createconfig /cf $config /dq en-US /pv 10.0.0 /o | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "makepri createconfig failed" }
  [xml]$cx = Get-Content $config
  if ($cx.resources.packaging) { [void]$cx.resources.RemoveChild($cx.resources.packaging) }   # one package, no resource packs
  $cx.Save($config)
  & $makepri new /pr $pri /cf $config /mn (Join-Path $pri "AppxManifest.xml") /of (Join-Path $layout "resources.pri") /o | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "makepri failed" }
  Remove-Item $pri, $config -Recurse -Force

  if ($LayoutOnly) { "Package folder: $layout"; continue }

  # ------------------------------------------------------------ pack (MakeAppx also checks the manifest against the schemas)
  $msix = Join-Path $out "WinOrbit_$($msixVersion)_$a.msix"
  $packLog = & $makeappx pack /d $layout /p $msix /o 2>&1   # it lists every file; shown only if it fails
  if ($LASTEXITCODE -ne 0) { $packLog; throw "makeappx pack failed" }
  $packages += $msix
}
if ($LayoutOnly) { return }

# ---------------------------------------------------------------- upload file
$upload = Join-Path $out "WinOrbit_$msixVersion.msixupload"
Remove-Item $upload -ErrorAction SilentlyContinue
if ($packages.Count -gt 1) {
  $bundleDir = Join-Path $out "bundle"
  Remove-Item $bundleDir -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory $bundleDir | Out-Null
  Copy-Item $packages $bundleDir
  $bundle = Join-Path $out "WinOrbit_$msixVersion.msixbundle"
  & $makeappx bundle /d $bundleDir /p $bundle /bv $msixVersion /o
  if ($LASTEXITCODE -ne 0) { throw "makeappx bundle failed" }
  Remove-Item $bundleDir -Recurse -Force
  Compress-Archive -Path $bundle -DestinationPath ($upload -replace '\.msixupload$', '.zip') -Force
} else {
  Compress-Archive -Path $packages[0] -DestinationPath ($upload -replace '\.msixupload$', '.zip') -Force
}
Move-Item ($upload -replace '\.msixupload$', '.zip') $upload -Force

# ---------------------------------------------------------------- optional test signature
if ($Sign) {
  if (-not $signtool) { throw "SignTool not found (Windows SDK, or -GetTools)." }
  $cert = New-SelfSignedCertificate -Type Custom -Subject $id.Publisher -KeyUsage DigitalSignature -FriendlyName "WinOrbit MSIX test (throwaway)" `
    -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddDays(30) -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}")
  try {
    foreach ($p in $packages) {
      $test = $p -replace '\.msix$', '.test.msix'
      Copy-Item $p $test -Force
      & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint /s My $test
      if ($LASTEXITCODE -ne 0) { throw "signtool failed" }
    }
    Export-Certificate -Cert $cert -FilePath (Join-Path $out "WinOrbit-test.cer") | Out-Null
  }
  finally { Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -DeleteKey -ErrorAction SilentlyContinue }
  "Signed test copies with a throwaway certificate (not trusted anywhere). Installing them needs WinOrbit-test.cer in Trusted People: see docs\STORE.md."
}

Get-ChildItem $out -File | Where-Object { $_.Extension -in ".msix", ".msixbundle", ".msixupload" } |
  ForEach-Object { "{0,-40} {1,8:N1} MB  SHA256 {2}" -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName).Hash }
if ($placeholder) { Write-Warning "Built with placeholder identity values: for local testing only." }
