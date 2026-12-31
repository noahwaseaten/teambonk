using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Common.Net;
using Xunit;

namespace TeamBonk.Tests;

/// <summary>Back into a run that goes on, after the game crashed.</summary>
public class ReturnTests
{
    private static Peer Host()
    {
        var host = new Peer();
        Assert.True(host.Net.Host("Host", new byte[] { 1 }, 0), host.Net.Error);
        return host;
    }

    private static Peer Guest(Peer host, ulong device, string name, params object[] others) => Guest(host, host.Net.Port, device, name, others);

    private static Peer Guest(Peer host, int port, ulong device, string name, params object[] others) => Back(host, port, 0, device, name, others);

    private static Peer Back(Peer host, int port, ulong place, ulong device, string name, params object[] others)
    {
        var guest = new Peer();
        guest.Net.DeviceId = device;
        guest.Net.ReturnTo = place;
        guest.Net.Join(name, "127.0.0.1", port);
        Wait.For("an answer", () => guest.Net.State is SessionState.Connected or SessionState.Failed, 4_000, others.Append(host).Append(guest).ToArray());
        return guest;
    }

    [Fact]
    public void Who_was_in_the_run_gets_the_old_place_back_and_a_stranger_does_not()
    {
        using var host = Host();
        var back = new List<uint>();
        host.Net.PeerReturned += (id, _) => back.Add(id);
        using var a = Guest(host, 11, "A");
        using var b = Guest(host, 22, "B", a);
        var place = a.Net.LocalId;
        var secret = a.Net.Place;
        host.Net.Locked = true;

        a.Net.Stop();
        Wait.For("A to be gone", () => host.Left.Count == 1, 2_000, host, b);

        // Any host A ever played with knows the device. It proves nothing.
        using var thief = Guest(host, 11, "A", b);
        Assert.Contains("already started", thief.Net.Error);
        using var guess = Back(host, host.Net.Port, secret + 2, 11, "A", b);
        Assert.Contains("already started", guess.Net.Error);

        using var again = Back(host, host.Net.Port, secret, 11, "A", b);
        Assert.Equal(SessionState.Connected, again.Net.State);
        Assert.Equal(place, again.Net.LocalId);
        Assert.Equal(secret, again.Net.Place);
        Assert.Equal(new[] { place }, back);
        Assert.Equal(2, host.Joined.Count); // not a newcomer

        using var stranger = Guest(host, 33, "A", b, again);
        Assert.Equal("That run has already started. Ask the host to come back to the lobby.", stranger.Net.Error);
        Assert.Equal(2, host.Net.PeerIds.Count());
    }

    [Fact]
    public void A_crash_that_nobody_has_noticed_yet_makes_no_second_player()
    {
        using var host = Host();
        using var bad = new BadNetwork(host.Net.Port);
        using var a = Guest(host, bad.Port, 11, "A");
        var place = a.Net.LocalId;
        host.Net.Locked = true;

        // No goodbye: the host still holds the place.
        bad.Cut = true;
        Wait.For("the host to miss A", () => host.Suspensions.Contains(true), 5_000, host);
        using var again = Back(host, host.Net.Port, a.Net.Place, 11, "A");
        Assert.Equal(place, again.Net.LocalId);
        Assert.Single(host.Left);
        Assert.Single(host.Net.PeerIds);
        host.Say(place, 5);
        Wait.For("a message on the new link", () => again.Got.Count == 1, 2_000, host, again);
    }

    [Fact]
    public void Somebody_who_was_removed_does_not_come_back()
    {
        using var host = Host();
        using var a = Guest(host, 11, "A");
        var secret = a.Net.Place;
        host.Net.Locked = true;
        host.Net.Kick(a.Net.LocalId, "The host removed you from this lobby.");
        using var again = Back(host, host.Net.Port, secret, 11, "A");
        Assert.Contains("removed you", again.Net.Error);
    }

