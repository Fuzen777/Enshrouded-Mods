using System;
using System.Linq;
using PocketLight;

// Checks how the settings' values become a light: colors as text, values outside their ranges, the area light's grid and brightness, Dusk to Dawn,
// and what the toggle key does.
int failures = 0;
void Check(bool condition, string what)
{
    if (!condition)
    {
        failures++;
        Console.WriteLine("FAIL: " + what);
    }
}

// Colors: #rrggbb and #rgb, with or without the #, in either case.
Check(LightRules.TryParseColor("#f7995c", out byte red, out byte green, out byte blue) && red == 0xf7 && green == 0x99 && blue == 0x5c, "#f7995c is read");
Check(LightRules.TryParseColor("A3E6FF", out red, out green, out blue) && red == 0xa3 && green == 0xe6 && blue == 0xff, "A3E6FF is read without #, in upper case");
Check(LightRules.TryParseColor(" #fff ", out red, out green, out blue) && red == 0xff && green == 0xff && blue == 0xff, "#fff is white, spaces around it ignored");
Check(LightRules.TryParseColor("#1a2", out red, out green, out blue) && red == 0x11 && green == 0xaa && blue == 0x22, "#1a2 is #11aa22");
foreach (string? unreadable in new string?[] { null, "", "#", "orange", "#12345", "#1234567", "#gg0000", "#-12345", "0x112233" })
{
    Check(!LightRules.TryParseColor(unreadable, out _, out _, out _), $"\"{unreadable ?? "null"}\" is not a color");
}

// The defaults are the game's small lantern, flickering gently, seen as far as the game's own lights.
LightLook defaults = LightRules.Look(LightRules.DefaultBrightness, LightRules.DefaultRadiusMeters, LightRules.DefaultColor,
    LightRules.DefaultHeightMeters, LightRules.DefaultForwardMeters, LightRules.DefaultFlicker, LightRules.DefaultFarFadeMeters);
Check(defaults == new LightLook(10f, 25f, 0xf7, 0x99, 0x5c, 1.4f, 0.3f, 1f, 50f), "the defaults are brightness 10, radius 25 m, lantern orange, 1.4 m up, 0.3 m forward, flicker 1, far fade 50 m");

// A color that can't be read is the default color; the other values stay.
LightLook badColor = LightRules.Look(20, 40, "blue-ish", 2, -1, 0, 80);
Check(badColor == new LightLook(20f, 40f, 0xf7, 0x99, 0x5c, 2f, -1f, 0f, 80f), "an unreadable color gives the lantern's orange");

// Values outside their ranges take the nearest allowed one.
LightLook tooMuch = LightRules.Look(1000, 1000, "#000000", 1000, 1000, 1000, 1000);
Check(tooMuch == new LightLook(50f, 100f, 0, 0, 0, 3f, 2f, 5f, 300f), "values above their ranges become the maximums");
LightLook tooLittle = LightRules.Look(-1000, -1000, "#000000", -1000, -1000, -1000, -1000);
Check(tooLittle == new LightLook(0f, 1f, 0, 0, 0, 0f, -2f, 0f, 10f), "values below their ranges become the minimums");
LightLook notNumbers = LightRules.Look(double.NaN, double.NaN, null, double.NaN, double.NaN, double.NaN, double.NaN);
Check(notNumbers == defaults, "values that are not numbers become the defaults");

// The same settings give an equal light, so an unchanged light is left running.
Check(LightRules.Look(12.5, 30, "#FFF", 1, 0, 0, 50) == LightRules.Look(12.5, 30, "ffffff", 1, 0, 0, 50), "the same settings written differently are the same light");
Check(LightRules.Look(12.5, 30, "#fff", 1, 0, 0, 50) != LightRules.Look(12.6, 30, "#fff", 1, 0, 0, 50), "a changed brightness is another light");

