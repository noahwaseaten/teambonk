<div align="center">

<img src="images/icon.png" alt="TeamBonk" width="128"/>

# TeamBonk

Co-op for **Megabonk**, for up to six players.

**[<kbd>Install</kbd>][Installation]**
**[<kbd>Features</kbd>][Features]**
**[<kbd>Play with friends</kbd>][Playing]**
**[<kbd>FAQ</kbd>][FAQ]**

[![Badge Version]][Releases]
[![Badge Downloads]][Releases]
[![Badge License]][License]

</div>

One shared run: same map, same enemies, same bosses, chests and shrines. XP and gold are shared too, so you level up together,
but everyone builds their own character. You send your friends an invite code and they paste it. You don't need a server and you
don't have to touch your router.

TeamBonk started as [OmniBonk](https://github.com/CEOYap/OmniBonk), which is based on
[Megabonk Together](https://github.com/Fcornaire/megabonk-together).

<img src="docs/images/boss.jpg" alt="Two players fighting Anubis and a ghost boss in the desert"/>

> The pictures here come from test sessions, some of them on older versions. The menus have changed a bit since.

## Requirements

- Megabonk on Steam, on Windows
- [BepInEx 6 for IL2CPP](https://builds.bepinex.dev/projects/bepinex_be) (x64)
- The same TeamBonk version for everyone in the lobby

## Installation

Back up your save first. It's in `%USERPROFILE%\AppData\LocalLow\Ved`, just copy that folder somewhere.

**With r2modman or the Thunderstore Mod Manager:** download `TeamBonk-x.y.z.zip` from the [releases][Releases] and import it as a
local mod. It needs `BepInExPack_IL2CPP` 6.0.788.

**By hand:**

1. Unpack BepInEx into the Megabonk folder, so that `winhttp.dll` is next to `Megabonk.exe`.
2. Start the game once and close it again. The first start takes a few minutes.
3. Unpack `TeamBonk-x.y.z.zip` into the same folder. You should now have `BepInEx\plugins\TeamBonk\TeamBonk.dll`.

Remove OmniBonk or MegabonkTogether first, they can't run next to TeamBonk. Same for MelonLoader: rename its `version.dll` to
`version.dll.off`, and back again when you want your MelonLoader mods.

To uninstall, delete `BepInEx\plugins\TeamBonk`. Your settings are in `BepInEx\config\TeamBonk.cfg`.

## Playing with friends

Choose **Multiplayer** in the main menu, right under Play.

| You want to play | Host | Everyone else |
| --- | --- | --- |
| Over the internet | **Host Game**, then **Copy**, and send the code | **Join Game**, **Paste**, **Join** |
| On the same network | **Host Game** | Click the game under "Games on your network" |
| By IP address | **Host Game**, with UDP port 27015 forwarded | **Join Game**, type `ip:27015`, **Join** |
| With a room code | Set up [your own server](docs/SERVER.md), then **Host Game** | **Join Game**, **Paste**, **Join** |

The invite code contains your IP address, so only send it to people you trust.

Some connections, mostly mobile internet, don't allow direct links. Let somebody else host, and if that fails too you need a room
code. The [guide](docs/GUIDE.md) explains votes, reviving, breaks, reconnecting and all the settings.

## Features

### Your own build

<img src="docs/images/level-up.jpg" alt="The level-up window with three offers" align="right" width="440"/>

- Level-ups, chests and shrines stop the game for the whole team, and each of you picks from your own offers
- On the first stage everyone gets the same offers. After that you have your own luck. Chests are always random
- Whatever one of you has unlocked can show up for all of you during the run. Nobody's save is changed by that
- Shops only concern whoever is in them: the game goes on, and nothing can hurt you in there

<br clear="right"/>

### Votes

<img src="docs/images/vote.jpg" alt="A vote: summon the boss, F1 yes, F2 no" align="right" width="360"/>

Leaving the stage, summoning the boss, cursed and greed shrines and the crypts change the run for everyone, so the team votes.
A small notice slides in, you press <kbd>F1</kbd> or <kbd>F2</kbd>, and the fight goes on meanwhile.

<br clear="right"/>

### Reviving

When you go down, you tap jump to dig yourself out of your grave. A teammate standing in the ring around it is a lot faster, and
every enemy killed in there helps. Medkits and some charge shrines make you quicker at it.

If everybody is down you get a **last stand**: 10 seconds for one of you to dig out. There are two in a run, and the second one is
9 seconds.

### Pointing at things

<img src="docs/images/pings.jpg" alt="Everything you can point at, with its outline" align="right" width="440"/>

Click the middle mouse button on an enemy, chest, shrine or portal and your whole team sees it outlined, with the distance and an
arrow on the minimap. It also works while you're down.

<br clear="right"/>

### End screen

<img src="docs/images/end-screen.jpg" alt="The end screen with the team table" align="right" width="440"/>

Damage, boss damage, kills, crits, biggest hit and revives for every player, so you can argue about who carried.

<br clear="right"/>

### And the rest

- You see your teammates' models, skins, weapons, auras and projectiles. If that's too much, there's an option that fades their attacks
- Open the pause menu, all of you, and the game really stops. It also shows what everyone is building
- If someone's connection drops, the game keeps their place for two minutes and reconnects by itself
- Endless goes through whole maps in the game's order, and every stage is harder than the last
- Enemies and bosses have more health with more players

### Keys

| Key | What it does |
| --- | --- |
| <kbd>F1</kbd> <kbd>F2</kbd> | Vote yes or no |
| <kbd>Middle mouse</kbd> | Point at something |
| <kbd>Jump</kbd> | Dig, while you're down |
| <kbd>Tab</kbd> | Open the map, also while you wait for someone's choice |

You can change the vote and pointing keys in `BepInEx\config\TeamBonk.cfg`. On a controller the interact button does both: tap for
yes, hold for no, and with nothing in reach it points.

## FAQ

**Does it change my save?**
By default nothing you earn in co-op is saved, and your save stays as it was. If you want to keep quests and silver, turn on
**Save progress** under Options in the lobby. Leaderboard uploads are off during co-op.

**Can someone join a run that has already started?**
No, only come back to a run they were in.

**How well is it tested?**
Mostly with two players. Four to six players, a real controller, Linux and the Steam Deck are untested, and the newest version has
often not seen a full run yet. If something breaks, I want to know.

**What gets sent where?**
The game traffic goes straight between you and your friends and isn't encrypted. To make invite codes work, the mod asks a public
STUN server (Google or Cloudflare) for your address, and uses [ntfy.sh](https://ntfy.sh) to tell the host that a friend is joining.
Both can be turned off in the config file.

**Something broke.**
Open an [issue](https://github.com/noahwaseaten/teambonk/issues) with `BepInEx\LogOutput.log` from both players. The log can
contain IP addresses and invite codes, so take those out first.

## Building

You need the .NET 8 SDK and a Megabonk folder with BepInEx in it that you've started once. The mod compiles against files BepInEx
makes from your own copy of the game, so none of those are in this repo.

```powershell
.\scripts\package.ps1 -MegabonkPath "C:\Program Files (x86)\Steam\steamapps\common\Megabonk"
```

This runs the tests and puts the mod and the server in `artifacts\release`. [ARCHITECTURE.md](docs/ARCHITECTURE.md) explains how
everything fits together, and [CONTRIBUTING.md](CONTRIBUTING.md) what to know before you open a pull request.

## Credits

[OmniBonk](https://github.com/CEOYap/OmniBonk) by CEOYap and [Megabonk Together](https://github.com/Fcornaire/megabonk-together) by
Fcornaire did the groundwork, and TeamBonk wouldn't exist without them. It uses [LiteNetLib](https://github.com/RevenantX/LiteNetLib)
and [MemoryPack](https://github.com/Cysharp/MemoryPack), and runs on [BepInEx](https://github.com/BepInEx/BepInEx).

Megabonk is made by vedinad. This is a fan project and has nothing to do with them.

## License

[GPL-2.0](LICENSE), like the projects it's based on. Notices for the libraries are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Made by [@noahwaseaten](https://github.com/noahwaseaten). What changed in each version is in the [changelog](CHANGELOG.md).

<!------- { Summary } ------>
[Installation]: #installation
[Features]: #features
[Playing]: #playing-with-friends
[FAQ]: #faq

<!------- { Links } -------->
[Releases]: https://github.com/noahwaseaten/teambonk/releases
[License]: LICENSE

<!------- { Badges } ------->
[Badge Version]: https://img.shields.io/github/v/release/noahwaseaten/teambonk?color=78D64B&label=Version
[Badge Downloads]: https://img.shields.io/github/downloads/noahwaseaten/teambonk/total?color=2E3036&label=Downloads
[Badge License]: https://img.shields.io/github/license/noahwaseaten/teambonk?color=FFC436&label=License
