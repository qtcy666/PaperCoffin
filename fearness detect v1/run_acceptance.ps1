$ErrorActionPreference = 'Stop'
$proj = 'D:\PaperCoffin'
$unity = 'D:\unity hub\editor\6000.6.6f1\Editor\Unity.exe'
$log = Join-Path $proj 'Logs\acceptance.log'
$status = Join-Path $proj 'Logs\acceptance_status.log'
$report = Join-Path $proj 'Logs\AcceptanceReport.json'

Remove-Item $log -Force -ErrorAction SilentlyContinue
Remove-Item $status -Force -ErrorAction SilentlyContinue
Remove-Item $report -Force -ErrorAction SilentlyContinue

$lock = Join-Path $proj 'Temp\UnityLockfile'
if (Test-Path $lock) { Remove-Item $lock -Force -ErrorAction SilentlyContinue }

$argList = @('-batchmode','-nographics','-projectPath',$proj,'-executeMethod','PaperCoffin.EditorTools.MvpCli.RunAcceptance','-logFile',$log)
$p = Start-Process -FilePath $unity -ArgumentList $argList -PassThru
$exited = $p.WaitForExit(540000)
if (-not $exited) {
    'UNITY_TIMEOUT'
    try { $p.Kill() } catch {}
} else {
    'UNITY_EXIT=' + $p.ExitCode
}

'----REPORT----'
if (Test-Path $report) { Get-Content $report -Raw } else { 'NO_REPORT' }
'----STATUS----'
if (Test-Path $status) { Get-Content $status -Raw } else { 'NO_STATUS' }
'----LOG_MATCHES----'
if (Test-Path $log) {
    Select-String -Path $log -Pattern '\[PASS\]|\[FAIL\]|\[Acceptance\]|Exception|error CS' |
        Select-Object -Last 120 | ForEach-Object { $_.Line }
}
