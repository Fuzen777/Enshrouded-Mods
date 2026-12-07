# Grimoire - Spells and Arrows Slots

Kiln mod (C#, id `grimoire`) that keeps spells and arrows out of the backpack in slots of their own, equipped and listed in the HUD in the player's own order (the equipped stack takes one backpack slot). Source in `src`, tests in `tests\GrimoireRulesTests` (the rules without the game). `Scripts\Build.ps1` runs the tests and builds the mod into `dist\grimoire`; with `-Install` it also packs it as `Dist\Install\<Mod Name> <version>.zip` for the Kiln Launcher (`My Mods\Scripts\InstallZip.ps1`). The settings are in Kiln's profile (`%LOCALAPPDATA%\Kiln\profiles\my-mods\config\grimoire.json`), so an install never touches them. Tags are `grimoire/vX.Y.Z`.

It was the spellbook of Better Spells (3.3.0-dev.1 to dev.11, 23 and 24 Nov 2026); that history, with what was found in game, is in `..\Better Spells\CHANGES.md`.

## 1.3.0

- **Nexus upload of 1.2.7** (asked 7 Dec 2026): no code change; the version moved and the mod icon ships. Net for players since the 1.2.5 upload: only the icon (1.2.6's Zero Backpack Slots is hidden again in 1.2.7), so `Changelog.mdbbcode` has the icon line alone. The Nexus page is unchanged.

## 1.2.7 (not uploaded)

- **Fix: the equipped spell or arrows no longer move from the action bar into the backpack on each switch** (the user's report, 7 Dec 2026). Zero Backpack Slots was on, and it cannot work on any Kiln yet: `Items.Equip` from a storage cell does not select the stack where it lies, the game moves it into the cell the slot's selection names or, with nothing selected, the first free backpack cell (Kiln docs `services/player-storage.md`; in-place selection asked in GitHub issue 186). Every zero-slot pick first unequipped the stack where it lay (the action bar cell the player had put it in) and filed it back, so nothing was selected, and the next one landed in the backpack (kiln.log, Kiln 0.2.0-dev.32.26: `landed outside the storage` on every pick, spells and arrows; already in the 32.20 logs).
- Zero Backpack Slots is now ignored whatever the setting says, and hidden from the F3 window (`KilnSelectsInStorage`, false). Picks use the classic swap again, where the picked stack takes the cell of the one equipped before, so a spell the player puts on the action bar stays there. The code stays for when Kiln can select in place. A stack already in the backpack from the zero-slot switches stays there until the player moves it back once.

## 1.2.6 (not uploaded, experiment)

- **Zero Backpack Slots (Experimental)**, off by default, in the F3 window under Mod Enabled and on the mod's page (`zeroSlot`). On, the equipped spell or arrows stay in the grimoire's storage: a pick with nothing equipped is `Items.Equip` from the storage cell (the only zero-slot route Kiln's dev named on GitHub issue 139); a pick while one is equipped in the storage swaps the two storage cells; a stack equipped in the backpack (the classic way) is unequipped where it lies and filed back first. Moves and equips only, nothing created or destroyed. Host or solo only: joined players keep the backpack slot (their setting is not sent).
- The item equipped from the storage is kept with the character (`CharacterData.Carried`, `zero-slot-spells` / `zero-slot-arrows`) and equipped from the storage again when the storage is restored after a load and nothing is equipped.
- If the slot empties while that stack is still in its storage cell, the game dropped the selection: it is logged (`zero-slot: the slot emptied, but …`), a toast says so, and it is not equipped again until the player picks it (no loop).
- Turned off again: the next pick unequips the storage stack and goes back to the backpack way.
- Unverified in game: casting from the storage cell, the count going down, running out to the next entry, HUD snap-back to a backpack spell, the choice after a reload. Installed 2 Dec 2026 with the game closed, test pending.

## 1.2.5 (not uploaded)

- **Diagnostic logging removed**: 1.2.4's HUD pick trace is gone, so the code is 1.2.3's again. With Kiln 0.2.0-dev.32.10 and Enshrouded Patch #2, 1.2.4 worked in game (HUD lists shown, picks go through, no errors; 2 Dec 2026), so the trace is no longer needed.
- `Changelog.mdbbcode`: 1.2.3 was never uploaded, so its entry is now headed 1.2.5. The Dist archive contains this build.

## 1.2.4 (diagnostic build)

- For two seconds after each Grimoire spell pick in the HUD, kiln.log records the pick, solo equipment changes and book updates, and every spell list returned to Kiln. Each line includes a sequence number, pick number, and milliseconds since the pick.

## 1.2.3 (not uploaded)

- HUD spell and arrow picks now go straight to the existing swap queue. Kiln 0.2.0-dev.31.21 keeps the list and cursor in place while the game rebuilds the list after a swap. The HUD Switch Delay setting has been removed from F3 and Kiln’s mod settings. Old delay values are ignored.

- Confirmed in game on 27 Nov 2026. The Dist archive contains the installed 1.2.3 build.

## 1.2.2 (not uploaded)

- **HUD Switch Delay: 25 ms by default, in steps of 5** (the user's ask, 27 Nov 2026, after trying 1.2.1): with 250 ms, and still with 50 ms, the HUD showed no switch while scrolling, so the player had to count scroll steps. The setting keeps 0 to 1000 ms. A value already saved in the player's config stays as it is.
- **Packaged as a patch** (asked 27 Nov 2026, after the user's test: 25 ms works better). `Changelog.mdbbcode` covers 1.2.1 and 1.2.2 under 1.2.2 (1.2.1 was never uploaded) and calls HUD Switch Delay a stopgap until Kiln can keep a Replace provider's rows over a new list revision (Kiln Report Tracker r35).

## 1.2.1 (not uploaded)

- **Fix: the HUD spell list no longer flickers when switching to a grimoire spell, and scrolls smoothly, also on dedicated servers** (the user's report, and a Nexus report that on a dedicated server the list could not be scrolled without stopping on each spell, 27 Nov 2026). The cause: every switch is a swap (the picked spell into the backpack cell, the old one into the grimoire), the game builds its list again on each backpack change, and Kiln lays the grimoire's rows only over the build they were made for. For the build after a swap the HUD showed the game's own rows (kiln.log, 26 Nov 2026: `game rows [Eternal Shroud Meteor x0, Eternal Ball Lightning I x1]`) with the cursor back on the equipped spell, until the grimoire published again a frame later. On a dedicated server the swap comes back a round trip after the pick, when the player has scrolled on, so the cursor jumped back to the spell the server had just equipped and the next scroll step started from there.
- **HUD Switch Delay** (new setting, 250 ms by default, 0 to 1000): a pick in the HUD list is sent only once the list's cursor has stayed on the entry that long. Kiln moves the cursor by itself and equips nothing, so scrolling past entries changes nothing in the backpack and the list does not rebuild; only the entry the player stops on is swapped in, once. 0 equips each entry as the cursor reaches it (as before). In the F3 window under Hide Other Spells And Arrows, and on the mod's page. A click in the F3 window still equips at once, and cancels a HUD pick still waiting.
- **No more x0 on the spell just switched away from**: the rows built for the game's new list came from the book's view before the swap, which still had the old spell equipped and took the game's count 0 of its row (revision 19 in the same log: `Eternal Shroud Meteor x0`). `GrimoireRules.HudRows` now keeps the view's count of the equipped stack when another entry has stock in the game's rows (the game has moved on), and shows an entry the game holds with stock at least at that stock (tested both ways: the game's rows newer than the view, and the view newer).
- The one rebuild left at the switch itself still shows the game's rows for a frame: that needs Kiln (keep a Replace provider's last rows over a new list revision until it publishes again), in the Kiln Report Tracker. Not tested in game yet.

## 1.2.0

- **Nexus upload of 1.1.1** (asked 26 Nov 2026): no code change, the DLL is 1.1.1's (ec159da); only kiln.mod.json's version changes. `Changelog.mdbbcode` covers 1.1.1. The Nexus page asks for Better Spells 1.3.0 (the upload of 1.2.1+) for docking.

## 1.1.1 (not uploaded)

- **Kiln's window docking replaces WindowPair** (asked 26 Nov 2026; Kiln 0.2.0-dev.31.16, GitHub issue 149). When the grimoire opens, it docks on the right of Better Spells' settings window (`Ui.FindWindow("better-spells", "settings")`, `DockTo(…, DockSide.Right)`), and Kiln keeps the two together in the same frame: no lag, no flash when one key opens both (Kiln holds the docked window back until Better Spells' opens, at most 250 ms), **Shift** while dragging moves one alone, dropping it back within 16 px docks it again, and the pair stays on the screen (the grimoire goes on the left when there is no room on the right). Shift-dragged away, it stays alone until the game restarts (`DockChanged` with `ByPlayer`). A place the grimoire only got from the dock is never remembered: opened alone, it goes back where the player left it. Docking needs Better Spells 1.2.1 (its window accepts docks).
- **Kiln remembers the window** (`RememberPlacement`, `PlacementId = "grimoire"`, in Kiln's `ui-placement.json`). `window.json` only gives its first place and size, until Kiln has one of its own, so players keep the place they had. `WindowPair.cs`, `WindowPairRules.cs` and their tests are gone; `WindowPlacement` only reads `window.json`, and keeps its old tracking for an older Kiln.
- **Older Kiln** (before 0.2.0-dev.31.16): the new members are used only in `[MethodImpl(NoInlining)]` helpers, whose `MissingMethodException` or `TypeLoadException` gives a plain window that opens where it was left (`window.json`, as before), not docked, with one line in kiln.log. Seen in game by the user on 26 Nov 2026 (Kiln 0.2.0-dev.31.16): fully working.

## 1.1.0

- **Nexus upload of 1.0.4** (asked 26 Nov 2026): no code change, the DLL is 1.0.4's (88d3336); only kiln.mod.json's version changes. `Changelog.mdbbcode` covers 1.0.1 to 1.0.4. The Nexus page says dedicated servers haven't been tested in game yet (the user's ask), and that docking with Better Spells needs Better Spells 1.2.0 and Kiln 0.2.0-dev.31.11.

## 1.0.4 (not uploaded)

- **No more flash when one key opens both windows** (the user's report, 26 Nov 2026: both windows showed for a split second at their own places before snapping together). The grimoire opened before it knew where Better Spells' window was going, so it showed at its own place and jumped beside it a frame or two later. Now, when its key is the same as Better Spells' (`KeyBindings.Find("better-spells.window")`) and Better Spells' window is not open yet, `WindowPair.Open` holds the grimoire back until Better Spells' first message (one tick after its window opens), at most 250 ms, and shows it already beside it. Opened alone, or on a different key, it shows at once as before. Not tested in game yet.

## 1.0.3 (not uploaded)

- **The grimoire and Better Spells' settings window keep together** (the user's report and asks, 26 Nov 2026, with Better Spells 1.1.3; Kiln has no window grouping, so both mods do it with `UiWindow.MoveTo`, mod API 0.2.20). `BesideBetterSpells` (Grimoire) and `WindowToGrimoire` (Better Spells) are replaced by one class, `WindowPair`, the same file in both mods with `WindowPairRules` (its geometry, tested) and `WindowPlacement` (now also the same file in both).
- Both windows now tell each other where they are (`grimoire.window` and `better-spells.window`: left, top, right, bottom as fractions of the viewport, then the seconds since the window opened and since the player last moved it), when that changes and every half second, and null when they close. Silent for 1.5 s counts as closed, as before.
- **Better Spells' window opens beside the grimoire when the grimoire is open first** (before, only the grimoire went beside Better Spells'). Better Spells goes on the left, the grimoire on the right, each on the other side when it only fits there.
- **One key for both** (the user has both on F3): Better Spells' window stays where it opens and the grimoire goes beside it, whichever mod gets the key first. Better Spells tells the grimoire where it is going as it opens; a grimoire that opened without knowing yet goes beside it on the first message within a second.
- **Docked windows move together**: while the two touch side by side, moving or resizing one moves the other with it (it follows a frame or two behind: the messages go through Kiln's tick). Hold **Shift** while dragging to move one alone; a window dropped within 16 pixels of the other's side snaps against it (tops lined up when they are that close too) and docks again. Of two docked windows that no longer touch, the one the player moved last stays and the other follows, so the two never chase each other (neither moved yet: Better Spells stays). Shift is read with `KeyInput.Listen` (a press or repeat within the last second counts as held, so a release lost to alt-tab does not leave it stuck).
- A place a window got beside or following the other one is not the player's: opened alone, it goes back to where the player left it (as 1.0.1 did for the grimoire, now for both). A window the player moves with their own drag keeps that place.
- On a Kiln before mod API 0.2.20 nothing moves, as before. Not tested in game yet.

## 1.0.2 (not uploaded)

- **Fix: Grimoire works on dedicated servers and for players who join another's world** (reported on Nexus, 26 Nov 2026: on a dedicated server F3 opened the grimoire, but "In Your Backpack" stayed empty and nothing could be added). 1.0.0 and 1.0.1 ran every step for the local player of a game that hosts its world: on a dedicated server the server had no local player and the player's game had no world (Kiln's inventory calls only work where the world runs), so nothing ran on either side. The server's kiln.log showed the storage restored and the slot changes of the player, and nothing else.
- Grimoire now has two halves. The **server half** runs where the world runs (a dedicated server, or the game hosting it) and does the steps for every player whose game has Grimoire: picks, add, take out, reorder, running out and the filing back, each player with their own queue entry, waiting pick and settling. After each change it sends the player's game a view of the book (entries, counts, the backpack's spells or arrows, the equipped one) and its toasts. The **player's half** draws the screen and the HUD lists from that view and sends its steps to the server, over Kiln's network channel `grimoire:net` (version 1, not required: a player without Grimoire joins as before). In a world the game hosts, both halves are in one game and call each other directly, as before.
- Each player's settings are their own: a joined game sends Mod Enabled and the slot counts to the server when it joins and when they change (the defaults until it did). Hide Other Spells And Arrows stays on the player's game.
- The server leaves players without Grimoire on their game alone (no filing back of spells they can't see).
- A joined game has no item catalog, so Ctrl+click there asks both books and the server's book of the other kind says nothing. Item names are the player's game's own (its language).
- Joined to a server without Kiln or without Grimoire, the screen says so instead of listing nothing.
- Needs Grimoire on the server (or host) and on each player's game that wants a grimoire. Not run on a real dedicated server yet.

## 1.0.1 (not uploaded)

- **The grimoire opens beside Better Spells' settings window while that one is open** (asked 25 Nov 2026, once Kiln 0.2.0-dev.31.11 shipped our request #146: `UiWindow.MoveTo`, mod API 0.2.20). Better Spells 1.1.1+ sends its window's edges (`better-spells.window`, fractions of the viewport) while the window is drawn, at most every half second when nothing changes, and null when it closes; a window not heard from for 1.5 s counts as closed. At F3 (or Open Grimoire on the mod's page) the grimoire's top left corner goes to Better Spells' top right corner, or its top right corner to the other's top left when it only fits on the left (`GrimoireRules.BesideOnRight`, tested). Kiln keeps the window on the screen.
- **Its own place stays the fallback** (the user's ask): without Better Spells' window open, the grimoire opens where the player left it, from `WindowPlacement` (`kiln\data\grimoire\window.json`) as in 1.0.0, and is moved back there after an open beside Better Spells. The place beside Better Spells is not written as the player's; a move from there is, and a resize there keeps the player's place with the new size.
- On a Kiln before mod API 0.2.20 the window cannot be moved: the grimoire opens where it was left, with one line in kiln.log. The manifest still asks for mod API 0.2.17.

## 1.0.0

- **First Nexus release** (asked 25 Nov 2026): 0.2.1 renumbered, no code change. The Nexus page (`Nexus Page.mdbbcode`) leads with the caveats, at the user's request: the equipped spell and arrows keep one backpack slot, host only, what joins the grimoire by itself, taking everything out before uninstalling, the HUD list limits, Quiver & Spellbook.
- **The grimoire's window can be resized and opens where you left it** (asked 25 Nov 2026, folded into 1.0.0). It is a Kiln window now (`Ui.Window`, interactive), not a Kiln screen: a screen always opens centred at a fixed size, with no option for either. ImGui keeps the place and size while the game runs; `WindowPlacement` writes them to `kiln\data\grimoire\window.json` half a second after a move or resize, and the window is created there at the next start (`UiWindowOptions.Position`, `Width`, `Height`). Escape still closes it (the screen did that by itself; the window claims Escape in its draw). Opening it beside Better Spells' window needs a Kiln request (a screen or window position that a mod can set while it runs): in the Kiln Report Tracker.
- **Hide Other Spells And Arrows** (asked 25 Nov 2026, on by default, folded into 1.0.0): the HUD's spell and arrow lists show only the grimoire's entries. The one exception is the player's own equipped item (not in the grimoire), which keeps its row: without it the game finds its selection missing and picks the first row, which would switch to a grimoire spell. In the F3 window after each tab's "In Your Backpack" section (the user's place for it), and on the mod's page in Kiln's menu (`hideOthers`). `GrimoireRules.HudRows` takes it (tested).
- Seen in game with 0.2.1 (the user, 25 Nov 2026): no anomaly when switching as fast as the game allows; at the most extreme speed the equipped spell can move to another hotbar slot, but it is always one spell.

## 0.2.1 (not released)

- **Fix: switching as fast as the game allows no longer leaves spells behind** (seen by the user in 0.2.0, 25 Nov 2026: copies left on the action bar that were never taken back, several spells in the backpack, a spell gone from the grimoire's list until added again). kiln.log showed three causes:
  - **Steps ran late and out of order.** A pick that came while a swap was running was retried every 250 ms, so a burst of picks ran in no set order, some of them seconds late. Steps now run one at a time in the order they came, and a pick replaces a pick still waiting: only the latest choice is equipped (the game can also raise the same pick several times within a few milliseconds).
  - **The game sometimes empties the Spell slot right after a swap** (11:33:05: Shock Wisp equipped at `11417:5`, the slot empty 80 ms later, with no pick of the mod's in between), with that spell still in the backpack. The next pick then took the picked spell out of the storage into a second backpack cell, and every such switch added one more. Now a grimoire spell still loose in the backpack takes the slot back first, where it lies, and the switch is a swap in that cell; one second after the last change of the slot, an empty slot gets its last spell back.
  - **Spells on the action bar could not be filed back**: Kiln refuses a plain move from the action bar ("the slot is on player 1's action bar"), and the equipped cell was an action bar cell (`11417:5`). Filing back now moves from the action bar too, and happens at the end of every switch and one second after the last change of the slot (was five seconds), so the backpack keeps one grimoire spell, the equipped one.
- A grimoire spell loose in the backpack keeps its entry and its place in the grimoire's list and the HUD list until it is filed back (it used to drop to the end of the HUD list, or off the grimoire's list).
- Ctrl+click and Add also take a spell from the action bar.

## 0.2.0 (not released)

- **Arrows** (asked 24 Nov 2026, after the user found spells working in 0.1.3): a second book on the same code, storage `grimoire:arrows` (32 slots, arrows only, kept on death), order key `order-arrows`, the bow's HUD arrow list in the player's order, and **Arrow Slots** (1 to 32, default 12). Same plain-moves-only rules as spells: the equipped arrows sit in one backpack cell, a pick swaps them with the stored ones, arrows that aren't the grimoire's stay in the backpack, and running out equips more of the same kind first, else the next in the order.
- **Spells and Arrows tabs in F3**, with the settings below them (Mod Enabled for both, and the shown tab's Slots). The screen opens on **Arrows** when no spell is loose in the backpack and either arrows are, or the grimoire holds arrows but no spells; on **Spells** otherwise (the user's rule; `GrimoireRules.OpenOnArrows`, tested). A tab clicked while the screen is open stays until it closes. The screen is 780 high (was 760) for the tab bar.
- Seen in game with 0.1.3 (the user, 24 Nov 2026): Grimoire spells work.

## 0.1.3 (not released)

- **Fix: no spell can be lost any more; the equipped spell takes one backpack slot again** (the user's choice of three, 24 Nov 2026, with a Kiln report so it can go back to none). In 0.1.2 the user found switching broken (the HUD snapped back to the first backpack spell) and Eternal Pillar Of Flames gone. kiln.log: the Pillar was equipped in the Equipment page cell `10385:7` when the game was quit at 06:35, and at the next load it was nowhere (not equipped, not stored, not in the backpack). The game does not keep a spell in that cell across a reload, or does not keep a stack Kiln's GiveEquip made there; the log can't tell which. The snap-back has the same cause: the game doesn't see a spell in that cell as equipped, so with any spell in the backpack it equipped that one within about 60 ms.
- Every step is now a plain move: no GiveEquip, no TakeSlot, nothing created or destroyed. A pick swaps the stored spell with the equipped one when that is a grimoire spell (the picked spell takes its backpack cell, as in Better Spells dev.11); a spell that isn't the grimoire's is unequipped and stays in the backpack, and the picked spell moves into a free backpack cell and is equipped there (backpack full: nothing happens).
- **Bringing back what 0.1.0 to 0.1.2 left in the Equipment page**: at every pick, take out, add and settle (and 5 s after the storage is restored at load), an equipped spell in an Equipment page cell is unequipped into the backpack by the game's own unequip and equipped again there, and one that isn't equipped is filed into the storage.
- A grimoire spell the game switched away from (a backpack spell picked from the game's own rows) stays in the backpack and is filed back 5 s later; the player's own backpack spells stay. A spell is the grimoire's while it is in the player's order or stored; Take Out removes it from the order.
- The four-times-a-second count check of 0.1.1 is gone: with the equipped spell in the backpack, the game's own rows carry its live count again.

## 0.1.2 (not released)

> [!danger]
> Withdrawn by 0.1.3: a spell equipped when the game is quit is lost (see 0.1.3).

- **Fix: a spell the game equipped from the backpack no longer joins the grimoire.** Seen by the user in 0.1.0: a looted Shroud Beam joined it during a switch. kiln.log, 24 Nov 2026 06:17: the game switched to the Shroud Beam in the backpack (`10546:5`) by itself, leaving Light Burst unequipped in the Equipment page's Spell cell; a pick 2 s later tried to move the Shroud Beam to the Equipment page, but GiveEquip found that cell taken ("no empty unselected equipment slot is available"), so the mod swapped the picked spell in, and the swap put the Shroud Beam into the storage. Now a pick first files back a stack left in the Equipment page (as the 5 s settle does, which worked: Light Burst filed back at 06:17:17), and an equipped backpack spell the grimoire doesn't hold is unequipped where it lies instead of moved; if it stays equipped, nothing is swapped.
- To clear the Shroud Beam: right-click it in the F3 screen (Take Out).

## 0.1.1 (not released)

- **Fix: the HUD count of the equipped spell follows casts.** Seen by the user in 0.1.0: Ball Lightning stayed at x10 while casting and showed the right count only after leaving the HUD and coming back. The equipped stack sits in the Equipment page, which the game's own rows don't list (kiln.log: `game rows []`), so a cast changed nothing the HUD list is rebuilt for, and the count came from the mod's last picture. The mod now looks at the equipped stack's count four times a second and refreshes the list when it changed.

Seen in game with 0.1.0 (the user, 24 Nov 2026: "everything seems to work"): the equipped spell takes no backpack slot. kiln.log: the equipped Hollow Wretch in backpack cell `10525:2` was unequipped, given into the Equipment page (`10526:7`) and its backpack stack taken; every later pick from the HUD list swapped into `10526:7`.

## 0.1.0 (not released)

- **Moved out of Better Spells** (asked 24 Nov 2026: Better Spells stays on spell settings, and the book will hold arrows too). Built on what Better Spells 3.3.0-dev.11 tested: Kiln's player storage (`Items.RegisterPlayerStorage`, Kiln 0.2.0-dev.31), here `grimoire:spells`, 32 slots, spells only, kept on death. The book kept in character data (dev.8) is dropped. Nothing moves over from Better Spells: its storage `better-spells:spellbook` was emptied by the user on 24 Nov 2026 at 05:41 (kiln.log).
- **F3 opens the grimoire** (Better Spells moved to Shift+F3, the user's choice). The screen lists the spells in the player's order: click to equip, drag to reorder, right-click (or drag onto the backpack list) to take out; the backpack's spells below it, click or drag them in to add; Ctrl+click a spell in the game's inventory adds it; Add All and Take All Out. **Mod Enabled** and **Spell Slots** (1 to 32, default 12) are at the bottom of the screen and on the mod's page in Kiln's menu.
- **The HUD's spell list follows the grimoire's order** (`Ui.AmmoList`, Replace), then the game's other rows. The order is kept with the character (`CharacterData.Carried`, key `order-spells`), because a swap from the storage puts the old spell into the picked slot and the storage's own order changes on every switch (found in dev.10, fixed in dev.11).
- **Fix: the equipped spell no longer takes a backpack slot.** Seen by the user in dev.11. The log showed why: the game equips a spell where it lies, and a swap from the storage puts the new spell into the cell of the spell equipped before (every pick went to the same backpack cell, `10582:2` or `10582:6`). Kiln's GiveEquip only creates a stack in the Equipment page while the slot is empty (`give_equip_run` in Kiln's native items service reuses an equipped cell, Generic cells included for arrows, spells and bait). So when the equipped spell lies in a backpack cell, the mod unequips it, gives the same stack into the Equipment page and takes the backpack stack (Reseat); an empty slot gets the picked spell given there and its stored stack taken; later swaps then land in the Equipment page's cell.
- **Running out**: when a charged spell runs out, more of it from the grimoire is equipped, else the next spell in the order.
- **A spell the game switched away from** (a backpack spell picked from the game's own rows) is left in the Equipment page where nothing shows it; five seconds after the last change of the slot it is filed back into the grimoire.
- Works in a world you host (single player or the host in co-op), as before.

> [!warning]
> Not seen in game yet. Not known until tried: whether the game's unequip keeps the spell in the backpack and empties the slot (Reseat needs both), whether a swap from the storage then lands in the Equipment page's cell, and whether a stack left in an Equipment page moves into the storage (`MoveOptions.Equipped`). kiln.log has every step under "spells:".
