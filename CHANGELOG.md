# Changelog

## 2.3.1

Steam:

- The Steam icon marks what goes through Steam: your name, friends' lobbies you can join, players in the lobby and the invite window. It comes from the Steam program on your computer.

Security:

- A guest with a modified game can no longer report made-up chests. Everyone got a free item from each one.
- Two players who start the same character fight at once get one enemy, and a modified game can't call more.
- With Steam only off, a stranger can't use part of your code to get in through Steam.
- Turning Steam only off during a run waits for the next lobby. Before, going back to the lobby could already allow direct connections, which show IP addresses.
- Somebody who keeps sending broken data to your lobby gets ignored after 10 tries.

For bug reports, the host's log now has the most XP, gold and damage each guest's game sent at once.

## 2.3.0

Playing through Steam only, and the fixes that were meant for 2.2.7. Tested in short sessions with two copies on one PC, not in a full run.
Joining through Steam hasn't been tried between two accounts yet, so please report how it goes.

If somebody in your group plays without Steam, everybody else turns **Steam only** off in the game's Settings, under TeamBonk.

Steam:

- Steam only turns itself on the first time you start the game with Steam. The connection goes through Steam's relays, so nobody in the lobby can see your IP address.
- Codes contain your Steam account and a key for the lobby, and no address. Anyone on Steam can join with one, also if you aren't friends.
- Your name in the lobby is your Steam name, and the host takes everyone's name from Steam. Without Steam you still type one in.
- Players on Steam have their Steam picture on their card. The others have the TeamBonk icon.
- Steam's friends list shows who is playing together, and everyone you played with is in the list of recent players.
- People you blocked on Steam can't join with a code.

Security:

- The host can remove somebody during a run, with the red X on their card in the pause menu. It asks for a second press.
- Removing somebody changes the code, for Steam codes too. Whoever tries 10 wrong keys gets no more answers.
- Fancy letters in names become normal ones, and invisible or stacked characters are taken out.
- Broken numbers from another player's game can't make an enemy immortal, throw off the physics or turn the team's XP negative.
- Text from another player's game can't change the size or colour of what's on your screen.
- The mod's own lines in the log no longer have IP addresses or codes in them.

Fixed:

- The main menu no longer shows behind the Multiplayer screen or the lobby, which happened now and then.
- A teammate's axes spread out like your own. All of them except the last one used to fly the same way.
- Sandstorms last as long for guests as for the host. For guests they were over right away.
- When somebody goes down, you see the message and the grave even if their character is missing on your screen.
- A boss that dies opens the portal for everyone, also when something goes wrong in its death on one computer.
- A magnet doesn't take the same orb twice, and an orb that was on its way to somebody who left can be picked up again.
- The duo mark on a charge shrine goes away when the shrine is done.
- A teammate's aura or shield comes back if it got lost.
- Teammate cards and the faces in a vote show up even if you never opened the character menu.
- If the host picks a map that your game doesn't have, the lobby tells you.
- A teammate's shot that couldn't be drawn completely no longer hangs in the air.
- Several errors when somebody leaves, comes back or the session ends in the middle of something.

Faster:

- Less of a hitch when a stage loads, when you enter the crypt, when somebody goes down and when a boss appears.
- Projectiles, hit effects, digging and the vote notice need less time per frame.
- The mod writes less into the log file.

## 2.2.6

- The version on Thunderstore no longer has the code for the Update button, because mod managers do the updating there. Apart from that it's
  the same as 2.2.5.

## 2.2.5

- Save progress is on by default now, so you keep the quests, silver and unlocks from co-op runs. This update turns it on for everyone. If you
  had it off on purpose, turn it off again under Options in the lobby.
- With Save progress off, nothing from a run ends up in your save. Before, what you earned could still be saved once you were back in the lobby.
- Settings you change during a run are saved, also with Save progress off.
- When the last stand runs out, your character falls over and stays down. It used to stand up again for the death screen.
- If you installed TeamBonk with a mod manager, the note about a new version comes from Thunderstore and its button opens the page there.

## 2.2.4

- Your saves are backed up. When the game starts with saves that changed since the last time, the mod copies them to `TeamBonk Backups`,
  next to the game's `Saves` folder. It keeps the newest 20 copies and the very first one, and an empty save never replaces a good copy.
- The ring around a grave is only the flames now, without the plain line on top.

## 2.2.3

Connects to 2.0.0 and later. The size of the ring, the revive times and the last stand are the same as before. Tested in short sessions with
two copies on one PC, not in a full run.

- The ring around a grave is one piece now. The dome, the flames and the line that fills up all follow the ground, up a slope and down over a
  ledge. They used to be separate, and on uneven ground some of them were in the air and some were in the hill.
- If a ledge drops down inside the ring, a teammate can also help from below, as long as it's no more than 12 metres down. It was 6.
- New sounds for digging and reviving. They come from the lamps in the crypt's last room, where the hum and the finish are made for each other.
  The old hum was a charge shrine's and didn't fit the end. Every time you dig you hear a note, and the notes go up as the ring fills.
- The whole team hears it when somebody is back, wherever they are. The gravestone breaking apart is quieter so it doesn't cover that sound.
- While you are down, the camera picks a side with room. With a tree or a wall behind the grave it used to end up inside the stone.
- The last stand clock and the messages at the top move down when a boss is alive. They covered its health bar.

