<div align="center">

<h1><img src="images/wordmark.png" alt="TeamBonk" width="560"/></h1>

**Online co-op for Megabonk, up to six players**

[![Download TeamBonk for Windows][Badge Download]][Download]

**[<kbd>Install</kbd>][Installation]**
**[<kbd>Features</kbd>][Features]**
**[<kbd>FAQ</kbd>][FAQ]**

[![Badge Version]][Releases]
[![Badge License]][License]

</div>

TeamBonk lets you play the whole game with your friends. You're all on the same map against the same enemies, you share the XP and gold, and you go
through every stage and boss together. Chests, shrines, pylons, crypts, quests and the end screen work for a team too.

Everyone needs the mod, in the same version.

<img src="docs/images/boss.jpg" alt="Two players fighting Anubis and a ghost boss in the desert"/>

## Installation

You need Megabonk on Steam and Windows, and everyone needs the same TeamBonk version.

### The easy way

1. Download **[TeamBonk-with-BepInEx.zip][Download]**. Everything you need is in it.
2. In Steam, right-click Megabonk, then **Manage** > **Browse local files**.
3. Extract the whole zip into that folder, so that `winhttp.dll` is next to `Megabonk.exe`.
4. Start the game. The first start takes a few minutes and needs internet. After that there's a **Multiplayer** button under Play.

When a new version is out, the Multiplayer screen and the lobby show it with an **Update** button. Press it and restart the game. Versions before
2.0 don't have the button: do the steps above again and overwrite the old files.

### With a mod manager, or if you already have BepInEx

Get `TeamBonk-x.y.z.zip` from the [releases][Releases]. Import it as a local mod in r2modman or the Thunderstore Mod Manager (it
needs `BepInExPack_IL2CPP` 6.0.788 or newer), or extract it into your Megabonk folder.

### Other mods

Mods that add characters, weapons and items work too, as long as everyone has the same ones as the host. If something is different, the
game shows you what when you join. Mods that only change your own screen, like a stat display or a minimap, don't have to match.

Other co-op mods can't run next to TeamBonk, so remove them first. BepInEx and MelonLoader don't go together either: rename
MelonLoader's `version.dll` to `version.dll.off`, and back when you want those mods again.

To uninstall, delete `BepInEx\plugins\TeamBonk`. Your settings are in `BepInEx\config\TeamBonk.cfg`.

## Playing with friends

Choose **Multiplayer** in the main menu, right under Play.

| You want to play | Host | Everyone else |
| --- | --- | --- |
| With Steam friends | **Host Game**, **Invite**, **Choose Friends** | Accept the invite, or press **Join** next to the host's name |
| With anyone on Steam, like your viewers | **Host Game**, **Invite**, **Copy**, and send the code | **Join With Code**, **Paste**, **Join** |

Everything goes through Steam's relays, so nobody in the lobby can see your IP address, and there's none in the code. Everyone has their
Steam name. The host can remove somebody in the lobby or from the pause menu during a run. They can't come back, and the code changes.

### Without Steam

If one of you plays without Steam, everybody else turns **Steam only** off in the game's Settings, under TeamBonk. It's off by itself for
whoever starts the game without Steam. You can then also play these ways:

| You want to play | Host | Everyone else |
| --- | --- | --- |
| With an IP code | **Host Game**, **Invite**, **Copy**, and send the code | **Join With Code**, **Paste**, **Join** |
| On the same network | **Host Game** | Press **Join** next to their name |
| By IP address | **Host Game**, with UDP port 27015 forwarded | **Join With Code**, type `ip:27015`, **Join** |
| With a room code | Set up [your own server](docs/SERVER.md), then **Host Game** | **Join With Code**, **Paste**, **Join** |

These codes contain your IP address, so only send them to people you trust. In the lobby, players on Steam have their Steam picture and
the Steam icon, and the others have the TeamBonk icon. Some connections, mostly mobile internet, don't allow direct links.

The [guide](docs/GUIDE.md) explains votes, reviving, breaks, reconnecting and all the settings.

## Features

### What you share

- The map, the enemies, XP and gold. You level up at the same time
- Level-ups, chests and shrines stop the game for everyone until the last one has picked. If somebody takes too long, the game
  picks for them. The host can turn that off with **Never pause**, and then you pick whenever you like
