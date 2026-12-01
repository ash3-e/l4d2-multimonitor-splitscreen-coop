<#
.SYNOPSIS
  Builds "L4D2 Co-Op Mod.exe" from src\*.cs with the C# compiler that ships with Windows.

.DESCRIPTION
  No SDK or Visual Studio is needed: csc.exe from .NET Framework 4 (C# 5) is part of Windows.
  The exe is written next to this script. By default a copy is also placed on the Desktop, with a
  small "<exe>.home" file that tells the Desktop copy where this folder is (it reads splitscreen.ini,
  cfg\ and steam-input\ from here). On the first build splitscreen.ini is created from
  splitscreen.example.ini.

.PARAMETER NoDesktopCopy
  Build only; don't copy to the Desktop.

.PARAMETER IconPath
  .ico file to embed. Default: left4dead2.ico from your L4D2 install, if it can be found in any of
  your Steam libraries.
#>
param(
    [switch]$NoDesktopCopy,
    [string]$IconPath
)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$name = 'L4D2 Co-Op Mod.exe'
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
$out  = Join-Path $base $name

# The game's icon is used only if it's found on this PC; it is not part of this repository.
if (-not $IconPath) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $libs = @($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            $libs += Select-String -Path $vdf -Pattern '"path"\s+"([^"]+)"' |
                ForEach-Object { $_.Matches[0].Groups[1].Value -replace '\\\\', '\' }
        }
        foreach ($l in $libs) {
            $c = Join-Path $l 'steamapps\common\Left 4 Dead 2\left4dead2.ico'
            if (Test-Path $c) { $IconPath = $c; break }
        }
    }
}

$cargs = @('/nologo', '/target:winexe', '/optimize+', "/out:$out",
           '/r:System.Windows.Forms.dll', '/r:System.Core.dll', '/r:System.Drawing.dll')
if ($IconPath -and (Test-Path $IconPath)) { $cargs += "/win32icon:$IconPath" }
$cargs += Get-ChildItem (Join-Path $base 'src') -Filter *.cs | ForEach-Object FullName
& $csc @cargs
if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }

$ini = Join-Path $base 'splitscreen.ini'
if (-not (Test-Path $ini)) {
    Copy-Item (Join-Path $base 'splitscreen.example.ini') $ini
    Write-Host "Created splitscreen.ini from splitscreen.example.ini"
}

if (-not $NoDesktopCopy) {
    $desk = [Environment]::GetFolderPath('Desktop')
    $dest = Join-Path $desk $name
    try { Copy-Item $out $dest -Force }
    catch {
        # The Desktop copy is running: Windows lets a running exe be renamed, not overwritten.
        Move-Item $dest "$dest.old" -Force
        Copy-Item $out $dest -Force
        Write-Host "The old Desktop copy was running; it is renamed '$name.old' (delete it after it exits)."
    }
    Set-Content -LiteralPath "$dest.home" -Value $base -Encoding UTF8
    Write-Host "Built $out and copied to $desk"
} else {
    Write-Host "Built $out"
}
