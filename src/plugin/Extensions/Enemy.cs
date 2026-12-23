using Assets.Scripts.Actors.Enemies;
using TeamBonk.Common.Models;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Snapshot;

namespace TeamBonk.Extensions
{
    public static class EnemyExtensions
    {
        /// <param name="transform">The enemy's own, which the caller keeps: this runs per enemy at 40 Hz.</param>
        public static EnemyModel ToModel(this Enemy enemy, uint enemyId, UnityEngine.Transform transform)
        {
            return new EnemyModel()
            {
                Id = enemyId,
                Position = Quantizer.Quantize(transform.position),
                Yaw = Quantizer.QuantizeYaw(transform.eulerAngles.y),
                Hp = enemy.hp,
                Debuffs = EnemyDebuffMirror.Read(enemy)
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
