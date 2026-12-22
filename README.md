# TeamBonk

Co-op for [Megabonk](https://store.steampowered.com/app/3405340/Megabonk/), for up to six players. One shared run: the same map,
enemies, bosses, chests and shrines. Everyone builds their own character.

- **Play how you like.** Send one invite code to play over the internet: no server, no router settings. Or LAN, an IP address, or your own
  server. No Steamworks involved.
- **Your own build.** XP and gold are shared, so you level up together, and each of you picks your own rewards. Your own XP and gold bonuses still count for you.
- **A fair start.** On the first stage everyone is offered the same level-ups and shrine rewards, and picks their own from them. After that everyone has their own luck. Chests are always a surprise of your own.
- **Pooled unlocks.** What any of you has unlocked can turn up for all of you during the run. Nobody's save is changed.
- **What everyone gets, everyone gets together.** A level-up, chest or shrine freezes the game for the whole team, and each of you chooses from
  your own offers. If someone takes too long, the game picks for them. A shop is only for whoever visits it, so it freezes nobody.
- **You see everything.** Teammates' models, weapons, auras, beams, projectiles and effects show on every screen.
- **Revive each other.** Stand in the ring at a teammate's grave to pull them out, and kill in it for more. Nobody near? They dig themselves out.
- **Big decisions are a team vote.** Leaving the stage, summoning the boss, cursed and greed shrines: a small notice, F1 or F2, and the fight goes on. Your build is never voted on.
- **Point at things.** The middle mouse button outlines an enemy, chest or shrine for the whole team, also while you are down.
- **Everyone has a colour.** Panel, name, minimap, pings, votes, lobby and end screen: you always know who is who.
- **Team break.** When everyone opens the pause menu, the game really stops. The menu also shows what your teammates are building.
- **Tell your attacks from theirs.** An optional setting makes teammates' attacks see-through on your screen. Nothing is hidden.
- **Safe while you shop.** Nothing can hurt you while a window that only you have is open.
- **See who did what.** The end screen compares everyone's damage, boss damage, kills, crits, biggest hit, revives and more.

## Install

Back up your save first: copy the folder `%USERPROFILE%\AppData\LocalLow\Ved`.

**With a mod manager** (r2modman, Thunderstore Mod Manager): import `TeamBonk-1.11.0.zip` as a local mod. It needs
`BepInExPack_IL2CPP` 6.0.788.

**By hand**

1. Unpack [BepInEx 6 for IL2CPP, x64](https://builds.bepinex.dev/projects/bepinex_be) into the Megabonk folder, so that
   `winhttp.dll` sits next to `Megabonk.exe`.
2. Start the game once and close it. The first start takes a few minutes.
3. Unpack `TeamBonk-1.11.0.zip` into the same folder. `BepInEx\plugins\TeamBonk\TeamBonk.dll` should now exist.

Everyone needs the same version of TeamBonk. Remove MegabonkTogether and OmniBonk first; they cannot run next to it.
**MelonLoader** and BepInEx should not run in the same game folder either: if you have MelonLoader, rename its `version.dll`
(next to `Megabonk.exe`) to `version.dll.off`. Renaming it back brings your MelonLoader mods back.

**Uninstall:** delete `BepInEx\plugins\TeamBonk`, and `BepInEx\config\TeamBonk.cfg` if you do not want to keep your settings.

## Play

Choose **Multiplayer** in the main menu, right under Play.

| You want to | Host | Everyone else |
|---|---|---|
| Play on one network | **Host Game** | The game appears under "Games on your network": choose it |
| Play over the internet | **Host Game**, then **Copy**, and send the code to your friends | **Join Game**, **Paste**, **Join** |
| Play by IP address | **Host Game**. Forward UDP port 27015 on your router | **Join Game**, type `your-ip:27015`, **Join** |
| Play with a room code | Set a server under "Online server" ([run your own](docs/SERVER.md)), **Host Game**, **Copy** | **Join Game**, **Paste**, **Join** |

**Invite codes** connect your computers directly. Two kinds of public service help with that, and neither carries the game: STUN servers
(Google, Cloudflare) tell each game its own internet address, and [ntfy.sh](https://ntfy.sh) tells the host's game the address of a friend
who uses the code. If ntfy is out of reach, the friend's game shows a reply code to send back by hand. The code contains your internet
address, so only give it to people you trust. It often stays the same until your provider gives you a new address.

Some connections (mobile networks, some providers) do not allow direct links. Try it with somebody else as the host; if that fails too, you
need a room code, for which you or a friend has to run the [server](docs/SERVER.md). In the same house, use the list on the Multiplayer
screen instead of the code: many routers cannot send a connection back to themselves.

In the lobby you see who is there and what they play. Everyone picks a **Character** and presses **Ready**; then the host picks
the map, and its **Confirm** starts the run. After a defeat or a victory you all return to the same lobby for the next run.
Leaving a run through the pause menu leaves the session.

**When you go down** you watch your teammates (left and right switch between them) and dig yourself out of your grave. The ring
around it goes from red to green; at 100% you are back. The ring is the only border: what is inside counts, jumping included.

- **You dig:** a marker runs along a bar; press jump when it is on the green. Timed well that takes about 17 seconds alone. Hammering
  the button takes about twice as long, holding it a minute.
- **BONK:** four hits in a row freeze the enemies around your grave for a second, which helps whoever is fighting there.
- **Your team pulls:** a teammate in the ring needs about 8 seconds, more of them are faster still. There is no button to hold: they can keep fighting.
- **Souls help:** every enemy killed in the ring sends its soul into the grave, for 2%. A boss killed in it fills it at once.
- **Being rescued pays for both:** with a teammate in the ring you return with full health, and they get a quarter of theirs back. Alone you
  return with half.
- **Falling again** on the same stage digs your grave deeper: 25% more each time, up to double.
- When you return, enemies around you freeze for 3 seconds and nothing can hurt you for 5.

**Last stand:** when everybody is down, the run is not over yet. You have 10 seconds in which digging counts double; if one of you gets out,
it goes on. The next last stand of the run is 2 seconds shorter, and after five there are none left.

Rewards you missed are waiting for you.

**What stops the game, and for whom**

| What | Who decides | Does the game stop? |
|---|---|---|
| Level-up, chest, reward shrine | Everyone picks for their own build | Yes, for all, until everyone has picked (30 seconds at most) |
| Leaving the stage, summoning the boss, cursed shrine, greed shrine | The team votes | No. A notice under the minimap asks, for 10 seconds at most |
| Shop, microwave | Only you | No, but nothing can hurt you in there |

**Taking a break:** the pause menu of one player does not stop the others. When everyone has it open, the game stands still until the first
one closes it; the menu says how many are there. It also lists each teammate's weapons, tomes and items.

**Jumping when a window opens:** a window that takes you by surprise takes no choice for the first second, and not before you let go of jump and the
mouse, so bunny hopping no longer picks something at random. `ChoiceGuardSeconds` in the config file changes the time.

**Away from the keyboard:** whoever lets the time for a choice run out counts as away until they touch a key or the mouse. Until then the team
waits only 6 seconds for them instead of 30, and the game keeps taking the first option.

**Your teammates' panels** say what is going on: DOWN with the progress of the grave, LOW HEALTH, SHOPPING, IN MENU, AWAY or RECONNECTING. The
connection time shows only when it is bad.

**Late in a run** levels come faster and faster. Between two stops for a level-up there is always some time to play: about 5 seconds at
first, up to 20 later on. What comes in meanwhile is chosen in one go. Chests and shrines never wait.

**Voting:** F1 is yes, F2 is no. On a controller, tap the interact button for yes and hold it for no. Using the same altar, portal or shrine yourself is a yes too. It ends as soon as
the result is clear. More than half must agree; with two players, one no is enough. Not answering blocks nobody: when the time is up, it
happens unless there are as many against as for it. Every shrine is a vote of its own. After a no, the same player can
ask for that thing again 15 seconds later. What is asked while a vote is open waits in line: a strip under the notice shows what comes next. The notice shows how far away the thing is, an arrow on the minimap
leads there, and the faces of the team show who said what. On a
controller the button still means the chest or the pot next to you, so take a step away to vote.

**Pointing:** press the middle mouse button (on a controller: the interact button with nothing in reach). Everyone sees your name, what it is
and how far away, and an arrow on the minimap, for 6 seconds. Pointing at what a teammate just pointed at adds your name to it. What you point at gets an outline: red for enemies, which are followed as they
move, yellow for chests, shrines and altars. Bosses, elites and chests near the middle of your screen come before ordinary enemies.

Rewards you had not chosen yet come along to the next stage.

**If your connection drops**, the game keeps your place for two minutes and reconnects by itself; nothing can hurt you meanwhile. If
everyone else has left for good, you can finish the run alone: pausing then really pauses, and choices have no time limit. If the **host**
leaves, the run ends for everyone.

## Settings

The lobby has an **Options** page. The rules of the run are the host's; "Fade teammates' attacks" is everyone's own. The keys for
votes and pointing, and the rest, are in `BepInEx\config\TeamBonk.cfg`.

| Setting | Default | What it does |
|---|---|---|
| `Gameplay/SharedExperience` | on | Shared XP and gold, choosing at the same time. Off: everyone earns their own, and nothing pauses |
| `Gameplay/ChoiceSeconds` | 30 | How long a choice may take (10 to 120) |
| `Gameplay/SameStart` | on | On the first stage everyone is offered the same ("Same start" in the lobby) |
| `Gameplay/ShareUnlocks` | on | Pool everyone's unlocks for the run |
| `Lobby/InstantChests` | off | On: chests give everyone their item without a window or a freeze |
| `Gameplay/AllowSavesDuringNetplay` | off | "Save progress": quests, silver and statistics earned together are saved. Off: your save stays as it was |
| `Network/ServerAddress` | empty | Server for room codes |
| `Network/InviteServers` | Google, Cloudflare | STUN servers for invite codes. Empty: no invite codes |
| `Network/ReplyService` | `https://ntfy.sh` | Lets the host's game know who uses the invite. Empty: reply codes by hand |
| `Network/RelayOnly` | off | As a guest, never show the host your IP address |

Leaderboard uploads are switched off during co-op.

## Known limits

- Tested on Windows with three copies of the game on one PC. Not tested with four to six players, between two homes over the
  internet (invite codes were tested with simulated routers), with a real controller, or on Linux and Steam Deck.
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
