<div align="center">

<h1><img src="images/wordmark.png" alt="TeamBonk" width="560"/></h1>

**Play Megabonk with up to five friends. One run, and everyone brings their own build.**

[![Download TeamBonk for Windows][Badge Download]][Download]

**[<kbd>Install</kbd>][Installation]**
**[<kbd>Features</kbd>][Features]**
**[<kbd>FAQ</kbd>][FAQ]**

[![Badge Version]][Releases]
[![Badge License]][License]

</div>

You drop into the same map, share the XP and gold, and level up at the same moment. Then everyone picks something different and it
gets out of hand together. When a friend goes down you stand on their grave until they climb back out, and when all of you go down
there are ten seconds to save the run.

<img src="docs/images/boss.jpg" alt="Two players fighting Anubis and a ghost boss in the desert"/>

- **Nobody dies while picking an upgrade.** Level-ups, chests and shrines freeze the game for the whole team
  while everyone picks. If someone falls asleep, the game picks for them.
- **The big calls are a team vote.** When somebody wants to wake the boss or use a greed shrine, a small notice pops up. You
  left click for yes or right click for no, and keep fighting.
- **Your friends don't need your unlocks.** What one of you has unlocked can show up for everyone during the run.
- **Dead players still have something to do.** You dig yourself out, teammates speed it up, and every enemy killed on the grave
  helps.
- **The game knows you're a team.** Enemies and bosses get more health for every extra player. With **Duo shrines** on, two players
  charge shrines, pylons and boss lamps twice as fast.
- **You see your friends' builds in action:** their skins, weapons, auras and projectiles. If it gets too
  much, one option fades their attacks.
- **There are quests for the team.** Charge shrines side by side, open the chests your friends point at, win without a weapon in common:
  the Quests screen has a **Team** tab with 12 of them.
- **Join through Steam or with a code.** Invite your Steam friends from the lobby, or send them a code to paste. You don't have to open
  any ports.

<img src="docs/images/team-quests.jpg" alt="The Team tab in the Quests screen, with twelve quests and their silver"/>

The menus are made from Megabonk's own windows, so it looks like it came with the game.

> The pictures here come from test sessions, some of them on older versions. The menus have changed a bit since.

## Installation

You need Megabonk on Steam and Windows, and everyone needs the same TeamBonk version. Back up your save first: copy the folder
`%USERPROFILE%\AppData\LocalLow\Ved` somewhere safe.

### The easy way

1. Download **[TeamBonk-with-BepInEx.zip][Download]**. Everything you need is in it.
2. In Steam, right-click Megabonk, then **Manage** > **Browse local files**.
3. Extract the whole zip into that folder, so that `winhttp.dll` is next to `Megabonk.exe`.
4. Start the game. The first start takes a few minutes and needs internet. After that there's a **Multiplayer** button under Play.

When a new version is out, the Multiplayer screen shows it with an **Update** button. Press it and restart the game. Versions before
2.0 don't have the button: do the steps above again and overwrite the old files.

### With a mod manager, or if you already have BepInEx

Get `TeamBonk-x.y.z.zip` from the [releases][Releases]. Import it as a local mod in r2modman or the Thunderstore Mod Manager (it
needs `BepInExPack_IL2CPP` 6.0.788), or extract it into your Megabonk folder.

### Other mods

Other co-op mods can't run next to TeamBonk, so remove them first. BepInEx and MelonLoader don't go together either: rename
MelonLoader's `version.dll` to `version.dll.off`, and back when you want those mods again.

To uninstall, delete `BepInEx\plugins\TeamBonk`. Your settings are in `BepInEx\config\TeamBonk.cfg`.

## Playing with friends

Choose **Multiplayer** in the main menu, right under Play.

| You want to play | Host | Everyone else |
| --- | --- | --- |
| Through Steam | **Host Game**, **Invite**, **Choose Friends** | Accept the invite, or press **Join** next to the host's name |
| With a code | **Host Game**, **Invite**, **Copy**, and send the code | **Join With Code**, **Paste**, **Join** |
| On the same network | **Host Game** | Press **Join** next to "On your network" |
| By IP address | **Host Game**, with UDP port 27015 forwarded | **Join With Code**, type `ip:27015`, **Join** |
| With a room code | Set up [your own server](docs/SERVER.md), then **Host Game** | **Join With Code**, **Paste**, **Join** |

The code contains your IP address, so only send it to people you trust. Every lobby gets a new one.

