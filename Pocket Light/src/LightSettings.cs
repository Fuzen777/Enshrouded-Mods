using Kiln;

namespace PocketLight;

/// <summary>The player's settings: kiln config pocket-light-client.json in the profile's config folder, changed from the Kiln menu or by saving the file. All of them apply while playing.</summary>
public sealed class LightSettings
{
    [ConfigKey("lightOn")]
    [Comment("Light On. The Toggle Light key (K by default; Kiln menu, Keys) switches this.")]
    public bool LightOn { get; set; } = true;

    [ConfigKey("brightness")]
    [Comment("Brightness. The game's small lantern is 10, a hand torch 15.")]
    [Range(LightRules.MinBrightness, LightRules.MaxBrightness)]
    public double Brightness { get; set; } = LightRules.DefaultBrightness;

    [ConfigKey("radiusMeters")]
    [Comment("Radius (m). How far the light reaches. The game's small lantern is 25, a hand torch 45.")]
    [Range(LightRules.MinRadiusMeters, LightRules.MaxRadiusMeters)]
    public double RadiusMeters { get; set; } = LightRules.DefaultRadiusMeters;

    [ConfigKey("color")]
    [Comment("Color, as #rrggbb. #f7995c is the lantern's orange, #ffffff white, #a3e6ff a pale blue.")]
    public string Color { get; set; } = LightRules.DefaultColor;

    [ConfigKey("heightMeters")]
    [Comment("Height (m). How high above your character's feet the light sits.")]
    [Range(LightRules.MinHeightMeters, LightRules.MaxHeightMeters)]
    public double HeightMeters { get; set; } = LightRules.DefaultHeightMeters;

    [ConfigKey("forwardMeters")]
    [Comment("Forward (m). How far in front of your character the light sits; negative is behind.")]
    [Range(LightRules.MinForwardMeters, LightRules.MaxForwardMeters)]
    public double ForwardMeters { get; set; } = LightRules.DefaultForwardMeters;

    [ConfigKey("flicker")]
    [Comment("Flicker. 0 is a steady light; the game's own fires flicker at 3.")]
    [Range(LightRules.MinFlicker, LightRules.MaxFlicker)]
    public double Flicker { get; set; } = LightRules.DefaultFlicker;

    [ConfigKey("farFadeMeters")]
    [Comment("Far Fade (m). How far from the camera the light starts to fade out; it is gone 25 m farther. The game's own lights use 50.")]
    [Range(LightRules.MinFarFadeMeters, LightRules.MaxFarFadeMeters)]
    public double FarFadeMeters { get; set; } = LightRules.DefaultFarFadeMeters;

    [ConfigKey("areaLight")]
    [Comment("Area Light. Also lights the ground all round: 25 steady lights 12 m apart, fixed to the world, in the light's color, brightness and radius (12 to 60 m).")]
    public bool AreaLight { get; set; } = false;

    [ConfigKey("duskToDawn")]
    [Comment("Dusk to Dawn. Switches the light on at dusk and off once it is light again, by the world's clock; the Toggle Light key still works in between.")]
    public bool DuskToDawn { get; set; } = false;
}
