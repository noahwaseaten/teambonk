# Changelog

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
