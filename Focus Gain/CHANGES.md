# Focus Gain

Kiln mod (since 2.0.0) that makes felling axes, pickaxes and weapons give more focus per hit, so their special abilities are ready sooner, widens the felling axe spin, can make specials cheaper and gives focus for kills. Source in `src\focus-gain-kiln` (id `focus-gain`), built by `Scripts\Build-Kiln.ps1` (`-Install` also packs it as `Dist\Install\<Mod Name> <version>.zip` for the Kiln Launcher). Up to 1.0.5 it was a Shroudforge Lua mod (id `tool-focus`, called Tool Focus until 1.0.1); that source stays in `src\tool-focus`, with its test in `tests` and its Vortex zips in `dist`. Nexus page text in `Nexus Page.mdbbcode`.

## 2.1.0

- **First Nexus upload of the Kiln version** (asked 7 Dec 2026): 2.0.0 with its version moved and the mod icon (`mod-icon.png`) in the archive. New `Changelog.mdbbcode` (the Kiln rebuild against the Shroudforge 1.0.5 upload). The Nexus page now asks for Kiln 0.2.0-dev.31 (mod API 0.2.17) instead of Shroudforge, installs through Kiln (`kiln\mods\focus-gain`), says to remove the Shroudforge version first, and adds Cheaper Specials and Focus On Kill.

## 2.0.0

- **Rebuilt on Kiln.** Every setting now applies while playing, in the Kiln menu (Mods, Focus Gain) or in the kiln config `focus-gain.json`: focus from the next hit, the spin from the next spin, costs from the next special. No restart. Every value is this mod's layer over the game's own, so a setting at 1 (or unloading the mod) gives the game's value back.
- **One focus multiplier per kind of gear** (1 to 20, steps of 0.5), replacing Tool Focus Multiplier and Weapon Focus Multiplier: **Felling Axe Focus Multiplier** (default 3), **Pickaxe Focus Multiplier** (3), **Melee Focus Multiplier** (2: swords, axes, maces, hammers, greatswords, daggers), **Bow Focus Multiplier** (2), **Magic Focus Multiplier** (2: staffs and wands), **Unarmed Focus Multiplier** (2). The kind comes from the item's name, equipment slot and animation set (build 26430625: 8 axes, 8 pickaxes, 326 melee, 62 bows, 107 staffs and wands, the fists). Focus per hit is rounded to a whole number and never drops below the game's.
- **Felling Axe Special Range** kept (1 to 4, steps of 0.5, default 2): the spin's box hits get wider and taller, with a new physics shape key per size (as Better Spells does for spheres).
- New **Weapon Special Cost Multiplier** and **Tool Special Cost Multiplier** (0.1 to 1, steps of 0.05, default 1): the focus a special costs. Weapon specials pay through the cost item `Ability_SpecialAbility`, felling axe and pickaxe specials through `Ability_SpecialAbility_Tools`; both cost 100 (`SpecialAbilityCost`, config `0x2de5f1f5`). Whether the game lets a special start with a partly filled bar is still to be seen in game.
- New **Focus On Kill** (0 to 100, default 0 = off): the player who lands the killing blow on an enemy or animal gets that much focus, through the game's attribute code. Only where the world runs (single player or a world you host).
- The pickaxe smash radius stays out (see 1.0.3 to 1.0.5).
- The log (`kiln\logs\kiln.log`, tag focus-gain) has one line per kind with each game value and what it became, one for the spin's reach, one per cost and the first few Focus On Kill grants.

> [!warning]
> Switch off or remove the Shroudforge version (`mods\tool-focus`) before using 2.0.0: both together multiply focus twice. `Build-Kiln.ps1 -Install` sets it to `"enabled": false` in place. Settings don't carry over from Shroudforge's F9 menu.

---

## 1.0.5

- **Pickaxe Special Range** removed. In game the 1.0.4 pickaxe smash didn't work either, so Fuzen chose to drop it (2026-11-14). The setting and all the code behind it are gone: no more copied dig program, impact registry entry or template change. The pickaxe smash keeps the game's own 2.5 m radius.
- **Felling Axe Special Range** is unchanged (1 to 4 in steps of 0.5, default 2).
- The `special range` log line now only covers felling axes.
- What was learned about the pickaxe smash stays in the 1.0.3 and 1.0.4 notes below, in case it's picked up again.

> [!note]
> Installing 1.0.5 over 1.0.4 in Vortex brings the settings back to their defaults. A Pickaxe Special Range value left over from 1.0.4 does nothing.

---

## 1.0.4

- **Pickaxe Special Range** now works. It goes from 1 to 1.5 in steps of 0.25, default 1.5, so the smash digs a 3.75 m radius instead of 2.5 m.
- Why 1.0.3's version did nothing: the smash's dig program (`c3b8b9f6`, started by the template `Terraform_Attack_ActiveSkill`) does read `RangeTerraforming::value`, and the changed value read back fine, but the game keeps its own copy of impact programs from before mods run. A second read-only probe pass showed the program's code passes that variable to its terraform call, at the player's cursor.
- What 1.0.4 does instead: it makes a copy of the dig program under its own fixed guid (`785eab2b-72e0-4604-a1d6-85ce0d04203c`, id = the guid's hash) with the bigger radius, adds it to the game's impact registry (`keen::ImpactRegistryResource`), and points the template's `keen::ecs::Impact` component at it. The original program stays untouched. At 1 nothing is made.
- Why it stops at 1.5: in test starts with a temporary test mod, a copy at 2.5 m and at 3.75 m gave dirt, while 4.375 m and 5 m dug wider but gave no dirt at all. The game apparently gives no loot once one hit removes too much ground. The pickaxe's own dig damage still reaches the copy (checked by setting the copy's own default to 1: the hole stayed normal).
- The `special range` log line now says `pickaxes x1.5 (dig radius 2.5 m -> 3.75 m)`. The 1.0.3 warning about other effects sharing the dig program is gone, since the original program no longer changes.

> [!warning]
> Digging into a hillside fills more of the sphere than flat ground, so x1.5 might hit the no-dirt limit there. Still to be checked in game.

> [!note]
> Installing 1.0.4 over 1.0.3 in Vortex brings the settings back to their defaults.

---

## 1.0.3

- New **Felling Axe Special Range** setting (F9 menu, 1 to 4 in steps of 0.5, default 2, applies on the next start). The felling axe special is a spin (`Attack_Player_Melee_SpecialAbility_WoodAxe_Chop_WhirlAttack`) that hits 7 times, each time with a 6 x 6 x 1 m box centred on you, so it reaches 3 m. The mod scales the width and height of those boxes, so the spin reaches 6 m at the default. The thickness stays.
- New **Pickaxe Special Range** setting (same range and default). The pickaxe special (`Attack_Player_Melee_SpecialAbility_Pickaxe_Mine_Smash`) spawns `Terraform_Attack_ActiveSkill`, whose impact program digs a 2.5 m radius (`RangeTerraforming::value`). That variable has no config id, so the mod changes its default in the program's data bytes: 5 m at the default. The pickaxe's own hit box stays as it is.
- Both specials are found through the tools' own `SpecialAbility` entries, with no fixed ids, and every change is read back after writing. At 1 nothing is written.
- New log line `special range: ...` with the old and new reach and dig radius. If anything else uses the same spin or the same dig program, a further line names it, since its range changes too.
- Found with a temporary read-only probe mod (`tool-special-probe`).

> [!note]
> Installing 1.0.3 over 1.0.2 in Vortex brings all four settings back to their defaults.

---

## 1.0.2

- **Weapon Focus Multiplier** now defaults to 2, so weapons give 6 to 10 focus per hit instead of 3 to 5. Tool Focus Multiplier stays at 3.
- What 1.0.1's log showed in game: besides the 8 felling axes and 8 pickaxes, 496 items carry focus per hit, 110 at 3, 279 at 4 and 107 at 5. They're 343 `Weapon_...` items, 152 `Craft_Weapon_...` lore variants, and the unarmed fists.

> [!note]
> Installing 1.0.2 over 1.0.1 in Vortex brings both settings back to their defaults.

---

## 1.0.1

- Renamed from Tool Focus to Focus Gain, since it no longer covers only tools. The id stays `tool-focus`, so the `mods\tool-focus` folder and the `[tool-focus]` log tag don't change.
- New **Weapon Focus Multiplier** setting (F9 menu, 1 to 20, default 1, applies on the next start): every item other than felling axes and pickaxes that has a focus per hit value gets this many times its normal focus. At 1 the game's own values stay.
- The tool setting is now labeled **Tool Focus Multiplier**. It's the same setting as before.
- A second log line covers those other items: how many carry focus per hit, each original value with what it became, how many items have it and a few example names, then how many items there are per name prefix. The probe read only the tools, so this line is the first look at which items give focus and how much.

> [!warning]
> In Vortex, remove Tool Focus 1.0.0 before installing Focus Gain 1.0.1, since both install to `mods\tool-focus`. Installing brings both settings back to their defaults (Tool Focus Multiplier 3, Weapon Focus Multiplier 1), so set them again in F9.

---

## 1.0.0

- The focus per hit of the 8 felling axes (`Tool_T0_Axe_...` to `Tool_T7_Axe_...`) and the 8 pickaxes (`Tool_T0_Pickaxe_...` to `Tool_T7_Pickaxe_...`) is multiplied by the **Focus Multiplier** setting (Shroudforge F9 menu, 1 to 20, default 3, applies on the next start). Felling axes and pickaxes give 3 focus per hit, so 9 at the default. Combat weapons keep their own focus gain.
- Focus is the game's `SpecialAbility` attribute. Each weapon and tool carries its focus per hit in `keen::ItemInfo.impactValues.simple` as a `keen::impact::Sint32ImpactConfig` with configId 1236200858, which the hit programs read through their `SpecialAbilityGain::value` variable. Found with a temporary read-only probe mod.
- One pass over the items, each in its own `pcall`, so a bad item can't fail the asset pass and roll back every other asset mod. Each change is read back after writing.
- Logs under `[tool-focus]` in `shroudforge\logs\shroudforge-client.log`: how many axes and pickaxes were raised and from what to what, plus any tool that has no focus per hit value.
- `tests\test_mod.py` runs the mod against a fake Shroudforge asset API (needs lupa).

> [!note]
> The probe read only the felling axes' value. The pickaxes' 3 was confirmed in game after release: the log showed all 8 axes and 8 pickaxes going from 3 to 9.

> [!note]
> Changing the setting in F9 saves it into `extended.mod.json` without replacing the file, so the Vortex hardlink holds and Vortex's staging copy gets the new value too. Reinstalling the mod in Vortex resets the setting to its default.
