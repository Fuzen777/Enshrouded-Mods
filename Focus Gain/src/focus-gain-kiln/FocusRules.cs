using System;
using System.Text.RegularExpressions;

namespace FocusGain;

/// <summary>The kinds of gear that give focus per hit, and the numbers: pure functions, no game calls.</summary>
public enum GearKind
{
    FellingAxe,
    Pickaxe,
    Melee,
    Bow,
    Magic,
    Unarmed,
}

public static class FocusRules
{
    public const double MinMultiplier = 1;
    public const double MaxMultiplier = 20;
    public const double MultiplierStep = 0.5;
    public const double MinRange = 1;
    public const double MaxRange = 4;
    public const double RangeStep = 0.5;
    public const double MinCost = 0.1;
    public const double MaxCost = 1;
    public const double CostStep = 0.05;
    public const int MaxFocusOnKill = 100;

    // Felling axes are Tool_T0_Axe_Stone_Grassland to Tool_T7_Axe_Celesthium_Ancientlands (category Tools, slot Tool),
    // pickaxes Tool_T0_Pickaxe_... to Tool_T7_Pickaxe_... (category BuildTools, slot BuildTool).
    private static readonly Regex FellingAxeName = new Regex(@"^Tool_T\d+_Axe_", RegexOptions.CultureInvariant);
    private static readonly Regex PickaxeName = new Regex(@"^Tool_T\d+_Pickaxe_", RegexOptions.CultureInvariant);

    /// <summary>
    /// The kind of an item that gives focus per hit, from its name, its equipment slot and its primary animation set (build 26430625:
    /// 8 axes, 8 pickaxes, melee SingleAndShield/TwoHanded/DualWield/GreatSword, RangeWeapon Bow, RangeWeapon Staff, MidRangeWeapon Wand,
    /// and the fists _Weapon_Unarmed_Fists_Hand_lvl00 with no animation set). Anything else that gives focus counts as melee.
    /// </summary>
    public static GearKind KindOf(string name, string? slot, string? animationSet)
    {
        if (FellingAxeName.IsMatch(name))
        {
            return GearKind.FellingAxe;
        }
        if (PickaxeName.IsMatch(name))
        {
            return GearKind.Pickaxe;
        }
        if (name.Contains("Unarmed", StringComparison.OrdinalIgnoreCase))
        {
            return GearKind.Unarmed;
        }
        if (animationSet == "Bow")
        {
            return GearKind.Bow;
        }
        if (animationSet == "Staff" || animationSet == "Wand" || slot == "MidRangeWeapon")
        {
            return GearKind.Magic;
        }
        if (slot == "RangeWeapon")
        {
            return GearKind.Bow;
        }
        return GearKind.Melee;
    }

    public static string Label(GearKind kind) => kind switch
    {
        GearKind.FellingAxe => "Felling Axes",
        GearKind.Pickaxe => "Pickaxes",
        GearKind.Melee => "Melee",
        GearKind.Bow => "Bows",
        GearKind.Magic => "Magic",
        GearKind.Unarmed => "Unarmed",
        _ => kind.ToString(),
    };

    /// <summary>The focus per hit at a multiplier: rounded to a whole number (the game keeps a whole number), never less than the game's.</summary>
    public static long Focus(long game, double multiplier)
    {
        if (game <= 0)
        {
            return game;
        }
        double value = Math.Round(game * Clamp(multiplier, MinMultiplier, MaxMultiplier), MidpointRounding.AwayFromZero);
        return Math.Max(game, (long)Math.Min(value, int.MaxValue));
    }

    /// <summary>A special's focus cost at a multiplier: rounded, at least 1, never more than the game's.</summary>
    public static long Cost(long game, double multiplier)
    {
        if (game <= 1)
        {
            return game;
        }
        double value = Math.Round(game * Clamp(multiplier, MinCost, MaxCost), MidpointRounding.AwayFromZero);
        return Math.Clamp((long)value, 1, game);
    }

    public static double Clamp(double value, double min, double max)
    {
        return double.IsNaN(value) ? min : Math.Min(max, Math.Max(min, value));
    }

    public static bool Same(double first, double second)
    {
        return Math.Abs(first - second) < 1e-6;
    }

    /// <summary>
    /// The key of a box's physics shape at a new size (as Better Spells' ShapeKey for spheres): the game may keep built shapes by that
    /// key, so a box that keeps its key at a new size could get the old shape back. FNV-1a over the game's key and the multiplier, so one
    /// size always has the same key, and it is never the game's own. At x1 the game's key.
    /// </summary>
    public static uint ShapeKey(uint gameKey, double multiplier)
    {
        if (Same(multiplier, 1))
        {
            return gameKey;
        }
        uint hash = 2166136261;
        long thousandths = (long)Math.Round(multiplier * 1000.0);
        foreach (long part in new long[] { gameKey, thousandths, 0x46474258 })
        {
            for (int shift = 0; shift < 64; shift += 8)
            {
                hash ^= (byte)(part >> shift);
                hash *= 16777619;
            }
        }
        return hash == gameKey ? hash ^ 1u : hash;
    }
}