## 2.2.2

Connects to 2.0.0 and later. The rules of digging, reviving and last stands are the same as before. Tested in short sessions with two copies on
one PC, not in a full run.

- New last stand. A clock counts down at the top of the screen and ticks once a second. With every tick it gets darker, the edges flash red
  and the camera moves a little closer. The music sounds muffled until somebody is up.
- The screen while you are down has one bar at the bottom that shows how far you are. The faces of teammates who are also digging move
  along on top of it. The circle and the percentages in the middle of the screen are gone, so you can see your grave and what is around it.
- The screen no longer goes black for a few seconds when the whole team goes down close together. The camera was inside a gravestone.
- When you watch from inside the dome of a grave, the dome no longer colours the whole screen.
- The "!" above a teammate's grave is gone. It is the game's sign for things you press E at, and a grave isn't one.
- The light around a grave follows the ground. It was one flat piece, so on a slope half of it was in the air.
- The ghost next to a grave floats above the grass and grows while the ring fills. It used to come out of the ground, and on a slope you
  could see the buried part. It also no longer shows up on the game over screen.
- In a last stand you see your own grave, not a teammate's.
- Your aura and the small health bar under your character go away while you are down. They used to stay at the grave.
- Pings go away when a last stand starts. They covered the clock.

## 2.2.1

Connects to 2.0.0 and later, but everyone should update. In 2.2.0 your game didn't tell the others which items you got. Tested in short
sessions with two copies on one PC, not in a full run.

- Items are sent to your teammates again. 2.2.0 broke that, so a teammate's Beacon had no healing ring for you, and legendary items never
  showed up on their card.
- The healing ring of a teammate's Beacon has the right size. It was drawn 25 times too big, so you couldn't see where it was.
- New look for graves. The dome, the ring and the light above it have the colour of the player who went down, a bright line around the ring
  shows how far they are back, and a ghost of their character climbs out of the ground next to the stone. The size of the ring and
  the revive times are the same as before.
- A legendary item on a teammate's card spins in with rays and sparks, and flies into their portrait at the end.
- The camera no longer jumps up to the player you watch when they stand in the healing ring of a Beacon.

## 2.2.0

Connects to 2.0.0 and later. Everyone in the lobby should update, because most of these fixes need the new version on both sides. Tested in six short
sessions with two copies on one PC and with automated tests, not in a full run. The healing ring of a Beacon didn't come up in them.

- Vote with the mouse: left click is yes, right click is no. "Vote with" in the game's settings switches back to F1 and F2.
- A chest gives everyone the same rarity. If you get a legendary item, so does your teammate, but which one is still random for each of you.
  The roll uses the team's average luck.
- New: when a teammate gets a legendary item, its icon shows on their card for five seconds.
- Items out of a chest that a teammate opened are told to the others. Before, a Beacon from such a chest gave the healing ring to its owner only.
- A ring that is already there grows for everyone when a teammate finds another Beacon.
- Gold from teammates that Megabonk doesn't accept in one frame is added in the next frames.
- The window of a Charge Shrine has the right height again. 2.1.0 broke it.
- Tab opens the map while you wait for someone after a chest.
- Two players looking at the map no longer stop the game.
- Guests no longer see everyone from behind in the lobby after a run, and they see everyone's rank there.
- Weapons, tomes and items that a teammate gets while your game is still loading the next stage are added once their character is there. Before, they
  could be missing on your side for the rest of the run.
- XP from teammates that arrives during loading is added right after it, not with their next gain.
- Chests keep their particle effects after the first time you waited for someone.
- A vote no longer waits for someone who dies or loses the connection while it is open. The others decide.
- A boss that fell through the map and is put back no longer falls through a second time from its own speed.
- XP pulled in by a magnet goes only to players whose character is in the stage. One who was still loading could stop the whole pull.
- Pings stay up for their full time when a level-up comes in between.
- After each pylon phase of the final boss, the random part of its attacks repeated. Now only the places of the pylons are fixed.
- Tumbleweeds that came to rest are sent again every second, so a lost packet no longer leaves one in the wrong place for a guest.
- The map is uncovered around a teammate when they move, instead of 50 times a second. It still keeps up while they run.
- Watching a teammate costs less when a lot of XP lies around them.
- The team list on the end screen is rebuilt only when a number changes. It used to do that every few seconds, and wrote the file of past runs each time.
- Each shotgun, revolver and sniper shot of a teammate left its muzzle flash object behind on a guest's PC. They are removed after three seconds.
- An object of the map that a guest can't place is skipped. Before, everything that came after it could be missing for the rest of the stage.
- An enemy whose setup fails halfway on a guest's PC still moves and can be killed.
- An aura or shield that the final boss took stays gone when its owner is revived, until the boss gives it back.
- An aura picked while its owner is down shows up when they are back, not before.
- A Slutty Cannon rocket or a burger whose end arrives before its start no longer stays on the map.
- A rocket that was used to show a teammate's shot works normally when your own cannon uses it next.
- Switching characters quickly in the lobby always ends on the last one for guests too.
- The hat of a teammate is put on once, and a failed hat no longer leaves a second body standing there.
- Shields, lasers and dragon's breath of a player who just left no longer cause errors.
- Teammate cards, enemy updates and the "Protected" text do less work in each frame.

