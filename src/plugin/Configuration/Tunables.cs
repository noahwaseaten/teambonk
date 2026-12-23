namespace TeamBonk.Configuration
{
    /// <summary><c>const</c>, not <see cref="ModConfig"/>: player edits would cause hangs and desyncs. None changes the wire format.</summary>
    internal static class Tunables
    {
        #region Send rates

        /// <summary>Own player state to host, Hz. Unreliable, superseded each tick.</summary>
        internal const float LOBBY_UPDATE_TICK_RATE = 60f;

        /// <summary>Hz. The dominant bandwidth cost; also the <c>EnemyDamageAggregator</c> flush cadence.</summary>
        internal const float ENEMY_UPDATE_TICK_RATE = 40f;

        /// <summary>Host projectile snapshots, Hz.</summary>
        internal const float PROJECTILE_UPDATE_TICK_RATE = 20f;

        /// <summary>Host tumbleweed state, Hz (Desert only).</summary>
        internal const float TUMBLEWEED_UPDATE_TICK_RATE = 20f;

        #endregion

        #region Enemy delta stream

        /// <summary>Min move, world units, to include an enemy in the delta. Cheapest, risk-free bandwidth lever.</summary>
        internal const float ENEMY_POSITION_THRESHOLD = 0.1f;

        /// <summary>Min rotation, degrees, to include an enemy in the delta.</summary>
        internal const float ENEMY_YAW_THRESHOLD = 5.0f;

        /// <summary>Min HP change to include an enemy. Do not raise: suppressed changes look like enemies that won't die.</summary>
        internal const ushort ENEMY_HP_THRESHOLD = 1;

        /// <summary>Measured serialized size of one <c>EnemyModel</c>, bytes. Re-measure if its shape changes.</summary>
        internal const int ENEMY_MODEL_WIRE_BYTES = 20;

        /// <summary>Byte budget for one enemy tick, before splitting.</summary>
        internal const int MAX_ENEMY_TICK_BYTES = 3600;

        /// <summary>Derived enemy cap per tick (currently 180), regardless of how many are alive.</summary>
        internal const int MAX_ENEMIES_PER_TICK = MAX_ENEMY_TICK_BYTES / ENEMY_MODEL_WIRE_BYTES;

        /// <summary>Ticks before an unchanged enemy is re-sent. Correctness bound for lost unreliable packets.</summary>
        internal const int ENEMY_REFRESH_PERIOD_TICKS = 40;

        /// <summary>Further than this from every guest, world units, an enemy is read and sent only every
        /// <see cref="ENEMY_FAR_PERIOD_TICKS"/> ticks.</summary>
        internal const float ENEMY_FAR_DISTANCE = 45f;

        /// <summary>Three ticks are 75 ms, still less than the 100 ms that guests show enemies late, so they keep moving smoothly.</summary>
        internal const int ENEMY_FAR_PERIOD_TICKS = 3;

        /// <summary>Queued enemy spawns a client applies per frame.</summary>
        internal const int MAX_ENEMY_SPAWNS_PER_FRAME = 32;

        /// <summary>The most one attack fires; the game stops at 80. The host fires for guests by the number they send, so it needs an end.</summary>
        internal const int MAX_VOLLEY = 500;

        /// <summary>Past this many in the air, projectiles are read and sent in turns.</summary>
        internal const int PROJECTILES_PER_TICK = 250;

        /// <summary>Two ticks are the 100 ms that guests show projectiles late. More would make them stutter.</summary>
        internal const int PROJECTILE_MAX_TURNS = 2;

        #endregion

        #region Transport

        /// <summary>Keep below MTU: LiteNetLib fragments reliable only, so larger unreliable sends are lost.</summary>
        internal const int MAX_PACKET_SIZE_BYTES = 1000;

        #endregion

        #region Distance throttling

        /// <summary>Within this distance an entity updates every tick.</summary>
        internal const float DISTANCE_CLOSE = 25f;

        /// <summary>Beyond this an entity is <c>Far</c>: updates dropped but still drawn (OB-30).</summary>
        internal const float DISTANCE_MEDIUM = 60f;

        /// <summary><c>Medium</c>-distance update interval, seconds.</summary>
        internal const float MEDIUM_DISTANCE_UPDATE_INTERVAL_SECONDS = 1f;

        #endregion

        #region Session timing

        /// <summary>Delay between readiness re-reports, seconds. Needed even on clean links.</summary>
        internal const float READY_RETRY_SECONDS = 2f;

        #endregion

        #region Spawn fairness (OB-11)

        /// <summary><b>UNVERIFIED</b>: the game's own distances were not decompiled.</summary>
        internal const float MIN_BOSS_RING_RADIUS = 20f;

        /// <summary>Max ring radius, world units. Coffin spawns otherwise derive radii of hundreds.</summary>
        internal const float MAX_BOSS_RING_RADIUS = 60f;

        /// <summary>Ring width as a fraction of radius.</summary>
        internal const float BOSS_RING_BAND = 0.35f;

        /// <summary>Sanity bound on world coordinates; rejects free-falling avatars as anchors.</summary>
        internal const float MAX_PLAUSIBLE_WORLD_COORDINATE = 100000f;

        internal const int BOSS_RING_ATTEMPTS = 50;

        #endregion

        #region Balance

        /// <summary>Extra enemy HP per additional player, fraction. Read on both peers, so builds must match.</summary>
        internal const float HP_SCALING_PER_ADDITIONAL_PLAYER = 0.5f;

        /// <summary>Higher for bosses: the whole team shoots at the one target, while ordinary enemies split up between players. Untuned.</summary>
        internal const float BOSS_HP_SCALING_PER_ADDITIONAL_PLAYER = 0.75f;

        /// <summary>As fast as two shrines apart, and capped at two players, so that stacking never beats splitting up. Host only.</summary>
        internal const float SHRINE_DUO_CHARGE_SPEED = 2f;

        /// <summary>Players counted toward <see cref="SHRINE_DUO_CHARGE_SPEED"/>; more add nothing.</summary>
        internal const int SHRINE_DUO_MAX_CHARGERS = 2;

        #endregion

        #region Diagnostics

        /// <summary>Bandwidth/allocation report cadence, seconds.</summary>
        internal const float DIAGNOSTIC_REPORT_INTERVAL_SECONDS = 10f;

        #endregion

    }
}
