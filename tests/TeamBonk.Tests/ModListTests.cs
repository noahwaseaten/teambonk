using LiteNetLib.Utils;
using TeamBonk.Common.Net;
using Xunit;

namespace TeamBonk.Tests;

public class ModListTests
{
    private static readonly ModEntry Loader = new("CustomCharacterLoader", "1.4.0", false), Slots = new("Slots", "1.1.0", false);
    private static readonly ModEntry Sonic = new("Sonic", "character 2070366220", true);

    private static Peer Host(params ModEntry[] mods)
    {
        var host = new Peer();
        host.Net.Mods = mods;
        Assert.True(host.Net.Host("Host", [1], 0));
        return host;
    }

    private static Peer Join(Peer host, bool anyway, params ModEntry[] mods)
    {
        var guest = new Peer();
        guest.Net.Mods = mods;
        guest.Net.AcceptsOtherMods = anyway;
        guest.Net.Join("Guest", "127.0.0.1", host.Net.Port);
        Wait.For("an answer", () => guest.Net.State is SessionState.Connected or SessionState.Failed, 5_000, host, guest);
        return guest;
    }

    [Fact]
    public void The_same_mods_join_in_whatever_order_they_were_loaded()
    {
        using var host = Host(Loader, Slots, Sonic);
        using var guest = Join(host, false, Sonic, Slots, Loader);
        Assert.Equal(SessionState.Connected, guest.Net.State);
        Assert.Null(guest.Net.HostMods);
    }

    [Fact]
    public void A_guest_with_other_mods_learns_what_the_host_has_and_can_join_anyway()
    {
        using var host = Host(Loader, Slots);
        var told = new List<(string, bool)>();
        host.Net.CameWithOtherMods += (name, joined) => told.Add((name, joined));

        using var guest = Join(host, false, Loader with { Version = "1.3.0" });
        Assert.Equal(SessionState.Failed, guest.Net.State);
        Assert.Equal(new[] { new ModDifference(Loader.Name, false, "1.3.0", "1.4.0"), new ModDifference(Slots.Name, false, null, "1.1.0") },
            ModList.Compare(guest.Net.Mods, guest.Net.HostMods!));
        Assert.Empty(host.Net.PeerIds);

        guest.Net.AcceptsOtherMods = true;
        guest.Net.Join("Guest", "127.0.0.1", host.Net.Port);
        Wait.For("joining anyway", () => guest.Net.State == SessionState.Connected && told.Count == 2, 5_000, host, guest);
        Assert.Equal(new[] { ("Guest", false), ("Guest", true) }, told);
        Assert.Null(guest.Net.HostMods);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void What_a_mod_adds_to_the_game_has_to_be_there_on_both_sides(bool hostHasIt, bool guestHasIt)
    {
        using var host = Host(hostHasIt ? [Loader, Sonic] : [Loader]);
        using var guest = Join(host, true, guestHasIt ? [Loader, Sonic] : [Loader]);
        Assert.Equal(SessionState.Failed, guest.Net.State);
        Assert.True(Assert.Single(ModList.Compare(guest.Net.Mods, guest.Net.HostMods!)).IsContent);
    }

    [Fact]
    public void A_very_long_list_arrives()
    {
        var many = Enumerable.Range(0, 390).Select(i => new ModEntry($"{i} {new string('x', 90)}", "weapon 1", true)).ToArray();
        using var host = Host(many);
        using var guest = Join(host, false);
        Assert.Equal(390, ModList.Compare(guest.Net.Mods, guest.Net.HostMods!).Count);
    }

    [Fact]
    public void Somebody_who_lost_the_connection_comes_back_without_being_asked_about_mods()
    {
        using var host = Host(Loader);
        using var bad = new BadNetwork(host.Net.Port);
        using var guest = new Peer();
        guest.Net.AcceptsOtherMods = true;
        guest.Net.Join("Guest", "127.0.0.1", bad.Port);
        Wait.For("joining", () => guest.Net.State == SessionState.Connected, 5_000, host, guest);
        guest.Net.AcceptsOtherMods = false;
        bad.Cut = true;
        Wait.For("the drop", () => guest.Net.State == SessionState.Reconnecting, 8_000, host, guest);
        bad.Cut = false;
        Wait.For("the return", () => guest.Net.State == SessionState.Connected, 8_000, host, guest);
    }

    [Fact]
    public void Broken_lists_do_not_hang_or_spill_over()
    {
        var writer = new NetDataWriter();
        writer.Put((ushort)60_000);
        Assert.ThrowsAny<Exception>(() => ModList.Read(new NetDataReader(writer.CopyData())));

        var odd = new[] { new ModEntry("a\nb\t<b>", "1", false), new ModEntry("a\nb\t<b>", "2", false) };
        writer.Reset();
        ModList.Write(writer, odd);
        Assert.Empty(ModList.Compare(odd, ModList.Read(new NetDataReader(writer.CopyData()))));
        Assert.All(ModList.Compare(odd, []), d => Assert.DoesNotContain(d.Name, char.IsControl));
    }
}
