using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Services;
using TeamBonk.Common.Messages;
using MemoryPack;
using Xunit;

namespace TeamBonk.Services
{
    /// <summary>Stands in for the plugin's counters.</summary>
    internal static class BandwidthDiagnostics
    {
        internal static void RecordEnemyDamageBatch(int hits, int entries) { }
    }
}

namespace TeamBonk.Tests
{
    /// <summary>Damage on its way from the host to everyone: nothing may be lost, doubled or credited to somebody else.</summary>
    public class DamageTests
    {
        private static void Hit(EnemyDamageAggregator damage, uint enemy, uint attacker, float amount, string source = "Bone", bool crit = false) =>
            damage.Add(enemy, attacker, source, amount, 0, 0, 1f, 0, 0, 0f, crit);

        /// <summary>What a client reads out of the batches: damage per enemy, attacker and source.</summary>
        private static Dictionary<(uint, uint, string), float> Flush(EnemyDamageAggregator damage, List<int>? sizes = null)
        {
            var got = new Dictionary<(uint, uint, string), float>();
            damage.Flush(sent =>
            {
                var bytes = MemoryPackSerializer.Serialize<IGameNetworkMessage>(sent);
                sizes?.Add(bytes.Length);
                var batch = Assert.IsType<EnemyDamagedBatch>(MemoryPackSerializer.Deserialize<IGameNetworkMessage>(bytes));
                Assert.True(batch.IsWellFormed());
                for (var i = 0; i < batch.EnemyIds.Count; i++)
                {
                    var key = (batch.EnemyIds[i], batch.AttackerIds[batch.AttackerIndices[i]], batch.DamageSources[batch.SourceIndices[i]]);
                    got[key] = got.GetValueOrDefault(key) + batch.Damages[i];
                }
            });
            return got;
        }

        [Fact]
        public void Two_players_hitting_one_enemy_keep_their_own_damage()
        {
            var damage = new EnemyDamageAggregator();
            Hit(damage, 7, 1, 10);
            Hit(damage, 7, 2, 5);
            Hit(damage, 7, 1, 10);
            Hit(damage, 7, 2, 5, "Aegis");

            var got = Flush(damage);

            Assert.Equal(3, got.Count);
            Assert.Equal(20, got[(7, 1, "Bone")]);
            Assert.Equal(5, got[(7, 2, "Bone")]);
            Assert.Equal(5, got[(7, 2, "Aegis")]);
            Assert.Empty(Flush(damage)); // never sent twice
        }

        [Fact]
        public void A_crowd_is_split_into_packets_that_fit_and_nothing_is_lost()
        {
            var damage = new EnemyDamageAggregator();
            for (uint enemy = 1; enemy <= 600; enemy++)
            {
                Hit(damage, enemy, 1 + enemy % 6, enemy, "Weapon" + enemy % 30);
            }

            var sizes = new List<int>();
            var got = Flush(damage, sizes);

            Assert.Equal(600, got.Count);
            Assert.All(got, hit => Assert.Equal(hit.Key.Item1, hit.Value));
            Assert.True(sizes.Count > 1);
            Assert.All(sizes, size => Assert.InRange(size, 1, Configuration.Tunables.MAX_PACKET_SIZE_BYTES));
        }

        [Fact]
        public void The_last_hits_go_out_before_a_death()
        {
            var damage = new EnemyDamageAggregator();
            Hit(damage, 7, 1, 10);
            var sent = 0;
            damage.FlushIfPending(8, _ => sent++);
            Assert.Equal(0, sent);
            damage.FlushIfPending(7, _ => sent++);
            Assert.Equal(1, sent);
        }

        [Fact]
        public void A_guests_hits_arrive_one_by_one()
        {
            var damage = new EnemyDamageAggregator();
            for (var i = 0; i < 3; i++)
            {
                damage.Add(7, 1, "Bone", 10, 0, 0, 1f, 0, 0, 0f, false);
                damage.Add(7, 2, "Bone", 10, 0, 0, 1f, 0, 0, 0f, false, apart: true);
            }

            var hits = 0;
            damage.Flush(batch => hits += batch.EnemyIds.Count);
            Assert.Equal(1 + 3, hits);
        }

        [Fact]
        public void A_failed_send_does_not_repeat_the_damage()
        {
            var damage = new EnemyDamageAggregator();
            Hit(damage, 7, 1, 10);
            Assert.Throws<InvalidOperationException>(() => damage.Flush(_ => throw new InvalidOperationException()));
            Hit(damage, 7, 1, 3);
            Assert.Equal(3, Flush(damage)[(7, 1, "Bone")]);
        }
    }
}
