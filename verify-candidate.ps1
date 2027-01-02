param(
    [ValidateRange(5, 30)][int]$Runs = 5,
    [string]$Results = (Join-Path $PSScriptRoot 'checks')
)
$ErrorActionPreference = 'Stop'

function Get-NabizInputs {
    $source = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Force)
    $source += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Tests') -File)
    foreach ($file in ($source | Sort-Object FullName)) {
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash
        $file.Name + '=' + $hash
    }
}

$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
$folder = New-Item -ItemType Directory -Path (Join-Path $Results $stamp) -Force
$folder = $folder.FullName
$inputs = @(Get-NabizInputs)
$compiler = Join-Path $PSScriptRoot 'build.ps1'
$binary = Join-Path $folder 'bin'
& $compiler -Destination $binary -Verify
& $compiler -Destination $binary
$verifier = Join-Path $binary 'Verify.exe'
$candidate = Join-Path $binary 'Nabiz-dev.exe'
$versionHash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
$testHash = (Get-FileHash -LiteralPath $verifier -Algorithm SHA256).Hash
$records = @()
for ($round = 1; $round -le $Runs; $round++) {
    $trial = New-Item -ItemType Directory -Path (Join-Path $folder "round-$round")
    $log = Join-Path $trial.FullName 'verify.txt'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    Push-Location -LiteralPath $trial.FullName
    try {
        & $verifier | Out-File -LiteralPath $log -Encoding utf8
        $code = $LASTEXITCODE
    } finally { Pop-Location }
    $lines = @(Get-Content -LiteralPath $log -Encoding utf8)
    $passed = @($lines | Where-Object { $_ -like 'OK *' })
    $required = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Tests\expected.txt') -Encoding utf8)
    if ($code -ne 0 -or $passed.Count -lt 255 -or ($lines -match '^SKIP ') -or
        (Compare-Object -ReferenceObject $required -DifferenceObject $passed) -or
        $passed -notcontains 'OK English default' -or
        $passed -notcontains 'OK invalid language falls back to English' -or
        @($passed | Where-Object { $_ -match '^OK UI language and compact layout (en|tr|de|es|fr)$' } | Sort-Object -Unique).Count -ne 5 -or
        $passed -notcontains 'OK session reports in all languages' -or
        $passed -notcontains 'OK recording export defaults to private' -or
        $passed -notcontains 'OK folder and nested file restored intact' -or
        $passed -notcontains 'OK new file after folder review vetoes recycle' -or
        $passed -notcontains 'OK two recycled test files restored and recorded' -or
        $passed -notcontains 'OK file row delete opens preview without deleting' -or
        $passed -notcontains 'OK drivers in five languages without automatic online search' -or
        $passed -notcontains 'OK successful software receipt requires exact installed ID and version' -or
        $passed -notcontains 'OK driver license requires positive consent' -or
        $passed -notcontains 'OK recovery only offered for same device and earlier driver' -or
        $passed -notcontains 'OK driver backup failure preserves pending offers and stops queue' -or
        $passed -notcontains 'OK four selected apps processed exactly once' -or
        $passed -notcontains 'OK two distinct driver fixtures processed sequentially' -or
        $passed -notcontains 'OK clearing update history leaves backups intact' -or
        $passed -notcontains 'OK active Plug and Play driver version lookup by instance ID' -or
        $passed -notcontains 'OK skip covers only one software version without storing its name' -or
        $passed -notcontains 'OK live one-click driver cancellation and double-click guard with fixture' -or
        $passed -notcontains 'OK live one-click software update retains other rows and logs no name with fixture' -or
        $passed -notcontains 'OK startup exact restore on fixture' -or
        $passed -notcontains 'OK only selected DirectX fixture removed' -or
        $passed -notcontains 'OK live dropdown opens and saves a threshold' -or
        $passed -notcontains 'OK folder baseline round trip' -or
        $passed -notcontains 'OK exact leftover review is read only' -or
        @($passed | Where-Object { $_ -match '^OK storage cleanup history alerts and accent (en|tr|de|es|fr)$' } | Sort-Object -Unique).Count -ne 5 -or
        $passed -notcontains 'OK comparison deltas and missing sensors' -or
        $passed -notcontains 'OK live recording and stutter marker while hidden' -or
        $passed -notcontains 'OK restore from tray and finish live recording' -or
        $passed -notcontains 'OK tray disposed on exit' -or
        @($passed | Where-Object { $_ -match '^OK diagnostics theme and tabs (en|tr|de|es|fr)$' } | Sort-Object -Unique).Count -ne 5 -or
        $passed -notcontains 'OK low space opens map without starting scan' -or
        $passed -notcontains 'OK high load opens corresponding chart' -or
        $passed -notcontains 'OK duplicate restored intact' -or
        $passed -notcontains 'OK modified keeper blocked before recycle' -or
        $passed -notcontains 'OK browser reopened after scan' -or
        $passed -notcontains 'OK only selected cache fixture removed' -or
        $passed -notcontains 'OK Chrome and Edge numbered profiles at 30 days' -or
        $passed -notcontains 'OK unreadable exclusions block cleanup' -or
        $passed -notcontains 'OK disk stale row refused after restore' -or
        $passed -notcontains 'OK disk restore only disposable fixture' -or
        $passed -notcontains 'OK live disk scan, folder, type drill-down and non-destructive preview' -or
        $passed -notcontains 'OK own test priority restored') {
        Get-Content -LiteralPath $log -Tail 10
        throw "Verification failed in round $round. No success report. Log: $log"
    }
    if ((Compare-Object -ReferenceObject $inputs -DifferenceObject @(Get-NabizInputs)) -or
         $versionHash -ne (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash -or
         $testHash -ne (Get-FileHash -LiteralPath $verifier -Algorithm SHA256).Hash) {
        throw 'Inputs changed during verification. Start a fresh series.'
    }
    $records += [pscustomobject]@{Round=$round; Checks=$passed.Count; Seconds=[Math]::Round($timer.Elapsed.TotalSeconds,1)}
    Write-Output "Round $round/$Runs passed ($($passed.Count) checks)"
}
$report = [pscustomobject]@{
    Status='local-tests-passed'
    CreatedUtc=[DateTime]::UtcNow.ToString('o')
    Source=$inputs
    DevelopmentBuildSHA256=$versionHash
    VerifierSHA256=$testHash
    Rounds=$records
    Checks=$passed
}
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $folder 'passed.json') -Encoding utf8
Write-Output "Local test evidence: $folder"
