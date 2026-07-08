using System;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace BuildersInventory
{
    // The mod's own settings (spec §8), server-authoritative. Plain value fields with
    // standard .NET attributes: [Description] → GUI tooltip, [Range] → GUI slider +
    // range, [DefaultValue]. ConfigLib, if installed, reflects these to build an
    // in-game settings menu — but they're standard framework attributes, so this class
    // has ZERO ConfigLib dependency and works fine (JSON-edited) without it.
    public class BuildersInventoryConfig
    {
        [Description("Horizontal reach of the panel. Clamped 1-64.")]
        [Range(1, 64)]
        [DefaultValue(7)]
        public int RadiusHorizontal = 7;

        [Description("Vertical reach of the panel. Clamped 1-128.")]
        [Range(1, 128)]
        [DefaultValue(15)]
        public int RadiusVertical = 15;

        [Description("How many containers you can track at once, basically the amount of tabs you can have. Ugly at higher numbers. Clamped 1-99.")]
        [Range(1, 99)]
        [DefaultValue(3)]
        public int MaxTaggedContainers = 3;

        [Description("Allow taking items out of containers.")]
        [DefaultValue(true)]
        public bool AllowTake = true;

        [Description("Allow putting items into containers.")]
        [DefaultValue(true)]
        public bool AllowPut = true;

        [Description("Require being out of combat to open the panel. Taking damage closes it.")]
        [DefaultValue(true)]
        public bool RequireOutOfCombat = true;

        // float (not double): ConfigLib's default-value reader does a (float) unbox on
        // the boxed value, which throws for a boxed double and aborts registration.
        [Description("Cooldown until the panel can be re-opened. Clamped 0-60.")]
        [Range(0.0, 60.0)]
        public float CombatCooldownSeconds = 6f;

        // Fold out-of-range/invalid values back into supported ranges. (ConfigLib's
        // slider also enforces [Range], but a hand-edited JSON still needs this.)
        public void Normalize()
        {
            RadiusHorizontal = Math.Clamp(RadiusHorizontal, 1, 64);
            RadiusVertical = Math.Clamp(RadiusVertical, 1, 128);
            MaxTaggedContainers = Math.Clamp(MaxTaggedContainers, 1, 99);
            CombatCooldownSeconds = Math.Clamp(CombatCooldownSeconds, 0f, 60f);
        }
    }
}
