using BepInEx.Configuration;
using UnityEngine;

namespace TeamBonk.Configuration
{
    public static class ModConfig
    {
        private static ConfigFile configFile;

        public static ConfigEntry<string> PlayerName { get; private set; }
        public static ConfigEntry<bool> SteamOnly { get; private set; }
        public static ConfigEntry<bool> SteamOnlyChosen { get; private set; }
        public static ConfigEntry<string> AcceptedMods { get; private set; }
        public static ConfigEntry<bool> FadeTeammateAttacks { get; private set; }
        public static ConfigEntry<float> TeammateAttackOpacity { get; private set; }
        public static ConfigEntry<bool> CheckForUpdates { get; private set; }
        public static ConfigEntry<bool> BetaVersions { get; private set; }
        public static ConfigEntry<KeyCode> PingKey { get; private set; }
        public static ConfigEntry<KeyCode> TeamBonkKey { get; private set; }
        public static ConfigEntry<bool> VoteWithMouse { get; private set; }
        public static ConfigEntry<KeyCode> VoteYesKey { get; private set; }
        public static ConfigEntry<KeyCode> VoteNoKey { get; private set; }
        public static ConfigEntry<string> ServerAddress { get; private set; }
        public static ConfigEntry<int> ServerPort { get; private set; }
        public static ConfigEntry<string> InviteServers { get; private set; }
        public static ConfigEntry<string> ReplyService { get; private set; }
        public static ConfigEntry<int> HostPort { get; private set; }
        public static ConfigEntry<bool> RelayOnly { get; private set; }
        public static ConfigEntry<int> ChoiceSeconds { get; private set; }
        public static ConfigEntry<bool> SaveProgress { get; private set; }
        public static ConfigEntry<bool> TeamQuests { get; private set; }
        public static ConfigEntry<bool> EnabledSharedExperience { get; private set; }
        public static ConfigEntry<bool> ShareUnlocks { get; private set; }
        public static ConfigEntry<bool> SameStart { get; private set; }
        public static ConfigEntry<bool> ItemTrading { get; private set; }
        public static ConfigEntry<bool> SkipChestAnimation { get; private set; }

        public static ConfigEntry<bool> NeverPause { get; private set; }
        public static ConfigEntry<bool> ShrineDuoBoost { get; private set; }
        public static ConfigEntry<bool> TeamBonk { get; private set; }
        public static ConfigEntry<bool> LastStands { get; private set; }
        public static ConfigEntry<bool> HarderSwarm { get; private set; }
        public static ConfigEntry<bool> AimMode { get; private set; }
        public static ConfigEntry<bool> SmallCards { get; private set; }
        public static ConfigEntry<bool> OriginalGame { get; private set; }
        public static ConfigEntry<bool> EndlessRun { get; private set; }
        public static ConfigEntry<float> ChoiceGuardSeconds { get; private set; }
        public static ConfigEntry<bool> LogAllocationRate { get; private set; }
        public static ConfigEntry<bool> LogFrameTiming { get; private set; }
#if DEBUG
        // Debug-only, so a player cannot turn the bot on by editing their config.
        public static ConfigEntry<bool> BotMode { get; private set; }
        public static ConfigEntry<bool> BotInvincible { get; private set; }
        public static ConfigEntry<float> BotFollowDistance { get; private set; }
        public static ConfigEntry<float> BotStuckSeconds { get; private set; }
        public static ConfigEntry<bool> AutoHost { get; private set; }
        public static ConfigEntry<int> AutoHostPlayers { get; private set; }
        public static ConfigEntry<float> AutoHostStageMinutes { get; private set; }
        public static ConfigEntry<string> AutoHostMap { get; private set; }
        public static ConfigEntry<string> TestItems { get; private set; }
        public static ConfigEntry<string> TestWeapons { get; private set; }
        public static ConfigEntry<string> TestCharacter { get; private set; }
        public static ConfigEntry<bool> TestSeekBurgers { get; private set; }
        public static ConfigEntry<int> TestSpawnEnemies { get; private set; }
        public static ConfigEntry<float> TestFrailSeconds { get; private set; }
        public static ConfigEntry<int> TestMapTier { get; private set; }
        public static ConfigEntry<bool> TestLobbyExits { get; private set; }
        public static ConfigEntry<bool> TestOpenPauseMenu { get; private set; }
        public static ConfigEntry<bool> TestSeekShadyGuy { get; private set; }
        public static ConfigEntry<bool> TestSeekEverything { get; private set; }
        public static ConfigEntry<bool> TestShareShrines { get; private set; }
        public static ConfigEntry<bool> TestShowLobbyOptions { get; private set; }
#endif
        public static ConfigEntry<bool> LogEncounterPause { get; private set; }
        public static ConfigEntry<bool> LogBandwidth { get; private set; }
        public static ConfigEntry<bool> LogDesync { get; private set; }
        public static ConfigEntry<bool> LogUnityStackTraces { get; private set; }
        public static ConfigEntry<bool> LogUnityMessageStackTraces { get; private set; }

