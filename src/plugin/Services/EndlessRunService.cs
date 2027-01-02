using Assets.Scripts.Game.Other;
using Assets.Scripts.Managers;
using BepInEx.Logging;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Helpers;
using System.Collections.Generic;

namespace TeamBonk.Services
{
    /// <summary>
    /// Steers <c>LoadNextStage</c> (VA 0x180421DF0) / <c>LoadFinalStage</c> (0x180421C00) via <c>currentMap</c>/<c>index</c>.
    /// The host sends each room one change ahead. <b>UNVERIFIED, not run in-game.</b>
    /// </summary>
    public interface IEndlessRunService
    {
        bool Active { get; }

        EndlessRoom CurrentRoom { get; }

        int Transitions { get; }

        int CompletedLoops { get; }

        void BeginRun(bool isHost, RunConfig config);

        /// <summary>Always, in Endless: without the host's word a guest works out the same one. Taking the game's own way instead ended their run.</summary>
        bool NextRoomKnown { get; }

        /// <summary>False when this redirected to the other load method.</summary>
        bool OnStageLoadRequested(bool finalStageRequested);

        /// <summary>Host: where the route goes after this room.</summary>
        EndlessRoom NextRoom { get; }

        /// <summary>Guest: back in a run that has come this far already.</summary>
        void Resume(int transitions, EndlessRoom room, EndlessRoom next, int loops);

        /// <summary>The scene's first crypt is only passed through on the way to a later Graveyard room.</summary>
        bool IsPassingFirstCrypt { get; }

        bool TakeGraveyardArrival(out EndlessRoom room);

        bool TakeGraveyardActivation(out EndlessRoom room);

        void Reset();
    }

    internal class EndlessRunService : IEndlessRunService
    {
        private readonly ILobbySettingsService lobbySettingsService;
        private readonly INetTransport transport;
        private readonly ManualLogSource logger;

        private bool isHost;
        private int transitions;
        private EndlessRoom current;
        private bool redirecting;
        private int graveyardPreparedFor = -1;
        private bool graveyardActivationPending;

        // Host only.
        private readonly Dictionary<int, EndlessRoom> planned = [];

        // Client only, by stage-change sequence.
        private readonly Dictionary<int, EndlessRoom> received = [];

        public EndlessRunService(ILobbySettingsService lobbySettingsService, INetTransport transport, ManualLogSource logger)
        {
            this.lobbySettingsService = lobbySettingsService;
            this.transport = transport;
            this.logger = logger;
            EventManager.SubscribeEndlessNextRoomEvents(OnReceivedNextRoom);
        }

        public bool Active { get; private set; }

        public EndlessRoom CurrentRoom => current;

        public int Transitions => transitions;

        public int CompletedLoops { get; private set; }

        public bool NextRoomKnown => Active;

        public void BeginRun(bool isHost, RunConfig config)
        {
            Clear();
            this.isHost = isHost;

            if (!lobbySettingsService.EndlessEnabled)
            {
                return;
            }

            // From the config: on the host MapController may not be set yet here.
            var map = config?.mapData ?? MapController.currentMap;
            // Always its first stage. The config's stage is the tier's, and a run on tier 2 was taken for one that starts on a second stage.
            var start = map == null ? null : EndlessRooms.FromStage(map.eMap, 0, false);
            if (!start.HasValue)
            {
                logger.LogWarning($"[endless] Endless needs a Forest, Desert or Graveyard start (this run: {map?.eMap.ToString() ?? "no map"}); off for this run.");
                return;
            }

            Active = true;
            current = start.Value;
            logger.LogInfo($"[endless] Endless Run on; starting room {current} ({(isHost ? "host leads the route" : "following the host")}).");

            if (isHost)
            {
                PlanAndSend(1);
            }
        }

        public EndlessRoom NextRoom => planned.TryGetValue(transitions + 1, out var room) ? room : EndlessRooms.After(current);