## 2.1.2

Connects to 2.0.0 and later. Everyone with 2.1.0 or 2.1.1 has to update. Tested with one copy that presses the buttons like a mouse does.

- The buttons on the Multiplayer screen work again. In 2.1.0 and 2.1.1 none of them could be pressed, so nobody could host or join.
- A large window no longer flashes up right before the Multiplayer screen.

## 2.1.1

Connects to 2.0.0 and later. If you host, please update. Tested in short sessions with two copies on one PC and with automated tests.

- One attack fires at most 500 projectiles. 2.1.0 had no limit at all, so a player with a tampered game could freeze the host with an absurd number.
  Megabonk itself stops at 80.
- The host no longer accepts stats from a player that aren't numbers.
- Arrows, and any other shot that ends without the game saying so, now go away for the other players too. 2.1.0 only fixed this for some weapons.

## 2.1.0

Connects to 2.0.0 and 2.0.1, but the fixes for speed help most when everyone updates. Tested in short sessions with two copies on one PC and up to
550 enemies, not in a full run.

- The mod itself needs less of the processor with a big crowd, for the host and for guests. The average frame rate of the host stayed about the same
  in the tests: most of the time goes to the game's own physics, enemies and drawing.
- A level-up no longer makes the game stand still while the panel of stats is laid out. This was the longest stutter with many enemies, and it is
  Megabonk's own.
- Shots that hit at point-blank range, or that the game used again, stayed on the other players' PCs until the stage ended. Now they go away, so the
  frame rate doesn't sink during a long stage.
- The options "No shot limit" and "No enemy limit" are gone. Shots are never cut off any more, and up to 550 enemies can be alive at once, as many
  as in the game alone (600 from four players on).
- **New lobby screen:** Unlocks, Quests and Shop are on the left like in the main menu, with a red Leave button under them. Character, Choose Map or
  Ready, and Options are at the bottom.
- Multiplayer opens without the big stutter.
- Players stand on the ground in the lobby and on the Multiplayer screen.
- Typing an E in your name or a code no longer presses the button.
- The Multiplayer screen no longer explains where friends will show up.

## 2.0.1

Connects to 2.0.0. The fixes only do something on the host's side. Tested with automated tests, not in the game.

- Nobody can guess the code of a lobby by trying again and again. After ten wrong codes an address has to wait for the next lobby.
- If you play with your own room code server, removing a player now gives the room a new code, so they can't come back with the old one. Update the
  server too.

## 2.0.0

Everyone has to update: this version doesn't connect to older ones. Tested in short sessions with two copies on one PC, not in a full run. "Finish a
stage without anybody going down" and the quests for a won run haven't been finished in a normal run yet.

- **Team quests:** the Quests screen has a new tab "Team" with 12 quests for two or more players, such as charging shrines side by side, opening chests a
  teammate pointed at, or winning without a weapon in common. None of them asks you to die. A finished quest shows the game's own pop-up during the run
  and is on the end screen.
- Team quests pay 1 to 8 silver, like the game's. You can only claim it while **Save progress** is on. Without it your save isn't touched, and the quest
  waits for you.
- Your quest progress is in a file of its own next to the mod's settings.

## 1.17.0

Everyone has to update: this version doesn't connect to older ones. Tested in short sessions with two copies on one PC, not in a full run.

- **Past Runs** on the Multiplayer screen keeps your last 10 runs: the map, the time, and what the end screen said about everyone. The list is on
  your PC only and starts with the first run you finish on this version.
- **Item trading** is a new option for the host, off by default. Everyone can then give a teammate one of their items on every stage, with the Give
  button in the pause menu.
- The invite window no longer explains that a code is for one lobby.
- Option cards and the invite window have tidier spacing.
- Numbers that a teammate's game sends for the end screen are checked before they are shown.

## 1.16.0

Everyone has to update: this version doesn't connect to older ones. Joining through Steam was only tested with a stand-in for Steam, never
between two accounts. Everything else ran in short sessions with two copies on one PC, not in a full run.

### Joining

- **Friends can join through Steam.** Invite them from the lobby, or they press Join next to your name on the Multiplayer screen. Codes still
  work, both at the same time.
- **Every lobby has a new code,** and it stays hidden until you press Show. An old code no longer lets anybody in.
- Somebody you remove from the lobby can't come back to it, however they try.
- **Updates install from the Multiplayer screen.** When a new version is out, press Update and restart the game. With a mod manager the button
  opens the page, because the manager wants to do it itself.

### Screens

- **The Multiplayer screen, the lobby and its windows are new.** Your team stands on the stage with a card under each player, and the options are cards with
  a picture and one switch each.
- **Everything the game tells you as a team is in one kind of banner,** with faces, keys and a bar when time is running out. "Team break" is now "Paused
  for everyone", or "Your team is still fighting!" as long as somebody isn't in the menu.
- The last stand has a proper time bar with the seconds in it, and it flashes for the last three.
- An Endless stage says its number and what to do there on the game's own title card. The long line about it is gone.
- Teammates' cards, pings, graves and the team in the pause menu match the game's frames.
- **"Fade teammates' attacks" is also in the game's settings,** and you can switch it in the middle of a run.

