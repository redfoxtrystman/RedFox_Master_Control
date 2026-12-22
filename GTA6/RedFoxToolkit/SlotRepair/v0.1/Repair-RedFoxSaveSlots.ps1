# RedFox Slot Repair v0.1 - offline, no network access, no save payload edits.
# Works with a VODKA/CNF-style PC save folder. Preview and explicit confirmation required.
[CmdletBinding()]
param(
    [string]$Profile,
    [ValidatePattern('^SARC00(?:0[0-9]|1[0-4])$')][string]$KeepSlot = 'SARC0000',
    [string]$BackupRoot,
    [switch]$PreviewOnly
)
$ErrorActionPreference = 'Stop'
$storyPattern = '^(SARC00(?:0[0-9]|1[0-5]))(?:~[0-9a-f]{16})?$'
function Assert-Plain([System.IO.FileSystemInfo]$Item) {
    if ($Item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Linked or junction path refused: $($Item.FullName)"
    }
}
function Get-Inventory([string]$Root) {
    $base = (Get-Item -LiteralPath $Root -Force).FullName.TrimEnd('\')
    $result = @{}
    $pending = [System.Collections.Generic.Queue[string]]::new()
    $pending.Enqueue($base)
    while ($pending.Count -gt 0) {
        $dir = Get-Item -LiteralPath ($pending.Dequeue()) -Force
        Assert-Plain $dir
        foreach ($item in (Get-ChildItem -LiteralPath $dir.FullName -Force)) {
            Assert-Plain $item
            $relative = $item.FullName.Substring($base.Length + 1)
            if ($item.PSIsContainer) {
                $result["D:$relative"] = 'directory'
                $pending.Enqueue($item.FullName)
            } else {
                $result["F:$relative"] = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
            }
        }
    }
    return $result
}
function Assert-Same($A,$B,[string]$Label) {
    if ($A.Count -ne $B.Count) { throw "$Label - inventory count differs." }
    foreach ($key in $A.Keys) {
        if (-not $B.ContainsKey($key) -or $A[$key] -ne $B[$key]) {
            throw "$Label - mismatched entry: $key"
        }
    }
}
function Assert-Closed {
    $active = @(Get-Process -ErrorAction Stop | Where-Object {
        $_.ProcessName -match '^(larp|vodka|vodka-launcher|larp-launcher|AmericasLauncher|GTA6|GTA6Launcher)$'
    })
    if ($active.Count) { throw "Close the game and launcher first: $($active.ProcessName -join ', ')" }
}
function Get-StoryDirs([string]$Root) {
    foreach ($d in (Get-ChildItem -LiteralPath $Root -Force)) {
        if ($d.Name -match $storyPattern) {
            Assert-Plain $d
            if (!$d.PSIsContainer) { throw "Story entry is not a folder: $($d.Name)" }
            $d
        } elseif ($d.Name -like 'SARC*') {
            throw "Unrecognized story entry: $($d.Name). No changes made."
        }
    }
}
function Read-SlotHeader($Folder) {
    $slot = $Folder.Name.Substring(0,8).ToUpperInvariant()
    $versions = @(Get-ChildItem -LiteralPath $Folder.FullName -Directory -Force |
        Where-Object { $_.Name -match '^v[0-9]+$' } |
        Sort-Object { [long]$_.Name.Substring(1) } -Descending)
    if (!$versions.Count) { return [pscustomobject]@{Slot=$slot; Version='?'; Date='?'; Title='No version'; Valid=$false} }
    $v = $versions[0]
    Assert-Plain $v
    $p = Join-Path $v.FullName '0'
    if (!(Test-Path -LiteralPath $p -PathType Leaf)) {
        return [pscustomobject]@{Slot=$slot; Version=$v.Name; Date='?'; Title='No Save Game Data'; Valid=$false}
    }
    $file = Get-Item -LiteralPath $p -Force
    Assert-Plain $file
    if ($file.Length -lt 368 -or $file.Length -gt 64MB) {
        return [pscustomobject]@{Slot=$slot; Version=$v.Name; Date='?'; Title='Unexpected size'; Valid=$false}
    }
    $b = [IO.File]::ReadAllBytes($p)
    $name = [Text.Encoding]::ASCII.GetString($b,0x128,40).Split([char]0)[0]
    $valid = ([Text.Encoding]::ASCII.GetString($b,0,4) -eq 'ASAV' -and
        [BitConverter]::ToUInt32($b,4) -eq 2 -and
        [BitConverter]::ToUInt32($b,8) -eq 1 -and
        [BitConverter]::ToUInt32($b,0x15C) -eq [int]$slot.Substring(4) -and
        $name -eq $slot -and [BitConverter]::ToUInt32($b,0x168) -eq $b.Length)
    $date = '?'
    try { $date = [DateTimeOffset]::FromUnixTimeSeconds([BitConverter]::ToInt64($b,0x20)).LocalDateTime.ToString('yyyy-MM-dd HH:mm:ss') } catch {}
    $title = [Text.Encoding]::Unicode.GetString($b,0x28,256).Split([char]0)[0]
    return [pscustomobject]@{Slot=$slot; Version=$v.Name; Date=$date; Title=$title; Valid=$valid}
}
try {
    Write-Host 'RedFox - Reset story slots, preserve one manual save' -ForegroundColor Cyan
    Write-Host 'This does not change the kept save, Player, Settings, Kerosene, or PS5 data.'
    if (!$Profile) { $Profile = Read-Host 'Paste the PC saves USER or CONFIG folder path' }
    $Profile = $Profile.Trim().Trim('"')
    $selected = Get-Item -LiteralPath $Profile -Force
    Assert-Plain $selected
    if (!$selected.PSIsContainer) { throw 'Select an extracted PC folder, not a ZIP.' }
    if ($selected.Parent.Name -eq 'saves') {
        $configs = @(Get-ChildItem -LiteralPath $selected.FullName -Directory -Force)
        if ($configs.Count -ne 1) { throw 'Select the exact configuration folder inside your user folder.' }
        $selected = $configs[0]
    }
    Assert-Plain $selected
    if ($selected.Parent.Parent.Name -ne 'saves' -or $selected.Parent.Parent.Parent.Name -ne '7952987A') {
        throw 'Expected 7952987A\saves\USER\CONFIG. Refusing an unexpected path.'
    }
    $provider = $selected.FullName
    $data = $selected.Parent.Parent.Parent.Parent.FullName
    $story = @(Get-StoryDirs $provider)
    if (!$story.Count) { throw 'No story saves found.' }
    $rows = @($story | ForEach-Object { Read-SlotHeader $_ } | Sort-Object Slot)
    $rows | Format-Table -AutoSize | Out-Host
    $keep = @($story | Where-Object { $_.Name.Substring(0,8) -eq $KeepSlot })
    $keepRow = @($rows | Where-Object { $_.Slot -eq $KeepSlot })
    if ($keep.Count -ne 1 -or $keepRow.Count -ne 1 -or !$keepRow[0].Valid) {
        throw "Cannot identify exactly one recognizable $KeepSlot save. No changes made."
    }
    $remove = @($story | Where-Object { $_.Name.Substring(0,8) -ne $KeepSlot })
    Write-Host "Keep: $KeepSlot - $($keepRow[0].Title) - $($keepRow[0].Date)" -ForegroundColor Green
    Write-Host "Quarantine: $($remove.Count) other story folders, including autosave. Game can create a fresh autosave." -ForegroundColor Yellow
    Write-Host "Target: $provider"
    if (!$remove.Count) { Write-Host 'Already only the selected story slot. Nothing to quarantine.'; exit 0 }
    if ($PreviewOnly) { Write-Host 'Preview only. Nothing changed.'; exit 0 }
    Assert-Closed
    $answer = Read-Host "Confirm this is the working save. Type KEEP $KeepSlot to continue"
    if ($answer -cne "KEEP $KeepSlot") { Write-Host 'Cancelled; nothing changed.'; exit 0 }
    $before = Get-Inventory $provider
    if (!$BackupRoot) { $BackupRoot = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'RedFoxSaveBackups' }
    $BackupRoot = [IO.Path]::GetFullPath($BackupRoot.Trim().Trim('"'))
    $savesRoot = $selected.Parent.Parent.FullName.TrimEnd('\')
    if ($BackupRoot -eq $savesRoot -or $BackupRoot.StartsWith($savesRoot+'\',[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Backup must be outside the saves tree.'
    }
    $id = 'repair-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
    $backupDir = Join-Path $BackupRoot $id
    $quarantine = Join-Path (Join-Path $data 'RedFoxSaveBackups') $id
    if ((Test-Path -LiteralPath $backupDir) -or (Test-Path -LiteralPath $quarantine)) { throw 'Backup path already exists.' }
    $null = New-Item -ItemType Directory -Path $backupDir -Force
    $copy = Join-Path $backupDir 'original-profile'
    Write-Host 'Copying the entire original profile and verifying SHA-256 hashes...'
    Copy-Item -LiteralPath $provider -Destination $copy -Recurse -Force
    Assert-Same $before (Get-Inventory $copy) 'Backup verification'
    $null = New-Item -ItemType Directory -Path $quarantine -Force
    $restore = @"
Close game and launcher. Move the current active configuration folder outside the saves tree.
Copy original-profile from this backup to this exact active configuration folder path:
$provider
Do not merge. All original story, Player, and settings files are in original-profile.
The quarantined story folders are also available at:
$quarantine
"@
    Set-Content -LiteralPath (Join-Path $backupDir 'RESTORE.txt') -Value $restore -Encoding UTF8
    Assert-Closed
    Assert-Same $before (Get-Inventory $provider) 'Live profile changed since backup'
    $expected = @{}
    foreach ($key in $before.Keys) {
        $top = $key.Substring(2).Split('\')[0]
        if ($top -notin $remove.Name) { $expected[$key] = $before[$key] }
    }
    $moved = [System.Collections.Generic.List[string]]::new()
    try {
        foreach ($d in $remove) {
            Assert-Closed
            $dest = Join-Path $quarantine $d.Name
            if (Test-Path -LiteralPath $dest) { throw "Quarantine conflict: $dest" }
            Move-Item -LiteralPath $d.FullName -Destination $dest
            $moved.Add($d.Name)
        }
        Assert-Same $expected (Get-Inventory $provider) 'Remaining profile verification'
    } catch {
        Write-Warning "Interrupted: $($_.Exception.Message). Attempting to reverse completed moves."
        foreach ($name in $moved) {
            $src = Join-Path $quarantine $name
            $dst = Join-Path $provider $name
            if ((Test-Path -LiteralPath $src) -and !(Test-Path -LiteralPath $dst)) {
                Move-Item -LiteralPath $src -Destination $dst
            }
        }
        throw "Repair interrupted. Full verified original backup is at $backupDir. Do not launch until checked."
    }
    Write-Host 'DONE: Only the selected story save remains. Retained files verified unchanged.' -ForegroundColor Green
    Write-Host "Full backup: $backupDir"
    Write-Host "Quarantined slots: $quarantine"
    Write-Host 'Launch offline, load the kept manual save, then test one new manual slot and reload it.'
    Write-Host 'If new slots still fail, stop and ZIP the current profile for comparison. Do not delete Player.'
} catch {
    Write-Host "STOP: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