// The area light: 5 x (brightness / torch)² torches a light, radius kept between 12 and 60 m, the light's color and far fade.
AreaLook torchArea = LightRules.Area(LightRules.Look(15, 45, "#ffffff", 1, 0, 1, 50), 6, 100);
Check(Near(torchArea.Brightness, 75f) && torchArea.RadiusMeters == 45f, "a torch's brightness gives five torches a light, its radius stays");
AreaLook lanternArea = LightRules.Area(defaults, 6, 100);
Check(Near(lanternArea.Brightness, 100f / 3f) && lanternArea.RadiusMeters == 25f, "the lantern's brightness 10 gives 33.3 a light");
Check(lanternArea.Red == 0xf7 && lanternArea.Green == 0x99 && lanternArea.Blue == 0x5c && lanternArea.FarFadeMeters == 50f, "the area light keeps the color and far fade");
Check(LightRules.Area(LightRules.Look(10, 5, null, 1, 0, 1, 50), 6, 100).RadiusMeters == 24f, "a radius under 24 m is 24 m for the area light, so its lights blend");
Check(LightRules.Area(LightRules.Look(10, 90, null, 1, 0, 1, 50), 6, 100).RadiusMeters == 60f, "a radius over 60 m is 60 m for the area light");
Check(LightRules.Area(LightRules.Look(0, 25, null, 1, 0, 1, 50), 6, 100).Brightness == 0f, "brightness 0 gives dark area lights");
// Area Brightness is a share of the curve, Area Height where the grid sits; both inside their ranges.
AreaLook softArea = LightRules.Area(defaults, LightRules.DefaultAreaHeightMeters, LightRules.DefaultAreaBrightnessPercent);
Check(Near(softArea.Brightness, 50f / 3f) && softArea.HeightMeters == 6f, "by default the area light is half as bright, 6 m up");
Check(Near(LightRules.Area(defaults, 6, 300).Brightness, 100f) && LightRules.Area(defaults, 6, 0).Brightness == 0f, "Area Brightness scales from off to three times");
Check(Near(LightRules.Area(defaults, 6, 1000).Brightness, 100f) && LightRules.Area(defaults, 6, -5).Brightness == 0f, "Area Brightness outside 0 to 300% is kept inside");
Check(LightRules.Area(defaults, 0, 50).HeightMeters == 1f && LightRules.Area(defaults, 50, 50).HeightMeters == 12f, "Area Height stays between 1 and 12 m");
Check(LightRules.Area(defaults, double.NaN, double.NaN) == softArea, "values that are not numbers give the defaults");
Check(LightRules.OnStep(6.3, 1, 12, 0.5) == 6.5 && LightRules.OnStep(47, 0, 300, 5) == 45, "Area Height snaps to 0.5 m, Area Brightness to 5%");

// The grid: snapped to multiples of 12 m, so it doesn't swim as the player walks.
Check(LightRules.GridLine(0) == 0 && LightRules.GridLine(5.9) == 0 && LightRules.GridLine(6) == 1 && LightRules.GridLine(17.9) == 1, "positions snap to the nearest 12 m line");
Check(LightRules.GridLine(-5.9) == 0 && LightRules.GridLine(-6) == -1 && LightRules.GridLine(-18.1) == -2, "negative positions snap the same way");
Check(LightRules.GridLine(4812.3) == 401, "far positions snap too");
GridSpot[] grid = LightRules.GridSpots(25, -13);
Check(grid.Length == 25, "the grid has 25 lights");
Check(grid[12] == new GridSpot(2, -1), "the middle light stands on the nearest grid point");
Check(grid[0] == new GridSpot(0, -3) && grid[24] == new GridSpot(4, 1), "the grid reaches two steps (24 m) each way");
Check(grid.Distinct().Count() == 25, "no two lights share a spot");
Check(LightRules.GridSpots(25, -13).SequenceEqual(LightRules.GridSpots(29.9, -17.9)), "walking inside one cell keeps the same grid");
Check(!LightRules.GridSpots(25, -13).SequenceEqual(LightRules.GridSpots(30.1, -13)), "crossing into the next cell moves the grid");

// Moving the grid one step: the 20 lights still in it stay, the 5 that left go to the 5 new spots.
GridSpot[] movedGrid = LightRules.GridSpots(37, -13);
int[] assigned = LightRules.Reassign(grid, movedGrid);
Check(assigned.Distinct().Count() == 25, "every new spot gets one light");
Check(Enumerable.Range(0, 25).Count(i => movedGrid[assigned[i]] == grid[i]) == 20, "20 lights keep their spot");
Check(Enumerable.Range(0, 25).Where(i => movedGrid[assigned[i]] != grid[i]).All(i => grid[i].X == 0), "the lights that move are the ones the grid left behind");
int[] jumped = LightRules.Reassign(grid, LightRules.GridSpots(1000, 1000));
Check(jumped.SequenceEqual(Enumerable.Range(0, 25)), "after a long jump every light moves, in order");

// Dusk to Dawn: dark from 45 game minutes before nightfall to 45 after daybreak (the game's day is 6:00 to 18:00).
Check(!LightRules.IsDark(12, 6, 18), "noon is light");
Check(!LightRules.IsDark(17.2, 6, 18), "17:12 is light");
Check(LightRules.IsDark(17.25, 6, 18), "17:15 is dusk");
Check(LightRules.IsDark(23.9, 6, 18) && LightRules.IsDark(0, 6, 18) && LightRules.IsDark(3, 6, 18), "the night is dark, across midnight");
Check(LightRules.IsDark(6.7, 6, 18), "6:42 is still dawn");
Check(!LightRules.IsDark(6.75, 6, 18), "6:45 is light again");
Check(LightRules.IsDark(24.5, 6, 18) && !LightRules.IsDark(-12, 6, 18), "hours outside 0 to 24 wrap round");
Check(LightRules.IsDark(19.8, 7, 20.5) && !LightRules.IsDark(7.8, 7, 20.5), "another day length moves dusk and dawn with it");