    [Fact]
    public void The_next_run_does_not_remember_the_last_one()
    {
        using var host = Host();
        using var a = Guest(host, 11, "A");
        var secret = a.Net.Place;
        host.Net.Locked = true;
        a.Net.Stop();
        Wait.For("A to be gone", () => host.Left.Count == 1, 2_000, host);
        host.Net.Locked = false;
        host.Net.Locked = true;
        using var again = Back(host, host.Net.Port, secret, 11, "A");
        Assert.Contains("already started", again.Net.Error);
    }

    [Fact]
    public void The_log_leaves_out_what_is_over()
    {
        var log = new RunLog();
        void Note(IGameNetworkMessage m, RunLog.Use left = RunLog.Use.Gone) => log.Note(m, _ => left);

        Note(new SpawnedObject { Id = 1, PrefabName = "Shrine" });
        Note(new SpawnedObject { Id = 2, PrefabName = "Altar" });
        Note(new SpawnedObject { Id = 3, PrefabName = "Shop" });
        Note(new SpawnedEnemy { Id = 1, TargetId = 5 });
        Note(new SpawnedEnemy { Id = 2, TargetId = 5 });
        Note(new SpawnedPickup { Id = 1 });
        Note(new InteractableUsed { NetplayId = 1 });
        Note(new InteractableUsed { NetplayId = 2 }, RunLog.Use.Changed);
        Note(new InteractableUsed { NetplayId = 3 }, RunLog.Use.Personal);
        Note(new EnemyDied { EnemyId = 1 });
        Note(new RetargetedEnemies { Enemy_NewTargetids = new[] { (2u, 7u) } });
        Note(new PickupApplied { PickupId = 1 });

        Assert.Equal(new[] { "SpawnedObject 2", "SpawnedObject 3", "SpawnedEnemy 2>7", "InteractableUsed 2" }, log.Stage.Select(m => m switch
        {
            SpawnedObject o => $"SpawnedObject {o.Id}",
            SpawnedEnemy e => $"SpawnedEnemy {e.Id}>{e.TargetId}",
            InteractableUsed u => $"InteractableUsed {u.NetplayId}",
            _ => m.GetType().Name,
        }));

        log.NewStage();
        Assert.Empty(log.Stage);
    }

    [Fact]
    public void A_player_who_was_brought_back_is_not_down_in_the_log()
    {
        var log = new RunLog();
        void Note(IGameNetworkMessage m) => log.Note(m, _ => RunLog.Use.Gone);
        Note(new PlayerDied { PlayerId = 2 });
        Note(new SpawnedReviver { OwnerConnectionId = 2, ReviverId = 9 });
        Assert.Equal(2, log.Stage.Count());
        Note(new PlayerRespawned { OwnerId = 2 });
        Assert.Empty(log.Stage);
    }

    [Fact]
    public void Builds_outlast_the_stage_and_leave_with_their_player()
    {
        var log = new RunLog();
        void Note(IGameNetworkMessage m) => log.Note(m, _ => RunLog.Use.Gone);
        Note(new WeaponAdded { OwnerId = 1, Weapon = 4, Upgrades = new List<StatModifierModel>() });
        Note(new ItemAdded { OwnerId = 1, EItem = 8 });
        Note(new ItemAdded { OwnerId = 1, EItem = 8 });
        Note(new ItemRemoved { OwnerId = 1, EItem = 8 });
        Note(new ItemAdded { OwnerId = 2, EItem = 3 });
        Note(new PlayerStatsChanged { OwnerId = 1, Stats = new() { [1] = 1f, [2] = 2f } });
        Note(new PlayerStatsChanged { OwnerId = 1, Stats = new() { [2] = 5f } });
        log.NewStage();

        Assert.Equal(4, log.Builds.Count());
        var stats = Assert.Single(log.Builds.OfType<PlayerStatsChanged>());
        Assert.Equal((1f, 5f), (stats.Stats[1], stats.Stats[2]));

        log.Forget(1);
        Assert.Equal(2u, Assert.IsType<ItemAdded>(Assert.Single(log.Builds)).OwnerId);
    }
}
