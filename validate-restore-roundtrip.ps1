$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$asmPath = Join-Path $repoRoot 'Botkiller.App\bin\AgentValidation\Botkiller.App.exe'
$logPath = Join-Path $repoRoot 'restore-validation.log'

if (Test-Path $logPath)
{
    Remove-Item $logPath -Force
}

function Write-Log
{
    param([string]$Message)

    Add-Content -Path $logPath -Value $Message
}

[void][System.Reflection.Assembly]::LoadFrom($asmPath)

$log = New-Object Botkiller.App.Services.LogService
$appLogPath = Join-Path $repoRoot 'botkiller-validation-app.log'
$logPathField = [Botkiller.App.Services.LogService].GetField('<CurrentLogFilePath>k__BackingField', [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::NonPublic)
$logPathField.SetValue($log, $appLogPath)
$registryHelper = New-Object Botkiller.App.Services.RegistryHelper($log)
$taskHelper = New-Object Botkiller.App.Services.TaskSchedulerHelper($log)
$signatureVerifier = New-Object Botkiller.App.Services.SignatureVerifier($log)
$serviceFacade = New-Object Botkiller.App.Services.ServiceControllerFacade($log, $signatureVerifier)
$backupManager = New-Object Botkiller.App.Services.BackupManager($registryHelper, $taskHelper, $serviceFacade, $log)
$remover = New-Object Botkiller.App.Services.AutorunRemover($registryHelper, $taskHelper, $log)

$testId = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$taskPath = "\\BotkillerCopilotValidation-$testId"
$registryPath = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
$registryName = "BotkillerCopilotValidation-$testId"
$registryBytes = [byte[]](2,0,0,0,0,0,0,0,0,0,0,0)
$manifestPath = $null
$backupDirectory = $null
$startupLocation = $null

function Test-TaskExists
{
    param([string]$Path)

    return $taskHelper.EnumerateTasks($true) | Where-Object { $_.Path -eq $Path } | Select-Object -First 1
}

try
{
    Write-Log "Creating task $taskPath"
    & schtasks.exe /Create /TN $taskPath /SC DAILY /ST 23:59 /TR 'cmd.exe /c exit 0' /F | Out-Null
    Write-Log 'Task created'

    $startupLocation = New-Object Botkiller.App.Models.RegistryLocation
    $startupLocation.Hive = [Botkiller.App.Models.RegistryHiveName]::CurrentUser
    $startupLocation.View = [Botkiller.App.Models.RegistryViewKind]::Default
    $startupLocation.Path = $registryPath
    $registryHelper.SetValue($startupLocation, $registryName, $registryBytes, [Microsoft.Win32.RegistryValueKind]::Binary)
    Write-Log "Registry value created: $registryName"

    $startupItem = New-Object Botkiller.App.Models.AutorunItem
    $startupItem.Name = $registryName
    $startupItem.Mechanism = 'StartupApproved Run'
    $startupItem.MechanismKey = 'startupApproved'
    $startupItem.ItemType = [Botkiller.App.Models.AutorunItemType]::StartupApprovedState
    $startupItem.ChangeCapability = [Botkiller.App.Models.ChangeCapability]::SafeApply
    $startupItem.RegistryLocation = $startupLocation
    $startupItem.RegistryValueName = $registryName
    $startupItem.RegistryValueKind = 'Binary'
    $startupItem.SerializedValueData = [Convert]::ToBase64String($registryBytes)

    $taskItem = New-Object Botkiller.App.Models.AutorunItem
    $taskItem.Name = "BotkillerCopilotValidation-$testId"
    $taskItem.Mechanism = 'Geplante Aufgabe'
    $taskItem.MechanismKey = 'scheduledTasks'
    $taskItem.ItemType = [Botkiller.App.Models.AutorunItemType]::ScheduledTask
    $taskItem.ChangeCapability = [Botkiller.App.Models.ChangeCapability]::SafeApply
    $taskItem.ScheduledTaskPath = $taskPath
    $taskItem.ScheduledTaskWasEnabled = $true

    $items = New-Object 'System.Collections.Generic.List[Botkiller.App.Models.AutorunItem]'
    [void]$items.Add($startupItem)
    [void]$items.Add($taskItem)
    $services = New-Object 'System.Collections.Generic.List[Botkiller.App.Models.ServiceScanResult]'
    Write-Log 'Capturing backup snapshot'
    $manifest = $backupManager.CaptureSnapshot($items, $services, $false, $null, [System.Threading.CancellationToken]::None)
    $manifestPath = Join-Path $manifest.BackupDirectory 'backup-manifest.json'
    $backupDirectory = $manifest.BackupDirectory
    Write-Log "Manifest created: $manifestPath"

    $forcedItems = New-Object 'System.Collections.Generic.HashSet[Botkiller.App.Models.AutorunItem]'
    $cleanupErrors = New-Object 'System.Collections.Generic.List[string]'
    Write-Log 'Applying remover'
    $remover.ApplyAsync($items, $forcedItems, $manifest, $null, $cleanupErrors, [System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Write-Log ('Cleanup errors count: ' + $cleanupErrors.Count)

    $deletedRegistry = $null -eq $registryHelper.GetValue($startupLocation, $registryName, $null)
    $deletedTask = $null -eq (Test-TaskExists $taskPath)
    Write-Log ("Deleted registry: $deletedRegistry")
    Write-Log ("Deleted task: $deletedTask")

    if (-not $deletedRegistry)
    {
        throw 'StartupApproved value was not deleted.'
    }

    if (-not $deletedTask)
    {
        throw 'Scheduled task was not deleted.'
    }

    if ($cleanupErrors.Count -gt 0)
    {
        throw ('Cleanup errors: ' + ($cleanupErrors -join ' | '))
    }

    Write-Log 'Restoring from manifest'
    $backupManager.RestoreFromManifest($manifestPath, $null, [System.Threading.CancellationToken]::None)

    $restoredRegistryRaw = $registryHelper.GetValue($startupLocation, $registryName, $null)
    $restoredTask = Test-TaskExists $taskPath
    $registryRestored = $restoredRegistryRaw -is [byte[]] -and (($restoredRegistryRaw -join ',') -eq ($registryBytes -join ','))
    $taskRestored = $null -ne $restoredTask
    Write-Log ("Registry restored: $registryRestored")
    Write-Log ("Task restored: $taskRestored")

    if (-not $registryRestored)
    {
        throw 'StartupApproved value was not restored correctly.'
    }

    if (-not $taskRestored)
    {
        throw 'Scheduled task was not restored correctly.'
    }

    Write-Log 'TEST_OK'
}
catch
{
    Write-Log ('TEST_FAILED: ' + $_.Exception.Message)
    throw
}
finally
{
    try
    {
        if ($startupLocation -ne $null -and $null -ne $registryHelper.GetValue($startupLocation, $registryName, $null))
        {
            $registryHelper.DeleteValue($startupLocation, $registryName)
            Write-Log 'Cleanup registry value removed'
        }
    }
    catch
    {
        Write-Log ('Cleanup registry failed: ' + $_.Exception.Message)
    }

    try
    {
        if ($null -ne (Test-TaskExists $taskPath))
        {
            & schtasks.exe /Delete /TN $taskPath /F | Out-Null
            Write-Log 'Cleanup scheduled task removed'
        }
    }
    catch
    {
        Write-Log ('Cleanup task failed: ' + $_.Exception.Message)
    }

    try
    {
        if (-not [string]::IsNullOrWhiteSpace($backupDirectory) -and (Test-Path $backupDirectory))
        {
            Remove-Item -LiteralPath $backupDirectory -Recurse -Force
            Write-Log 'Cleanup backup directory removed'
        }
    }
    catch
    {
        Write-Log ('Cleanup backup directory failed: ' + $_.Exception.Message)
    }
}

Write-Output "LOG_PATH=$logPath"