### Reviving

- **The ring at a grave is a little bigger** and grows from 10 to 14 metres in the first 15 minutes, because everyone keeps getting faster. It was 9.
  A line on the ground shows where it ends, also from the inside. Reviving takes as long as before.
- Revive Speed is in the stats list, the shrine log and the description of the Medkit. An offer never gives more than what still counts.

### Fixes

- **Your stats no longer flash to 0 or to a teammate's numbers.** Their stat changes also reached your own panel, pickup range and enemy spawner.
- One hook of the mod could catch other parts of the game and crash it. It's gone, and a check now looks for others like it.
- The notice about the team's break no longer lies across the settings and the map in the pause menu.
- Guests see the rank of everyone who was in the lobby before them.
- Less work per frame for teammates, projectiles, debuffs and pings, and about 400 lines of code nobody used are gone.

## 1.15.6

Not played yet, and the speed changes are not measured. Connects to 1.14.2 and later.

- **Less work per frame for host and guests.** Enemies, projectiles, tumbleweeds, teammates' cards and damage bookkeeping ask the game for much
  less. Enemies far from every guest are sent a third as often. A magnet over a thousand orbs and each use of a shrine or shop no longer
  search through everything on the map.
- **Bosses have the whole team's health even if somebody is down when they appear.** Until now such a boss had the health for the players
  still standing. Ordinary enemies still get lighter while a teammate is down.
- **Closing the game tells the others at once.** They waited two minutes for a player who was not coming back.
- **Leaving a lobby with others in it asks first,** so Escape by accident no longer closes it for everyone.
- Projectiles no longer hang in the air on a guest's screen after a lost packet, and the final boss's orbs cannot get stuck the same way.
- Endless stays on if a guest misses the message about the next map.
- Teammates no longer turn north for a moment when they start to walk.
- Teammates' cards show levels as plain numbers. With three or more players "LVL 1" ran into the next one.
- Teammates' cards from earlier stages kept running in the background; they are removed now.

## 1.15.5

Not played yet. Connects to 1.14.2 and later.

- **The last stand works as it did before 1.15.4:** everybody digs for themselves and one who gets up is enough, so nobody depends on how
  fast a teammate is. Its new look stays: the time as a bar with the seconds beside it, a teammate's face with how far they are, ticks in
  the last three seconds, and "final stand" for the second and last one. The red screen edges are gone.

## 1.15.4

Connects to 1.14.2 and later.

- **The lobby shows the rank of everyone's character**, with the game's own badge, and the coloured bars beside the players are gone.
- **Choosing a character from the lobby shows your rank with each one**, in the corner of its picture.
- The "!" on Unlocks, Quests and Shop is whole; the button cut half of it off. It asks the page behind the button what is new there, so it
  no longer shows with nothing to claim.
- **The screen while you are down is clearer.** "1 reward saved for you" in place of a number in a square; with two or more teammates to watch,
  the left and right click that switch between them stand beside the name; the ping hint is gone.
- **The last stand is one fight for the whole team.** Everybody digs for whoever is closest to getting up, and all screens show the same
  circle with that player's face. Together you are faster, but every dig counts a little less the more of you are down, and the others stay
  down until they are helped. The time is a bar that runs out while the edges of the screen turn red, the last three seconds beat, and the
  second one, after which there is no other, is called the final stand. Still two in a run, of 10 and 9 seconds.

## 1.15.3

Connects to 1.14.2 and later.

- **You can look around while the game waits for somebody else's choice**, with your own mouse or stick settings, also while watching a
  teammate. The map still opens as before.

## 1.15.2

Connects to 1.14.2 and later.

- **Unlocks, Quests and Shop in the lobby have the game's "!"** when there is something to see, at the same moments as in the main menu.
- **XP can be picked up right after it drops, as in the normal game.** On the host every orb was locked for two extra seconds, and for two
  more each time another one landed on it.
- **Shared gold is the same amount for everyone.** Each player's own gold bonus was added to what teammates earned as well, so the one with
  the bigger bonus pulled ahead. Gold earned while the other player still loads is no longer lost.
- A downed player pays for the team's chests like everyone else; they get their item once they are up, as before.

## 1.15.1

Connects to 1.14.2 and later.

- **Final boss: a teammate's panel greys out the weapons taken from them.** It followed the weapons taken from you, so it showed the wrong ones or none.
- **Pylons have circles in place of texts.** Each one still to be charged has a circle over it that fills, green while somebody charges it,
  with the distance; out of view it waits at the edge of the screen. "Pylon charged, 1 to go" is gone.
- **Two last stands in a run,** of 10 and 9 seconds. It was three.
- **Two players at a shrine, pylon or lamp:** its own circle turns green with "x2" in it. The text about it is gone.

## 1.15.0

Connects to 1.14.2 and 1.14.3, but Revive Speed needs it on the host.

- **Revive Speed, a new upgrade.** In a team about one charge shrine in four has it as its last option: 10% for a common one, up to 50% for a
  legendary one. Every Medkit adds 10%. It counts for pulling teammates out and for digging yourself out, up to twice as fast, and the grave
  says so while it does. Not in a last stand, which can be won without.
