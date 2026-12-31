using Xunit;
using System.Reflection;
using System.Text.RegularExpressions;
using MemoryPack;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;

namespace TeamBonk.Tests;

public class MessageTests
{
    private static readonly Type[] Messages = typeof(IGameNetworkMessage)
        .GetCustomAttributes<MemoryPackUnionAttribute>().Select(a => a.Type).ToArray();

    /// <summary>A client could otherwise act in another player's name. The exceptions are sent by the host only, or name a killer.</summary>
    [Fact]
    public void Messages_that_name_a_player_are_stamped_by_the_host()
    {
        string[] exempt = ["LobbyRoster", "PlayerDisconnected", "PlayerLinkChanged", "PlayerBack", "PlayerRespawned", "PlayersStateUpdate", "ReviveProgress", "SpawnedReviver",
            "LightningStrike", "EnemyDied", "EnemyDamaged"];

        var unstamped = Messages
            .Where(t => !typeof(IFromPlayer).IsAssignableFrom(t) && !exempt.Contains(t.Name))
            .Where(t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance)
                .Any(m => m is PropertyInfo or FieldInfo && Regex.IsMatch(m.Name, "(Owner|Sender|Player|Connection)\\w*Id$")))
            .Select(t => t.Name);

        Assert.Empty(unstamped);
    }

    [Fact]
    public void Every_message_survives_the_wire()
    {
        foreach (var type in Messages)
        {
            var sent = (IGameNetworkMessage)Activator.CreateInstance(type)!;
            var bytes = MemoryPackSerializer.Serialize(typeof(IGameNetworkMessage), sent);
            var received = MemoryPackSerializer.Deserialize(typeof(IGameNetworkMessage), bytes);
            Assert.IsType(type, received);
        }
    }

    /// <summary>Guests go by what arrives, and nobody is in it before a host said so.</summary>
    [Fact]
    public void The_original_game_leaves_out_every_extra()
    {
        var settings = new LobbySettings
        {
            EndlessEnabled = true, SharedExperience = true, SkipChestAnimation = true, ShrineDuoBoost = true, SameStart = true, ItemTrading = true, NeverPause = true,
        };
        settings.TeamUnlocks.Items.Add(1);
        Assert.False(settings.OriginalGame);

        settings.MakeOriginal();
        var told = MemoryPackSerializer.Deserialize<LobbySettings>(MemoryPackSerializer.Serialize(settings))!;
        Assert.True(told.OriginalGame);
        Assert.True(told.SharedExperience && told.NeverPause && told.SkipChestAnimation);
        Assert.False(told.EndlessEnabled || told.ShrineDuoBoost || told.SameStart || told.ItemTrading);
        Assert.Empty(told.TeamUnlocks.Items);
    }

    [Fact]
    public void The_real_sender_replaces_the_claimed_one()
    {
        IGameNetworkMessage message = new SelectedCharacter { ConnectionId = 3 };
        ((IFromPlayer)message).Sender = 2;
        Assert.Equal(2u, ((SelectedCharacter)message).ConnectionId);
    }

    [Fact]
    public void Missing_or_nonsense_content_does_not_break_the_host()
    {
        var spawns = new ItemProjectilesSpawned { Spawns = null! };
        ((IFromPlayer)spawns).Sender = 2;
        Assert.Empty(spawns.Spawns);

        spawns.Spawns = [null!, new ItemProjectileSpawn { OwnerId = 9 }];
        ((IFromPlayer)spawns).Sender = 2;
        Assert.Equal(2u, Assert.Single(spawns.Spawns).OwnerId);

        var team = new UnlockSet { Weapons = [1] };
        team.Add(null!);
        team.Add(new UnlockSet { Weapons = null!, Tomes = [2], Items = [3, -1, int.MaxValue] });
        Assert.Equal([1], team.Weapons);
        Assert.Equal([2], team.Tomes);
        Assert.Equal([3], team.Items);
    }

    /// <summary>The router needs the game to run, so this reads its source: a message nobody handles is a feature that silently does nothing.</summary>
    [Fact]
    public void Every_message_has_somebody_who_handles_it()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "TeamBonk.sln")))
        {
            folder = folder.Parent!;
        }

        var services = Path.Combine(folder.FullName, "src", "plugin", "Services");
        var source = File.ReadAllText(Path.Combine(services, "NetMessageRouter.cs")) + File.ReadAllText(Path.Combine(services, "NetTransportService.cs"));
        var unhandled = typeof(IGameNetworkMessage).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IGameNetworkMessage).IsAssignableFrom(type))
            .Where(type => !Handled(type))
            .Select(type => type.Name);

        Assert.Empty(unhandled);

        bool Handled(Type? type) => type != null && type != typeof(object)
            && (System.Text.RegularExpressions.Regex.IsMatch(source, $@"(case|is) {type.Name}\b") || Handled(type.BaseType));
    }
}
