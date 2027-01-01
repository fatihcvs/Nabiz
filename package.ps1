param(
    [Parameter(Mandatory=$true)][string]$Evidence,
    [string]$Compiler = 'iscc.exe',
    [string]$OutDir = (Join-Path $PSScriptRoot 'dist'),
    [switch]$SignRelease
)
$ErrorActionPreference = 'Stop'
$Evidence = (Resolve-Path -LiteralPath $Evidence).Path
$report = Get-Content -LiteralPath (Join-Path $Evidence 'passed.json') -Encoding utf8 -Raw | ConvertFrom-Json
if ($report.Status -ne 'local-tests-passed' -or $report.Rounds.Count -lt 5 -or
    @($report.Rounds | Where-Object { $_.Checks -ne $report.Checks.Count }).Count) { throw 'Five completed runs required.' }
$inputs = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Force)
$inputs += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Tests') -File)
$actual = @($inputs | ForEach-Object { $_.Name + '=' + (Get-FileHash -LiteralPath $_.FullName).Hash })
if (Compare-Object $report.Source $actual) { throw 'Source changed since verification.' }
$bin = Join-Path $Evidence 'bin'
$exe = Join-Path $bin 'Nabiz-dev.exe'
if ((Get-FileHash -LiteralPath $exe).Hash -ne $report.DevelopmentBuildSHA256) { throw 'Different binary.' }
$tag = 'v' + (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
if ($tag -notmatch '^v\d+\.\d+\.\d+$') {throw 'Invalid version'}
$OutDir = (New-Item -ItemType Directory -Force -Path $OutDir).FullName
& $Compiler /Q "/DInputDir=$bin" "/O$OutDir" (Join-Path $PSScriptRoot 'Nabiz.iss')
if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed.' }
$setup = Join-Path $OutDir 'Nabiz-Setup.exe'
$hash = (Get-FileHash -LiteralPath $setup).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $OutDir 'SHA256SUMS.txt'), "$hash  Nabiz-Setup.exe" + [Environment]::NewLine, [Text.Encoding]::ASCII)
if ($SignRelease) {
    $cp = [System.Security.Cryptography.CspParameters]::new(24)
    $cp.KeyContainerName = 'Nabiz.Release.fatihcvs.v1'
    $cp.Flags = [System.Security.Cryptography.CspProviderFlags]::UseExistingKey
    $key = [System.Security.Cryptography.RSACryptoServiceProvider]::new($cp)
    try {
        if ($key.ToXmlString($false) -cne [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReleaseKey.xml')).Trim()) {throw 'Unexpected public key'}
        $payload = [Text.Encoding]::UTF8.GetBytes("Nabiz" + [char]10 + $tag + [char]10 + $hash)
        $proof = $key.SignData($payload, 'SHA256')
        if (!$key.VerifyData($payload, 'SHA256', $proof)) {throw 'Signature verification failed.'}
        [IO.File]::WriteAllBytes((Join-Path $OutDir 'Nabiz-Setup.sig'),$proof)
    } finally { $key.Dispose() }
}
Write-Output "$tag  $hash  $setup"