Some connections, mostly mobile internet, don't allow direct links with a code. Use Steam then, or let somebody else host. The [guide](docs/GUIDE.md) explains votes, reviving, breaks, reconnecting and all the settings.

## Features

### Your own build

<img src="docs/images/level-up.jpg" alt="The level-up window with three offers" align="right" width="440"/>

- Everyone picks from their own offers. On the first stage they're the same for all of you, so nobody starts out ahead. After
  that you have your own luck
- Chests cost the same for everyone and give everyone the same rarity, but each player gets a random item
- Shops don't stop the others. The game goes on, and nothing can hurt you in there
- If you were down when a reward came, it's saved for you

<br clear="right"/>

### Votes

<img src="docs/images/vote.jpg" alt="A vote: summon the boss, yes or no" align="right" width="360"/>

Leaving the stage, summoning the boss, cursed and greed shrines and the crypts change the run for everyone, so the team votes.
The notice sits under the minimap and shows who asked, how far away it is and who said what. If two of you ask for something, the
second one waits in line.

<br clear="right"/>

### Reviving

When you go down, you tap jump to dig yourself out of your grave. A teammate standing in the ring around it is a lot faster, and
every enemy killed in there helps. Medkits and some charge shrines make you quicker at it.

If everybody is down you get a last stand, 10 seconds for one of you to dig out. You get two in a run, and the second is a second
shorter.

### Pointing at things

<img src="docs/images/pings.jpg" alt="Everything you can point at, with its outline" align="right" width="440"/>

Click the middle mouse button on an enemy, chest, shrine or portal and your whole team sees it outlined, with the distance and an
arrow on the minimap. It also works while you're down.

<br clear="right"/>

### End screen

<img src="docs/images/end-screen.jpg" alt="The end screen with the team table" align="right" width="440"/>

Damage, boss damage, kills, crits, biggest hit and revives for every player, so you can argue about who carried. Your last 10 runs
stay under **Past Runs** on the Multiplayer screen.

<br clear="right"/>

### And the rest

- When all of you have the pause menu open, the game stops. The menu also shows what everyone is building
- With **Item trading** on, everyone can give a teammate one item per stage from the pause menu
- If someone's connection drops, the game keeps their place for two minutes and reconnects by itself
- Endless goes through whole maps in the game's order, and every stage is harder than the last
- After a run you're all back in the same lobby
- You can also play on your home network or by IP address, or run [your own server](docs/SERVER.md)

### Keys

| Key | What it does |
| --- | --- |
| Left click, right click | Vote yes or no (<kbd>F1</kbd> and <kbd>F2</kbd> if you turn mouse voting off in the settings) |
| <kbd>Middle mouse</kbd> | Point at something |
| <kbd>Jump</kbd> | Dig, while you're down |
| <kbd>Tab</kbd> | Open the map, also while you wait for someone's choice |

You can change the vote and pointing keys in `BepInEx\config\TeamBonk.cfg`. On a controller the interact button does both: tap for
yes, hold for no, and with nothing in reach it points.

## FAQ

**Does it change my save?**
By default nothing you earn in co-op is saved, and your save stays as it was. If you want to keep quests and silver, turn on
**Save progress** under Options in the lobby. Co-op runs never go to the leaderboards.

**Can someone join a run that has already started?**
No, only come back to a run they were in.

**How well is it tested?**
Mostly with two players. Four to six players, a real controller, Linux and the Steam Deck are untested, and the newest version has
often not seen a full run yet. Joining through Steam is new in 2.0 and hasn't been tried between two accounts.

**What gets sent where?**
With a code, the game traffic goes straight between you and your friends and isn't encrypted. Through Steam it uses Steam's network. To make invite codes work, the mod asks a public
STUN server (Google or Cloudflare) for your address, and uses [ntfy.sh](https://ntfy.sh) to tell the host that a friend is joining.
Both can be turned off in the config file. Once per start it asks GitHub whether there's a new version, and that can be turned off too.

**Something broke.**
Open an [issue](https://github.com/noahwaseaten/teambonk/issues) with `BepInEx\LogOutput.log` from both players. The log can
contain IP addresses and invite codes, so take those out first.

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

Megabonk is made by vedinad. This is a fan project and has nothing to do with them.

## License

[GPL-2.0](LICENSE), like the projects it's based on. Notices for the libraries are in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Made by [@noahwaseaten](https://github.com/noahwaseaten).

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