- **A new screen for when you are down.** Your face in the circle that fills, green while somebody helps. Under it cards in place of three
  sentences: the key to press, which moves as you press it; the nearest teammate's face and distance; and how many upgrades you can pick later.
- **You see it when the team gets an upgrade.** The number jumps with a sound, and while the game waits a card shows who is choosing and the key for
  the map. The long "Waiting for ..." text is gone from this screen.
- Who you watch has their face at the bottom. The hint about pinging goes away after a few seconds.

## 1.14.3

Found in the log of the first evening with 1.14.2. Connects to 1.14.2.

- **Minibosses and bosses stay with whoever fights them.** They took the nearest player at one moment and kept to them for 8 to 14 seconds, so
  one jump away could send a golem up a cliff after a teammate, and down again. Now they leave only somebody more than 25 m away, and only
  for a player at half that distance; they look every second or two.
- **A miniboss that falls through the map** is put back where it last stood.
- **No reward window opens during the journey to the next stage.** A level-up in that moment slipped past the mod. Open windows, menus and
  "Waiting for ..." are closed when the team leaves.
- **What you bring along is chosen by everybody at once,** 4 seconds after the arrival and with a countdown. It was one player after the
  other, and the game stood still twice.
- A reward that was already chosen when the team left is not given a second time.
- **The map opens with Tab whenever the game waits for others,** also while somebody chooses what they missed.

## 1.14.2

Everyone needs it: it does not connect to older versions.
1.14.0 and 1.14.1 were replaced by this; in 1.14.1 the later big bosses had so much health that they could heal faster than a team hits.

- **Endless goes through whole maps.** It used to jump between single stages of all three maps, so a third stage could be followed by a first
  one. Now a run plays its map in the game's own order up to its big boss, then the next map: forest, desert, graveyard, and around again.
- **Every stage of Endless is harder than the one before.** The game starts every map with weak enemies again. The first map is as the game
  has it; from the second on every stage starts out about as tough as a third one and rises by about 10% health and 6% damage a stage. Big
  bosses are a little tougher than they were.
- **One stage number.** Every stage says which one it is, which part of the map, what to do, and when the big boss comes; so does the pause
  menu. The game's title card shows the same number instead of the tier. The votes at the portals ask for the next stage; they spoke of
  "the final boss" and "the last portal".
- **The first two bosses in the graveyard's coffins have more health** in Endless: 4 and 2 times, on top of that. Late in a run they fell at
  once, when the fourth was a fight.
- **A boss that a teammate wakes is announced** to everyone by name, and a coffin's also with what they guard.
- **More health per extra player:** ordinary enemies +50% (was +25%), bosses +75% (was +50%), in every mode.
- **Pylons in the final fight charge twice as fast with two players in one**, like shrines, and the same lobby setting turns it off.
- **The final fight explains itself:** the pylons heal the boss, and with every charged one it says how many are left.
- **A new marker for a teammate who is down:** their face in a circle that fills as they come back, with percent, name and distance. It beats
  red while nobody helps and turns green while somebody does. When the grave is out of view it waits at the edge of the screen with an
  arrow; it used to vanish. Their portrait's frame on the left pulses red.
- **Three last stands in a run at most** (10, 9 and 8 seconds; there were four), and the screen says which one it is.
- **Whoever is down sees how far away the nearest teammate is.**
- Names from the network cannot carry text formatting into the game's labels.
- **Difficulty is one figure for the team.** Enemies' health, speed and numbers already followed the team's average; the damage they deal to
  you and the figure on the stats screen were still your own.
- **Opening the crypt, leaving one and leaving the Ghost King's arena** are quick votes, like a portal. They took everyone along without
  asking.
- **The lamps in the Ghost King's arena are the same for everyone.** Each machine put them out at its own random moment, so the players saw
  different lamps burning and a different shield. The host decides now.
- **The map uncovers the same for everyone.** What teammates explored while you were down or had a window open stayed dark on yours.
- **Two players charge a lamp twice as fast**, like a shrine and a pylon.
- **Watching a teammate with large projectiles:** the camera took them for walls and jumped right up to the player.
- **Endless:** a teammate who took the exit of the second crypt could leave the host behind. The game builds two crypts there, and the exit
  could carry the number of the first.
- Nobody is left behind at the graveyard's key door or the Ghost King's exit because their own game counted a key less or missed the end of
  the fight.
- Two players using two exits at the same moment no longer skip a stage.
- Whoever goes down in a shrine, pylon or lamp no longer keeps charging it, and nobody is still counted as standing in one on the next stage.

## 1.13.0

Everyone needs it: it does not connect to older versions.

- **A chest costs everyone the same**, the least that anyone would pay alone (with shared gold). Every machine rolled for itself whether a
  Key opens a chest for free, which does not raise the price, so the prices drifted apart. A chest the team opened while you were down
  counts for your price too.
- **Fast chests sound like what is in them:** the game's own four sounds for a skipped chest, common to legendary. Of several at once
  the best one is heard.
- **The map opens while the others are still choosing.** It closes by itself when the game goes on.
- **Your own arrow on the big map is almost twice as large** as your teammates'.
- **A teammate's Beacon ring has its owner's size on every screen.** It took each player's own Size, so with a build for size it was huge.
- **Guests: lifesteal, heals on crits and items that count hits work for every single hit.** Several hits on one enemy at once arrived as one.
- Portraits show the character and not the round sample of the skin's colours.
- The teammates' items in the pause menu lie on the colour of their rarity, the rarest first.

