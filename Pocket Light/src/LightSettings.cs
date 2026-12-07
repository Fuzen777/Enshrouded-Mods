using Kiln;

namespace PocketLight;

/// <summary>The player's settings: kiln config pocket-light-client.json in the profile's config folder, changed from the settings window (Shift+F5),
/// the Kiln menu or by saving the file. All of them apply while playing. The keys are LightRules' Key constants, which the window writes.</summary>
public sealed class LightSettings
{
    [ConfigKey(LightRules.LightOnKey)]
    [Comment("Light On. The Toggle Light key (K by default; Kiln menu, Keys) switches this.")]
    public bool LightOn { get; set; } = true;

    [ConfigKey(LightRules.BrightnessKey)]
    [Comment("Brightness. The game's small lantern is 10, a hand torch 15.")]
    [Range(LightRules.MinBrightness, LightRules.MaxBrightness, LightRules.BrightnessStep)]
    public double Brightness { get; set; } = LightRules.DefaultBrightness;

    [ConfigKey(LightRules.RadiusKey)]
    [Comment("Radius. How far the light reaches. The game's small lantern is 25, a hand torch 45.")]
    [Range(LightRules.MinRadiusMeters, LightRules.MaxRadiusMeters, LightRules.RadiusStepMeters, Unit = "m")]
    public double RadiusMeters { get; set; } = LightRules.DefaultRadiusMeters;

    [ConfigKey(LightRules.ColorKey)]
    [Comment("Color, as #rrggbb. #f7995c is the lantern's orange, #ffffff white, #96beff moonlight. The settings window (Shift+F5) has swatches.")]
    public string Color { get; set; } = LightRules.DefaultColor;

    [ConfigKey(LightRules.HeightKey)]
    [Comment("Height. How high above your character's feet the light sits.")]
    [Range(LightRules.MinHeightMeters, LightRules.MaxHeightMeters, LightRules.PositionStepMeters, Unit = "m")]
    public double HeightMeters { get; set; } = LightRules.DefaultHeightMeters;

    [ConfigKey(LightRules.ForwardKey)]
    [Comment("Forward. How far in front of your character the light sits; negative is behind.")]
    [Range(LightRules.MinForwardMeters, LightRules.MaxForwardMeters, LightRules.PositionStepMeters, Unit = "m")]
    public double ForwardMeters { get; set; } = LightRules.DefaultForwardMeters;

    [ConfigKey(LightRules.FlickerKey)]
    [Comment("Flicker. 0 is a steady light; the game's own fires flicker at 3.")]
    [Range(LightRules.MinFlicker, LightRules.MaxFlicker, LightRules.FlickerStep)]
    public double Flicker { get; set; } = LightRules.DefaultFlicker;

    [ConfigKey(LightRules.FarFadeKey)]
    [Comment("Far Fade. How far from the camera the light starts to fade out; it is gone 25 m farther. The game's own lights use 50.")]
    [Range(LightRules.MinFarFadeMeters, LightRules.MaxFarFadeMeters, LightRules.FarFadeStepMeters, Unit = "m")]
    public double FarFadeMeters { get; set; } = LightRules.DefaultFarFadeMeters;

    [ConfigKey(LightRules.AreaLightKey)]
    [Comment("Area Light. Also lights the ground all round: 25 steady lights 12 m apart, fixed to the world, in the light's color, brightness and radius (24 to 60 m).")]
    public bool AreaLight { get; set; } = false;

    [ConfigKey(LightRules.AreaHeightKey)]
    [Comment("Area Height. How high above your feet the area light's grid sits.")]
    [Range(LightRules.MinAreaHeightMeters, LightRules.MaxAreaHeightMeters, LightRules.AreaHeightStepMeters, Unit = "m")]
    public double AreaHeightMeters { get; set; } = LightRules.DefaultAreaHeightMeters;

    [ConfigKey(LightRules.AreaBrightnessKey)]
    [Comment("Area Brightness. The area light's brightness, as a share of what Brightness gives it.")]
    [Range(LightRules.MinAreaBrightnessPercent, LightRules.MaxAreaBrightnessPercent, LightRules.AreaBrightnessStepPercent, Unit = "%")]
    public double AreaBrightness { get; set; } = LightRules.DefaultAreaBrightnessPercent;

    [ConfigKey(LightRules.OffInShroudKey)]
    [Comment("Off in Shroud. Switches the light off when you enter the Shroud and back on when you leave, if it was on; the Toggle Light key still works inside.")]
    public bool OffInShroud { get; set; } = false;

    [ConfigKey(LightRules.OffInBasesKey)]
    [Comment("Off in Bases. Switches the light off when you enter a base (a Flame Altar's area) and back on when you leave, if it was on; the Toggle Light key still works inside.")]
    public bool OffInBases { get; set; } = false;

    [ConfigKey(LightRules.DuskToDawnKey)]
    [Comment("Dusk to Dawn. Switches the light on at dusk and off once it is light again, by the world's clock; the Toggle Light key still works in between.")]
    public bool DuskToDawn { get; set; } = false;
}
