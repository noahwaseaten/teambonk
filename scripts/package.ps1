<#
Builds what players and server owners download, into artifacts/release:
  TeamBonk-<version>.zip          the mod, for mod managers or for unzipping into the game folder
  TeamBonk-<version>-Thunderstore.zip   the same without the code that installs updates
  TeamBonk-Server-<version>.zip   the optional room-code server (needs the .NET 8 runtime)

-MegabonkPath is a Megabonk folder with BepInEx in it, started once so that BepInEx/interop exists. Nothing there is changed.
#>
param([Parameter(Mandatory)] [string] $MegabonkPath, [switch] $SkipTests)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$out = Join-Path $repo "artifacts\release"
$version = ([xml](Get-Content "$repo\src\plugin\TeamBonk.Plugin.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (Test-Path $out) { Remove-Item $out -Recurse -Force -Confirm:$false }

function Invoke-Dotnet { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed" } }

# CI=true: never copy the build into a game folder.
$env:CI = "true"
# The build folder, and with it the builder's user name, stays out of the files.
$private = @("-p:PathMap=$repo=/teambonk", "-p:DebugType=none")
if (-not $SkipTests) { Invoke-Dotnet test "$repo\tests\TeamBonk.Tests" -c Release --nologo -v q }
Invoke-Dotnet build "$repo\src\plugin" -c Release --no-incremental --nologo -v q "-p:MegabonkPath=$MegabonkPath" $private -o "$out\build"
Invoke-Dotnet publish "$repo\src\server" -c Release --nologo -v q -p:UseAppHost=false $private -o "$out\server"

# The test bot and loadouts are Debug-only; make sure none of it reaches players.
$dll = [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$out\build\TeamBonk.dll"))
$dllShifted = [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes("$out\build\TeamBonk.dll"), 1, ([IO.File]::ReadAllBytes("$out\build\TeamBonk.dll")).Length - 1)
foreach ($word in "BotMode", "TestWeapons", "test-saves", "127.0.0.1") {
    if ($dll.Contains($word) -or $dllShifted.Contains($word)) { throw "Release build contains '$word'" }
}

$mod = New-Item -ItemType Directory -Force "$out\mod\BepInEx\plugins\TeamBonk"
foreach ($file in "TeamBonk.dll", "TeamBonk.Common.dll", "LiteNetLib.dll", "MemoryPack.Core.dll") { Copy-Item "$out\build\$file" $mod }
Copy-Item "$repo\LICENSE", "$repo\THIRD-PARTY-NOTICES.md", "$repo\CHANGELOG.md", "$repo\images\icon.png" "$out\mod"
# The page on Thunderstore, which shows no pictures from inside the package and no links relative to it.
Copy-Item "$repo\docs\THUNDERSTORE.md" "$out\mod\README.md"
@{
    name = "TeamBonk"; version_number = "$version"; website_url = "https://github.com/noahwaseaten/teambonk"
    description = "Online co-op (coop) multiplayer mod for Megabonk: play the whole game with friends, up to 6 players. Shared XP and gold, same map and bosses, revives, votes, pings and team quests. Join through Steam or with an invite code."
    dependencies = @("BepInEx-BepInExPack_IL2CPP-6.0.788")
} | ConvertTo-Json | ForEach-Object { [IO.File]::WriteAllText("$out\mod\manifest.json", $_) }

Copy-Item "$repo\LICENSE", "$repo\THIRD-PARTY-NOTICES.md", "$repo\docs\SERVER.md" "$out\server"

# tar, not Compress-Archive: Windows PowerShell 5.1 writes backslashes into zips, which mod managers on Linux misread.
& "$env:SystemRoot\System32\tar.exe" -a -c -f "$out\TeamBonk-$version.zip" -C "$out\mod" @((Get-ChildItem "$out\mod").Name)
# Packages on Thunderstore may not be able to update themselves.
Invoke-Dotnet build "$repo\src\plugin" -c Release --no-incremental --nologo -v q "-p:MegabonkPath=$MegabonkPath" -p:Thunderstore=true $private -o "$out\build-thunderstore"
Copy-Item "$out\mod" "$out\thunderstore" -Recurse
foreach ($file in "TeamBonk.dll", "TeamBonk.Common.dll") {
    Copy-Item "$out\build-thunderstore\$file" "$out\thunderstore\BepInEx\plugins\TeamBonk" -Force
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$out\build-thunderstore\$file")).Contains("PluginFiles")) { throw "$file for Thunderstore can still update itself" }
}
& "$env:SystemRoot\System32\tar.exe" -a -c -f "$out\TeamBonk-$version-Thunderstore.zip" -C "$out\thunderstore" @((Get-ChildItem "$out\thunderstore").Name)
& "$env:SystemRoot\System32\tar.exe" -a -c -f "$out\TeamBonk-Server-$version.zip" -C "$out\server" @((Get-ChildItem "$out\server").Name)
Get-ChildItem $out -Filter *.zip | Select-Object Name, Length, @{ n = "SHA256"; e = { (Get-FileHash $_.FullName).Hash } } | Format-List
