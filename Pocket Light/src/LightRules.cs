using System;
using System.Globalization;

namespace PocketLight;

/// <summary>What the light looks like and where it sits: the settings' values, each inside its range.</summary>
public readonly record struct LightLook(float Brightness, float RadiusMeters, byte Red, byte Green, byte Blue, float HeightMeters, float ForwardMeters, float Flicker, float FarFadeMeters);

/// <summary>What each light of the area grid looks like: brightness and radius on the area's own scale, steady.</summary>
public readonly record struct AreaLook(float Brightness, float RadiusMeters, byte Red, byte Green, byte Blue, float FarFadeMeters, float HeightMeters);

/// <summary>A color the settings window offers as a swatch.</summary>
public readonly record struct ColorPreset(string Name, string Hex);

/// <summary>What an Off in Shroud or Off in Bases switch did last: whether the player was inside (null: not known yet), and whether it was this switch
/// that turned the light off, so leaving turns it back on only then.</summary>
public readonly record struct ZoneSwitch(bool? WasInside, bool SwitchedOff)
{
    public static readonly ZoneSwitch Unknown = new(null, false);
}

/// <summary>What a zone switch does to the light at one reading.</summary>
public enum ZoneChange
{
    None,
    TurnOff,
    TurnOn,
}

/// <summary>One light of the area grid, in grid steps from the world's origin (multiply by <see cref="LightRules.AreaSpacingMeters"/>).</summary>
public readonly record struct GridSpot(long X, long Z);

/// <summary>The settings' ranges and defaults, and how their values become a light. No Kiln here, so the tests run without the game.</summary>
public static class LightRules
{
    // The game's own lights, for scale: the small lantern is brightness 10 and radius 25, a hand torch 15 and 45, the Hollow Halls chandelier radius 64.
    public const double MinBrightness = 0.0;
    public const double MaxBrightness = 50.0;
    public const double DefaultBrightness = 10.0;
    public const double BrightnessStep = 1.0;
    /// <summary>A held torch's brightness: the unit of the area light's curve.</summary>
    public const double TorchBrightness = 15.0;

    public const double MinRadiusMeters = 1.0;
    public const double MaxRadiusMeters = 100.0;
    public const double DefaultRadiusMeters = 25.0;
    public const double RadiusStepMeters = 1.0;

    /// <summary>The small lantern's orange.</summary>
    public const string DefaultColor = "#f7995c";

    // From the character's feet: chest height, a little in front, so the character's own shadow falls behind.
    public const double MinHeightMeters = 0.0;
    public const double MaxHeightMeters = 3.0;
    public const double DefaultHeightMeters = 1.4;
    /// <summary>Height and Forward move in 10 cm steps.</summary>
    public const double PositionStepMeters = 0.1;

    public const double MinForwardMeters = -2.0;
    public const double MaxForwardMeters = 2.0;
    public const double DefaultForwardMeters = 0.3;

    // The light effect's flicker speed: 0 is steady; the effect ships with 3, a lively fire.
    public const double MinFlicker = 0.0;
    public const double MaxFlicker = 5.0;
    public const double DefaultFlicker = 1.0;
    public const double FlickerStep = 0.1;

    // How far from the camera the light starts to fade out; it is gone 25 m farther. The effect ships with 50.
    public const double MinFarFadeMeters = 10.0;
    public const double MaxFarFadeMeters = 300.0;
    public const double DefaultFarFadeMeters = 50.0;
    public const double FarFadeStepMeters = 5.0;

    // The area light: a 5 x 5 grid of steady lights 12 m apart, fixed to the world so it does not swim as the player walks. Since 1.0.3 it sits higher
    // (Area Height, 6 m over the player's feet by default, 2.4 m before), is dimmer (Area Brightness, 50% by default) and reaches at least 24 m, so
    // the lights blend into one soft light instead of showing as separate bright balls.
    public const int AreaSide = 5;
    public const double AreaSpacingMeters = 12.0;
    public const double MinAreaHeightMeters = 1.0;
    public const double MaxAreaHeightMeters = 12.0;
    public const double DefaultAreaHeightMeters = 6.0;
    public const double AreaHeightStepMeters = 0.5;
    public const double MinAreaBrightnessPercent = 0.0;
    public const double MaxAreaBrightnessPercent = 300.0;
    public const double DefaultAreaBrightnessPercent = 50.0;
    public const double AreaBrightnessStepPercent = 5.0;
    public const double AreaMinRadiusMeters = 24.0;
    public const double AreaMaxRadiusMeters = 60.0;
    /// <summary>The grid is placed again when the player's feet are this much higher or lower than when it was placed.</summary>
    public const double AreaReplaceHeightMeters = 3.0;

    /// <summary>Dusk starts this long before nightfall and dawn ends this long after daybreak, in game hours (45 game minutes).</summary>
    public const double TwilightHours = 0.75;

