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
        string[] exempt = ["Introduced", "LobbyRoster", "PlayerDisconnected", "PlayerRespawned", "PlayersStateUpdate", "SpawnedReviver",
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

    [Fact]
    public void The_real_sender_replaces_the_claimed_one()
    {
        IGameNetworkMessage message = new SelectedCharacter { ConnectionId = 3 };
        ((IFromPlayer)message).Sender = 2;
        Assert.Equal(2u, ((SelectedCharacter)message).ConnectionId);
    }
}
