# Auto Doors (Kiln)

Doors in your bases open as you, a survivor or the build camera come near, and close again once everyone has left. A Kiln mod, rebuilt from the behaviour of SellTheWorldGames' Auto Doors (closed source), not from its code.

- Install: copy `dist\auto-doors-kiln` (or the built files) to `<game>\kiln\mods\auto-doors-kiln`. Turn the old Auto Doors off in Vortex.
- Settings: Kiln menu (Insert), Mods, Auto Doors. Distances are in metres; the sliders move in steps of 0.1 m. Needs Kiln 0.2.0-dev.32.12 or newer (mod API 0.2.40).
- Keys (Kiln menu, Keys): Shift + middle mouse (LB + Y on a controller) cycles the mode of the door you look at (Everyone, Players, Players & Survivors, Manual); Shift+F7 opens the settings window (with the on/off switch). Secret doors, shelves, floors and stairs (bases only): Close Only by default, the Door Mode key cycles Close Only, Players, Manual (message only, no label).
- Locked doors (lockpick or key) stay shut until you pick or unlock them, then work like any other door; the Bypass Locked Doors setting opens them anyway, which unlocks them for good.
- Line of Sight (on by default): a door opens only for someone who can see it, not through a wall, a floor or another closed door. The build camera opens doors without it.
- Build: `dotnet build src -c Release` (references `kiln\host` of the game install; override with `-p:KilnHost=...`).
- How it works: `CHANGES.md`, probe entries, and the comment at the top of `src\AutoDoorsMod.cs`.
