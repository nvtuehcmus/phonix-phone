# Dong goi Phonix-Phone-Setup.exe bang trinh bien dich co san trong Windows. Khong can cai Visual Studio hay .NET SDK.
# (Chu thich khong dau vi PowerShell 5.1 doc sai tieng Viet neu file khong co BOM.)
param(
    [string]$Out = (Join-Path $PSScriptRoot 'Phonix-Phone-Setup.exe')
)
$ErrorActionPreference = 'Stop'
$net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$net\csc.exe"
if (-not (Test-Path $csc)) { throw 'Windows nay thieu .NET Framework 4' }
$icon = Join-Path $PSScriptRoot 'icon.ico'

function Invoke-Csc([string]$to, [string[]]$them) {
    $a = @(
        '/nologo', '/utf8output', '/codepage:65001', '/target:winexe', '/platform:anycpu', '/optimize+', '/warn:4', '/warnaserror+', "/out:$to",
        "/win32manifest:$PSScriptRoot\app.manifest",
        "/reference:$net\WPF\PresentationFramework.dll", "/reference:$net\WPF\PresentationCore.dll", "/reference:$net\WPF\WindowsBase.dll",
        "/reference:$net\System.Xaml.dll", "/reference:$net\System.Windows.Forms.dll", "/reference:$net\System.IO.Compression.dll", "/reference:$net\System.IO.Compression.FileSystem.dll"
    ) + $them + @(Get-ChildItem "$PSScriptRoot\src" -Filter *.cs | ForEach-Object FullName)
    & $csc @a
    if ($LASTEXITCODE) { throw 'khong bien dich duoc' }
}

if (-not (Test-Path $icon)) {
    # Lan dau: bien dich mot ban chua co bieu tuong de no tu ve bieu tuong.
    $tam = Join-Path ([IO.Path]::GetTempPath()) "phonix-icon-$PID.exe"
    Invoke-Csc $tam @()
    Start-Process $tam -ArgumentList '--bieu-tuong', "`"$icon`"" -Wait
    Remove-Item $tam -Confirm:$false
    if (-not (Test-Path $icon)) { throw 'khong ve duoc bieu tuong' }
}
Invoke-Csc $Out @("/win32icon:$icon")
'{0}: {1:N0} KB, sha256 {2}' -f (Split-Path $Out -Leaf), ((Get-Item $Out).Length / 1KB), (Get-FileHash $Out -Algorithm SHA256).Hash.ToLower()