// The settings window: sliders land on their steps, swatches are known colors.
Check(LightRules.OnStep(12.4, 0, 50, 1) == 12 && LightRules.OnStep(12.5, 0, 50, 1) == 13, "Brightness snaps to whole numbers");
Check(LightRules.OnStep(24.7, 1, 100, 1) == 25 && LightRules.OnStep(0, 1, 100, 1) == 1, "Radius snaps to whole meters inside its range");
Check(LightRules.OnStep(1.43, 0, 3, 0.1) == 1.4 && LightRules.OnStep(-0.26, -2, 2, 0.1) == -0.3, "Height and Forward snap to 10 cm, without float noise");
Check(LightRules.OnStep(52, 10, 300, 5) == 50 && LightRules.OnStep(1000, 10, 300, 5) == 300, "Far Fade snaps to 5 m and stays in range");
Check(LightRules.OnStep(double.NaN, 0, 5, 0.1) == 0, "not a number gives the minimum");
Check(LightRules.FormatColor(0xf7, 0x99, 0x5c) == "#f7995c", "colors are written #rrggbb in lower case");
Check(LightRules.ColorPresets.Length == 10 && LightRules.ColorPresets.All(preset => LightRules.TryParseColor(preset.Hex, out _, out _, out _)), "the ten swatches are all colors");
Check(LightRules.ColorPresets.Select(preset => preset.Name).Distinct().Count() == 10, "every swatch has its own name");
Check(LightRules.PresetOf(LightRules.DefaultColor) == 0, "the default color is the Lantern swatch");
Check(LightRules.PresetOf("#96BEFF") == 5 && LightRules.PresetOf("96beff") == 5, "a swatch is found whatever the case or #");
Check(LightRules.PresetOf("#123456") == -1 && LightRules.PresetOf("blue") == -1, "other colors and non-colors are no swatch");

// Off in Shroud / Off in Bases: off once on entering, on again on leaving only if entering turned it off; the player's own switch inside wins.
ZoneSwitch zone = ZoneSwitch.Unknown;
zone = LightRules.FollowZone(zone, false, true, out ZoneChange change);
Check(change == ZoneChange.None && zone.WasInside == false, "starting outside changes nothing");
zone = LightRules.FollowZone(zone, true, true, out change);
Check(change == ZoneChange.TurnOff && zone.SwitchedOff, "entering with the light on turns it off");
zone = LightRules.FollowZone(zone, true, false, out change);
Check(change == ZoneChange.None, "staying inside changes nothing");
zone = LightRules.FollowZone(zone, false, false, out change);
Check(change == ZoneChange.TurnOn && !zone.SwitchedOff, "leaving turns it back on");
zone = LightRules.FollowZone(ZoneSwitch.Unknown, true, true, out change);
Check(change == ZoneChange.TurnOff, "being inside at the first reading counts as entering");
zone = LightRules.FollowZone(new ZoneSwitch(false, false), true, false, out change);
Check(change == ZoneChange.None && !zone.SwitchedOff, "entering with the light already off changes nothing");
zone = LightRules.FollowZone(zone, false, false, out change);
Check(change == ZoneChange.None, "and leaving then leaves it off");
zone = LightRules.FollowZone(new ZoneSwitch(false, false), true, true, out _);
zone = LightRules.FollowZone(zone, true, true, out change);
Check(change == ZoneChange.None && !zone.SwitchedOff, "turning it on by hand inside makes it the player's");
zone = LightRules.FollowZone(zone, true, false, out _);
zone = LightRules.FollowZone(zone, false, false, out change);
Check(change == ZoneChange.None, "then switched off by hand inside, leaving leaves it off");
ZoneSwitch held = new(true, true);
Check(LightRules.FollowZone(held, null, false, out change) == held && change == ZoneChange.None, "an unknown reading changes nothing");

// The toggle key: an odd number of presses in one step switches, an even number doesn't.
Check(LightRules.AfterPresses(true, 0), "no press leaves the light on");
Check(!LightRules.AfterPresses(true, 1), "one press switches the light off");
Check(LightRules.AfterPresses(false, 1), "one press switches the light on");
Check(LightRules.AfterPresses(true, 2), "two presses in one step leave the light as it was");
Check(!LightRules.AfterPresses(true, 3), "three presses in one step switch it once");

static bool Near(float value, float expected) => Math.Abs(value - expected) < 0.001f;

Console.WriteLine(failures == 0 ? "All light rule checks passed." : failures + " check(s) failed.");
return failures == 0 ? 0 : 1;