    /// <summary>The settings' keys in the config file, as the settings window writes them.</summary>
    public const string LightOnKey = "lightOn";
    public const string BrightnessKey = "brightness";
    public const string RadiusKey = "radiusMeters";
    public const string ColorKey = "color";
    public const string HeightKey = "heightMeters";
    public const string ForwardKey = "forwardMeters";
    public const string FlickerKey = "flicker";
    public const string FarFadeKey = "farFadeMeters";
    public const string AreaLightKey = "areaLight";
    public const string AreaHeightKey = "areaHeightMeters";
    public const string AreaBrightnessKey = "areaBrightness";
    public const string DuskToDawnKey = "duskToDawn";
    public const string OffInShroudKey = "offInShroud";
    public const string OffInBasesKey = "offInBases";

    /// <summary>The settings window's swatches: the lantern's orange, then Radiance's nine colors.</summary>
    public static readonly ColorPreset[] ColorPresets =
    [
        new("Lantern", "#f7995c"),
        new("Torch", "#ff8958"),
        new("Candle", "#ffaa5a"),
        new("Warm White", "#ffd6aa"),
        new("White", "#ffffff"),
        new("Moonlight", "#96beff"),
        new("Ice Blue", "#78dcff"),
        new("Emerald", "#50ff8c"),
        new("Violet", "#b46eff"),
        new("Crimson", "#ff3c32"),
    ];

