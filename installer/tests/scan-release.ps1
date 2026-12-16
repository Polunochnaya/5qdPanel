$ErrorActionPreference = 'Stop'
# Outside the source tree and tool cache. Refuse to accept a skipped/excluded scan.
$dir = New-Item ("C:\PanelScan-" + [guid]::NewGuid().ToString('N')) -ItemType Directory
try {
    Set-MpPreference -DisableRealtimeMonitoring $false
    $prefs = Get-MpPreference
    foreach ($kind in 'ExclusionExtension','ExclusionPath','ExclusionProcess') {
        $items = @($prefs.$kind | Where-Object { $_ -and $_ -notlike '*N/A*' })
        if ($items.Count) { $argsToRemove = @{}; $argsToRemove[$kind]=$items; Remove-MpPreference @argsToRemove }
    }
    # The Defender service can restart during a platform update on a hosted
    # runner. Retry the update only, never a detection or a failed file scan.
    for ($attempt=1; $attempt -le 3; $attempt++) {
        try {
            Update-MpSignature -ErrorAction Stop
            break
        } catch {
            if ($attempt -eq 3) { throw }
            Write-Warning "Definition update attempt $attempt failed: $($_.Exception.Message)"
            Start-Sleep -Seconds (12 * $attempt)
        }
    }
    $deadline = (Get-Date).AddSeconds(90)
    do {
        $state = Get-MpComputerStatus
        if ($state.RealTimeProtectionEnabled) { break }
        Start-Sleep -Seconds 2
    } while ((Get-Date) -lt $deadline)
    $state | Format-List AntivirusEnabled,RealTimeProtectionEnabled,AntivirusSignatureVersion,AntivirusSignatureAge
    if (-not $state.RealTimeProtectionEnabled -or -not $state.AntivirusEnabled -or -not $state.AntivirusSignatureVersion -or $state.AntivirusSignatureAge -gt 2) { throw 'Active up-to-date Defender required' }
    Copy-Item dist/5qdPanel.setup.exe $dir
    $setup = Join-Path $dir.FullName '5qdPanel.setup.exe'
    $extract = @'
import io, sys, zipfile
from pathlib import Path
sys.path.insert(0,"tests")
from verify_release import Assembly
p=Path(sys.argv[1])
with zipfile.ZipFile(io.BytesIO(Assembly(p.read_bytes()).resources["5qdPanel.Payload.zip"])) as z:
    (p.parent/"5qdPanel.exe").write_bytes(z.read("app/5qdPanel.exe"))
'@
    $extract | python - $setup
    if ($LASTEXITCODE -ne 0) { throw 'Extraction failed' }
    $scanner = Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    foreach ($file in Get-ChildItem -LiteralPath $dir.FullName -Filter '*.exe') {
        $hash = (Get-FileHash $file.FullName).Hash
        $result = & $scanner.FullName -Scan -ScanType 3 -File $file.FullName 2>&1
        $code = $LASTEXITCODE
        Write-Host $file.Name $hash ($result -join " ")
        if ($code -ne 0 -or ($result -join ' ') -notmatch 'found no threats' -or -not (Test-Path $file.FullName)) { throw "Scan failed for $file" }
    }
    if (@(Get-ChildItem $dir.FullName -Filter '*.exe').Count -ne 2) { throw 'Incomplete scan' }
} finally { Remove-Item -LiteralPath $dir.FullName -Recurse -Force }