## 1.12.2

Connects to 1.12.0 and 1.12.1.

- **Every last stand can be won.** 10, 9, 8 and 7 seconds, then none. It was 10, 8, 6...: from nothing, 6 seconds were too few however
  fast you tapped.
- **Boss lamps:** with a teammate down, a lamp no longer takes as long as for two.
- **"Teammate down" and "back" are a line of text under the clock** with the same sound. The note lay over your health bar.
- The text over a grave is white under the red name, and the big texts have an outline, so they can be read on the sky and on snow.
- **Guests: the game no longer gets slower the longer a run lasts.** Enemies are used again and again, and each time one more part that
  moves them was added and never removed. Also less work per enemy and update.

## 1.12.1

Connects to 1.12.0.

- **Clicking fast through a chest works.** The guard against picking something by accident counted every click as "still busy", so the faster
  you clicked, the longer it stayed shut. Now a click made after the window opened always counts, for a chest's item at once.
- The guard is only about jump now, and one short break from it is enough.
- "Teammate down" no longer shows up late, behind other notes, when they are back already.
- Guests: the last stand's old seconds no longer flash up the next time they go down.
- A map without a usable charge shrine cannot disturb the start of a stage.

## 1.12.0

Everyone needs this version: it does not connect to older ones.

- **The revive is simple again and works like a charge shrine:** its dome, its circle, its sounds. Down: tap jump to dig yourself out. Teammate
  down: stand in the ring.
- Gone: the timing bar, four in a row, graves getting deeper, half health when alone, the heal for the rescuer. You always return with full
  health.
- **Last stand** stays: 10 seconds to get one of you out when everybody is down.
- **Watching a fallen teammate shows their grave,** not the spot their body slid to.
- **The view no longer jumps up and around when you go down,** and trees in front of it turn see-through.
- Two players who are both down no longer get told to help each other.

## 1.11.0

Everyone needs this version: it does not connect to older ones.

- **Digging is a game now:** press jump when the marker is on the green. Four hits in a row are a BONK that freezes the enemies at your grave.
- **Last stand:** when everybody is down you have 10 seconds to dig somebody out, with digging counting double. 2 seconds less each time.
- **Rescues pay:** full health for the rescued player and a quarter back for the rescuer. Digging yourself out alone returns you with half.
- **Falling again on the same stage takes longer,** up to double.
- **Fixed: the run could end although a guest had just been revived.** With the host down, a late message that still said "0 health" made
  everybody look dead.
- Fixed: after a revive with everybody down, enemies kept going for players who were still down.

## 1.10.2

- **No lost pick when a teammate takes long after a revive.** The safety against endless waiting counted that time and could close the others'
  windows.
- **Every grave has its ring,** also on a map where no charge shrine has been seen, from which the look is borrowed.
- One sword's shots were handled as another weapon's when a teammate fired them.

## 1.10.1

Fixes for 1.10.0.

- **The game no longer stays frozen** when a teammate leaves for good while everybody waits for their choice, or when somebody is in a shop as
  that choice ends.
- **With three or more players**, one player's action that sets off another player's no longer mixes up where the two stand.
- "Protected" is not shown over a window while the game stands still.
- A used-up charge shrine no longer reports who walks through it.

## 1.10.0

Everyone needs this version: it does not connect to older ones.

- **Teammates' skins show.** Only a skin touched while already in a lobby was ever sent; now it is the one you wear. Also in the pictures in
  the lobby, on the panels, in the pause menu and on the end screen.
- **You dig yourself out of your grave** by tapping jump (holding is slower). It used to fill by itself, for no reason anyone could see.
- **One ring at the grave, and it is what counts.** There were two of different sizes, and kills counted far outside both. It is bigger, a jump
  no longer leaves it, and it beats while somebody stands in it.
- **Souls:** an enemy killed in the ring sends its soul flying into the grave.
- **The gravestone is in nobody's way** any more.
- The texts at the grave and while you are down say what to do.
- **Choosing after a revive stops the game for everyone.** What came while you were down used to open with the fight going on around it.
  The others see who is choosing, and the usual time limit applies. The protection after a revive no longer runs out meanwhile.
- **Instant chests are instant after a revive too.** Those the team opened while you were down still came with the whole animation.
- **Minibosses:** after a teleport or a failed spawn, enemies could be told that they stood where a teammate stands, until the next enemy
  appeared. Teleports also went to a random player. Now a boss that lost its target returns to that same player, in front of them and on
  their level of the map, and none appears on top of a rock 150 m up any more. Each such teleport is in the log.
- **The view while down** no longer snaps north when the camera is pressed against a wall.
- The log no longer fills up during a break, and an enemy that dies twice in one moment is not a warning.

## 1.9.2

Found in play with 1.9.1.

- **A waiting level-up no longer ends a team break.** Its waiting time ran on while the game stood still, then it closed the menu and the
  game went on. Now it waits until the break is over, and so does its time.
- **"Level up! You choose in 5"** shows when a level-up waits for the time to play between two stops. It used to come out of nowhere.

## 1.9.1