    /// <summary>"#rrggbb" in lower case, as the settings window writes a color.</summary>
    public static string FormatColor(byte red, byte green, byte blue)
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{red:x2}{green:x2}{blue:x2}");
    }

    /// <summary>The swatch a color text is, or -1 when it is none of them (or not a color).</summary>
    public static int PresetOf(string? color)
    {
        if (!TryParseColor(color, out byte red, out byte green, out byte blue))
        {
            return -1;
        }
        for (int i = 0; i < ColorPresets.Length; i++)
        {
            TryParseColor(ColorPresets[i].Hex, out byte presetRed, out byte presetGreen, out byte presetBlue);
            if (presetRed == red && presetGreen == green && presetBlue == blue)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>A slider's value on its step, as the settings window writes it: the nearest min + n * step, inside the range.</summary>
    public static double OnStep(double value, double minimum, double maximum, double step)
    {
        if (double.IsNaN(value))
        {
            return minimum;
        }
        double steps = Math.Round((Math.Clamp(value, minimum, maximum) - minimum) / step, MidpointRounding.AwayFromZero);
        // Rounded again to the step's own decimals, so 0.1 steps give 1.4 and not 1.4000000000000001.
        return Math.Clamp(Math.Round(minimum + steps * step, 6), minimum, maximum);
    }

    /// <summary>Reads "#rrggbb" or "#rgb", with or without the "#", in either case.</summary>
    public static bool TryParseColor(string? text, out byte red, out byte green, out byte blue)
    {
        red = green = blue = 0;
        if (text == null)
        {
            return false;
        }
        string digits = text.Trim();
        if (digits.StartsWith('#'))
        {
            digits = digits.Substring(1);
        }
        if (digits.Length == 3)
        {
            digits = string.Concat(digits[0], digits[0], digits[1], digits[1], digits[2], digits[2]);
        }
        if (digits.Length != 6 || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            return false;
        }
        red = (byte)(value >> 16);
        green = (byte)(value >> 8);
        blue = (byte)value;
        return true;
    }

    /// <summary>The light for these settings' values. A value outside its range takes the nearest allowed one; a color that can't be read is the default color.</summary>
    public static LightLook Look(double brightness, double radiusMeters, string? color, double heightMeters, double forwardMeters, double flicker, double farFadeMeters)
    {
        if (!TryParseColor(color, out byte red, out byte green, out byte blue))
        {
            TryParseColor(DefaultColor, out red, out green, out blue);
        }
        return new LightLook(
            Limit(brightness, MinBrightness, MaxBrightness, DefaultBrightness),
            Limit(radiusMeters, MinRadiusMeters, MaxRadiusMeters, DefaultRadiusMeters),
            red, green, blue,
            Limit(heightMeters, MinHeightMeters, MaxHeightMeters, DefaultHeightMeters),
            Limit(forwardMeters, MinForwardMeters, MaxForwardMeters, DefaultForwardMeters),
            Limit(flicker, MinFlicker, MaxFlicker, DefaultFlicker),
            Limit(farFadeMeters, MinFarFadeMeters, MaxFarFadeMeters, DefaultFarFadeMeters));
    }

    /// <summary>
    /// Each area light, from the character's light: brightness on a curve, 5 x (brightness / torch)² torches a light, because the game's exposure evens
    /// out bright light (Radiance measured 45 torches a light already looking full), times Area Brightness; radius kept between 24 and 60 m; same color
    /// and far fade; Area Height over the player's feet. A value outside its range takes the nearest allowed one.
    /// </summary>
    public static AreaLook Area(LightLook look, double areaHeightMeters, double areaBrightnessPercent)
    {
        double torches = look.Brightness / TorchBrightness;
        double share = Limit(areaBrightnessPercent, MinAreaBrightnessPercent, MaxAreaBrightnessPercent, DefaultAreaBrightnessPercent) / 100.0;
        return new AreaLook(
            (float)(5.0 * torches * torches * TorchBrightness * share),
            Math.Clamp(look.RadiusMeters, (float)AreaMinRadiusMeters, (float)AreaMaxRadiusMeters),
            look.Red, look.Green, look.Blue,
            look.FarFadeMeters,
            Limit(areaHeightMeters, MinAreaHeightMeters, MaxAreaHeightMeters, DefaultAreaHeightMeters));
    }

    /// <summary>The grid line nearest to a world coordinate, in grid steps (halfway rounds away from zero).</summary>
    public static long GridLine(double meters)
    {
        return (long)Math.Round(meters / AreaSpacingMeters, MidpointRounding.AwayFromZero);
    }

    /// <summary>The 25 spots of the area grid centred on the grid point nearest to the player.</summary>
    public static GridSpot[] GridSpots(double playerX, double playerZ)
    {
        long centerX = GridLine(playerX);
        long centerZ = GridLine(playerZ);
        var spots = new GridSpot[AreaSide * AreaSide];
        int half = AreaSide / 2;
        for (int i = 0; i < AreaSide; i++)
        {
            for (int j = 0; j < AreaSide; j++)
            {
                spots[i * AreaSide + j] = new GridSpot(centerX + i - half, centerZ + j - half);
            }
        }
        return spots;
    }

    /// <summary>
    /// Which new spot each running light takes when the grid moves: a light whose spot is still in the grid keeps it, the others take the spots that
    /// are new, in order. The result holds, for each running light, the index of its spot in <paramref name="newSpots"/>.
    /// </summary>
    public static int[] Reassign(GridSpot[] oldSpots, GridSpot[] newSpots)
    {
        var assigned = new int[oldSpots.Length];
        var taken = new bool[newSpots.Length];
        for (int i = 0; i < oldSpots.Length; i++)
        {
            assigned[i] = Array.IndexOf(newSpots, oldSpots[i]);
            if (assigned[i] >= 0)
            {
                taken[assigned[i]] = true;
            }
        }
        int next = 0;
        for (int i = 0; i < oldSpots.Length; i++)
        {
            if (assigned[i] >= 0)
            {
                continue;
            }
            while (taken[next])
            {
                next++;
            }
            taken[next] = true;
            assigned[i] = next;
        }
        return assigned;
    }

    /// <summary>
    /// Dark enough for the light, by the world's clock: from dusk (45 game minutes before nightfall) to the end of dawn (45 game minutes after
    /// daybreak). Hours, day start and night start are hours of the day, 0 to 24.
    /// </summary>
    public static bool IsDark(double hours, double dayStartHours, double nightStartHours)
    {
        double now = ((hours % 24.0) + 24.0) % 24.0;
        return now >= nightStartHours - TwilightHours || now < dayStartHours + TwilightHours;
    }

    /// <summary>
    /// Off in Shroud and Off in Bases: entering the zone (or being in it at the first reading) turns the light off once; leaving turns it back on
    /// once, only if entering is what turned it off. Turning the light on by hand inside makes it the player's: leaving then changes nothing.
    /// An unknown reading (null) changes nothing.
    /// </summary>
    public static ZoneSwitch FollowZone(ZoneSwitch state, bool? inside, bool lightOn, out ZoneChange change)
    {
        change = ZoneChange.None;
        if (inside == null)
        {
            return state;
        }
        if (inside.Value && state.WasInside != true)
        {
            if (lightOn)
            {
                change = ZoneChange.TurnOff;
                return new ZoneSwitch(true, true);
            }
            return new ZoneSwitch(true, false);
        }
        if (!inside.Value && state.WasInside == true)
        {
            if (state.SwitchedOff && !lightOn)
            {
                change = ZoneChange.TurnOn;
            }
            return new ZoneSwitch(false, false);
        }
        if (inside.Value && lightOn)
        {
            return new ZoneSwitch(true, false);
        }
        return state with { WasInside = inside.Value };
    }

    /// <summary>On or off after the toggle key was pressed this many times.</summary>
    public static bool AfterPresses(bool lightOn, int presses)
    {
        return (presses & 1) == 0 ? lightOn : !lightOn;
    }

    private static float Limit(double value, double minimum, double maximum, double fallback)
    {
        if (double.IsNaN(value))
        {
            return (float)fallback;
        }
        return (float)Math.Clamp(value, minimum, maximum);
    }
}