        public void Resume(int transitions, EndlessRoom room, EndlessRoom next, int loops)
        {
            this.transitions = transitions;
            current = room;
            CompletedLoops = loops;
            received[transitions + 1] = next;
        }

        public bool OnStageLoadRequested(bool finalStageRequested)
        {
            if (!Active || redirecting)
            {
                return true;
            }

            var sequence = transitions + 1;
            EndlessRoom room;
            if (isHost)
            {
                if (!planned.Remove(sequence, out room))
                {
                    room = EndlessRooms.After(current);
                }
            }
            else if (!received.Remove(sequence, out room))
            {
                room = EndlessRooms.After(current); // what the host works out too
                logger.LogWarning($"[endless] Stage change {sequence} came before the host's room for it; going to {room}.");
            }

            var mapData = DataManager.Instance?.GetMap(EndlessRooms.Map(room));
            var stage = EndlessRooms.Stage(room);
            if (mapData == null || mapData.stages == null || stage >= mapData.stages.Length || mapData.stages[stage] == null)
            {
                logger.LogError($"[endless] Room {room} has no stage data in this build; Endless off for this run.");
                Active = false;
                return true;
            }

            var stageData = mapData.stages[stage];
            var config = MapController.runConfig;
            if (config != null)
            {
                config.mapData = mapData;
                config.stageData = stageData;
            }

            MapController.currentMap = mapData;
            MapController.currentStage = stageData;
            MapController.isFinalBossStage = false;

            if (EndlessRooms.IsBoss(current))
            {
                CompletedLoops++;
                logger.LogInfo($"[endless] Boss loop {CompletedLoops} cleared.");
            }

            EndlessPace.OnStageChange();
            transitions = sequence;
            current = room;
            logger.LogInfo($"[endless] Stage change {sequence}: {room}.");

            if (isHost)
            {
                PlanAndSend(sequence + 1);
            }

            var finalStage = EndlessRooms.LoadsFinalStage(room);
            MapController.index = finalStage ? stage : stage - 1;

            if (finalStage == finalStageRequested)
            {
                return true;
            }

            redirecting = true;
            try
            {
                if (finalStage)
                {
                    MapController.LoadFinalStage();
                }
                else
                {
                    MapController.LoadNextStage();
                }
            }
            finally
            {
                redirecting = false;
            }

            return false;
        }

        private void PlanAndSend(int sequence)
        {
            var room = EndlessRooms.After(current);
            planned[sequence] = room;
            transport.SendToAllClients(new EndlessNextRoom { Sequence = sequence, Room = (int)room }, NetDelivery.ReliableOrdered);
        }

        private void OnReceivedNextRoom(EndlessNextRoom message)
        {
            if (message == null || !EndlessRooms.IsKnown(message.Room))
            {
                logger.LogWarning($"[endless] Ignored an unknown room {message?.Room} from the host.");
                return;
            }

            received[message.Sequence] = (EndlessRoom)message.Room;
        }

        public bool IsPassingFirstCrypt => Active && EndlessRooms.IsGraveyard(current) && current != EndlessRoom.Crypt1 && graveyardPreparedFor != transitions;

        public bool TakeGraveyardArrival(out EndlessRoom room)
        {
            room = current;
            if (!Active || !EndlessRooms.IsGraveyard(current) || graveyardPreparedFor == transitions)
            {
                return false;
            }

            graveyardPreparedFor = transitions;
            graveyardActivationPending = true;
            return true;
        }

        public bool TakeGraveyardActivation(out EndlessRoom room)
        {
            room = current;
            if (!graveyardActivationPending)
            {
                return false;
            }

            graveyardActivationPending = false;
            return Active;
        }

        public void Reset() => Clear();

        private void Clear()
        {
            Active = false;
            EndlessPace.Reset();
            transitions = 0;
            CompletedLoops = 0;
            redirecting = false;
            graveyardPreparedFor = -1;
            graveyardActivationPending = false;
            planned.Clear();
            received.Clear();
        }
    }
}