Lobby only.

- **Buttons go back to grey** after the pointer leaves them. Every grey button turned blue for good the first time it was touched.
- **In the options, blue is on and grey is off**, always. Before, the colour only showed which ones had been touched since the start.
- **The lobby's buttons stand in one grid** with equal widths, and what the team waits for stands right above Ready and Choose Map.
- **The options say what they do**, what happens when they are off, and which ones count only for you.
- **Friends can switch Save progress themselves**, under Options. It was always their own setting, but only the host could see it.
- **What you buy or change in the lobby is saved**, also with Save progress off.

## 1.9.0

Everything here comes from a first evening of real play.

**Dying and rewards**

- **Nobody waits for a player who is down, in a shop or catching up.** The team chooses, the game goes on, and that player picks their share
  when they can. Before, a player who was down could stop the game while the others had nothing to choose yet (up to 20 seconds), and after a
  revive everybody waited until the whole pile was chosen.
- **"Waiting for you" with nothing to choose** ends by itself after a moment. It used to last until a revive, or a minute.
- **A chest that is missing on your side still gives you its item.** It was lost, and the team waited for a choice that never came.
- Two players who touch the same chest at once each get its item once.
- A game that others are still choosing in no longer runs on after somebody closes the pause menu.

**Fairness**

- **Enemies and bosses go for the nearest player.** They all started on the host, and could stay there for a minute.
- **Bosses have 50% more health per extra player and ordinary enemies 25%, nothing else.** Hidden extras made it almost double for two players.
- **A Beacon's healing ring at a charge shrine is there for the whole team**, not only for its owner.
- **Duo shrines** charge twice as fast instead of 1.5 times, and say so on screen when the second player steps in.

**Windows and sound**

- **"... opened a chest" no longer blocks the button to open it.** Messages now stand above the window and let clicks through.
- **Bunny hopping no longer picks a random reward.** A new window takes no choice for the first second, and not before you let go of jump and
  the mouse. This used to be a third of a second, and only for level-ups and chests, not for shrines.
- **"Choosing for you in ..." can be heard**: when it starts, and on each of the last five seconds.
- **Teammates' names** are hidden while a window or the pause menu is open.
- **The vote notice is 40% bigger.**
- **Charge shrines hum exactly while they charge.** After a pause at the wrong moment the sound could go on forever or stay away.
- The level-up sound plays again when several level-ups follow each other.
- The end screen shows the silver of this run and, beside it, all you own.

**Lobby**

- **Unlocks, Quests and Shop** open from the lobby and lead back to it. What you unlock or switch off there counts for the next run.

## 1.8.0

- **One colour per player**, the same on every screen: panel, name, minimap arrow, pings, votes, lobby and end screen. Two players can no longer
  end up with the same colour, and nobody is red like the enemies.
- **Team break:** when everyone has the pause menu open, the game stops until the first one closes it. The menu says how many are there, and
  reminds the host that leaving ends the run for everyone.
- **Your teammates' builds in the pause menu:** weapons, tomes and all their items.
- **Away players no longer hold up the team.** After missing one choice, the others wait 6 seconds for them instead of 30, until they touch
  something.
- **Votes show who said what,** with faces instead of nameless squares, how far away the shrine is, and an arrow to it on the minimap.
- **Teammates' panels say what is going on:** DOWN with the progress of the grave, LOW HEALTH, SHOPPING, IN MENU, AWAY. The connection time shows only when it is bad,
  the shield bar only for those who have one.
- **While you are down you can still point at things** for your team. Pointing at what a teammate just pointed at adds your name to it.

## 1.7.1

- One player can have three questions waiting in the vote line, so that nobody can fill it up.

## 1.7.0

- **Every cursed and greed shrine is a vote of its own.** One yes no longer counts for all of them on the stage.
- **Votes wait in line.** Whoever asks for something while a vote is open is next. A slim strip under the notice shows who wants what
  next, and how many more are waiting. The result stays up for a moment before the next question slides in.
- Using the same shrine, altar or portal as a teammate is a yes to theirs, also while it is still waiting.
- After a no, only that one thing has to wait 15 seconds. You can ask for something else at once.

## 1.6.0

- **Same start:** on the first stage everyone is offered the same. Your third level-up, Moai or shrine is the same roll as your
  friends' third, and each of you still picks for your own build. What you already have changes what comes next, so offers drift apart as
  builds do; from the second stage on everyone has their own luck. The host can switch it off in the lobby options.
- Characters with more luck still get better rarities out of the same roll. Chests stay random for
  each player, and Shady Guy and microwave stay each player's own.
- Pointing at the way to the next stage after the boss is dead says "Portal", no longer "Boss Portal".

## 1.5.2

- **Teammates' attacks are now really see-through** with the option on, instead of having another colour. It is called "Fade teammates'
  attacks" and is still off at first. How strong it is: `TeammateAttackOpacity` in the config file.
- **Pointing at things works for all of them:** the boss portal, the portal to the next stage, the Shady Guy, microwaves, cursed and charge
  shrines and quest items used to be "a spot" without an outline. On a teammate's screen the outline was often missing too.
- **Labels no longer cover each other**, the teammates' panels or the minimap. They stand above what was pointed at.

## 1.5.1

