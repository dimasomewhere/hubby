# Builds the installer for Windows x64. .NET is inside, so nothing else has to be installed.
# .\installer\build.ps1 -Out <folder> [-Try] [-Inno <path to ISCC.exe>] [-Dotnet <path to dotnet.exe>]
# Without -Inno and -Dotnet both are looked for in the usual places.
param([Parameter(Mandatory)][string]$Out, [switch]$Try,
      [string]$Inno, [string]$Dotnet)
$ErrorActionPreference = 'Stop'
function First($paths) { $paths | Where-Object { $_ -and (Test-Path $_ -PathType Leaf) } | Select-Object -First 1 }
if (-not $Dotnet) { $Dotnet = First @("$env:USERPROFILE\.dotnet\dotnet.exe", (Get-Command dotnet.exe -ErrorAction SilentlyContinue).Source, "$env:ProgramFiles\dotnet\dotnet.exe") }
if (-not $Dotnet) { throw 'The .NET SDK 10 is not found: install it or pass -Dotnet <path to dotnet.exe>' }
if (-not $Inno) {
    # the folder that Inno Setup itself wrote down when it was installed, then the usual ones
    $noted = foreach ($hive in 'HKCU:\Software', 'HKLM:\Software', 'HKLM:\Software\WOW6432Node') {
        (Get-ItemProperty "$hive\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 7_is1" -ErrorAction SilentlyContinue).InstallLocation
    }
    $folders = @($noted) + "$env:ProgramFiles\Inno Setup 7", "${env:ProgramFiles(x86)}\Inno Setup 7", "$env:LOCALAPPDATA\Programs\Inno Setup 7"
    $Inno = First (@((Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source) + @($folders | Where-Object { $_ } | ForEach-Object { Join-Path $_ 'ISCC.exe' }))
}
if (-not $Inno) { throw 'Inno Setup 7 is not found: install it or pass -Inno <path to ISCC.exe>' }
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\EdgeMixer.csproj")).Project.PropertyGroup.Version
$work = Join-Path ([IO.Path]::GetTempPath()) ("hubby-setup-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory "$work\src" | Out-Null
Copy-Item "$root\*.cs", "$root\EdgeMixer.csproj", "$root\app.manifest", "$root\app.ico", "$root\fonts" "$work\src" -Recurse
& $Dotnet publish "$work\src\EdgeMixer.csproj" -c Release -r win-x64 --self-contained true -p:DebugType=none -p:SatelliteResourceLanguages=en -o "$work\out" --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
# the licences of what goes along: .NET, its desktop part and NAudio ask for it, Geist brings its own (fonts\OFL.txt)
$runtime = (Get-Content "$work\out\EdgeMixer.runtimeconfig.json" -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks
$packs = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
function Pack($name) { "$packs\$($name.ToLower()).runtime.win-x64\$(($runtime | Where-Object name -eq $name).version)" }
New-Item -ItemType Directory "$work\out\licenses" | Out-Null
Copy-Item "$(Pack 'Microsoft.NETCore.App')\LICENSE.TXT" "$work\out\licenses\NET-LICENSE.txt"
Copy-Item "$(Pack 'Microsoft.NETCore.App')\THIRD-PARTY-NOTICES.TXT" "$work\out\licenses\NET-THIRD-PARTY-NOTICES.txt"
Copy-Item "$(Pack 'Microsoft.WindowsDesktop.App')\LICENSE" "$work\out\licenses\NET-Desktop-LICENSE.txt"
Copy-Item "$PSScriptRoot\NAudio-LICENSE.txt", "$PSScriptRoot\Windows-SDK-NOTICE.txt", "$PSScriptRoot\BatteryTray-NOTICE.txt" "$work\out\licenses"
# the licence of Hubby itself, beside the program, and its additional permission for the libraries of Microsoft
Copy-Item "$root\LICENSE" "$work\out\LICENSE.txt"
Copy-Item "$root\THIRD-PARTY-NOTICES.md" "$work\out\licenses"
$extra = @(); if ($Try) { $extra = @('/DTRY') }
& $Inno /Qp "/DSource=$work\out" "/DVersion=$version" @extra "/O$Out" "$PSScriptRoot\hubby.iss"
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }
