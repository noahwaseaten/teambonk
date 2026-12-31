<#
.SYNOPSIS
    Runs a hands-off TeamBonk session on this PC: an auto-host copy and one or two BotMode copies.

.DESCRIPTION
    Debug builds only (the bot and auto-host are compiled out of Release). The script:
      1. builds the plugin in Debug (skip with -NoBuild) and copies it into both installs,
      2. backs up each copy's TeamBonk.cfg and BepInEx.cfg and writes the test settings,
      3. with -Server, starts the relay server; the bots then join by room code. Without it they join by address,
      4. launches both copies windowed, straight from their exe (no Steam needed), host first,
      5. waits -Minutes, closes both, restores the configs, and copies both logs into
         -OutDir with a short summary.
    The host opens a lobby, the bot joins through the room-code file, both ready up, the host
    starts, picks the map, wanders, and takes the portal every -StageMinutes. See
    docs/netplay/05-local-testing.md, "Hands-off session".

.EXAMPLE
    powershell -File scripts/test/run-local-session.ps1 -Minutes 12 -StageMinutes 4 -ClientItems "SoulHarvester, EnergyCore"
#>
[CmdletBinding()]
param(
    [string] $HostPath = "",
    [string] $ClientPath = "",
    [double] $Minutes = 10,
    [double] $StageMinutes = 3,
    [string] $Map = "Desert",
    # STUN servers, so that the copies join by invite code. With real ones they only meet if the router can reach itself.
    [string] $InviteServers = "",
    [string] $HostItems = "",
    [string] $ClientItems = "EnergyCore, SoulHarvester, Ghost",
    [string] $HostWeapons = "",
    [string] $ClientWeapons = "",
    [string] $HostCharacter = "",
    [string] $ClientCharacter = "",
    # A third copy, a second client, when set.
    [string] $ThirdPath = "",
    [string] $ThirdItems = "",
    [string] $ThirdWeapons = "",
    [string] $ThirdCharacter = "",
    [string] $OutDir = "",
    [switch] $ClientVulnerable,
    [switch] $HostVulnerable,
    # Following bots walk into burger copies (Borgor), so the eaten path runs.
    [switch] $SeekBurgers,
    # Extra skeletons the host requests; more than 600 lift the limit.
    # Every player gets their own XP and choices (the shared XP is the default).
    [switch] $OwnXp,
    # Join by room code through the local relay server; -RelayOnly also forbids a direct link.
    [switch] $Server,
    [switch] $RelayOnly,
    # Seconds between screenshots of every copy; 0 for none.
    [int] $CaptureEvery = 20,
    [int] $Width = 960,
    [switch] $ChestWindows,
    [switch] $DuoShrines,
    [switch] $OriginalGame,
    [switch] $NeverPause,
    [switch] $ShareShrines,
    [switch] $ShowLobbyOptions,
    # The client sees the attacks of its teammates faded; the host does not, to compare.
    [switch] $FadeOnClient,
    [switch] $OpenPauseMenu,
    [switch] $Endless,
    [switch] $SeekShadyGuy,
    # Bots teleport to every kind of interactable and use it.
    [switch] $SeekEverything,
    [int] $TestSpawnEnemies = 0,
    # Vulnerable copies only: down to 1 health every so many seconds.
    [int] $FrailSeconds = 0,
    [int] $Tier = 0,
    [switch] $LobbyExits,
    [switch] $NoBuild,
    [switch] $KeepConfigs
)

$ErrorActionPreference = "Stop"
if (-not $HostPath) { $HostPath = Join-Path $PSScriptRoot "..\..\..\dev\game" }
if (-not $ClientPath) { $ClientPath = Join-Path $PSScriptRoot "..\..\..\dev\game2" }
$HostPath = (Resolve-Path $HostPath).Path; $ClientPath = (Resolve-Path $ClientPath).Path
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
if (-not $OutDir) { $OutDir = Join-Path $repo "artifacts\local-session\$(Get-Date -Format 'yyyyMMdd-HHmmss')" }
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Set-CfgValue([string] $path, [string] $section, [string] $key, [string] $value) {
    $lines = [System.Collections.Generic.List[string]]::new()
    if (Test-Path $path) { $lines.AddRange([string[]](Get-Content $path)) }
    $inSection = $false; $sectionEnd = -1; $sectionFound = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i].Trim()
        if ($line -match '^\[(.+)\]$') {
            if ($inSection) { $sectionEnd = $i; break }
            $inSection = ($Matches[1] -eq $section)
            if ($inSection) { $sectionFound = $true }
            continue
        }
        if ($inSection -and $line -match "^$([regex]::Escape($key))\s*=") {
            $lines[$i] = "$key = $value"
            [System.IO.File]::WriteAllLines($path, [string[]]$lines)
            return
        }
    }
    if (-not $sectionFound) {
        $lines.Add(""); $lines.Add("[$section]"); $lines.Add("$key = $value")
    } elseif ($sectionEnd -ge 0) {
        $lines.Insert($sectionEnd, "$key = $value")
    } else {
        $lines.Add("$key = $value")
    }
    [System.IO.File]::WriteAllLines($path, [string[]]$lines)
}