- Chests cost the same for all of you and have the same rarity for all of you. Which item you get is random
- Charge shrines offer all of you the same, so a golden one is legendary for the whole team
- Shrines, pylons and boss lamps charge faster with every player in them (the **Duo shrines** option)
- A Beacon heals the whole team, and so does a campfire
- Key, Wrench, Pumpkin, Old Mask, Za Warudo and Speed Boi work for all of you, whoever has them
- What one of you has unlocked can show up for everyone during the run
- The Team Bonk. Your kills fill one circle together, and when it's full one of you starts it. The others have 5 seconds to join, then a
  hammer comes down on each of you. It hits harder with every player who joins, gets you back up if you're down, and gives you full health and Rage
- The parts of the map that a teammate uncovers

<img src="docs/images/team-quests.jpg" alt="The Team tab in the Quests screen, with quests and their silver"/>

### What's your own

<img src="docs/images/level-up.jpg" alt="The level-up window with three offers" align="right" width="440"/>

- Your build. The offers on the first stage are the same for everyone, after that each of you has their own luck
- Shops. The others play on while you're in one
- Your skin, weapons, auras and projectiles, and everyone sees them. If it's too much, you can fade your teammates' attacks
- Your picks, also while you're down. You don't have to wait until you're back

With **Item trading** on, you can give a teammate one item per stage from the pause menu. **Team quests** adds 19 quests for playing
together to your Quests screen.

<br clear="right"/>

### Just the original game

If you want plain Megabonk with your friends, the host turns on **Original game** in the lobby's options. Digging, last stands,
team quests and shared unlocks are off then, and so are Same start, Duo shrines, Endless and Item trading. You can also turn off just
the Team Bonk, the last stands or the harder final swarm. Everyone gets
their own luck in chests. If you go down, a teammate standing in the ring gets you out, and if everybody is down the run is over.

### Votes

<img src="docs/images/vote.jpg" alt="A vote at a cursed shrine: 2 bosses or 1 boss" align="right" width="360"/>

The team votes before somebody leaves the stage, summons the boss, opens a crypt or uses a cursed or greed shrine. The
card shows two choices, like "2 bosses" or "1 boss". Hold left click for the left one or right click for the right one, and keep playing
meanwhile. Everyone's face moves to what they picked. If two of you ask for something, the second vote comes after the first.

<br clear="right"/>

### Dying

<img src="docs/images/revive.jpg" alt="A teammate standing in the orange ring around a grave, which is 42% full" align="right" width="440"/>

When you go down you leave a grave with a ring around it, and the ghost of your character next to it grows while the ring fills. Tap
left click to dig yourself out. It goes a lot faster with teammates in the ring, and every enemy killed in there helps. Medkits and
some charge shrines speed it up as well.

If everybody is down, you have 10 seconds for one of you to dig out. That works twice in a run.

<br clear="right"/>

### Pointing at things

<img src="docs/images/pings.jpg" alt="Everything you can point at, with its outline" align="right" width="440"/>

Middle click an enemy, chest, shrine or portal and your team sees it outlined, with the distance and an arrow on the minimap. You can
do that while you're down, too.

<br clear="right"/>

### After the run

<img src="docs/images/end-screen.jpg" alt="The end screen with the team table" align="right" width="440"/>

The end screen shows damage and kills for every player, and boss damage, crits, biggest hit and revives when you point at one. Your last 10 runs are under
**Past Runs** on the Multiplayer screen with the same details, and all of you are back in the same lobby.

<br clear="right"/>

### Other things

- The game pauses when all of you have the pause menu open. That menu also shows what everyone is building
- If someone loses the connection, their place is kept for two minutes and they reconnect by themselves
- If someone's game crashes, they can go back into the run and keep their build
- Endless goes through whole maps in the game's order, and each stage is harder than the one before. From the second map on, bosses get more health when your team beats them fast, and less again after a long fight
- The menus are built from Megabonk's own windows and buttons

The pictures are from test sessions, some of them on older versions, so a few menus look different now.

### Keys

