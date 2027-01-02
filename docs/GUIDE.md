# Guide

The longer version of the [README](../README.md), for when you want to know how something works in a run.

## Connecting

The mod plays through Steam's relays. Nobody in the lobby can see anybody's IP address, and you have your Steam name and picture.

- **Friends:** press **Invite** in the lobby and then **Choose Friends**, or let them press **Join** next to your name on their Multiplayer
  screen. They don't need a code.
- **Anyone else on Steam:** send them the code from the **Invite** window. It starts with TS and contains your Steam account and a key for
  this lobby. Every lobby gets a new key, and so does yours when you remove somebody. The code stays hidden until you press **Show**, in case
  you're streaming.

Somebody you removed can't come back to that lobby, and people you blocked on Steam can't get in with a code. Everyone you played with is in
Steam's list of recent players, where you can block or report them.

### Without Steam

The mod turns **Steam only** on the first time you start the game with Steam. If somebody in your group plays without it, everybody else
turns that off in the game's Settings, under TeamBonk. It counts from the next lobby you host or join. Players on the same
network then see each other's lobbies, and codes start with TB and connect your computers directly.

A public STUN server (Google or Cloudflare) tells each game its own internet address, and [ntfy.sh](https://ntfy.sh) tells the host's game the
address of the friend who uses the code. The run itself never goes through either of them. If ntfy is down, your friend gets a reply code to
send back to you: copy it from the chat and a **Paste Reply** button appears in the lobby.

A TB code contains your internet address, so only give it to people you trust. Every lobby gets a new code and the old one stops working.
In the lobby, players on Steam have their Steam picture and the Steam icon, and the others have the TeamBonk icon.

In the same house, use the list on the Multiplayer screen and not the code. Many routers can't send a connection back to themselves.

If a direct link doesn't work with either of you as the host, you need a room code, and for that one of you has to run the
[server](SERVER.md).

## The lobby

You see who is there, what they play and their rank with that character. Everyone picks a **Character** and presses **Ready**. Then
the host picks the map, and **Confirm** starts the run. The host can remove somebody with the red X on their card, and they can't
come back to that lobby. During a run the same X is on the teammates in the host's pause menu. Unlocks, Quests and Shop open from here too, and what you buy counts for the
next run.

After a run you're all back in the same lobby. For the same map again, press **Play Again** on the end screen: once everyone has pressed it,
the next run starts. Leaving through the pause menu leaves the session, and if the host leaves, the run
ends for everyone.

## What stops the game

| What | Who decides | Does the game stop? |
| --- | --- | --- |
| Level-up, chest, reward shrine | Everyone, for their own build | Yes, until everyone has picked (30 seconds at most). No with Never pause on |
| Stonks, Rage, Shield, Haste, Magnet, Time Freeze | The whole team, whoever picks it up | No |
| Next stage, boss, cursed shrine, greed shrine, crypts | The team votes | No |
| Shop, microwave | Only you | No, but nothing can hurt you in there |

If the time runs out, the game takes the first option for you. While you wait for the others you can look around and open the map.

A window that catches you by surprise takes no choice for the first second, and not before you let go of jump, so bunny hopping
doesn't pick something at random. `ChoiceGuardSeconds` in the config file changes that time.

Late in a run levels come very fast. There are always some seconds of fighting between two level-up stops, 5 at first and up to 20
later, and whatever comes in meanwhile is chosen in one go.

If you're down, you pick together with the others, and the game waits for you like for anyone else. With Never pause on you open a
reward with jump instead (on a controller with the interact button).

### Items that work for the team

Your items are your own, but some of them change something that everyone shares:

- **Beacon, Pumpkin, Old Mask:** the extra shrines, pots and elites are there no matter who has the item. A charged Beacon shrine heals everyone
- **Wrench:** charge shrines fill faster for all of you. The better rewards are only for the owner
- **Key:** a chest is free for everyone or for nobody
- **Campfire:** heals whoever stands in its ring
- **Za Warudo, Speed Boi:** time stops or slows down for all of you
- **Echo Shard:** the extra XP comes from the owner's kills, and with Shared XP everyone gets it

If several of you have the same one, whoever has the most counts. They don't add up.

### Never pause

With **Never pause** on in the lobby's options, picking a reward doesn't stop the game for anyone.

- Level-ups and your teammates' chests and shrines wait for you. A card over your items shows how many there are
- Press the interact button (<kbd>E</kbd>) with nothing in reach to open them
- Chests and shrines you use yourself open right away
- You pick with the mouse or a controller. Keys choose nothing, so you can't take something by jumping or walking
- Nothing can hurt you for up to 10 seconds while you pick. That time comes back while you fight, at a third of the speed

Without Shared XP it always works like this.

## Votes

The card has two choices, like "2 bosses" and "1 boss" for a cursed shrine. Hold left click for the left one or right click for the
right one. Your face moves to the choice you picked, so everyone sees who wants what. A quick right click still turns aiming on or off. "Vote
with" in the game's settings switches to <kbd>F1</kbd> and <kbd>F2</kbd>. On a controller, hold the interact button for the left choice
and tap it for the right one. Using the same shrine or portal yourself counts as the left choice.

- More than half have to pick the left choice. With two players, one pick for the right choice is enough to stop it.
- When most have picked it, the others get 4 more seconds to answer.
- Not answering blocks nobody. After 10 seconds the left choice wins, unless as many are against it as for it. With four or more players,
  at least two have to pick it.
- If the team picks the right choice, the same player can ask for that thing again 15 seconds later.
- If someone asks for something while a vote is open, it waits in line, and a strip under the card shows what's next.

On a controller the button still means the chest or pot next to you, so take a step away from it to vote.

## Going down and getting up

Your grave has a ring around it that works like a charge shrine: the circle fills, and when it's full you're back. The ring is 10 metres
from the middle to the edge at the start of a run and 14 after a quarter of an hour.

- **You dig:** tap left click, or jump on a controller. Alone it takes about 18 seconds. Holding it works too, but slower.
- **Your team helps:** a teammate standing in the ring needs about 6 seconds, two need 3 and three need 2. They can keep fighting.
- **Kills count:** every enemy killed in the ring adds 2%, and a boss fills it at once.
- **Revive Speed:** some charge shrines offer it (10% to 50%, depending on rarity), and every Medkit adds 10%. It makes you faster
  at pulling others out and at digging yourself out, up to twice as fast.

You come back with full health. Enemies around you freeze for 3 seconds and nothing can hurt you for 5.
A shield bubble around a player shows that they can't be hurt, and the whole team sees it.

While you're down you watch your teammates, and <kbd>Q</kbd> and <kbd>E</kbd> switch between them.

When everybody is down you get a last stand: 10 seconds in which digging is much faster. If one of you gets out, the run goes on.
The second one is 9 seconds, and after that there are none left. Revive Speed doesn't count here.

### In the final swarm

The final swarm is there to end the run, so getting up gets harder in it:

- Enemies don't freeze when somebody gets up. You're protected for 5 seconds the first time, 4 the second and 3 after that
- Every time the same player gets up, the next time takes a third longer, up to 4 times as long. A boss killed in the ring fills only
  part of it then. Digging in a last stand is as fast as ever
- After the first minute enemies hit 10% harder per minute, and another 12% harder once everybody has been brought back once. New enemies
  get half of that as extra health
- Level-ups stop the game every 30 seconds at most

## Team Bonk

The circle in the bottom right corner fills up with everyone's kills. Elites and bosses count for five. It takes about a minute and a
half, and never less than 80 seconds.

When it's full, press <kbd>F</kbd>, or hold the interact button on a controller with nothing in reach. The others have 5 seconds to press
it too, also while they're down. Then a hammer comes down on everyone who joined, or on their grave, and hits all enemies around it.
If you were down, you're back up. Everyone who joined gets full health and Rage, and enemies that survive are frozen for 3 seconds.
All XP on the map flies to the team, and for 8 seconds every enemy takes 50% more damage from everyone.

| Joined | Radius | Normal enemies | Elites | Bosses |
| --- | --- | --- | --- | --- |
| 1 | 25 m | all of their health | 25% | 4% |
| 2 | 30 m | all of it | 50% | 8% |
| 3 | 35 m | all of it | 75% | 12% |
| 4 or more | 40 m | all of it | all of it | 16% |

Enemies are hit once, also where two circles overlap. What it kills doesn't count for the next one. The end screen lists it with your damage.

## Aiming

Tap the game's aim button, right click by default, to turn aiming on or off, or hold it to aim for as long as you hold it. A crosshair
shows up, and the enemy closest to it gets a yellow frame. Everything you fire that can reach that enemy goes there. Look at another
enemy to switch. If you look at a boss, the boss gets the frame, even when others run past in front of it.

This also works when you play alone. With **Original game** on, aiming works like in the normal game, so you need a Sniper or a Shotgun.

## Pointing at things

Press the middle mouse button, or the interact button on a controller with nothing in reach. For 6 seconds everyone sees your name,
what it is, how far away it is and an arrow on the minimap. Enemies are outlined in red and followed as they move, everything else
is yellow. If you point at what a teammate just pointed at, your name is added to it.

## Breaks, being away, losing the connection

One player's pause menu doesn't stop the others. When everyone has it open, the game stands still until the first one closes it.

If you let the time for a choice run out you count as away until you touch something, and the team only waits 6 seconds for you.

If you have to leave your keyboard, press <kbd>/</kbd>, type `afk` and press Enter. The team then goes on without waiting for your choices,
votes or the Team Bonk, and your card says AFK. Your rewards wait for you, and any key brings you back. Enemies can hurt you right away.

If your connection drops, the game keeps your place for two minutes and reconnects by itself. Nothing can hurt you meanwhile. If
everyone else has left for good you can finish the run alone, and pausing then really pauses.

## Commands

Press <kbd>/</kbd> during a run to see the commands. Type one and press Enter. The first letters are enough if no other command starts with
them, and <kbd>Tab</kbd> fills in the rest. <kbd>Esc</kbd> closes the list.

| Command | What it does |
| --- | --- |
| `/afk` | The team stops waiting for you |
| `/stuck` | Puts you back where you stood before. Use it again after 15 seconds to go further back |
| `/ping` | Your connection to the host, or to everyone if you're the host |
| `/code` | Copies the code for a teammate who wants to get back into this run |
| `/fade` | Fades your teammates' attacks, or stops it |
| `/cards` | Small teammate cards, or big ones |
| `/report` | Copies your log and opens the page to report a problem |

## Going back into a run

If your game crashed or you left, open Multiplayer and press **Back to the Run**. You load the stage your team is on and appear next to one of
them, with your weapons, tomes, items and level. If the team leveled up without you, those picks are waiting for you. Nobody has to stop for it.

When the team is at a big boss, you come in on the stage after it. The button is there for three hours or until the run is over, and it doesn't work for
players the host removed. Your build is saved on your own PC in `BepInEx\config\TeamBonk.ownrun.bin`.

## Giving items away

The host can turn on **Item trading** in the lobby's options. Every teammate in your pause menu then has a **Give** button: pick one of
your items and they get it. Each of you can do that once per stage, as long as you're both alive.

## Team quests

Turn on **Team quests** in the lobby's options to get a **Team** tab with 19 quests in your Quests screen. It's only for you, and your
progress stays when you turn it off. The quests count when at least two of you play. What the team does together counts for everyone who has them on. "In one run" quests keep your best run, the others add up.

Each pays 1 to 8 silver. If you turned off **Save progress** in the lobby's options, a finished quest stays finished and you can
claim it once it's on again. Your progress is in `BepInEx\config\TeamBonk.quests.json`.

## Past runs

The end screen shows everyone's damage and kills. Point at a player to see all their numbers, the damage of each weapon, and their weapons, tomes and items. A click keeps that player open. <kbd>Q</kbd> and <kbd>E</kbd> (left stick on a controller) switch between players.

**Past Runs** on the Multiplayer screen shows your last 10 runs in the same way. Runs from before 3.0 only have the numbers. They are in `BepInEx\config\TeamBonk.runs.json` on
your PC. Delete the file to clear the list.

## Original game

**Original game** in the lobby's options is for playing Megabonk without what TeamBonk adds. The host turns it on, and everyone
sees it in the lobby. With it on:

- Same start, Duo shrines, Endless and Item trading are off. The host's choices come back when it's off again
- Only a teammate in the ring can get you out of a grave. You can't dig, and kills, Medkits and charge shrines don't speed it up
- When everybody is down, the run is over
- Chest items and charge shrines have a different rarity for each of you
- Stonks, Rage, Shield and Haste only work for whoever picks them up, and a campfire only for its owner
- There's no Team Bonk, no last stand and no harder swarm
- Unlocks aren't shared, and team quests don't count
- An attack stops at the game's own limit of 80 shots

Enemies still get tougher with more players, and the team still votes on bosses, crypts and leaving. Shared XP, Never pause and Instant chests have
their own switches and work with it too.

## Settings

The lobby has an **Options** window. The rules of the run are up to the host, "Fade teammates' attacks", "Save progress" and "Team quests" are
everyone's own.

The host can also turn off single parts of the mod there:

- **Team Bonk:** the circle and the hammer
- **Last stands:** the seconds you get when everybody is down
- **Harder swarm:** enemies that get stronger the longer the final swarm lasts. Without it they only get stronger with your revives. In Endless every stage starts this again, and the stage's boss doesn't get more health from it

At the top of the game's own settings is a TeamBonk part. You can change these during a run:

- **Fade teammates' attacks**
- **Small teammate cards:** the cards on the left are always small, as with five players
- **Aim at one enemy:** right click sends your attacks at the enemy you look at. Off: the game's own aiming
- **Vote with:** the mouse, or two keys
- **Team Bonk key** and **Ping key:** press the row, then the key you want. <kbd>Esc</kbd> leaves it as it was
- **Steam only**
- **Beta versions:** the update button also offers versions that are still being tried out. Thunderstore copies don't have this, because the mod manager updates those. Switching it looks for a new version right away
- **Report a problem:** copies your log and opens the page to paste it into. Names, IP addresses, codes and Steam accounts are taken out. It's also saved as `BepInEx\TeamBonk-report.txt`, and nothing is sent until you do it yourself

If you're a guest and want one of the host's options changed, press **Suggest** next to it. The host sees who asked and turns it on or off with one press,
or says not now. Press the button again to take it back.

The rest is in `BepInEx\config\TeamBonk.cfg`, which is made the first time you start the game.

| Setting | Default | What it does |
| --- | --- | --- |
| `Gameplay/SharedExperience` | on | Shared XP and gold, and choosing at the same time. Off: everyone earns their own and nothing pauses |
| `Gameplay/NeverPause` | off | Rewards wait until you open them, and the game goes on |
| `Gameplay/ChoiceSeconds` | 30 | How long a choice may take (10 to 120) |
| `Gameplay/SameStart` | on | On the first stage everyone is offered the same. Only in this file |
| `Gameplay/ShareUnlocks` | on | Pool everyone's unlocks for the run |
| `Gameplay/ItemTrading` | off | Everyone can give a teammate one item per stage |
| `Lobby/OriginalGame` | off | Megabonk without what TeamBonk adds, see above |
| `Lobby/InstantChests` | off | Chests give everyone their item without a window or a freeze |
| `Gameplay/TeamBonk` | on | The circle and the hammer |
| `Gameplay/LastStands` | on | Twice per run, a few seconds to dig yourselves out when everybody is down |
| `Gameplay/HarderSwarm` | on | Enemies get stronger the longer the final swarm lasts |
| `Gameplay/SaveProgress` | on | "Save progress": keep the quests, silver, unlocks and statistics you earn in co-op. Off: your save goes back to how it was before the run |
| `Gameplay/TeamQuests` | off | 19 extra quests for playing together, only for you |
| `Keys/TeamBonk` | F | Starts the Team Bonk or joins it |
| `Player/AimMode` | on | Right click sends your attacks at the enemy you look at |
| `Player/SmallCards` | off | Small teammate cards, however many you are |
| `Player/BetaVersions` | off | Also offer versions that are still being tried out |
| `Network/SteamOnly` | on with Steam | Play through Steam's relays only. The settings below only matter while it's off. Also in the game's Settings |
| `Network/ServerAddress` | empty | Server for room codes |
| `Network/InviteServers` | Google, Cloudflare | STUN servers for invite codes. Empty: no invite codes |
| `Network/ReplyService` | `https://ntfy.sh` | Tells the host's game who is joining. Empty: reply codes by hand |
| `Network/RelayOnly` | off | As a guest, never show the host your IP address (needs a server) |
