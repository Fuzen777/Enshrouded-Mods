using Kiln;

namespace StreamlinedLogistics;

/// <summary>The player's settings: kiln config streamlined-logistics-client.json in the profile's config folder, changed from the Kiln menu or by saving the file. All of them apply while playing.</summary>
public sealed class ChestSettings
{
    [ConfigKey("showLinkedGemsInGemForge")]
    [Comment("Show Linked Gems in Gem Forge. Use loose gems from linked chests at the Gem Forge. Your backpack pays the cost and receives recycled essence.")]
    public bool ShowLinkedGemsInGemForge { get; set; } = true;

    [ConfigKey("craftFromLinkedChests")]
    [Comment("Craft From Linked Chests. On: crafting at a station, an NPC or from your inventory uses what your linked chests hold, in any base, after your backpack and the base's own chests; the tinting screen offers their dyes. Needs Kiln 0.2.0-dev.30.6. On dev.31.18 or newer, linked runes also pay for Flame Altar skill resets and unlearning a skill.")]
    public bool CraftFromLinkedChests { get; set; } = true;

    [ConfigKey("fillStationsFromLinkedChests")]
    [Comment("Fill Stations From Linked Chests. On: a production station's +1 and +10 also take from your linked chests, in any base, what your backpack and the base's own chests can't cover. Needs Craft From Linked Chests and Kiln 0.2.0-dev.31.12.")]
    public bool FillStationsFromLinkedChests { get; set; } = true;

    [ConfigKey("craftFromStationOutputs")]
    [Comment("Craft From Station Outputs. On: the finished items a production station holds (what its current recipe makes) count for crafting and station fills in that station's base, last, after your backpack and the chests: Kiln's station output sources, in a world you host. Never its queued ingredients or an earlier recipe's leftovers.")]
    public bool CraftFromStationOutputs { get; set; }

    [ConfigKey("buildFromLinkedChests")]
    [Comment("Build From Linked Chests. On: the Construction Hammer and the build menu count and use the blocks and materials your linked chests hold, in any base, after your backpack and the base's own chests. Needs Craft From Linked Chests and Kiln 0.2.0-dev.31.12.")]
    public bool BuildFromLinkedChests { get; set; } = true;

    [ConfigKey("locksFromLinkedChests")]
    [Comment("Lockpicks From Linked Chests. On: a lock that needs a lockpick or a key opens with one held in your linked chests, and takes it from there when your backpack has none. Needs Craft From Linked Chests and Kiln 0.2.0-dev.31.12.")]
    public bool LocksFromLinkedChests { get; set; } = true;

    [ConfigKey("linkRegularChests")]
    [Comment("Link Regular Chests. Off: only Magic Chests are offered for linking. On: regular chests too.")]
    public bool LinkRegularChests { get; set; }

    [ConfigKey("favoritesStayInBackpack")]
    [Comment("Favorites Stay In Backpack. On: the game's own Deposit Stacks, Deposit All and Quick Stack Station leave your favorite items in your backpack.")]
    public bool FavoritesStayInBackpack { get; set; } = true;

    [ConfigKey("searchAllTabs")]
    [Comment("Search Every Tab. On: while a search is typed, the grouped list shows what it finds in every category, whatever tab is open. Off: only in the open tab.")]
    public bool SearchAllTabs { get; set; } = true;

    [ConfigKey("allFavoritesInTabs")]
    [Comment("All Favorites In Every Tab. Off: a category tab of the grouped list shows its own favorites at the top. On: it shows all of them.")]
    public bool AllFavoritesInTabs { get; set; }

    [ConfigKey("favoritesInGameScreens")]
    [Comment("Favorites In The Game's Screens. On: a favorite's slot is gold in the game's own inventory and chest screens, and Shift + RMB on a slot there marks or unmarks its item.")]
    public bool FavoritesInGameScreens { get; set; } = true;

    [ConfigKey("quickDeposit")]
    [Comment("Quick Deposit. On: Sort Inventory pressed twice (G by default) puts your backpack's items into your linked chests, wherever you are, and a Quick Stack Station into its base's chests (into your linked chests when none there takes deposits): stacks the chests already hold are topped up, and the rest goes to a chest named for its category or already holding the item. Stays off while the Greeneye Quick Deposit mod runs.")]
    public bool QuickDeposit { get; set; } = true;

    [ConfigKey("depositReportInChat")]
    [Comment("Deposit Report In Chat. On: after a quick deposit, your chat says which chest got what and what stayed. The same is always written to quick-deposit-report.txt.")]
    public bool DepositReportInChat { get; set; } = true;

    [ConfigKey("autoSalvage")]
    [Comment("Auto Salvage. On: gear you loot that a salvage rule takes (the rules are in the Settings tab of the mod's screen) is salvaged into runes once it has settled in your backpack (about 1.5 s, so loot-level mods can set its level first), with the game's own Trash yield. Favorites, worn gear, gear with a gem and gear in the hotbars are never salvaged.")]
    public bool AutoSalvage { get; set; }

    [ConfigKey("autoQuickDeposit")]
    [Comment("Auto Quick Deposit. On: when looting leaves fewer free backpack slots than Auto Deposit Free Slots (taking an item lying in the world, harvesting, looting a container in the world), a quick deposit runs by itself, by the same rules. Taking from your own storage chests and crafting never start it.")]
    public bool AutoQuickDeposit { get; set; }