| Key | What it does |
| --- | --- |
| Hold left click, hold right click | Pick the left or right choice in a vote (<kbd>F1</kbd> and <kbd>F2</kbd> if you turn mouse voting off in the settings) |
| <kbd>Right mouse</kbd> | Aim, with any weapon: tap for on and off, or hold. Your weapons go for the enemy in the yellow frame. Also works when you play alone |
| <kbd>F</kbd> | Start the Team Bonk, or join it |
| <kbd>Middle mouse</kbd> | Point at something |
| <kbd>Left click</kbd> | Dig, while you're down |
| <kbd>Q</kbd> <kbd>E</kbd> | Switch between teammates, while you're down |
| <kbd>Tab</kbd> | Open the map, also while you wait for someone's choice |
| <kbd>/</kbd> | Commands: `/afk`, `/stuck`, `/ping`, `/code`, `/fade`, `/cards`, `/report` ([what they do](docs/GUIDE.md#commands)) |

You can change the pointing and Team Bonk keys in the game's Settings, under TeamBonk, and the vote keys in `BepInEx\config\TeamBonk.cfg`. On a controller the interact button does all of
them: hold for the left choice in a vote, tap for the right one. With nothing in reach a tap points, and holding it is for the Team Bonk.

## FAQ

**Does it change my save?**
You keep the quests, silver and unlocks you earn in co-op. If you don't want that, turn off **Save progress** under Options in the lobby,
and your save goes back to how it was before the run. Co-op runs never go to the leaderboards.

When you start the game, TeamBonk copies your saves to `%USERPROFILE%\AppData\LocalLow\Ved\Megabonk\TeamBonk Backups` if they changed
since the last time. It keeps the newest 20 copies and the very first one. To go back to one, close the game and copy what's in it over
the `Saves` folder next to it.

**Can someone join a run that has already started?**
No, only come back to a run they were in.

**How well is it tested?**
Mostly with two players. Four to six players, a real controller, Linux and the Steam Deck are untested.

**What gets sent where?**
The game traffic goes through Steam's network, which encrypts it. Players in your lobby can see which Steam account you play with.

With **Steam only** off, an IP code connects you and your friends directly, and that isn't encrypted. The mod then asks a public STUN server
(Google or Cloudflare) for your address, and uses [ntfy.sh](https://ntfy.sh) to tell the host that a friend is joining. At the start and after every run it asks GitHub (or Thunderstore, if a mod manager
installed it) whether there's a new version, and that can be turned off too.

**Something broke.**
Press **Report a problem** in the game's Settings, under TeamBonk. It copies your log without names, IP addresses and codes, and opens
the page to paste it into. If you can, get one from the host too. The same text is in `BepInEx\TeamBonk-report.txt`.

## Building

You need the .NET 8 SDK and a Megabonk folder with BepInEx in it that you've started once. The mod compiles against files BepInEx
makes from your own copy of the game, so none of those are in this repo.

```powershell
.\scripts\package.ps1 -MegabonkPath "C:\Program Files (x86)\Steam\steamapps\common\Megabonk"
```

This runs the tests and puts the mod and the server in `artifacts\release`. If you want to change something, read
[ARCHITECTURE.md](docs/ARCHITECTURE.md) and [CONTRIBUTING.md](CONTRIBUTING.md) first.

## Credits

[OmniBonk](https://github.com/CEOYap/OmniBonk) by CEOYap and [Megabonk Together](https://github.com/Fcornaire/megabonk-together) by
Fcornaire are what TeamBonk started from, and a lot of their code is still in here. It also uses
[LiteNetLib](https://github.com/RevenantX/LiteNetLib) and [MemoryPack](https://github.com/Cysharp/MemoryPack), and runs on [BepInEx](https://github.com/BepInEx/BepInEx).
The clock you hear in a last stand is by [Paul368](https://freesound.org/s/264065).

Much of the code was written with Claude, an AI assistant.

Megabonk is made by vedinad. This is a fan project and has nothing to do with them.
Steam and the Steam logo are trademarks of Valve Corporation, which has nothing to do with it either.

## License

[GPL-2.0](LICENSE), like the projects it's based on. Notices for the libraries are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Made by

Noah ([@noahwaseaten](https://github.com/noahwaseaten)), in Sofia. Everything else I make is on [noahwaseaten.com](https://noahwaseaten.com).

<!------- { Summary } ------>
[Installation]: #installation
[Features]: #features
[FAQ]: #faq

<!------- { Links } -------->
[Download]: https://github.com/noahwaseaten/teambonk/releases/latest/download/TeamBonk-with-BepInEx.zip
[Releases]: https://github.com/noahwaseaten/teambonk/releases
[License]: LICENSE

<!------- { Badges } ------->
[Badge Version]: https://img.shields.io/github/v/release/noahwaseaten/teambonk?color=78D64B&label=Version
[Badge Download]: https://img.shields.io/badge/Download-TeamBonk_for_Windows-FF8A1F?style=for-the-badge&labelColor=2E3036
[Badge License]: https://img.shields.io/github/license/noahwaseaten/teambonk?color=FFC436&label=License
