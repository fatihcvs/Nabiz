param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw '64-bit .NET Framework compiler not found.' }
New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$Destination = (Resolve-Path -LiteralPath $Destination).Path
$files = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
$arguments = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/warn:4',
    "/reference:$framework\WPF\PresentationCore.dll",
    "/reference:$framework\WPF\PresentationFramework.dll",
    "/reference:$framework\WPF\WindowsBase.dll",
    "/reference:$framework\System.Xaml.dll",
    "/reference:$framework\System.Runtime.Serialization.dll",
    "/reference:$framework\System.Windows.Forms.dll",
    "/reference:$framework\System.Drawing.dll",
    "/reference:$framework\System.Management.dll",
    "/resource:$PSScriptRoot\Shell.xaml,Shell.xaml",
    "/resource:$PSScriptRoot\Languages.txt,Languages.txt",
    "/resource:$PSScriptRoot\ReleaseKey.xml,ReleaseKey.xml",
    "/win32icon:$PSScriptRoot\Nabiz.ico",
    "/win32manifest:$PSScriptRoot\app.manifest")
if ($Verify) {
    $files += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Tests') -Filter '*.cs' -File | Select-Object -ExpandProperty FullName)
    $arguments += @('/target:exe','/main:Nabiz.Verification',"/out:$Destination\Verify.exe")
} else {
    $arguments += @('/target:winexe',"/out:$Destination\Nabiz-dev.exe")
}
& $compiler @arguments @files
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
