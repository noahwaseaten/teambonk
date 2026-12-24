using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Scripts.Modal;

namespace TeamBonk.Services
{
    /// <summary>An invite accepted in Steam: with the game running it arrives as an event, otherwise Steam starts the game with it.</summary>
    internal static class SteamInvites
    {
        private static ulong waiting;
        private static SteamJoinListener listener;

        internal static void Start()
        {
            waiting = SteamFriends.ReadInvite(string.Join(' ', Environment.GetCommandLineArgs()));
            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<SteamJoinListener>();
                listener = new SteamJoinListener();
                Steamworks.CallbackDispatcher.Register(listener);
            }
            catch (Exception ex)
            {
                // Friends still find the lobby on the multiplayer screen.
                Plugin.Log.LogWarning($"[steam] accepting invites while the game runs is unavailable: {ex.GetType().Name}: {ex.Message}");
            }

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<SteamKnockListener>();
                knocks = new SteamKnockListener();
                Steamworks.CallbackDispatcher.Register(knocks);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[steam] only friends can join, a Steam code does not work for others: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private static SteamKnockListener knocks;

        internal static void Accepted(string invite)
        {
            waiting = SteamFriends.ReadInvite(invite);
            Plugin.Log.LogInfo($"[steam] an invite was accepted{(waiting == 0 ? ", but not one of ours" : "")}.");
            Follow();
        }

        /// <summary>Also when the main menu opens: from a run, or right after starting the game, it has to wait for that.</summary>
        internal static void Follow()
        {
            if (waiting == 0)
            {
                return;
            }

            if (Plugin.Instance.GetMainMenu() == null)
            {
                Plugin.StartNotification(("TeamBonk", "InviteWaiting"), ("TeamBonk", "InviteWaiting_Description"), [SteamFriends.Instance.NameOf(waiting)]);
                return;
            }

            var friend = waiting;
            waiting = 0;
            if (!SteamFriends.Instance.IsFriend(friend))
            {
                Plugin.Log.LogWarning("[steam] ignored an invite: it is not from a friend.");
                return;
            }

            LobbyPanel.JoinFriend(friend);
        }
    }

    /// <summary>The game's own dispatcher hands Steam's events to these.</summary>
    internal sealed class SteamJoinListener : Steamworks.Callback
    {
        public SteamJoinListener(IntPtr pointer) : base(pointer)
        {
        }

        public SteamJoinListener() : base(ClassInjector.DerivedConstructorPointer<SteamJoinListener>()) => ClassInjector.DerivedConstructorBody(this);

        public override bool IsGameServer => false;

        public override Il2CppSystem.Type GetCallbackType() => Il2CppType.Of<Steamworks.GameRichPresenceJoinRequested_t>();

        /// <summary>GameRichPresenceJoinRequested_t: the friend, then the text of the invite.</summary>
        public override void OnRunCallback(IntPtr pvParam)
        {
            try
            {
                SteamInvites.Accepted(System.Runtime.InteropServices.Marshal.PtrToStringUTF8(pvParam + 8));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[steam] {ex}");
            }
        }

        public override void SetUnregistered()
        {
        }
    }

    /// <summary>Somebody who is not a friend wants to reach us.</summary>
    internal sealed class SteamKnockListener : Steamworks.Callback
    {
        public SteamKnockListener(IntPtr pointer) : base(pointer)
        {
        }

        public SteamKnockListener() : base(ClassInjector.DerivedConstructorPointer<SteamKnockListener>()) => ClassInjector.DerivedConstructorBody(this);

        public override bool IsGameServer => false;

        public override Il2CppSystem.Type GetCallbackType() => Il2CppType.Of<Steamworks.SteamNetworkingMessagesSessionRequest_t>();

        /// <summary>SteamNetworkingMessagesSessionRequest_t: nothing but who it is.</summary>
        public override void OnRunCallback(IntPtr pvParam)
        {
            try
            {
                SteamFriends.Instance.Knocked(pvParam);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[steam] {ex}");
            }
        }

        public override void SetUnregistered()
        {
        }
    }
}
