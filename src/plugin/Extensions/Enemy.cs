using Assets.Scripts.Actors.Enemies;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Snapshot;

namespace TeamBonk.Extensions
{
    public static class EnemyExtensions
    {
        /// <param name="transform">The enemy's own, which the caller keeps: this runs per enemy at 40 Hz.</param>
        /// <summary>Of a living object. The addresses are those of <paramref name="enemy"/> and <paramref name="transform"/>.</summary>
        internal static EnemyModel ToModel(this Enemy enemy, uint enemyId, UnityEngine.Transform transform, nint address, nint transformAddress)
        {
            RawEngine.Read(transformAddress, transform, out var position, out var rotation);
            return new EnemyModel()
            {
                Id = enemyId,
                Position = Quantizer.Quantize(position),
                Yaw = Quantizer.QuantizeYaw(PlainMaths.YawOf(rotation)),
                Hp = RawEngine.Hp(address, enemy),
                Debuffs = RawEngine.HasNoDebuffs(address) ? (byte)0 : EnemyDebuffMirror.Read(enemy)
            };
        }

        public static EnemySnapshot ToSnapshot(this EnemyModel enemy, double timestamp)
        {
            return new EnemySnapshot()
            {
                Timestamp = timestamp,
                Position = Quantizer.Dequantize(enemy.Position),
                Rotation = Quantizer.Dequantize(enemy.Yaw),
                Hp = enemy.Hp
            };
        }
    }
}