    [ConfigKey("autoDepositFreeSlots")]
    [Comment("Auto Deposit Free Slots. Auto Quick Deposit runs when looting leaves fewer free backpack slots than this, so several items arriving at once don't spill into the hotbar. 1: only when the backpack is full.")]
    [Range(ChestRules.MinAutoDepositFreeSlots, ChestRules.MaxAutoDepositFreeSlots)]
    public int AutoDepositFreeSlots { get; set; } = ChestRules.DefaultAutoDepositFreeSlots;

    [ConfigKey("alwaysTidy")]
    [Comment("Always Tidy. On: every loot (the same as Auto Quick Deposit's) is followed by a quick deposit once looting has paused for the Tidy Delay, however many backpack slots are free. Each new loot restarts the wait. It waits while an inventory or the mod's screen is open, and names once what no linked chest took. Needs Quick Deposit; Auto Quick Deposit need not be on.")]
    public bool AlwaysTidy { get; set; }

    [ConfigKey("tidyDelaySeconds")]
    [Comment("Tidy Delay (s). How long after the last loot Always Tidy's quick deposit runs.")]
    [Range(ChestRules.MinTidyDelaySeconds, ChestRules.MaxTidyDelaySeconds)]
    public int TidyDelaySeconds { get; set; } = ChestRules.DefaultTidyDelaySeconds;

    [ConfigKey("pauseInCombat")]
    [Comment("Pause In Combat. On (the default): while the game says you are in combat, and 3 s after, Always Tidy, Auto Quick Deposit and Auto Salvage wait; what they queued runs once the fight is over. Quick Deposit by hand still works.")]
    public bool PauseInCombat { get; set; } = true;

    [ConfigKey("stationAutoDeposit")]
    [Comment("Station Auto Deposit. On: every Station Deposit Interval, the production stations of the world you host put their finished items (and what is left of an earlier recipe) into your linked chests, by Quick Deposit's rules: stacks the chests already hold are topped up, the rest goes to a chest named for its category or already holding the item. What no linked chest takes stays in the station. Queued ingredients are never moved.")]
    public bool StationAutoDeposit { get; set; }

    [ConfigKey("stationDepositSeconds")]
    [Comment("Station Deposit Interval (s). How often Station Auto Deposit empties the stations.")]
    [Range(ChestRules.MinStationDepositSeconds, ChestRules.MaxStationDepositSeconds)]
    public int StationDepositSeconds { get; set; } = ChestRules.DefaultStationDepositSeconds;

    [ConfigKey("autoNameChests")]
    [Comment("Auto-Name Chests. 0 Off. 1 Children: when Quick Deposit or Re-Sort finds no chest named for an item with room, the closest chest that still has its default name (and a free slot) is named for the item's sub-category (\"Weapons\"). 2 Parent: named for its group (\"Gear\").")]
    [Range(0, 2)]
    public int AutoNameChests { get; set; }

    [ConfigKey("highlightDepositedChests")]
    [Comment("Highlight Chests After A Deposit. On: the chests a quick deposit put items into are lit while your inventory is open and then for the Highlight Time. The chests themselves get the game's outline when Streamlined Logistics Glow is installed (greeneye\\streamlined-logistics-glow); otherwise each gets a box and its name.")]
    public bool HighlightDepositedChests { get; set; } = true;

    [ConfigKey("highlightSeconds")]
    [Comment("Highlight Time (s). How long a chest clicked in the Chests list stays marked in the world, counted from the moment the screen closes, and how long the chests of a quick deposit stay lit once your inventory is closed.")]
    [Range(ChestRules.MinHighlightSeconds, ChestRules.MaxHighlightSeconds)]
    public int HighlightSeconds { get; set; } = ChestRules.DefaultHighlightSeconds;

    [ConfigKey("outlineThroughWalls")]
    [Comment("Outline Through Walls. On: a lit chest's outline is also drawn through walls and the ground, in the chest's own shape. Off (the default): the game's outline shows where the chest is in sight, and a box and the chest's name show through walls. Kiln 0.2.0-dev.32.13 and newer can cost a lot of frame rate on Windows while such outlines show, so leave it off unless your Kiln is fixed.")]
    public bool OutlineThroughWalls { get; set; }

    [ConfigKey("linkRadiusMeters")]
    [Comment("Link Radius (m). How far from your character Link Nearby Chests reaches.")]
    [Range(ChestRules.MinLinkRadiusMeters, ChestRules.MaxLinkRadiusMeters)]
    public int LinkRadiusMeters { get; set; } = (int)ChestRules.DefaultLinkRadiusMeters;

    [ConfigKey("iconSizePercent")]
    [Comment("Icon Size (%). The size of the item icons and grid cells in the mod's screen, in percent of their usual size. The screen as a whole follows Kiln's own Size and Text Size settings (Settings > Kiln).")]
    [Range(ChestRules.MinIconSizePercent, ChestRules.MaxIconSizePercent)]
    public int IconSizePercent { get; set; } = ChestRules.DefaultIconSizePercent;
}
