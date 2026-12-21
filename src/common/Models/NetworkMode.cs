namespace TeamBonk.Common.Models
{
    public enum NetworkModeType
    {
        Solo,
        Friendlies
    }

    public enum Role
    {
        Host,
        Client
    }

    public class NetworkMode
    {
        public NetworkModeType Mode { get; set; }
        public Role Role { get; set; }
        /// <summary>The host's setting; null until a session exists.</summary>
        public bool? EnabledSharedExperience { get; set; } = null;
    }
}
