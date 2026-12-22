# TeamBonk

Co-op for [Megabonk](https://store.steampowered.com/app/3405340/Megabonk/), for up to six players. One shared run: the same map,
enemies, bosses, chests and shrines. Everyone builds their own character.

- **Play how you like.** LAN, by IP address, or with a room code. No Steamworks involved.
- **Your own build.** XP and gold are shared, so you level up together, and each of you picks your own rewards. Your own XP and gold bonuses still count for you.
- **Pooled unlocks.** What any of you has unlocked can turn up for all of you during the run. Nobody's save is changed.
- **Nobody holds you up.** If someone takes too long to choose, the game picks for them. Shops pause nobody.
- **You see everything.** Teammates' models, weapons, auras, beams, projectiles and effects show on every screen.
- **Revive each other.** Open a teammate's coffin and beat their ghost.

## Install

Back up your save first: copy the folder `%USERPROFILE%\AppData\LocalLow\Ved`.

**With a mod manager** (r2modman, Thunderstore Mod Manager): import `TeamBonk-1.0.0.zip` as a local mod. It needs
`BepInExPack_IL2CPP` 6.0.788.

**By hand**

1. Unpack [BepInEx 6 for IL2CPP, x64](https://builds.bepinex.dev/projects/bepinex_be) into the Megabonk folder, so that
   `winhttp.dll` sits next to `Megabonk.exe`.
2. Start the game once and close it. The first start takes a few minutes.
3. Unpack `TeamBonk-1.0.0.zip` into the same folder. `BepInEx\plugins\TeamBonk\TeamBonk.dll` should now exist.

Everyone needs the same version of TeamBonk. Remove MegabonkTogether and OmniBonk first; they cannot run next to it.
**MelonLoader** and BepInEx should not run in the same game folder either: if you have MelonLoader, rename its `version.dll`
(next to `Megabonk.exe`) to `version.dll.off`. Renaming it back brings your MelonLoader mods back.

**Uninstall:** delete `BepInEx\plugins\TeamBonk`, and `BepInEx\config\TeamBonk.cfg` if you do not want to keep your settings.

## Play

Choose **Multiplayer** in the main menu, right under Play.

| You want to | Host | Everyone else |
|---|---|---|
| Play on one network | **Host Game** | The game appears under "Games on your network": choose it |
| Play by IP address | **Host Game**, then **Copy**. Forward UDP port 27015 on your router | **Join Game**, **Paste**, **Join** |
| Play with a room code | Set a server under "Online server" ([run your own](docs/SERVER.md)), **Host Game**, **Copy** | **Join Game**, **Paste**, **Join** |

There is no public server: room codes need one that you or a friend runs.

In the lobby you see who is there and what they play. Everyone picks a **Character** and presses **Ready**; then the host picks
the map, and its **Confirm** starts the run. After a defeat or a victory you all return to the same lobby for the next run.
Leaving a run through the pause menu leaves the session.

**When you go down** you watch your teammates (left and right switch between them) until one of them opens your coffin. That
lets out your ghost. You are back as soon as it is beaten, or after 30 seconds at the latest, since it fades by itself.
Rewards you missed are waiting for you. When everybody is down, the run is over.

If your connection drops, the game keeps your place and reconnects by itself. If the **host** leaves, the run ends for everyone.

## Settings

The host's lobby has an **Options** page; only the host's choices count. The rest is in `BepInEx\config\TeamBonk.cfg`.

| Setting | Default | What it does |
|---|---|---|
| `Gameplay/SharedExperience` | on | Shared XP and gold, choosing at the same time. Off: everyone earns their own, and nothing pauses |
| `Gameplay/ChoiceSeconds` | 30 | How long a choice may take (10 to 120) |
| `Gameplay/ShareUnlocks` | on | Pool everyone's unlocks for the run |
| `Lobby/SkipChestAnimation` | on | Chests give their item without a window |
| `Gameplay/AllowSavesDuringNetplay` | off | "Save progress": quests, silver and statistics earned together are saved. Off: your save stays as it was |
| `Network/ServerAddress` | empty | Server for room codes |
| `Network/RelayOnly` | off | As a guest, never show the host your IP address |

Leaderboard uploads are switched off during co-op.

## Known limits

- Tested on Windows with three copies of the game on one PC. Not tested with four to six players, over the real internet,
  with a real controller, or on Linux and Steam Deck.
- Entering a room code needs a keyboard, or **Paste**.
- Traffic is not encrypted, and the host is trusted: play with people you know.
- A player cannot join a run that has already started, except to come back to their own place.

If something breaks, `BepInEx\LogOutput.log` from both players shows what happened.

## Build it yourself

You need the .NET 8 SDK or newer and a Megabonk folder with BepInEx in it, started once.

```
powershell -File scripts/package.ps1 -MegabonkPath "C:\Program Files (x86)\Steam\steamapps\common\Megabonk"
```

This runs the tests and puts the mod and the server into `artifacts/release`. How it all works:
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). What has been tested: [docs/CHECKLIST.md](docs/CHECKLIST.md).

## Licence and credits

GPL-2.0, see [LICENSE](LICENSE). TeamBonk is built on **OmniBonk** by CEOYap, which is based on **Megabonk Together** by
Fcornaire. Without their work this would not exist. Details: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