- Two players pointing at the same thing no longer print their labels over each other: the newest one shows.

## 1.5.0

- **The vote notice is much smaller** and has its own keys: F1 for yes, F2 for no. On a controller it is still a tap or a hold.
- **Pointing moved to the middle mouse button.** Enemies can be pointed at too and are followed as they move. What you point at gets an
  outline: red for enemies, yellow for chests, shrines and altars. It goes away when the enemy is dead or the chest is open.
- **New option: tint teammates' attacks.** Dimmer and bluish on your own screen, so that yours stand out. Off at first. Guests now have an
  Options window of their own for it.

## 1.4.0

- **Votes no longer stop the game.** A small notice slides in under the minimap: tap the interact button for yes, hold it for no.
- **Point at things:** the interact button, pressed with nothing in reach, shows the whole team what you are looking at.
- **Fewer stops late in a run:** level-ups that come right after each other are chosen in one go, with time to play in between.

## 1.3.0

- **Team votes** for what changes the run for everybody: leaving the stage, summoning the boss, cursed shrines and greed shrines. The game
  stops for 12 seconds at most, in a window made of the game's own parts that shows who voted what. This replaces the portal countdown.
- What you pick for your own build is never voted on.

## 1.2.1

- **Chests freeze the game for the whole team**, like level-ups and shrines: everyone opens their own chest at the same time and takes or
  banishes their own item. The screen says who opened it. The host can turn on "Instant chests" in the lobby options for items without a window or a freeze.
- While you wait for the others, you see who is still choosing.
- Fixed: whoever left a chest unopened until the time was up could lose the item.

## 1.2.0

- **New revive.** No more coffin and ghost. A fallen player's grave charges by itself in 45 seconds, in about 7 with a teammate inside its
  dome, and faster with every enemy killed near it. A boss killed there brings them back at once.
- **Last chance.** When everybody is down but a grave is at least half charged, that player comes back instead of the run ending.
- **Safe windows.** Nothing can hurt you while your shop, chest or reward window is open, or just after you close it.
- **Portals wait for the team.** Using one starts a 10-second countdown, skipped when everybody is already there. Rewards you had not chosen
  yet come along to the next stage.
- **More patient reconnecting.** Your place is kept for two minutes instead of 45 seconds, and nothing can hurt you while you are away
  or for 5 seconds after.
- **Left alone?** When everyone else has left the session, the pause menu and reward windows really pause, without a time limit.
- Fixed: after everyone else had left, the last player got stuck on the loading screen at the next portal.
- Fixed: a player who came back over a relay server slightly before the host did could not get in again.
- Fixed: errors on every frame for the host after a player with projectiles in the air left for good.

## 1.1.0

- **Invite codes.** Play over the internet by sending one code: no server, no port forwarding. The two computers connect directly, so it
  depends on both internet connections allowing that.
- **Team table on the end screen.** Damage and share, boss damage, kills, elites, bosses, crits, biggest hit, revives, downs and best weapon
  of every player, with a title for whoever stood out. Finished quests are listed below it.
- **The host copes with big swarms.** With 400 enemies and three players the host's game used to collapse to 3 FPS. In the same test, with
  three copies of the game sharing one PC, it now stays between 8 and 12, and around 20 when the host has most of the processor to itself.

## 1.0.0

First TeamBonk release, made from OmniBonk 1.0.0 (see `THIRD-PARTY-NOTICES.md`).

**Connecting**
- No Steamworks: LAN search, joining by IP address, and room codes through a server you can run yourself.
- Direct links where routers allow it, relaying where they do not, and reconnecting after a dropped link.

**Menu and lobby**
- **Multiplayer** sits in the main menu under Play. All of its screens are made of the game's own windows, buttons and fonts.
- The lobby shows every player with their character, readiness and ping. You choose your character from there, in the game's own
  character screen, and the host picks the map in the game's own map screen.
- After a run everyone returns to the same lobby.

**Playing**
- Everyone builds their own character. XP and gold are shared.
- Weapons, tomes and items that any player has unlocked can be offered to all, for that run only.
- Slow choices are made for you after a time limit instead of holding up the team.
- Rewards earned while dead are kept until you are revived.
- Reviving: open the coffin, beat the ghost. The ghost fades by itself within 30 seconds, nearby enemies freeze when the player
  returns, and both get a moment of protection.
- While down you see who you are watching, what brings you back and how long it takes at most. The minimap follows along.
- Chests give everyone an item without a pause. Shops pause nobody.

**Seeing each other**
- Lasers and Dragon's Breath point at the same enemy on every screen.
- Enemies set on fire, frozen or poisoned look that way for everyone.
- A teammate's Aegis shows the shields they really have left.
- A gun's first shot is no longer invisible to teammates.
- Teammates playing a character you have not unlocked show their portrait instead of a black shape.

**Fixed from the projects this is built on**
- Using the boss altar while its portal was open sent the other players to the next stage without you, for good.
- The minimap stayed at the place of your death after a revive, and lost its arrows when a stage boss died.
- Leaving while waiting for others to load made the next session hang.
- Notifications renamed quests in the Quests menu until the game was restarted.

**Balance**
- Enemies have 25% more health per extra player, bosses 50%.

**Safety**
- The host checks who sent each message, and malformed messages are ignored.
