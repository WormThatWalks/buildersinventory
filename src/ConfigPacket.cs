using ProtoBuf;

namespace BuildersInventory
{
    // Server -> client sync of the settings. Values only.
    [ProtoContract]
    public class ConfigPacket
    {
        [ProtoMember(1)] public int RadiusHorizontal;
        [ProtoMember(2)] public int RadiusVertical;
        [ProtoMember(3)] public int MaxTaggedContainers;
        [ProtoMember(4)] public bool AllowTake;
        [ProtoMember(5)] public bool AllowPut;
        [ProtoMember(6)] public bool RequireOutOfCombat;
        [ProtoMember(7)] public float CombatCooldownSeconds;

        public static ConfigPacket FromConfig(BuildersInventoryConfig c) => new()
        {
            RadiusHorizontal = c.RadiusHorizontal,
            RadiusVertical = c.RadiusVertical,
            MaxTaggedContainers = c.MaxTaggedContainers,
            AllowTake = c.AllowTake,
            AllowPut = c.AllowPut,
            RequireOutOfCombat = c.RequireOutOfCombat,
            CombatCooldownSeconds = c.CombatCooldownSeconds,
        };

        public void ApplyTo(BuildersInventoryConfig c)
        {
            c.RadiusHorizontal = RadiusHorizontal;
            c.RadiusVertical = RadiusVertical;
            c.MaxTaggedContainers = MaxTaggedContainers;
            c.AllowTake = AllowTake;
            c.AllowPut = AllowPut;
            c.RequireOutOfCombat = RequireOutOfCombat;
            c.CombatCooldownSeconds = CombatCooldownSeconds;
        }
    }
}
