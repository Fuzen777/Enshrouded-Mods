using Kiln;

namespace FocusGain;

/// <summary>The player's settings: kiln config focus-gain.json in the profile's config folder, changed in the Kiln menu (Mods, Focus Gain)
/// or by saving the file. Every setting applies while playing: focus to the next hit, the spin to the next spin, costs to the next special.
/// Focus (the game's SpecialAbility attribute) is what fills the special ability bar.</summary>
public sealed class FocusSettings
{
    // Focus per hit
    [ConfigKey("fellingAxeFocusMultiplier")]
    [Comment("Felling Axe Focus Multiplier. Felling axes give this many times their normal focus per hit (normally 3, so 9 at the default). 1 keeps the game's own value.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double FellingAxeFocusMultiplier { get; set; } = 3;

    [ConfigKey("pickaxeFocusMultiplier")]
    [Comment("Pickaxe Focus Multiplier. Pickaxes give this many times their normal focus per hit (normally 3, so 9 at the default). 1 keeps the game's own value.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double PickaxeFocusMultiplier { get; set; } = 3;

    [ConfigKey("meleeFocusMultiplier")]
    [Comment("Melee Focus Multiplier. Swords, axes, maces, hammers, greatswords and daggers give this many times their normal focus per hit (normally 3 to 5). 1 keeps the game's own values.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double MeleeFocusMultiplier { get; set; } = 2;

    [ConfigKey("bowFocusMultiplier")]
    [Comment("Bow Focus Multiplier. Bows give this many times their normal focus per hit. 1 keeps the game's own values.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double BowFocusMultiplier { get; set; } = 2;

    [ConfigKey("magicFocusMultiplier")]
    [Comment("Magic Focus Multiplier. Staffs and wands give this many times their normal focus per hit. 1 keeps the game's own values.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double MagicFocusMultiplier { get; set; } = 2;

    [ConfigKey("unarmedFocusMultiplier")]
    [Comment("Unarmed Focus Multiplier. Fists give this many times their normal focus per hit. 1 keeps the game's own value.")]
    [Range(FocusRules.MinMultiplier, FocusRules.MaxMultiplier, FocusRules.MultiplierStep)]
    public double UnarmedFocusMultiplier { get; set; } = 2;

    // Special abilities
    [ConfigKey("fellingAxeSpecialRange")]
    [Comment("Felling Axe Special Range. The felling axe special (the spin) reaches this many times as far around you (normally 3 m, so 6 m at the default). 1 keeps the game's own reach.")]
    [Range(FocusRules.MinRange, FocusRules.MaxRange, FocusRules.RangeStep)]
    public double FellingAxeSpecialRange { get; set; } = 2;

    [ConfigKey("weaponSpecialCostMultiplier")]
    [Comment("Weapon Special Cost Multiplier. A weapon special costs this much of its normal focus (normally 100). 0.5 makes it ready at half the bar. 1 keeps the game's own cost.")]
    [Range(FocusRules.MinCost, FocusRules.MaxCost, FocusRules.CostStep)]
    public double WeaponSpecialCostMultiplier { get; set; } = 1;

    [ConfigKey("toolSpecialCostMultiplier")]
    [Comment("Tool Special Cost Multiplier. A felling axe or pickaxe special costs this much of its normal focus (normally 100). 1 keeps the game's own cost.")]
    [Range(FocusRules.MinCost, FocusRules.MaxCost, FocusRules.CostStep)]
    public double ToolSpecialCostMultiplier { get; set; } = 1;

    // Kills
    [ConfigKey("focusOnKill")]
    [Comment("Focus On Kill. Focus you get each time you kill an enemy or an animal, on top of the focus from the hits. 0 is off. Only in a world you host.")]
    [Range(0, FocusRules.MaxFocusOnKill, 1)]
    public int FocusOnKill { get; set; } = 0;
}