        public static void Initialize(ConfigFile config)
        {
            configFile = config;

            PlayerName = config.Bind(
                "Player",
                "PlayerName",
                "Player",
                "Your name for other players, when the game does not run through Steam. With Steam it is your name there."
            );
            FadeTeammateAttacks = config.Bind(
                "Player",
                "FadeTeammateAttacks",
                false,
                "Show the attacks of teammates see-through, so that your own stand out. Nothing is hidden, and only your own screen " +
                "changes. Also in the lobby, under Options, and in the game's settings."
            );
            CheckForUpdates = config.Bind(
                "Player",
                "CheckForUpdates",
                true,
                "Ask GitHub when the game starts and after every run whether there is a newer TeamBonk, and say so in the menu. It is only installed when you press the button."
            );
            BetaVersions = config.Bind(
                "Player",
                "BetaVersions",
                false,
                "Also offer versions that are still being tried out, for copies that were not installed from Thunderstore. Everyone in a " +
                "team should have the same version. Also in the game's settings."
            );
            TeammateAttackOpacity = config.Bind(
                "Player",
                "TeammateAttackOpacity",
                0.3f,
                "How much of them stays visible with FadeTeammateAttacks: from 0.1 (barely) to 1 (all)."
            );
            PingKey = config.Bind(
                "Keys",
                "Ping",
                KeyCode.Mouse2,
                "Shows the team what you are looking at. Mouse2 is the middle mouse button. On a controller it is the interact button, " +
                "with nothing in reach."
            );
            TeamBonkKey = config.Bind("Keys", "TeamBonk", KeyCode.F, "Starts the Team Bonk when it is ready, or joins it. On a controller: hold the interact button, with nothing in reach.");
            VoteWithMouse = config.Bind("Keys", "VoteWithMouse", true, "Hold left click to pick the left choice of a team vote, or right click for the right one. A quick right click still turns aiming on or off. Off: the two keys below. Also in the game's settings.");
            VoteYesKey = config.Bind("Keys", "VoteYes", KeyCode.F1, "Hold for the left choice of a team vote, with VoteWithMouse off. On a controller: hold the interact button.");
            VoteNoKey = config.Bind("Keys", "VoteNo", KeyCode.F2, "Hold for the right choice of a team vote, with VoteWithMouse off. On a controller: tap the interact button.");
            SteamOnly = config.Bind(
                "Network",
                "SteamOnly",
                true,
                "Play through Steam's relays only. Nobody in the lobby can see anybody's IP address, everyone has their Steam name, and codes " +
                "contain no address. Off: people without Steam can join too, and your IP address is in the code you give them. Also in the " +
                "game's settings. The other settings here only matter while this is off."
            );
            AcceptedMods = config.Bind("Network", "AcceptedMods", "", "Set by the mod: the different mods for which you last pressed Join Anyway.");
            SteamOnlyChosen = config.Bind("Network", "SteamOnlyChosen", false, "Set by the mod. While it's false, SteamOnly follows whether the game started with Steam.");
            ServerAddress = config.Bind(
                "Network",
                "ServerAddress",
                "",
                "Address of a TeamBonk server (see docs/SERVER.md). It gives your lobby a room code and helps players behind " +
                "routers reach each other. Leave empty to play over LAN or by IP address only. Guests do not need to set it: " +
                "the invite you copy from the lobby contains it."
            );
            ServerPort = config.Bind(
                "Network",
                "ServerPort",
                Common.Net.RelayServer.DefaultPort,
                "UDP port of that server."
            );
            InviteServers = config.Bind(
                "Network",
                "InviteServers",
                "stun.l.google.com:19302,stun.cloudflare.com:3478",
                "Public STUN servers that tell the game its own internet address, for invite codes. They see that address and " +
                "nothing else. Leave empty to never ask them; then there are no invite codes."
            );
            ReplyService = config.Bind(
                "Network",
                "ReplyService",
                "https://ntfy.sh",
                "Public ntfy server through which the game of a friend who uses your invite code tells yours their internet address, " +
                "so that your router lets them in. Nothing else goes through it. Leave empty to exchange reply codes by hand."
            );
            HostPort = config.Bind(
                "Network",
                "HostPort",
                Common.Net.SessionTransport.DefaultPort,
                "UDP port used when you host. The next free port is used if it is taken. If friends cannot join with your " +
                "invite code, forwarding this port on your router helps. Joining through Steam never needs that."
            );
            RelayOnly = config.Bind(
                "Network",
                "RelayOnly",
                false,
                "When you join: do not show the host your IP address. Room codes then always go through the server, Steam goes through its " +
                "relays, and invite codes are refused. Adds latency. It does not hide the address of a host who gives out an invite code."
            );
            LogAllocationRate = config.Bind(
                "Diagnostics",
                "LogAllocationRate",
                false,
                "Log the mod's own managed allocation rate every 10 seconds during a session. Off " +
                "by default. Turn it on when investigating stutter: the Unity Profiler cannot " +
                "attach to a retail IL2CPP build, so this is how GC pressure gets measured here."
            );
#if DEBUG
            BotMode = config.Bind(
                "Bot",
                "BotMode",
                false,
                "Developer tool, leave off for normal play. Turns this copy of the game into a test " +
                "bot that joins the host's lobby by itself, follows the host, cannot take damage, " +
                "picks rewards at random, uses nearby chests and shrines, and revives the host. " +
                "Meant for a second copy on the same PC (see docs/netplay/05-local-testing.md)."
            );
            BotInvincible = config.Bind(
                "Bot",
                "BotInvincible",
                true,
                "Developer tool. With BotMode on, whether the bot cannot take damage. Turn it off to " +
                "let the bot die, so a run can reach game over and the end screen, and so a bot's " +
                "death and revive can be tested. Needs a restart."
            );
            BotFollowDistance = config.Bind(
                "Bot",
                "BotFollowDistance",
                8f,
                "Developer tool. How far, in world units, the bot may drift from the host it follows."
            );
            TestItems = config.Bind(
                "Testing",
                "TestItems",
                "",
                "Developer tool, leave empty for normal play. Items this copy of the game is given " +
                "when a multiplayer run starts, comma-separated by internal item name, with an " +
                "optional count: \"IceCube, CursedDoll*2, Cactus\". Names are the game's EItem " +
                "names (Big Bonk is Bonker, Thunder Mitts is GloveLightning); an unknown name is " +
                "logged and skipped. Granted once per session, through the normal item path, so " +
                "every peer sees them. Each run also logs its end-screen damage rows (OB-45)."
            );
            TestWeapons = config.Bind(
                "Testing",
                "TestWeapons",
                "",
                "Developer tool, leave empty for normal play. Weapons this copy of the game is given " +
                "when a multiplayer run starts, comma-separated by the game's EWeapon names: " +
                "\"Mine, Rockets\". Granted once per session through the normal weapon path, so every " +
                "peer sees them; a weapon already held is skipped."
            );
            TestCharacter = config.Bind(
                "Testing",
                "TestCharacter",
                "",
                "Developer tool, leave empty for normal play. The character the bot picks, by the " +
                "game's ECharacter name (\"TonyMcZoom\"), or several with commas, one per run; empty picks at random."
            );
            TestSeekBurgers = config.Bind(
                "Testing",
                "TestSeekBurgers",
                false,
                "Developer tool, leave off for normal play. A following bot walks into the nearest " +
                "Borgor burger copy, so the eaten path runs (OB-62)."
            );
            TestOpenPauseMenu = config.Bind(
                "Testing",
                "TestOpenPauseMenu",
                false,
                "Developer tool, leave off for normal play. The bot opens the pause menu every 15 s and leaves it open, " +
                "so a reward window arriving under it runs the OB-64 path."
            );
            TestSeekEverything = config.Bind(
                "Testing",
                "TestSeekEverything",
                false,
                "Debug builds only. Bots teleport to every kind of interactable on the map and use it, with gold to pay for it.");

            TestSeekShadyGuy = config.Bind(
                "Testing",
                "TestSeekShadyGuy",
                false,
                "Developer tool, leave off for normal play. From 3 min into a stage the bot detours to the " +
                "stage's Shady Guy at any range and shops there (OB-67)."
            );
            TestShareShrines = config.Bind(
                "Testing",
                "TestShareShrines",
                false,
                "Developer tool, leave off for normal play. The auto-host walks to the nearest charge shrine and stands in " +
                "it until it completes; a client bot walks into the shrine its host stands at (Duo Shrines)."
            );
            TestShowLobbyOptions = config.Bind(
                "Testing",
                "TestShowLobbyOptions",
                false,
                "Developer tool, leave off for normal play. The auto-host opens the lobby's Netplay Options view for a " +
                "few seconds before starting, so its layout can be checked and screenshotted."
            );
            TestLobbyExits = config.Bind(
                "Testing",
                "TestLobbyExits",
                false,
                "Developer tool, leave off for normal play. The auto-host removes a player from the lobby and then leaves while the others choose a character."
            );
            TestMapTier = config.Bind(
                "Testing",
                "TestMapTier",
                0,
                "Developer tool, leave 0 for normal play. The auto-host starts this tier of the map (1 to 3). Higher tiers have more stages."
            );
            TestFrailSeconds = config.Bind(
                "Testing",
                "TestFrailSeconds",
                0f,
                "Developer tool, leave 0 for normal play. Every so many seconds the bot is left with 1 health and no shield, so that " +
                "the next hit kills it."
            );
            TestSpawnEnemies = config.Bind(
                "Testing",
                "TestSpawnEnemies",
                0,
                "Developer tool, leave 0 for normal play. The host asks for this many extra skeletons, 30 s into a run, " +
                "through the capped spawn path, so the enemy cap (or No Enemy Cap) shows in the [enemy-cap] log line."
            );
            BotStuckSeconds = config.Bind(
                "Bot",
                "BotStuckSeconds",
                6f,
                "Developer tool. Seconds without progress toward its target before the bot " +
                "teleports next to the host."
            );
            AutoHost = config.Bind(
                "Bot",
                "AutoHost",
                false,
                "Developer tool, leave off for normal play. With BotMode on, this copy hosts instead " +
                "of joining: it opens a lobby (its room code reaches BotMode copies through the " +
                "room-code file), starts once AutoHostPlayers are in and ready, picks a character and " +
                "the map, wanders the stage, and moves on to the next stage after AutoHostStageMinutes. " +
                "Together with a BotMode copy, a test session needs no one at the keyboard " +
                "(scripts/test/run-local-session.ps1). Needs a restart."
            );
            AutoHostPlayers = config.Bind(
                "Bot",
                "AutoHostPlayers",
                2,
                "Developer tool. With AutoHost on, how many players (the host included) must be in " +
                "the lobby and ready before it starts."
            );
            AutoHostStageMinutes = config.Bind(
                "Bot",
                "AutoHostStageMinutes",
                3f,
                "Developer tool. With AutoHost on, minutes on each stage before the host opens the " +
                "stage's portal and goes through it. 0 stays on the first stage."
            );
            AutoHostMap = config.Bind(
                "Bot",
                "AutoHostMap",
                "Desert",
                "Developer tool. With AutoHost on, the map it picks: Forest, Desert, Hell or Graveyard " +
                "(the game's EMap names). Desert has the fewest obstacles and puzzles for a bot. Empty " +
                "keeps whatever map the menu has selected."
            );
#endif
            LogFrameTiming = config.Bind(
                "Diagnostics",
                "LogFrameTiming",
                false,
                "Log frame timing every 10 seconds during a session instead of once a minute: average FPS, the 1% and 0.1% " +
                "lows, the worst frame, how many frames took over 33 ms and over 100 ms, gen-2 " +
                "garbage collections, and the enemy and player count at the time. " +
                "Turn it on for performance testing; the lows and the >100 ms count are what show " +
                "stutter, which an average hides. Pairs with LogAllocationRate and LogBandwidth, " +
                "which report over the same 10 seconds."
            );
            LogEncounterPause = config.Bind(
                "Diagnostics",
                "LogEncounterPause",
                false,
                "Log whether the encounter-window pause actually holds while the window is open. " +
                "Off by default. Turn it on to investigate enemies taking damage during a reward " +
                "pop-up (OB-13): it prints one line whenever the window state, MyTime.paused or " +
                "Physics.simulationMode changes, and flags any moment the window is open without " +
                "the game being paused."
            );
            LogDesync = config.Bind(
                "Diagnostics",
                "LogDesync",
                false,
                "Compare the host's and each client's view of the run every 5 seconds and log what " +
                "disagrees: enemy and pickup counts, player level, the shared-experience barrier " +
                "round, and every interactable counter. Off by default. Turn it on on EVERY machine " +
                "for a test session, and only when everyone runs the same build - an older build " +
                "cannot read the message. Costs about 20 bytes per second. A mismatch is only " +
                "reported if it persists across two comparisons, so in-flight spawns are not noise."
            );
            LogBandwidth = config.Bind(
                "Diagnostics",
                "LogBandwidth",
                false,
                "Log outgoing bandwidth per message type every 10 seconds, plus the state of the " +
                "link to each peer. Off by default. Use it to find which stream is responsible " +
                "for a bandwidth problem, or to see how a session is holding up on a poor " +
                "connection."
            );
            LogUnityStackTraces = config.Bind(
                "Diagnostics",
                "LogUnityStackTraces",
                false,
                "Re-enable Unity's script stack traces. Note that BepInEx's own LogOutput.log " +
                "records the exception message and discards the stack trace regardless of this " +
                "setting - read Unity's player log instead, at " +
                @"%USERPROFILE%\AppData\LocalLow\Ved\Megabonk\Player.log, which keeps " +
                "the full trace. Off by default because it changes logging for the whole game, " +
                "not just the mod."
            );
            LogUnityMessageStackTraces = config.Bind(
                "Diagnostics",
                "LogUnityMessageStackTraces",
                false,
                "Also record script stack traces for Unity's plain Log and Warning messages, such as " +
                "'Look rotation viewing vector is zero' (OB-25), in Unity's player log at " +
                @"%USERPROFILE%\AppData\LocalLow\Ved\Megabonk\Player.log. Needs LogUnityStackTraces " +
                "on too. Off by default: it adds a stack to every message the game logs, so the " +
                "player log grows quickly. Turn it on for one run, then off."
            );
            ChoiceGuardSeconds = config.Bind(
                "Gameplay",
                "ChoiceGuardSeconds",
                1f,
                "A reward window takes no choice for this many seconds after it opens, and not before you let go of jump. " +
                "Jump is also confirm, and a teammate can open a window while you are jumping. A mouse click always counts. " +
                "Set to 0 to disable."
            );
            // Was "AllowSavesDuringNetplay" and off, which is written in every older config file. Hence the new name.
            SaveProgress = config.Bind(
                "Gameplay",
                "SaveProgress",
                true,
                "Keep the quests, silver, unlocks and statistics you earn in team runs. Off: after a team run your save is as it was before it."
            );
            TeamQuests = config.Bind(
                "Gameplay",
                "TeamQuests",
                false,
                "Extra quests for playing together, in a tab of their own in the Quests screen. Only for you. What you have done stays when you turn it off."
            );
            EnabledSharedExperience = config.Bind(
                "Gameplay",
                "SharedExperience",
                true,
                "Everyone earns the same XP and gold and levels up together. The game pauses while each player picks their own reward, " +
                "then resumes for everyone at once, unless NeverPause is on. Off gives each player their own XP and never pauses. " +
                "Builds are always your own. Only the host's setting counts."
            );
            TeamBonk = config.Bind("Gameplay", "TeamBonk", true, "Kills fill a circle, and when it is full the team can bring the hammer down. Only the host's setting counts.");
            LastStands = config.Bind("Gameplay", "LastStands", true, "When everyone is down you get a few seconds to dig yourselves out, twice a run. Off: the run is over. Only the host's setting counts.");
            HarderSwarm = config.Bind("Gameplay", "HarderSwarm", true, "Enemies hit harder and have more health the longer the final swarm lasts. Only the host's setting counts.");
            AimMode = config.Bind("Player", "AimMode", true, "Right click sends your attacks at the enemy you look at. Off: the game's own aiming. Also in the game's settings.");
            SmallCards = config.Bind("Player", "SmallCards", false, "Always show your teammates on small cards, as with five players. Also in the game's settings.");
            NeverPause = config.Bind(
                "Gameplay",
                "NeverPause",
                false,
                "The game goes on while players choose. Level-ups and what teammates open wait until you press the interact button with nothing " +
                "in reach; your own chests and shrines open at once. You are protected for up to 10 seconds while you choose. Only the host's setting counts."
            );
            ChoiceSeconds = config.Bind(
                "Gameplay",
                "ChoiceSeconds",
                30,
                new ConfigDescription(
                    "How long a player may hold up the others while the game is paused for rewards. After that their first option " +
                    "is taken for them. Only the host's setting counts.",
                    new AcceptableValueRange<int>(10, 120))
            );
            SameStart = config.Bind(
                "Gameplay",
                "SameStart",
                true,
                "On the first stage everyone is offered the same level-ups and shrine rewards, and picks their own from them. " +
                "Chests are always random for each player. From the second stage on everyone has their own luck. Only the host's setting counts."
            );
            ItemTrading = config.Bind(
                "Gameplay",
                "ItemTrading",
                false,
                "Everyone can give a teammate one of their items on every stage, in the pause menu. Only the host's setting counts."
            );
            ShareUnlocks = config.Bind(
                "Gameplay",
                "ShareUnlocks",
                true,
                "During a run, weapons, tomes and items that any player has unlocked can be offered to everyone. Nothing is unlocked " +
                "permanently. Only the host's setting counts."
            );
            OriginalGame = config.Bind(
                "Lobby",
                "OriginalGame",
                false,
                "Play Megabonk without what TeamBonk adds to it. Same Start, Duo Shrines, Endless, Item Trading and shared unlocks " +
                "are off, whatever their own settings say. So are team quests, the same chest rarity for everyone, digging, revive speed and last " +
                "stands: only a teammate can revive you, and the run is over when everybody is down. Only the host's setting counts."
            );
            SkipChestAnimation = config.Bind(
                "Lobby",
                "InstantChests", // was SkipChestAnimation, on by default; a new name so that saved files get the new default
                false,
                "Off: a chest freezes the game for the whole team, and everyone opens their own at the same time. On: " +
                "every chest opens straight into your items, with no chest window and no freeze, for every player, whatever their own " +
                "Skip Chest Animation game setting says. With Shared XP on, this lobby setting decides for everyone (so nobody waits " +
                "on a window only they can see); with Shared XP off, a player's own game setting still works too. " +
                "Only the host's setting counts: it applies to everyone in the session."
            );
            ShrineDuoBoost = config.Bind(
                "Lobby",
                "ShrineDuoBoost",
                false,
                "Duo Shrines: a charge shrine fills faster with every player standing in it: twice as fast with two, three times " +
                "with three, and so on. " +
                "Only the host's setting counts: it applies to everyone in the session."
            );
            EndlessRun = config.Bind(
                "Lobby",
                "EndlessRun",
                false,
                "Endless Run: the run never ends at the tier's last stage. It goes through Forest, Desert and Graveyard in turn, each in its own order " +
                "(the Graveyard's crypts and surface count as rooms), with a boss (Ent, Pharaoh or the Ghost King) after every three; only death ends it. " +
                "Start the run on Forest, Desert or Graveyard. " +
                "Only the host's setting counts: it applies to everyone in the session."
            );
        }

        public static void Save()
        {
            configFile?.Save();
        }
    }
}