function Get-Copies {
    @(
        @{ Name = "host";   Path = $HostPath;   Player = "AutoHost"; Items = $HostItems;   Weapons = $HostWeapons;   Character = $HostCharacter;   AutoHost = "true" },
        @{ Name = "client"; Path = $ClientPath; Player = "Bot";      Items = $ClientItems; Weapons = $ClientWeapons; Character = $ClientCharacter; AutoHost = "false" }
        if ($ThirdPath) {
            @{ Name = "client2"; Path = $ThirdPath; Player = "Bot2"; Items = $ThirdItems; Weapons = $ThirdWeapons; Character = $ThirdCharacter; AutoHost = "false" }
        }
    )
}

# A run killed before its finally block leaves its backups behind: put the player's configs back first.
foreach ($copy in Get-Copies) {
    Get-ChildItem (Join-Path $copy.Path "BepInEx\config") -Filter "*.session-backup" -ErrorAction SilentlyContinue | ForEach-Object {
        Move-Item $_.FullName ($_.FullName -replace '\.session-backup$', '') -Force
        Write-Warning "Restored $($_.Name) left by an interrupted run."
    }
}

# 1. Build and deploy.
if (-not $NoBuild) {
    Write-Host "Building Debug..."
    dotnet build (Join-Path $repo "TeamBonk.sln") -c Debug -nologo -v quiet "-p:MegabonkPath=$HostPath" -p:CI=true
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }
}
$buildOut = Join-Path $repo "src\plugin\bin\Debug\net6.0"
$builtDll = Join-Path $buildOut "TeamBonk.dll"
if (-not (Test-Path $builtDll)) { throw "No Debug build at $buildOut." }
$builtHash = (Get-FileHash $builtDll).Hash

foreach ($copy in Get-Copies) {
    if (Get-Process Megabonk -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$($copy.Path)*" }) {
        throw "Megabonk is already running from $($copy.Path). Close it first."
    }
    # TeamBonk stays off beside the old plugin; a pre-rename build may have put it back.
    $old = Get-ChildItem (Join-Path $copy.Path "BepInEx\plugins") -Recurse -Filter "MegabonkTogether.dll" -ErrorAction SilentlyContinue
    if ($old) { throw "Old MegabonkTogether plugin at $($old[0].DirectoryName): TeamBonk will not load beside it. Move it out of plugins." }
    $plugins = Join-Path $copy.Path "BepInEx\plugins\TeamBonk"
    if (Test-Path $plugins) { Remove-Item $plugins -Recurse -Force }
    New-Item -ItemType Directory -Force $plugins | Out-Null
    Get-ChildItem $buildOut -File | Copy-Item -Destination $plugins -Force
    if ((Get-FileHash (Join-Path $plugins "TeamBonk.dll")).Hash -ne $builtHash) { throw "Copy to $plugins did not take." }
}
Write-Host "Deployed build $($builtHash.Substring(0, 12)) to $(@(Get-Copies).Count) copies."

# 2. Back up and write the test settings.
$backups = @()
foreach ($copy in Get-Copies) {
    foreach ($file in "TeamBonk.cfg", "BepInEx.cfg") {
        $path = Join-Path $copy.Path "BepInEx\config\$file"
        if (Test-Path $path) {
            $backup = "$path.session-backup"
            Copy-Item $path $backup -Force
            $backups += @{ Path = $path; Backup = $backup }
        }
    }
    $cfg = Join-Path $copy.Path "BepInEx\config\TeamBonk.cfg"
    Set-CfgValue $cfg "Bot" "BotMode" "true"
    Set-CfgValue $cfg "Bot" "BotInvincible" $(if (($ClientVulnerable -and $copy.Name -like "client*") -or ($HostVulnerable -and $copy.Name -notlike "client*")) { "false" } else { "true" })
    Set-CfgValue $cfg "Testing" "TestFrailSeconds" $(if (($ClientVulnerable -and $copy.Name -like "client*") -or ($HostVulnerable -and $copy.Name -notlike "client*")) { [string]$FrailSeconds } else { "0" })
    Set-CfgValue $cfg "Bot" "AutoHost" $copy.AutoHost
    Set-CfgValue $cfg "Bot" "AutoHostPlayers" ([string]@(Get-Copies).Count)
    Set-CfgValue $cfg "Testing" "TestSeekBurgers" $(if ($SeekBurgers) { "true" } else { "false" })
    Set-CfgValue $cfg "Testing" "TestSpawnEnemies" $(if ($copy.AutoHost -eq "true") { [string]$TestSpawnEnemies } else { "0" })
    Set-CfgValue $cfg "Lobby" "InstantChests" $(if ($ChestWindows) { "false" } else { "true" })
    Set-CfgValue $cfg "Lobby" "ShrineDuoBoost" $(if ($DuoShrines) { "true" } else { "false" })
    Set-CfgValue $cfg "Lobby" "OriginalGame" $(if ($OriginalGame) { "true" } else { "false" })
    Set-CfgValue $cfg "Gameplay" "NeverPause" $(if ($NeverPause) { "true" } else { "false" })
    Set-CfgValue $cfg "Gameplay" "ItemTrading" $(if ($env:TB_GIVE) { "true" } else { "false" })
    Set-CfgValue $cfg "Testing" "TestShareShrines" $(if ($ShareShrines) { "true" } else { "false" })
    Set-CfgValue $cfg "Testing" "TestShowLobbyOptions" $(if ($ShowLobbyOptions) { "true" } else { "false" })
    Set-CfgValue $cfg "Gameplay" "SharedExperience" $(if ($OwnXp) { "false" } else { "true" })
    Set-CfgValue $cfg "Testing" "TestLobbyExits" $LobbyExits.IsPresent.ToString().ToLower()
    Set-CfgValue $cfg "Testing" "TestMapTier" ([string]$Tier)
    Set-CfgValue $cfg "Testing" "TestSeekEverything" $(if ($SeekEverything) { "true" } else { "false" })
    Set-CfgValue $cfg "Testing" "TestSeekShadyGuy" $(if ($SeekShadyGuy) { "true" } else { "false" })
    Set-CfgValue $cfg "Testing" "TestOpenPauseMenu" $(if ($OpenPauseMenu) { "true" } else { "false" })
    Set-CfgValue $cfg "Bot" "AutoHostStageMinutes" ([string]$StageMinutes)
    Set-CfgValue $cfg "Bot" "AutoHostMap" $Map
    Set-CfgValue $cfg "Testing" "TestItems" $copy.Items
    Set-CfgValue $cfg "Testing" "TestWeapons" $copy.Weapons
    Set-CfgValue $cfg "Testing" "TestCharacter" $copy.Character
    Set-CfgValue $cfg "Player" "PlayerName" $copy.Player
    Set-CfgValue $cfg "Player" "FadeTeammateAttacks" $(if ($FadeOnClient -and $copy.AutoHost -ne "true") { "true" } else { "false" })
    Set-CfgValue $cfg "Network" "ServerAddress" $(if ($Server) { "127.0.0.1" } else { "" })
    Set-CfgValue $cfg "Network" "InviteServers" $InviteServers
    Set-CfgValue $cfg "Network" "ReplyService" $(if ($InviteServers) { "https://ntfy.sh" } else { "" })
    Set-CfgValue $cfg "Network" "SteamOnly" "false" # the copies run without Steam
    Set-CfgValue $cfg "Network" "RelayOnly" $(if ($RelayOnly) { "true" } else { "false" })
    Set-CfgValue $cfg "Diagnostics" "LogBandwidth" "true"
    Set-CfgValue $cfg "Diagnostics" "LogDesync" "true"
    Set-CfgValue $cfg "Diagnostics" "LogFrameTiming" "true"
    Set-CfgValue $cfg "Lobby" "EndlessRun" $(if ($Endless) { "true" } else { "false" })
    # Both copies share one Megabonk save folder; a test session must not write it.
    Set-CfgValue $cfg "Gameplay" "SaveProgress" $(if ($env:TB_SAVEPROGRESS) { $env:TB_SAVEPROGRESS } else { "false" })
    Set-CfgValue (Join-Path $copy.Path "BepInEx\config\BepInEx.cfg") "Logging.Disk" "WriteUnityLog" "true"
}

$relay = $null
$processes = @()
try {
    # 3. Relay server.
    if ($Server) {
        $relay = Start-Process dotnet -ArgumentList ('"' + (Join-Path $repo "src\server\bin\Debug\net8.0\TeamBonk.Server.dll") + '"') `
            -PassThru -WindowStyle Minimized -RedirectStandardOutput (Join-Path $OutDir "server.log") -RedirectStandardError (Join-Path $OutDir "server.err.log")
    }

    # 4. Launch, host first so its room code is written before the bot looks for it.
    $windowArgs = "-screen-fullscreen 0 -screen-width $Width -screen-height $([int]($Width * 9 / 16))"
    foreach ($copy in Get-Copies) {
        $exe = Join-Path $copy.Path "Megabonk.exe"
        Write-Host "Launching the $($copy.Name) copy: $exe"
        $log = Join-Path $copy.Path "BepInEx\LogOutput.log"
        Remove-Item $log -ErrorAction SilentlyContinue
        # A log of its own: the copies share a Player.log, and the second one takes it away from the first.
        $processes += Start-Process $exe -ArgumentList "$windowArgs -logFile `"$(Join-Path (Resolve-Path $OutDir) "$($copy.Name).Player.log")`"" -WorkingDirectory $copy.Path -PassThru
        $processes[-1].PriorityClass = "BelowNormal"
        for ($i = 0; $i -lt 300 -and -not ((Test-Path $log) -and (Select-String -Path $log -Pattern "\[lobby\] Opened|Error loading \[TeamBonk" -Quiet)); $i++) { Start-Sleep -Milliseconds 500 }
        if ((Test-Path $log) -and (Select-String -Path $log -Pattern "Error loading \[TeamBonk" -Quiet)) {
            throw "TeamBonk did not load in the $($copy.Name) copy; see its LogOutput.log."
        }
    }

    # 5. Let it play.
    $start = Get-Date
    $crashes = 0
    $end = $start.AddMinutes($Minutes)
    Write-Host "Session running until $($end.ToString('HH:mm:ss'))."
    while ((Get-Date) -lt $end) {
        # TB_CRASH=<seconds,seconds...>: the last copy is killed then, and started again.
        $crash = @("$env:TB_CRASH" -split ',' | Where-Object { $_ })[$crashes]
        if ($crash -and (Get-Date) -gt $start.AddSeconds([double]$crash)) {
            $crashes++
            Write-Host "Killing the last copy ($crashes)."
            Stop-Process -Id $processes[-1].Id -Force
            Start-Sleep 5
            $copy = @(Get-Copies)[-1]
            Copy-Item (Join-Path $copy.Path "BepInEx\LogOutput.log") (Join-Path $OutDir "$($copy.Name).before$crashes.log")
            $env:TB_REJOIN = "1"
            $processes[-1] = Start-Process (Join-Path $copy.Path "Megabonk.exe") -ArgumentList "$windowArgs -logFile `"$(Join-Path (Resolve-Path $OutDir) "$($copy.Name).Player$crashes.log")`"" -WorkingDirectory $copy.Path -PassThru
        }
        if ($processes[0].HasExited -or -not ($processes | Select-Object -Skip 1 | Where-Object { -not $_.HasExited })) { Write-Warning "The host or every guest exited early."; break }
        if ($CaptureEvery -gt 0) {
            & (Join-Path $PSScriptRoot "capture-game-windows.ps1") -OutDir (Join-Path $OutDir "captures") -HostPath "$HostPath\" | Out-Null
            Start-Sleep $CaptureEvery
        } else { Start-Sleep 10 }
    }
}
finally {
    foreach ($p in $processes) {
        if (-not $p.HasExited) { $null = $p.CloseMainWindow() }
    }
    Start-Sleep 15
    foreach ($p in $processes) {
        if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
    }
    if ($relay) { Stop-Process -Id $relay.Id -Force -ErrorAction SilentlyContinue }

    if (-not $KeepConfigs) {
        foreach ($b in $backups) { Move-Item $b.Backup $b.Path -Force }
        Write-Host "Restored the copies' configs."
    }

    foreach ($copy in Get-Copies) {
        $log = Join-Path $copy.Path "BepInEx\LogOutput.log"
        if (Test-Path $log) { Copy-Item $log (Join-Path $OutDir "$($copy.Name).LogOutput.log") -Force }
    }

    $pattern = '\[bot\]|\[net\]|\[session\]|\[team\]|\[item-fx\]|\[rocket\]|\[report\]|\[endless\]|Lobby is ready|Exception|\[Error'
    $summary = foreach ($copy in Get-Copies) {
        "=== $($copy.Name)"
        $log = Join-Path $OutDir "$($copy.Name).LogOutput.log"
        if (Test-Path $log) { Select-String -Path $log -Pattern $pattern | ForEach-Object { $_.Line } }
    }
    [System.IO.File]::WriteAllLines((Join-Path $OutDir "summary.txt"), [string[]]@($summary))
    Write-Host "Logs and summary in $OutDir"
}
