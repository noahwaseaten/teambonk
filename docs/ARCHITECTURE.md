# How TeamBonk works

## Who decides what

One player hosts and their game is the truth. Everyone else sends what they do and shows what the host reports.

| Decided by | What |
|---|---|
| Host | enemies, bosses, damage, kills, most weapon projectiles, pickups, map seed, stage changes, the run's clock, run end |
| Each player's own game | their movement, health, build (weapons, tomes, items), their shop, where their laser and Dragon's Breath aim |
| Host, over everyone's input | who is in the session, the sender of every message, when a shared choice is over, the lobby options |

The host overwrites the sender id in every message a client sends (`IFromPlayer`), so nobody can act as somebody else.

## Parts

| Where | What |
|---|---|
| `src/common/Net/SessionTransport.cs` | One session: hosting, joining, LAN search, room codes, direct links, relay fallback, reconnecting. Knows nothing about the game, so the tests run it without one |
| `src/common/Net/ReliableChannel.cs` | Numbers, confirms and replays important messages, so a reconnect neither loses nor repeats one |
| `src/common/Net/PublicEndpoint.cs`, `ReplyMailbox.cs` | Invite codes: finding our public address (STUN, through the game's own socket) and bringing the guest's address to the host (ntfy), so that both routers are opened from the inside |
| `src/common/Net/RelayServer.cs`, `src/server` | The optional server: room codes, help with routers, relaying |
| `src/common/Messages` | Everything that is sent. MemoryPack is positional: any change raises `Protocol.Version` |
| `src/plugin/Services` | Game state. `SynchronizationService` applies messages, `StateBroadcastService` sends the steady streams, `EncounterService` runs shared choices |
| `src/plugin/Patches` | Harmony hooks into the game. Each starts by checking that a co-op run is on, so single player is untouched |

## Connecting

With `SteamOnly` (on from the first start with Steam) a session has no socket that others can reach. `SteamFriends` carries the same frames over Steam's messages,
with direct routes switched off, so all of it goes through Steam's relays. A Steam friend may join as they are. Anybody else needs the
lobby's key, which is in the TS code next to the host's account number, and after 10 wrong keys an account gets no more answers. The host
takes the name and the account from Steam and not from what the guest says.

Without it:

1. A player on the same network is found by a LAN broadcast. An IP address works directly.
2. Without a server the host shows an invite code: their public address, as seen by a STUN server through the game's own socket.
   The guest dials it and leaves their own address at a place on ntfy that only the code leads to. The host sends packets there,
   which makes the host's router let the guest in. Without ntfy the guest's address is a reply code for the host to paste.
3. With a server configured the host gets a room code. The guest asks the server for that room, and both sides try a direct
   link through their routers.
4. If that fails, the server passes the traffic along.
5. If a link drops, the player keeps their place for a while and picks up where they were.

A different mod version is refused with a message that says so.

## From the menu to a run and back

`LobbyPanel` (built with `MenuKit` out of clones of the game's own windows) is a hub. Choosing a character or a map opens the
game's own screen; `MainMenuPatches` lead its CONFIRM and its X back to the lobby. The host's CONFIRM on the map screen locks the
session and sends `RunStarted` with the map and its seed.

A stage starts only when every player reports it loaded (`ReadinessService`). A guest repeats its report until the host answers,
and somebody who leaves is no longer waited for.

When the run is over for the whole team, opening the menu resets the game state but keeps the connections
(`NetworkHandler.ResetNetworking(keepLobby: true)`). The host sends the roster again, and each guest that is back answers with
its character.

## Shared progress, separate builds

- XP and gold are shared, so everyone levels up at the same moment. The game pauses for all, each player chooses from their own
  offers, and the host releases everyone once all have reported.
- **Same start** (`Patches/SameStart.cs`, `SharedRoll`): on the first stage level-ups, Moai and shrines are rolled from the session's seed
  and the number of the reward, so nothing needs to be sent. New weapons and tomes come from one queue for the team; whoever cannot take
  one gets the next.
- Charge shrines are the same roll on every stage, with the average luck of the team. Whether one is golden comes from the seed and
  where it stands.
- Chests share their rarity on every stage, rolled from the same seed with the average luck of the team. Which item of that rarity it is,
  each game rolls for itself.
- Choosing has a time limit (30 seconds by default). When it runs out the first offer is taken, so nobody loses a reward and
  nobody is held up. A lost connection stops counting at once.
- A dead player's rewards wait until they are revived.
- Opening a chest starts the same kind of round: the game pauses and every player opens their own. With `InstantChests` everyone gets their
  item without a window instead. Shops and microwaves are personal and pause nobody;
  `Helpers/Protection.cs` keeps the player unharmed while such a window is open.
- **Pings** (`Helpers/Ping.cs`) send a position, and the id of an enemy; every game looks up by itself what stands there and
  outlines it with the game's own outline materials (`Helpers/PingOutline.cs`).
- **Aiming** (`Helpers/AimLock.cs`): the game reads the aim button only with a Shotgun or a Sniper Rifle, which is one flag in the weapon
  inventory. With it set for everyone, `EnemyTargeting.GetEnemy` answers with the enemy next to the crosshair. The host fires everyone's
  weapons, so guests tell it which enemy they aim at (`PlayerAimed`).
- **Teammates' attacks** (`Helpers/TeammateLook.cs`) can be faded with see-through copies of their materials. The game's particle
  shaders cannot be see-through (opacity only removes pixels), so those effects are drawn with `Sprites/Default`; models get their opacity
  from the game's `ParticleOpacity`, which would overwrite any other. The game reuses these objects for everybody, so the fade comes off whenever one returns to its pool or is taken from it.
- **What a player is busy with** (`PlayerBusy`, `Helpers/TeamBreak.cs`) goes to everyone when it changes. The teammates' panels show it, and
  when all are in the pause menu each game pauses by itself; nobody decides it for the others.
- **Votes** (`Helpers/TeamVote.cs`, rules in `TeamDecision`) are only for what changes the run for all. The host counts and sends the
  whole vote each time; whoever asked then uses the portal, altar or shrine on their own machine, through the usual path. One vote is open at a time; the
  host keeps the rest in line (`VoteLine`) and sends what comes next along with the open vote.
- **Unlocks are pooled for the run.** Each player's game tells the host which weapons, tomes and items they have unlocked; the
  union is what all are offered. Nothing is written to anyone's save.

## Seeing each other's attacks

- Projectiles are created by the host for every player and sent to all, with the owner's size and lifetime.
- Auras, shields and beams run on every machine as a copy on the teammate's model, using the teammate's stats.
- A laser or fire breath picks its target anew on each machine, so the owner sends what it is aimed at (`AttackAimed`).
- Burning, frozen, poisoned... enemies are part of the enemy stream. A client gives its enemy the same status for show.
- Item effects are sent by whichever machine runs the item (`ItemVisualEffects`, `ItemProjectilesSpawned`).

## Traffic

Positions go out unreliably at 60 (players), 40 (enemies that changed) and 20 (projectiles) times a second; events are reliable.
Settings under `[Diagnostics]` log bandwidth, frame times and a comparison of host and client state.

More detail, much of it from the projects this one is based on, is in `docs/netplay`.

## Hooks on busy methods

A Harmony hook on an IL2CPP game enters .NET on every call. That is fine for most methods, but not for the ones the game calls for every
enemy in every physics step. Those nine go through `Patches/NativeGate.cs`: a few machine instructions look at a flag and jump straight to
the game's own method unless there is something to do.

- Unity's `transform`, `position`, `rotation` and `Rigidbody.position` getters: .NET is entered only while a teammate's action is being
  replayed, or when the object is destroyed.
- Enemy movement: skipped on guests, untouched on the host.
- Whom an enemy walks towards: looked up four times a second, not in every step.

If a gate cannot be installed, the ordinary Harmony hook takes its place and a warning is logged.

The host reads enemies for the network stalest first and stops when the message is full. With `LogFrameTiming` on, the `[perf]` lines show
frame times and physics steps per frame. A rising step count means that slow frames are being paid for with extra steps.
