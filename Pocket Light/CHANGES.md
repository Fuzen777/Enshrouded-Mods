# Pocket Light

A Kiln mod (id `pocket-light`, C#, `src\`, side "client") that puts a light on your character with nothing to equip. Made after Hands-Free Lantern (Nexus 235) had to be disabled: its startup step and the content mod of Elixir Well Infestations both rewrite the game's English texts, and ShroudForge's startup pass fails when two mods do that. Pocket Light takes no part in that pass, adds no item and writes nothing to saves.

How it works: it plays the game's light-only effect (`826ea0d6-2181-4fea-8aba-3491cd40c39d`, a point light with no flame, the effect the Radiance mod uses) on the local player's character through Kiln's `Vfx.PlayOn`, which attaches it so it moves with the character. The effect's own parameters carry the settings: `light_intensity`, `light_radius`, `light_color`, `light_flicker_speed` and `distance_fade_far_start` (Far Fade; the name was recovered from its hash `0x698087fc`, its partner `distance_fade_far_distance` is `0x3e69575b`). Area Light plays the mod's own light-only effect (`blocks\area-light.json`, built by Kiln; since 1.0.2) at 25 world positions (`Vfx.PlayAt`, moved with `Vfx.Move`), found from the character's position in the client's world (`ClientItems.Position`); Dusk to Dawn reads the client's clock (`ClientTime`). 1.0.0 used the lit small lantern's effect (`ca49de18-616f-4b87-8c00-19efe3f027bb`) with its flame shrunk.

`Scripts\Build.ps1` runs the tests, builds against Kiln's assemblies in `<game>\kiln\host` and puts the mod in `dist\pocket-light`; `-Install` also packs it as `Dist\Install\<Mod Name> <version>.zip` for the Kiln Launcher (`My Mods\Scripts\InstallZip.ps1`).

## 1.1.0

- **First Nexus release** (asked 7 Dec 2026): 1.0.6 with its version moved and the mod icon in the archive. New `Changelog.mdbbcode` and `Nexus Page.mdbbcode`, symlinked into `Dist`. The page's requirement (Kiln 0.2.0-dev.32.9) comes from the manifest's mod API 0.2.37.

## 1.0.6

- The settings window uses Kiln's compact widgets: smaller text and rows, so more settings fit.
- It shows a scrollbar on its right edge while there are more settings than fit: a thin rail with a thumb for where you are. The game look hides the window's own scrollbar, so before nothing showed that more settings were below.
- Off in Shroud, Off in Bases and Dusk to Dawn are on by default. A settings file that already has them keeps its values.

## 1.0.5

- Two new settings, in the window and in Kiln's settings, both off by default (on since 1.0.6):

  | Setting | What it does |
  | --- | --- |
  | Off in Shroud | Entering the Shroud switches the light off once; leaving switches it back on, if entering is what switched it off |
  | Off in Bases | The same for a base (inside a Flame Altar's area), so a base's own lighting shows |

- Toggle Light still works inside: switched on by hand there, the light is yours and leaving changes nothing. Being inside when a world loads counts as entering. The Area Light follows Light On, so it goes off and on with it.
- With Dusk to Dawn on, dusk inside the Shroud or a base (with its switch on) keeps the light off, and leaving switches it on.
- Where the player is comes from Kiln's player states (`PlayerStates.Check(Client.LocalPlayer, InShroud / InBase)`: the game's own InFog, and Kiln's flame altar zones). If Kiln can't tell, kiln.log says so once and the light is left alone.
- `tests\LightRulesTests` checks entering, leaving, the first reading, a light switched by hand inside and an unknown reading.

> [!note]
> Not yet checked in game, nor in a world someone else hosts (InBase is worked out from Kiln's base list, which a joined client may not have).

## 1.0.4

- The settings window no longer blurs and dims the world behind it, so the light can be tuned while looking at it.
- The area light's balls are the game's fog lit by each light: they float in the air, and show in foggy places. Kiln's light blocks have no way to keep a light out of the fog, and nothing found in the game's data does it either, so a request is drafted for Kiln. Until then, Area Height and Area Brightness (1.0.3) are the way to soften them: a higher, dimmer grid spreads the glow.

## 1.0.3

- Area Light still showed as bright balls in 1.0.2, though it ran on Kiln's own light (kiln.log: "Area Light uses Kiln's own light effect (no glow sprite)"), which draws nothing but a point light. So the balls are the light itself: 25 lights each 3 to 4 times as bright as the character's, only 2.4 m up, either glowing in the game's fog or making bright spots on the ground under them. Not yet known which.
- Two new settings, in the window and in Kiln's settings, to tune it live:

  | Setting | Range | Default | Notes |
  | --- | --- | --- | --- |
  | Area Height | 1 to 12 m, steps of 0.5 | 6 m | How high above your feet the grid sits; 1.0.2 used 2.4 m |
  | Area Brightness | 0 to 300%, steps of 5 | 50% | A share of the brightness the curve gives each light; 1.0.2 was 100% |

- The area light's radius is now at least 24 m (12 m before), so neighbouring lights 12 m apart overlap and blend.
- `tests\LightRulesTests` checks the two settings, their ranges and steps, and the new radius floor.

> [!note]
> Not yet checked in game. If the balls float in the air, they are fog lit by each light: a higher, dimmer grid should spread them out. If they are bright spots on the ground, a higher grid with a wider radius should even them.

## 1.0.2

- A settings window, **Shift+F5** (Open Settings in the Kiln menu's Keys tab, or the Open Settings Window button on the mod's page): every setting in four sections (Light, Color, Position, Extras), in Kiln's game-look widgets. Changes go through the mod's config, so the Kiln menu, the file and the light follow at once; a slider drag is saved when it ends. Escape closes it, and Kiln remembers where it was and its size.
- Color has swatches in the window: a preview of the current color next to its hex code, and ten swatches (Lantern, then Radiance's Torch, Candle, Warm White, White, Moonlight, Ice Blue, Emerald, Violet, Crimson). The chosen one is outlined.
- Kiln's settings form can't put swatches next to a text setting: its swatches are only for a setting whose options are a list (an enum), so the hex code there stays a text field.
- Sliders snap: Brightness and Radius by 1, in Kiln's settings and the window; Height and Forward by 0.1 m, Flicker by 0.1, Far Fade by 5 m. Radius, Height, Forward and Far Fade show "m" after the number. A value typed or saved off the step is kept as it is.
- Area Light no longer shows small bright dots: the game's light-only effect draws a glow sprite (its `vfx_glow_soft` texture on a camera-facing quad) besides its light, and none of its parameters with a known name hides it. The grid now uses an effect of the mod's own, `blocks\area-light.json`, which Kiln builds at the game's start: a point light and nothing else (60 m, scaled down to the Radius setting; color and brightness set per light). If Kiln doesn't know it or it fails to start, the grid goes back to the game's effect, dots included, and kiln.log says why. The character's own light keeps the game's effect.
- Mod API 0.2.37 (Kiln 0.2.0-dev.32.9 or later) for the window's widgets and the units.
- `tests\LightRulesTests` also checks the slider steps, the color text the window writes and the swatches.

> [!note]
> Not yet checked in game. In `kiln\logs\kiln.log`: `loaded 1.0.2: K switches the light, …; Shift+F5 opens the settings window`. With Area Light on: `Area Light uses Kiln's own light effect (no glow sprite)`, or a line saying why it uses the game's effect instead.
>
> Kiln's own effects have not been seen in a game yet (its docs say so): whether the area light's brightness matches 1.0.1's at the same setting, and whether the scale changes its radius, are not known until tried.

## 1.0.1

- The light is now the game's light-only effect: no flame at all, so Flame Size is gone.
- New settings, all applied while playing:

  | Setting | Range | Default | Notes |
  | --- | --- | --- | --- |
  | Flicker | 0 to 5 | 1 | 0 is steady; the effect ships with 3 |
  | Far Fade (m) | 10 to 300 | 50 | How far from the camera the light starts to fade; it is gone 25 m farther |
  | Area Light | on / off | off | 25 steady lights 12 m apart round you, on the world's 12 m grid so they don't swim, 2.4 m over your feet; each in the light's color, radius kept between 12 and 60 m, brightness 5 × (Brightness / 15)² torches |
  | Dusk to Dawn | on / off | off | On at dusk (45 game minutes before nightfall), off at the end of dawn (45 after daybreak), and once on entering a world; K still works in between |

- The area light moves only when you reach another grid point (the lights still in the grid stay, the others move to the new spots, without restarting) or when you are 3 m higher or lower than where it was placed.
- Shadows were not added: the effect's `light_shadows_enabled` is a bool, and Kiln's effect parameters take only floats, vectors, colors and integers (a parameter of another type is ignored by the game).
- `tests\LightRulesTests` also checks the area light's grid, its brightness curve and radius, the reassignment of lights when the grid moves, and the dusk and dawn hours.

> [!note]
> Not yet checked in game. To check in `kiln\logs\kiln.log`: `[mod:pocket-light] loaded 1.0.1`, then `light on character …: …, flicker 1, far fade 50 m`. With Area Light on: `area light round grid point (…) at … m: 25 lights …`; "the game refused to move an area light" or "an area light went out" repeated means the grid is being placed again. With Dusk to Dawn on: `Dusk to Dawn at HH:mm: dusk, the light goes on`, or "the world's clock can't be read yet (…)".
>
> Not known until tried: whether the light-only effect lights as brightly as the lantern did at the same Brightness, and whether Flicker and Far Fade take effect.

## 1.0.0

- A light follows your character while you are in a world. **K** switches it on or off; the key is Toggle Light in the Kiln menu's Keys tab and can be changed there.
- On or off is remembered: the light starts as you left it.
- Settings, in the Kiln menu or in `%LOCALAPPDATA%\Kiln\profiles\my-mods\config\pocket-light-client.json` (Kiln reloads it when saved); all apply while playing:

  | Setting | Range | Default | Notes |
  | --- | --- | --- | --- |
  | Light On | on / off | on | What the key switches |
  | Brightness | 0 to 50 | 10 | The game's small lantern is 10, a hand torch 15 |
  | Radius (m) | 1 to 100 | 25 | The small lantern is 25, a hand torch 45 |
  | Color | `#rrggbb` | `#f7995c` | The lantern's orange; a color that can't be read gives this one |
  | Height (m) | 0 to 3 | 1.4 | Above the character's feet |
  | Forward (m) | -2 to 2 | 0.3 | In front of the character; negative is behind |
  | Flame Size | 0 to 2 | 0 | 0 shows no flame, only the light; 2 is a placed lantern's flame |

- A changed setting restarts the light with the new values (at most five times a second).
- The light is put back after a respawn or a new world: when it goes out by itself, it is started again within a second.
- Only your own game shows the light; other players don't see it.
- `tests\LightRulesTests` checks the colors it reads, values outside their ranges, the defaults and the toggle key.

> [!note]
> Not yet checked in game. Installed by hand in `<game>\kiln\mods\pocket-light` while the game ran; Kiln loads it at the next start.
>
> To check in `kiln\logs\kiln.log`: `[mod:pocket-light] loaded 1.0.0: K switches the light`, then in a world `light on character …: brightness 10, radius 25 m, …`. "the light went out (…)" names why an effect ended; repeated every second, it means the game refuses the effect.
>
> Not known until tried: whether the game takes the effect's parameters by name through Kiln (if not, the light is the plain lantern's: orange, radius 25, with its flame), whether Flame Size 0 hides the flame, and whether Forward points the way the character faces.
