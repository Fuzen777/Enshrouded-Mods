using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using Kiln;

namespace BetterSpells;

/// <summary>
/// Calibrate (formerly Better Spells; the id, namespace and dll keep that name) on Kiln: spells that last longer, hit harder, reach wider and summon more, one setting per spell, applied while playing
/// to what is cast afterwards. Every value is changed through Kiln's game data service as this mod's layer over the game's own value:
/// a setting at its neutral value gives the layer back, and unloading the mod gives back all of them.
/// Items, templates and casts are found by name (SpellCatalog); each spell item names the template it places.
/// The settings window (Shift+F3, or the button on the mod's page in Kiln's menu) has a row per spell with a stepped control
/// per setting; Kiln's own sliders on the mod's page are free and land on the nearest step.
/// </summary>
public sealed partial class BetterSpellsMod : Mod
{
    // Fields of keen::ItemInfo.
    private const string PlacedTemplatePath = "equipment.placedEntity";
    private const string DamageModifierPath = "damageSetup.dmgMod";
    private const string LockOnRangePath = "itemTargetingSetup.targetingRange";
    private const string TooltipList = "uiValues";
    // A buff type's own lifetime, in seconds.
    private const string BuffLifetimePath = "defaultLifeTime";
    // The SpawnTemplate config of the necromancy and skull gems' programs: which summon a gem spawns.
    private const string SpawnTemplateConfig = "0xf6a785cd";
    // The gem programs that spawn a summon (Gem of Skulls, the three Necromancy gems): only these wait for OnImpactStarting.
    private static readonly uint[] SyncPrograms = SpellCatalog.GemStats.Where(stat => stat.Program != null)
        .Select(stat => Abilities.IdOf(Guid.Parse(stat.Program!))).Distinct().ToArray();
    // The scripts whose variables a skill stat sets as each run starts (Echoing Explosives' chance, 1.5.3): these wait for
    // OnImpactStarting too.
    private static readonly uint[] SkillScriptPrograms = SpellCatalog.SkillStats.Where(stat => stat.Route == SkillRoute.ScriptValue)
        .SelectMany(stat => stat.Targets!).Select(program => Abilities.IdOf(Guid.Parse(program))).Distinct().ToArray();
    // Config values an item carries, by config id. Charge Time is the game's own name for the first (its tooltip line); the second keeps
    // the caster locked in the cast (seen in game); the third is RangeTerraforming in the game's scripts, the radius of the ground cursor.
    private const string CursorRangePath = "impactValues.0x5258131e";
    // Tooltip lines, by text id: Duration and Charge Time in milliseconds, Radius in metres times 100.
    private const uint DurationTooltipLocaId = 609674671;
    private const uint RadiusTooltipLocaId = 3386387946;

    // Fields of a keen::ecs::TemplateResource, by component type. LifeTime is what removes what a spell places, in seconds here.
    private const string LifetimePath = "LifeTime.lifeTime";
    // A placed entity's health (see ApplyHealth).
    private const string HealthPath = "Health.dataStorage[0]";
    private const string HealthMaxBasePath = "Health.dataStorage[2]";
    private const string HealthScaleFactorPath = "EnemyScaling.enemyLevelScaling.healthScaleFactor";
    // An item's summon: its lifetime (TimeValues, read by the summoning scripts) and the template it spawns.
    private const string ItemLifetimeConfigPath = "impactValues.0x663d391d";
    private const string SpawnTemplateConfigPath = "impactValues.0xf6a785cd";
    // The Lightning Wisp's own flags: immune and not handling hits.
    private const string ImmunePath = "CombatFlags.immune";
    private const string HandleHitsPath = "CombatFlags.handleHits";
    // The faction an entity gets when it spawns. Totems are PlayerAlly, like skeletons and wisps.
    private const string FactionPath = "Faction.faction";
    // Enemies Ignore Totems: totems get a faction of their own, and every enemy faction is made neutral toward it. AutomatedPlayer is on
    // the players' side in the game's own rules (so a totem and its shots still treat players and their summons as friends and enemies
    // as enemies), and the game uses it for one template only, Player_Vukah_Melee.
    private static readonly Faction TotemFaction = Faction.AutomatedPlayer;
    // The factions the totems' own script shoots at (its FactionMask).
    private static readonly Faction[] EnemyFactions =
    {
        Faction.Fogger, Faction.Vukah, Faction.Scavenger, Faction.Wildlife, Faction.WildBeast, Faction.Skeleton, Faction.Cyclops, Faction.Drak, Faction.Ancients,
    };
    private const string ColliderComponent = "ColliderResourceComponent";
    private static readonly Regex CheckAgainstPath = new Regex(@"^ColliderResourceComponent\.colliders\[[^\]]+\]\.(dataArray\[[^\]]+\]\.flags|combinedFlags|joltObjects\[[^\]]+\]\.flags)\.checkAgainst$", RegexOptions.CultureInvariant);
    private static readonly Regex ColliderRadiusPath = new Regex(@"^ColliderResourceComponent\.colliders\[[^\]]+\]\.dataArray\[[^\]]+\]\.shape\.radius$", RegexOptions.CultureInvariant);
    // How many colliders and shapes per collider are tried by index when Kiln's listing names no radius (the spells' templates have one collider with one or two shapes).
    private const int MaxCollidersTried = 2;
    private const int MaxShapesTried = 4;
    // Config values of a template's script: how long a zone's debuff lasts on an enemy, how far Root's zone reaches, the wait between two hits.
    private const string DebuffDurationPath = "ImpactConfiguration.configValues.0x130a0ef2";
    // Arrows (1.6.1): the poison share of an arrow's hit, the launch speed of a bow (arrows hold 0, so their bow's applies), the flat
    // shroud damage of a Shroud Arrow's zone (an int the zone's program passes to createDamageSetup), and a collider's gravity factor.
    private const string PoisonSharePath = "damageSetup.distribution.poisonDamage";
    private const string LaunchSpeedPath = "equipment.placedEntityLocalSpawnVelocity.z";
    private const string ZoneFlatDamagePath = "ImpactConfiguration.configValues.0x72864524";
    // The explosive arrows' crater: its range on the terraform template, its damage by hardness on the template and on the items (the
    // items' configs reach what their arrows spawn), and the items' damage to blocks and props.
    private const string TerraformRangePath = "ImpactConfiguration.configValues.0x5258131e";
    private static readonly string[] TerraformDamagePaths = new[] { "ImpactConfiguration.configValues.0x928ebfe3", "impactValues.0x928ebfe3" };
    private static readonly string[] TerrainHardness = new[] { "softDamage", "slightlyHardDamage", "moderatelyHardDamage", "hardDamage", "veryHardDamage" };
    private static readonly string[] StructureDamagePaths = new[] { "damageSetup.distribution.woodDamage", "damageSetup.distribution.stoneDamage", "damageSetup.distribution.metalDamage" };
    private static readonly Regex GravityFactorPath = new Regex(@"physicsSetup\.gravityFactor$", RegexOptions.CultureInvariant);
    private const string ReachPath = "ImpactConfiguration.configValues.0x6c2fad6d";
    private const string HitWaitPath = "ImpactConfiguration.configValues.0xe21b4b72";
    private const string VfxParametersPath = "VfxParametersTemplateComponent.parameters.data";
    // Each transform is {position, orientation, scale}; RenderTransform also has the two it interpolates between.
    private static readonly string[] TransformPaths = { "CurrentTransform.transform", "RenderTransform.transform", "RenderTransform.interpolationSource", "RenderTransform.interpolationTarget" };
    private static readonly string[] ScaleAxes = { "x", "y", "z" };

    // Fields of a cast's one spawn event, in its keen::actor::ActorSubSequenceResource.
    private const string SpawnEventPath = "events[SpawnEntityEvent#0]";
    private const string SpawnSpeedPath = SpawnEventPath + ".spawnVelocity.z";
    // Chain Lightning's cast places its script with a sphere of its own (keen::actor::SpawnImpact), and the sphere's physics shape is
    // looked up by the key next to it.
    private const string ChainImpactPath = "events[SpawnImpact#0].colliderData";
    private const string ChainSpherePath = ChainImpactPath + ".dataArray[0].shape.radius";
    private static readonly string[] ChainShapeKeyPaths = { ChainImpactPath + ".joltObjects[0].hash", ChainImpactPath + ".joltObjects[0].hash.value" };

    private const int MaxRefusalLines = 40;
    private const string WindowBindingId = "better-spells.window";
    private const string WindowDefaultKey = "F3";
    private const string WindowTitle = "Calibrate";
    // The id Grimoire finds this window by (Ui.FindWindow("better-spells", "settings")) to dock its own to it (1.2.1).
    private const string WindowPlacementId = "settings";
    // The window's first size before the overlay's scale: it fits the longest card (Totems) under the six rows of icons, with the hint
    // wrapped to the width. The player can resize and move the window, and Kiln keeps both for the next game start (WindowPlacement on
    // a Kiln without window docking).
    private const float ScreenWidth = 370f;
    private const float ScreenHeight = 760f;
    // The tables' ids. The overlay keeps a table's column widths by id, so a changed layout gets new ids and starts from fitted widths.
    // A row's height, before the overlay's scale: the spell's icon is a square of it, and so are the - and + buttons.
    private const float RowHeight = 26f;
    // A spell's icon button in its section's row, before the overlay's scale.
    private const float IconButtonSize = 36f;

    private ModConfig<SpellSettings>? _settings;
    private IDisposable? _settingsPage;
    // A Kiln window, not a screen (1.1.0): a screen always opens centred with a fixed size. The window takes the input while open
    // (Interactive), Escape closes it (claimed in DrawWindow), Kiln remembers its place and size (window.json gives the first ones), and
    // Grimoire's window docks to it (1.2.1, Kiln 0.2.0-dev.31.16).
    private UiWindow? _window;
    // Only on a Kiln without window docking (before 0.2.0-dev.31.16): follows the window and keeps its place in window.json.
    private WindowPlacement? _placement;
    // The Settings tab's options (render side only).
    private ModOptions? _options;
    // The size the screen's contents took, as last logged, to tune ScreenWidth and ScreenHeight.
    private string _loggedContentSize = "";
    // The left edge of the first line and the right edge of the widest item, in screen pixels, measured while drawing.
    private float _contentLeft;
    private float _contentRight;
    private KeyBinding? _windowKey;
    // The mouse wheel: a notch over a value steps it. The listener runs on the game's window thread, the window on the render side.
    private KeyListener? _wheelListener;
    private const uint WheelUpKey = 0x100;
    private const uint WheelDownKey = 0x101;
    // Shift and Ctrl, held while clicking - or + or turning the wheel, make one click or notch worth 10 or 100 steps.
    private const int ShiftSteps = 10;
    private const int CtrlSteps = 100;
    private static readonly uint[] ShiftKeys = { 0x10, 0xA0, 0xA1 };
    private static readonly uint[] CtrlKeys = { 0x11, 0xA2, 0xA3 };
    private volatile bool _shiftHeld;
    private volatile bool _ctrlHeld;
    // A hover older than this is from a window that is no longer drawn (closed), and the wheel goes to the game.
    private const long HoverFreshMilliseconds = 250;
    // The setting under the mouse as the window last drew it, and when; the notches waiting for the next frame and their setting.
    private volatile string? _hoveredKey;
    private long _hoveredAt;
    private string? _hoveredThisFrame;
    private volatile string? _wheelKey;
    private int _wheelNotches;
    // Each setting's description, by key: the comments of the settings file, shown as tooltips.
    private readonly Dictionary<string, string> _descriptions = new Dictionary<string, string>();
    private bool _subscribed;
    private bool _waitingForWorldLogged;
    // The settings' values at the last run of Apply (see AppliedValues).
    private string _appliedValues = "";
    // Values a click on the settings page asked for and the settings file doesn't hold yet (it is written on the world's thread).
    private readonly Dictionary<string, double> _pendingValues = new Dictionary<string, double>();
    private readonly object _pendingLock = new object();

    // What one run of Apply found and did, for the log.
    private List<GameDataEntry> _spellItems = new List<GameDataEntry>();
    // Values written by the current run (the others were already in place).
    private int _valuesWritten;
    // Set while a run for changed settings is waiting for the world's thread, with the keys that changed: changes made in a row
    // (a value stepped several times, a slider dragged) wait for one run.
    private readonly object _changesLock = new object();
    private readonly SortedSet<string> _pendingChanges = new SortedSet<string>(StringComparer.Ordinal);
    private bool _applyQueued;
    private List<GameDataEntry> _areaTemplates = new List<GameDataEntry>();
    // The item whose icon each row of the settings window shows, by row; 0 until a world has loaded. Found on the world's thread, drawn
    // on the game's render side, so a new array replaces the old one as a whole.
    private volatile uint[] _rowIconItems = new uint[SpellCatalog.WindowSpells.Count];
    // The spell whose card the settings window shows, by its place in SpellCatalog.WindowSpells; kept while the game runs.
    private volatile int _selectedSpell;
    // The Gems tab: its gem items (found with the spell items), each gem card's icon, the chosen gem, and whether the tab is shown.
    private List<GameDataEntry> _gemItems = new List<GameDataEntry>();
    // The gem items by the name SpellCatalog.GemSpells gives them (an item the list misses is looked up by that name).
    private Dictionary<string, GameDataEntry> _gemItemsByName = new Dictionary<string, GameDataEntry>(StringComparer.Ordinal);
    private bool _gemLookupLogged;
    private volatile uint[] _gemIconItems = new uint[SpellCatalog.GemWindowSpells.Count];
    // The Gems tab's cards to leave out: gems the world's item list does not have (Gem of Necromancy is not obtainable in game).
    private volatile bool[] _hiddenGems = new bool[SpellCatalog.GemWindowSpells.Count];
    private volatile int _selectedGem;
    // The Arrows tab: the arrow and bow items (found with the spell items), each card's icon and the chosen card.
    private List<GameDataEntry> _arrowItems = new List<GameDataEntry>();
    private List<GameDataEntry> _bowItems = new List<GameDataEntry>();
    private volatile uint[] _arrowIconItems = new uint[SpellCatalog.ArrowWindowSpells.Count];
    private volatile int _selectedArrow;
    // The window's tab: 0 Spells, 1 Gems, 2 Skills, 3 Settings, 4 Arrows (shown before Settings).
    private volatile int _tab;
    private const int SpellsTab = 0;
    private const int GemsTab = 1;
    private const int SkillsTab = 2;
    private const int SettingsTab = 3;
    private const int ArrowsTab = 4;
    // The Skills tab's chosen skill, and each skill stat's game value and scaleFactor (NaN for none) by setting key, found by Apply.
    private volatile int _selectedSkill;
    private volatile Dictionary<string, (double Value, double Scale)> _skillOriginals = new Dictionary<string, (double Value, double Scale)>();
    // The Skills tab's search text, each skill's game name and description (read on the client's main thread), the numbers of its
    // description at max level (found by Apply), its icon, and the language the texts are in.
    private string _skillSearch = "";
    private volatile Dictionary<string, (string Name, string Description)> _skillTexts = new Dictionary<string, (string Name, string Description)>();
    private volatile Dictionary<string, double[]> _skillTextValues = new Dictionary<string, double[]>();
    private volatile Dictionary<string, UiImage> _skillIcons = new Dictionary<string, UiImage>();
    private volatile string? _skillTextLanguage;
    private int _skillTextsQueued;
    private bool _skillIconsTried;
    // Each gem stat's game value and scaleFactor (NaN for none), by setting key, found by Apply for the window's results.
    private volatile Dictionary<string, (double Value, double Scale)> _gemOriginals = new Dictionary<string, (double Value, double Scale)>();
    private IDisposable? _heldPrograms;
    // Each script variable a skill stat sets (by program id, variable), with the value it gets; empty while every one is at the game's.
    private volatile Dictionary<(uint Program, string Variable), float> _skillScriptValues = new Dictionary<(uint Program, string Variable), float>();
    // Measured once per frame: a row's height on screen, a line of text's height, the room a control's value gets between its - and +
    // buttons, and the gap beside each button.
    private float _rowHeight;
    private float _textHeight;
    private float _valueWidth;
    private float _controlGap;
    // A checkbox's size as last drawn, to center the next ones in their cells; 0 until one was drawn.
    private float _checkboxWidth;
    private float _checkboxHeight;
    private Tally _tally = new Tally("");
    private int _valuesInPlace;
    private int _valuesRefused;
    private int _refusalLines;

    private sealed class Tally
    {
        public Tally(string name)
        {
            Name = name;
        }

        public string Name { get; }
        public int InPlace;
        public int Refused;
        public string? Example;
    }

    public override void OnLoad()
    {
        _settings = Config.Register<SpellSettings>(ConfigKind.Common, null);
        if (!Content.Available || !Content.GameDataAvailable)
        {
            Log.Warn($"loaded {Context.Info.Version}, but it can't change spells here: Kiln's content and game data services are not both available");
            return;
        }
        _settings.Changed += OnSettingsChanged;
        _subscribed = true;
        try
        {
            _heldPrograms = Abilities.HoldPrograms(SyncPrograms.Concat(SkillScriptPrograms).Distinct().ToArray());
        }
        catch (Exception error)
        {
            Log.Info($"Sync With Player is not available here: {error.Message}");
        }
        // Runs at every world load, after Kiln has put the game's data in place.
        Content.OnReady(_ =>
        {
            Apply("world loaded");
            QueueSkillTexts();
        });
        if (Ui.Available)
        {
            ReadDescriptions();
            _options = new ModOptions(Context.DataDirectory, Log);
            var placement = new WindowPlacement(Context.DataDirectory, Log, ScreenWidth, ScreenHeight);
            UiWindowOptions options = placement.Options(new UiWindowOptions { Interactive = true, StartOpen = false });
            try
            {
                // Kiln remembers where the player leaves it, and Grimoire's window may dock to it (1.2.1); window.json gives its first place.
                _window = DockableWindow(options);
                TryMakeStatsWindow();
            }
            catch (Exception error) when (error is MissingMethodException or TypeLoadException)
            {
                Log.Info($"this Kiln has no window docking (0.2.0-dev.31.16 or newer): the settings window opens where it was left, Grimoire's does not dock to it ({error.Message})");
                _window = Ui.Window(WindowTitle, DrawWindow, options);
                _placement = placement;
            }
            _windowKey = KeyBindings.Register(WindowBindingId, WindowDefaultKey, ToggleWindow, "Open Settings Window", Context.Info.Name);
            _wheelListener = KeyInput.Listen(OnKeyOrWheel);
            if (!_wheelListener.Ok || !_wheelListener.Mouse)
            {
                Log.Info($"the mouse wheel can't step values here: {_wheelListener.Reason ?? "this Kiln's overlay gives keys only"}");
            }
            _settingsPage = Ui.AddConfigPage(Context.Info.Id, DrawSettingsPage);
        }
        Log.Info($"loaded {Context.Info.Version}: {SpellCatalog.Settings.Count} settings{(_window == null ? ", without its settings window (Kiln's menu is not available)" : $", {_windowKey?.Key} opens the settings window")}");
    }

    public override void OnUnload()
    {
        if (_subscribed && _settings != null)
        {
            _settings.Changed -= OnSettingsChanged;
            _subscribed = false;
        }
        _heldPrograms?.Dispose();
        _heldPrograms = null;
        _settingsPage?.Dispose();
        _settingsPage = null;
        _windowKey?.Dispose();
        _windowKey = null;
        _wheelListener?.Dispose();
        _wheelListener = null;
        _statsWindow?.Dispose();
        _statsWindow = null;
        _window?.Dispose();
        _window = null;
    }

    // Settings ----------------------------------------------------------------------------------------------------

    // A setting changed in the Kiln menu or in the file. Kiln's game data and settings may only be changed on the world's own thread.
    private void OnSettingsChanged(ConfigChangedEvent change)
    {
        lock (_changesLock)
        {
            _pendingChanges.UnionWith(change.Changed);
            if (_applyQueued)
            {
                return;
            }
            _applyQueued = true;
        }
        Context.Scheduler.Post(() =>
        {
            string reason;
            lock (_changesLock)
            {
                reason = "settings changed (" + string.Join(", ", _pendingChanges) + ")";
                _pendingChanges.Clear();
                _applyQueued = false;
            }
            SnapSettingsToSteps();
            // Writing a snapped value back may raise this event again, with the values already applied.
            if (AppliedValues() != _appliedValues)
            {
                Apply(reason);
            }
        });
    }

    // Every setting as it is applied, as one text: what tells a real change from an event that changes nothing.
    private string AppliedValues()
    {
        var values = new System.Text.StringBuilder();
        foreach (SettingInfo setting in SpellCatalog.Settings)
        {
            values.Append(Value(setting.Key).ToString("R", CultureInfo.InvariantCulture)).Append(';');
        }
        return values.ToString();
    }

    // Puts every number on its step in the settings file, so Kiln's free sliders land on x3.5 and not x3.3712.
    private void SnapSettingsToSteps()
    {
        ModConfig<SpellSettings>? settings = _settings;
        if (settings == null)
        {
            return;
        }
        foreach (SettingInfo setting in SpellCatalog.Settings)
        {
            if (setting.IsToggle)
            {
                continue;
            }
            double stored = StoredValue(setting);
            double snapped = SpellRules.Snap(setting, stored);
            if (!SpellRules.Same(stored, snapped))
            {
                Store(setting, snapped);
            }
        }
    }

    // A setting as the settings file holds it; a toggle is 1 for on.
    private double StoredValue(SettingInfo setting)
    {
        try
        {
            object? value = _settings?.Get(setting.Key);
            return value switch
            {
                null => setting.Default,
                bool on => on ? 1 : 0,
                _ => Convert.ToDouble(value, CultureInfo.InvariantCulture),
            };
        }
        catch (Exception error) when (error is FormatException or InvalidCastException or KeyNotFoundException or ArgumentException)
        {
            return setting.Default;
        }
    }

    // The grey line beside the General cards' header (the user's wording).
    private const string GeneralDefaultsNote = "Modifiers with their vanilla values are ignored. At Least never raises a spell set below vanilla.";

    // A setting as it is applied: inside its range and on its step.
    private double Value(string key)
    {
        SettingInfo setting = SpellCatalog.Setting(key);
        double own = setting.IsToggle ? StoredValue(setting) : SpellRules.Snap(setting, StoredValue(setting));
        string? generalKey = SpellCatalog.GeneralKeyFor(setting);
        if (generalKey == null)
        {
            return own;
        }
        // A per-spell multiplier, with the General card's of its kind. A General modifier at its default (x1, the game's) is ignored in
        // both modes: under At Least it would otherwise lift every spell set below x1 back to x1.
        SettingInfo general = SpellCatalog.Setting(generalKey);
        double generalValue = SpellRules.Snap(general, StoredValue(general));
        if (SpellRules.Same(generalValue, general.Default))
        {
            return own;
        }
        bool atLeast = Toggle(SpellCatalog.AtLeastKeyFor(setting));
        bool lowerIsBetter = SpellCatalog.LowerIsBetter(setting.Group);
        // Under At Least, a spell the player set worse than the game's (below x1, or above x1 where lower is better) keeps its own value:
        // the floor only lifts spells left at x1 or set better.
        if (atLeast && !SpellRules.Same(own, setting.Default) && (lowerIsBetter ? own > setting.Default : own < setting.Default))
        {
            return own;
        }
        return SpellRules.Combine(own, generalValue, atLeast, lowerIsBetter);
    }

    private bool Toggle(string key)
    {
        return Value(key) != 0;
    }

    // Writes one setting to the settings file. World thread only.
    private bool Store(SettingInfo setting, double value)
    {
        ModConfig<SpellSettings>? settings = _settings;
        if (settings == null)
        {
            return false;
        }
        object boxed = setting.Kind switch
        {
            SettingKind.Toggle => value != 0,
            SettingKind.Count => (int)Math.Round(value),
            _ => value,
        };
        try
        {
            if (settings.TrySet(setting.Key, boxed, out string error))
            {
                return true;
            }
            Log.Warn($"could not save {setting.Label}: {error}");
        }
        catch (InvalidOperationException error)
        {
            Log.Warn($"could not save {setting.Label}: {error.Message}");
        }
        return false;
    }

    private void ReadDescriptions()
    {
        foreach (System.Reflection.PropertyInfo property in typeof(SpellSettings).GetProperties())
        {
            string? key = (Attribute.GetCustomAttribute(property, typeof(ConfigKeyAttribute)) as ConfigKeyAttribute)?.Key;
            string? description = (Attribute.GetCustomAttribute(property, typeof(CommentAttribute)) as CommentAttribute)?.Text;
            if (key != null && description != null)
            {
                _descriptions[key] = description;
            }
        }
    }

    // Kiln 0.2.0-dev.31.16's members are used only here: on an older Kiln the call fails (MissingMethodException) instead of the whole
    // OnLoad.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private UiWindow DockableWindow(UiWindowOptions options) =>
        Ui.Window(WindowTitle, DrawWindow, options with { PlacementId = WindowPlacementId, AcceptDock = true, RememberPlacement = true });

    private void ToggleWindow()
    {
        if (_window?.Open == true)
        {
            HideWindow();
        }
        else
        {
            OpenWindow();
        }
    }

    private void OpenWindow()
    {
        if (_window == null || _window.Open)
        {
            return;
        }
        _window.Show();
    }

    private void HideWindow()
    {
        _window?.Hide();
        HideStatsWindow();
    }

    // The mod's own part of its page in the Kiln menu, under Kiln's generated sliders: the way to the settings window.
    private void DrawSettingsPage(UiDraw ui)
    {
        if (ui.Button("Open Settings Window"))
        {
            OpenWindow();
        }
        ui.SameLine();
        ui.TextDisabled($"or press {_windowKey?.Key}: the spells by element, click one to see its settings. The sliders above are free and land on the nearest step.");
    }

    // The settings window: a row of spell icons per section; clicking one opens its card below, with a line per setting. The card's
    // area keeps the height of the longest card, so the window does not change size from one spell to the next. Everything in a line
    // is as tall as the line or centered in it.
    private void DrawWindow(UiDraw ui)
    {
        _placement?.Track(ui);
        // Escape closes it, as it closed the Kiln screen it was before 1.1.0.
        if (ui.KeyPressed(UiKey.Escape, claim: true))
        {
            HideWindow();
        }
        _rowHeight = RowHeight * ui.Scale;
        _textHeight = ui.MeasureText("X").Height;
        // Every value gets the room of the widest one, so the + buttons of a card line up.
        _valueWidth = Math.Max(Math.Max(ui.MeasureText("x00.00").Width, ui.MeasureText("00 units").Width), Math.Max(ui.MeasureText("-29.99%").Width, ui.MeasureText("0.333 s").Width));
        _controlGap = _textHeight * 0.35f;
        float iconSize = IconButtonSize * ui.Scale;
        float sectionWidth = 0f;
        float labelWidth = 0f;
        int longestCard = 0;
        // Both tabs are measured, so the window keeps its size from one tab to the other.
        foreach (WindowSection section in SpellCatalog.WindowSections.Concat(SpellCatalog.GemSections).Concat(SpellCatalog.SkillSections).Concat(SpellCatalog.ArrowSections))
        {
            sectionWidth = Math.Max(sectionWidth, ui.MeasureText(section.Name).Width);
            foreach (WindowSpell spell in section.Spells)
            {
                longestCard = Math.Max(longestCard, spell.Lines.Length);
                foreach (CardLine line in spell.Lines)
                {
                    labelWidth = Math.Max(labelWidth, ui.MeasureText(line.Label).Width);
                }
            }
        }
        sectionWidth += _textHeight;
        labelWidth += _textHeight;
        int tab = _tab;
        bool gemsTab = tab == GemsTab;
        bool skillsTab = tab == SkillsTab;
        bool arrowsTab = tab == ArrowsTab;
        IReadOnlyList<WindowSection> sections = gemsTab ? SpellCatalog.GemSections : skillsTab ? SpellCatalog.SkillSections : arrowsTab ? SpellCatalog.ArrowSections : SpellCatalog.WindowSections;
        IReadOnlyList<WindowSpell> spells = gemsTab ? SpellCatalog.GemWindowSpells : skillsTab ? SpellCatalog.SkillWindowSpells : arrowsTab ? SpellCatalog.ArrowWindowSpells : SpellCatalog.WindowSpells;
        uint[] rowIconItems = gemsTab ? _gemIconItems : skillsTab ? Array.Empty<uint>() : arrowsTab ? _arrowIconItems : _rowIconItems;
        bool[] hiddenRows = gemsTab ? _hiddenGems : Array.Empty<bool>();
        int selected = Math.Clamp(gemsTab ? _selectedGem : skillsTab ? _selectedSkill : arrowsTab ? _selectedArrow : _selectedSpell, 0, spells.Count - 1);
        if (selected < hiddenRows.Length && hiddenRows[selected])
        {
            selected = 0;
        }
        ApplyWheelNotches();
        _hoveredThisFrame = null;
        FollowSettingsWindow(tab == SpellsTab && spells[selected].IconItem != null, selected);

        // The tabs: spells, weapon gems with their own General card, and skill-tree skills.
        float tabWidth = (float)Math.Ceiling(new[] { "Spells", "Gems", "Skills", "Arrows", "Settings" }.Max(name => ui.MeasureText(name).Width) + 1.2f * _textHeight);
        if (ModeButton(ui, "Spells##tab", tab == SpellsTab, tabWidth))
        {
            _tab = SpellsTab;
        }
        _contentLeft = ui.LastItem.MinX;
        _contentRight = ui.LastItem.MaxX;
        ui.SameLine(0f, _controlGap);
        if (ModeButton(ui, "Gems##tab", gemsTab, tabWidth))
        {
            _tab = GemsTab;
        }
        ui.Tooltip("Weapon gems: damage, durations, chances and more. A gem takes a new value when its weapon is next equipped or switched to on the hotbar.");
        _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
        ui.SameLine(0f, _controlGap);
        if (ModeButton(ui, "Skills##tab", skillsTab, tabWidth))
        {
            _tab = SkillsTab;
        }
        ui.Tooltip("Skill-tree skills and attribute nodes. A change applies after returning to the main menu and loading the world again.");
        _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
        ui.SameLine(0f, _controlGap);
        if (ModeButton(ui, "Arrows##tab", arrowsTab, tabWidth))
        {
            _tab = ArrowsTab;
        }
        ui.Tooltip("Arrows and bows: damage, speed, lifetime, gravity and the arrows' effects. Applies to arrows shot afterwards.");
        _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
        ui.SameLine(0f, _controlGap);
        if (ModeButton(ui, "Settings##tab", tab == SettingsTab, tabWidth))
        {
            _tab = SettingsTab;
        }
        ui.Tooltip("Options of the mod itself.");
        _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
        if (tab == SettingsTab)
        {
            DrawSettingsTab(ui, labelWidth);
            _hoveredKey = _hoveredThisFrame;
            Interlocked.Exchange(ref _hoveredAt, Environment.TickCount64);
            return;
        }
        ui.TextWrapped(skillsTab
            ? "Pick a skill or a group, scroll over a value to change it, right-click it to reset it; hold Shift for 10 steps, Ctrl for 100. Return to the main menu and load the world again to apply a change."
            : arrowsTab
            ? "Click a kind of arrow to see its settings, scroll over a value to change it, right-click it to reset it; hold Shift for 10 steps, Ctrl for 100. Applies to arrows shot afterwards."
            : gemsTab
            ? "Click a gem to see its settings, scroll over a value to change it, right-click it to reset it; hold Shift for 10 steps, Ctrl for 100. Switch away from the weapon and back to apply a change."
            : "Click a spell to see its settings, scroll over a value to change it, right-click it to reset it; hold Shift for 10 steps, Ctrl for 100. A dot marks a spell with a changed value.");
        if (skillsTab)
        {
            DrawSkillsTab(ui, labelWidth);
            _hoveredKey = _hoveredThisFrame;
            Interlocked.Exchange(ref _hoveredAt, Environment.TickCount64);
            return;
        }
        int spellIndex = 0;
        foreach (WindowSection section in sections)
        {
            DrawRowText(ui, section.Name, sectionWidth, iconSize, false, ui.Palette.TextMuted);
            foreach (WindowSpell spell in section.Spells)
            {
                if (spellIndex < hiddenRows.Length && hiddenRows[spellIndex])
                {
                    spellIndex++;
                    continue;
                }
                ui.SameLine(0f, _controlGap);
                DrawSpellButton(ui, spell, spellIndex, spellIndex == selected, spellIndex < rowIconItems.Length ? rowIconItems[spellIndex] : 0, iconSize);
                spellIndex++;
            }
        }

        ui.Separator();
        WindowSpell shown = spells[selected];
        uint shownIcon = selected < rowIconItems.Length ? rowIconItems[selected] : 0;
        if (shownIcon != 0)
        {
            ui.ItemIconTrimmed(new ItemId(shownIcon), _rowHeight);
        }
        else
        {
            ui.Space(_rowHeight, _rowHeight);
        }
        ui.SameLine(0f, _controlGap);
        DrawRowText(ui, shown.Spell, ui.MeasureText(shown.Spell).Width, _rowHeight, false, null);
        if (shown.Spell == SpellCatalog.GeneralSpell || shown.Spell == SpellCatalog.GemGeneralSpell)
        {
            ui.SameLine(0f, 2f * _controlGap);
            DrawRowText(ui, GeneralDefaultsNote, ui.MeasureText(GeneralDefaultsNote).Width, _rowHeight, false, ui.Palette.TextMuted);
        }
        foreach (CardLine line in shown.Lines)
        {
            SettingInfo setting = SpellCatalog.Setting(line.Key);
            DrawRowText(ui, line.Label, labelWidth, _rowHeight, false, null);
            Describe(ui, setting);
            ui.SameLine(0f, _controlGap);
            DrawControl(ui, line.Key);
            _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
        }
        _hoveredKey = _hoveredThisFrame;
        Interlocked.Exchange(ref _hoveredAt, Environment.TickCount64);
        LogContentSize(ui, sectionWidth, iconSize, labelWidth);
    }

    // The Settings tab: the mod's own options, which change what the windows show and never a spell.
    private void DrawSettingsTab(UiDraw ui, float labelWidth)
    {
        ModOptions? options = _options;
        if (options == null)
        {
            return;
        }
        ui.Separator("Spell Stats");
        DrawRowText(ui, "Debug Mode", labelWidth, _rowHeight, false, null);
        ui.Tooltip(DebugModeTip);
        ui.SameLine(0f, _controlGap);
        if (_checkboxHeight > 0)
        {
            UiCursor cursor = ui.Cursor;
            ui.SetCursor(cursor.X, cursor.Y + (float)Math.Floor(Math.Max(0f, _rowHeight - _checkboxHeight) / 2f));
        }
        bool debug = options.Debug;
        if (ui.Checkbox("##debugMode", ref debug))
        {
            options.Debug = debug;
        }
        else if (ui.ItemClicked(UiMouseButton.Right))
        {
            options.Debug = false;
        }
        ui.Tooltip(DebugModeTip + " Default: Off (right-click to reset).");
        _contentRight = Math.Max(_contentRight, ui.LastItem.MaxX);
    }

    private const string DebugModeTip = "Spell Stats lists, under the numbers, Kiln's reason for each one it can't work out (a dash).";

    // The Skills tab: a search box, the list of groups and skills (full names, the icon of an active skill), and the chosen one's
    // card: its game description with the numbers it has now, then its settings.
    private void DrawSkillsTab(UiDraw ui, float labelWidth)
    {
        if (_skillTextLanguage != null && Content.TextLanguage is { } language && language != _skillTextLanguage)
        {
            _skillTextLanguage = null;
            QueueSkillTexts();
        }
        DrawRowText(ui, "Search", ui.MeasureText("Search").Width, _rowHeight, false, null);
        ui.SameLine(0f, _controlGap);
        ui.NextItemWidth(-1f);
        string search = _skillSearch;
        if (ui.InputText("##skillSearch", ref search, 64))
        {
            _skillSearch = search;
        }
        IReadOnlyList<WindowSpell> cards = SpellCatalog.SkillWindowSpells;
        int selected = Math.Clamp(_selectedSkill, 0, cards.Count - 1);
        float rowSize = (float)Math.Ceiling(_textHeight * 1.5f);
        float nameWidth = 0f;
        foreach (WindowSpell card in cards)
        {
            nameWidth = Math.Max(nameWidth, ui.MeasureText(SkillName(card.Spell)).Width);
        }
        float listWidth = (float)Math.Ceiling(rowSize + _controlGap + nameWidth + 2.5f * _textHeight);
        string filter = search.Trim();
        if (ui.BeginChild("##skillList", listWidth, 0f, UiChildFlags.Border, UiWindowFlags.None))
        {
            int index = 0;
            foreach (WindowSection section in SpellCatalog.SkillSections)
            {
                bool header = false;
                foreach (WindowSpell card in section.Spells)
                {
                    int cardIndex = index++;
                    string name = SkillName(card.Spell);
                    if (filter.Length > 0 && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 && card.Spell.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0
                        && SkillSearchText(card).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                    if (!header)
                    {
                        ui.TextDisabled(section.Name);
                        header = true;
                    }
                    if (_skillIcons.TryGetValue(card.Spell, out UiImage? icon))
                    {
                        ui.Image(icon, rowSize, rowSize);
                    }
                    else
                    {
                        ui.Space(rowSize, rowSize);
                    }
                    ui.SameLine(0f, _controlGap);
                    bool overridden = card.Lines.All(line => OverriddenBy(line.Key) != null);
                    bool clicked;
                    using (ui.PushColor(UiColorSlot.Text, overridden ? ui.Palette.TextMuted : ui.Palette.Text))
                    {
                        clicked = ui.Selectable(name + "##skill" + cardIndex.ToString(CultureInfo.InvariantCulture), cardIndex == selected, 0f, rowSize, UiSelectableFlags.None);
                    }
                    if (clicked)
                    {
                        _selectedSkill = cardIndex;
                        selected = cardIndex;
                    }
                    if (IsChanged(card))
                    {
                        UiItem row = ui.LastItem;
                        float dot = 7f * ui.Scale;
                        float top = row.MinY + (float)Math.Floor((row.MaxY - row.MinY - dot) / 2f);
                        ui.DrawRect(UiLayer.Window, row.MaxX - dot - _controlGap, top, row.MaxX - _controlGap, top + dot, ui.Palette.Accent, dot / 2f);
                    }
                }
            }
        }
        ui.EndChild();
        ui.SameLine(0f, _controlGap);
        if (ui.BeginChild("##skillCard", 0f, 0f, UiChildFlags.None, UiWindowFlags.None))
        {
            DrawSkillCard(ui, cards[selected], labelWidth);
        }
        ui.EndChild();
    }

    // What the search looks through besides a card's name: the description its card shows (the game's, with its numbers) and the
    // labels of its lines; for a group, its members' names.
    private string SkillSearchText(WindowSpell card)
    {
        var text = new System.Text.StringBuilder();
        foreach (CardLine line in card.Lines)
        {
            text.Append(line.Label).Append(' ');
        }
        SkillGroup? group = SpellCatalog.SkillGroups.FirstOrDefault(skillGroup => skillGroup.Name == card.Spell);
        if (group != null)
        {
            foreach (SkillStat stat in SpellCatalog.SkillStats.Where(stat => group.Members.Contains(stat.Key)))
            {
                text.Append(SkillName(stat.Skill)).Append(' ');
            }
            return text.ToString();
        }
        SkillInfo? info = SpellCatalog.SkillInfos.FirstOrDefault(skill => skill.Skill == card.Spell);
        if (info != null && _skillTexts.TryGetValue(info.Skill, out var texts))
        {
            text.Append(SkillDescription(info, texts.Description).Replace(NumberStart.ToString(), "", StringComparison.Ordinal).Replace(NumberEnd.ToString(), "", StringComparison.Ordinal));
        }
        return text.ToString();
    }

    // A card's name: the game's, in the player's language, once read.
    private string SkillName(string skill)
    {
        return _skillTexts.TryGetValue(skill, out var text) && text.Name.Length > 0 ? text.Name : skill;
    }

    // The group whose Override mode replaces a setting's value, or null.
    private SkillGroup? OverriddenBy(string key)
    {
        SkillGroup? group = SpellCatalog.GroupOf(key);
        return group != null && ShownValue(SpellCatalog.Setting(group.ModeKey)) != 0 ? group : null;
    }

    private void DrawSkillCard(UiDraw ui, WindowSpell card, float labelWidth)
    {
        float width = Math.Max(_textHeight * 8f, ui.WindowRect.Width - _textHeight);
        SkillInfo? info = SpellCatalog.SkillInfos.FirstOrDefault(skill => skill.Skill == card.Spell);
        float iconSide = (float)Math.Ceiling(_textHeight * 2.4f);
        if (_skillIcons.TryGetValue(card.Spell, out UiImage? icon))
        {
            ui.Image(icon, iconSide, iconSide);
            ui.SameLine(0f, _controlGap);
            DrawRowText(ui, SkillName(card.Spell), ui.MeasureText(SkillName(card.Spell)).Width, iconSide, false, null);
        }
        else
        {
            DrawRowText(ui, SkillName(card.Spell), ui.MeasureText(SkillName(card.Spell)).Width, _rowHeight, false, null);
        }
        SkillGroup? group = SpellCatalog.SkillGroups.FirstOrDefault(skillGroup => skillGroup.Name == card.Spell);
        if (group != null)
        {
            var members = SpellCatalog.SkillStats.Where(stat => group.Members.Contains(stat.Key)).Select(stat => SkillName(stat.Skill)).Distinct();
            WrapMuted(ui, "One value for " + string.Join(", ", members) + ". At Least: each takes the higher of its own value and this one. Override: each takes this one, and its own is greyed out.", width);
        }
        else if (info != null && _skillTexts.TryGetValue(info.Skill, out var text) && text.Description.Length > 0)
        {
            WrapDescription(ui, SkillDescription(info, text.Description), width);
            if (info.MaxLevel > 1)
            {
                ui.TextDisabled(string.Create(CultureInfo.InvariantCulture, $"At level {info.MaxLevel}, with your settings once the world is loaded again."));
            }
        }
        ui.Spacing();
        foreach (CardLine line in card.Lines)
        {
            SettingInfo setting = SpellCatalog.Setting(line.Key);
            SkillGroup? overriding = OverriddenBy(line.Key);
            DrawRowText(ui, line.Label, labelWidth, _rowHeight, false, overriding != null ? ui.Palette.TextMuted : null);
            Describe(ui, setting);
            ui.SameLine(0f, _controlGap);
            if (overriding == null)
            {
                DrawControl(ui, line.Key);
                continue;
            }
            // Override: the group's value, greyed, without its buttons.
            SettingInfo groupSetting = SpellCatalog.Setting(overriding.Key);
            ui.Space(_rowHeight, _rowHeight);
            ui.SameLine(0f, _controlGap);
            DrawRowText(ui, groupSetting.Format(ShownValue(groupSetting)), _valueWidth, _rowHeight, true, ui.Palette.TextMuted);
            ui.SameLine(0f, _controlGap);
            ui.Space(_rowHeight, _rowHeight);
            ui.SameLine(0f, _controlGap);
            string note = "Set By " + overriding.Name;
            DrawRowText(ui, note, ui.MeasureText(note).Width, _rowHeight, false, ui.Palette.TextMuted);
        }
    }

    // A description that wraps at the given width: greyed, its numbers bold and green. One text per word, side by side, so each
    // number can have its own font and colour.
    private void WrapDescription(UiDraw ui, string text, float width)
    {
        float space = ui.MeasureText(" ").Width;
        foreach (string paragraph in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            // The paragraph's words, each with whether it is (or holds) a number of the settings.
            var words = new List<(string Word, bool Number)>();
            bool inNumber = false;
            var word = new System.Text.StringBuilder();
            bool wordHasNumber = false;
            void Flush()
            {
                if (word.Length > 0)
                {
                    words.Add((word.ToString(), wordHasNumber));
                }
                word.Clear();
                wordHasNumber = inNumber;
            }
            foreach (char c in paragraph)
            {
                if (c == NumberStart || c == NumberEnd)
                {
                    // A number is its own run, so the words around it keep their look.
                    Flush();
                    inNumber = c == NumberStart;
                    wordHasNumber = inNumber;
                }
                else if (c == ' ')
                {
                    Flush();
                    words.Add((" ", false));
                }
                else
                {
                    word.Append(c);
                }
            }
            Flush();
            if (words.All(entry => entry.Word == " "))
            {
                ui.Spacing();
                continue;
            }
            float x = 0f;
            bool lineStarted = false;
            foreach ((string Word, bool Number) entry in words)
            {
                if (entry.Word == " ")
                {
                    if (lineStarted)
                    {
                        x += space;
                    }
                    continue;
                }
                float wordWidth;
                using (entry.Number ? ui.Font(UiFont.GameBold) : default)
                {
                    wordWidth = ui.MeasureText(entry.Word).Width;
                }
                if (lineStarted && x + wordWidth > width)
                {
                    lineStarted = false;
                    x = 0f;
                }
                if (lineStarted)
                {
                    // Right after the previous word: the space before it, if any, is already in x.
                    ui.SameLine(0f, 0f);
                    UiCursor cursor = ui.Cursor;
                    ui.SetCursor(_wrapLeft + x, cursor.Y);
                }
                else
                {
                    _wrapLeft = ui.Cursor.X;
                }
                using (entry.Number ? ui.Font(UiFont.GameBold) : default)
                {
                    ui.Text(entry.Number ? ui.Palette.Ok : ui.Palette.TextMuted, entry.Word);
                }
                x += wordWidth;
                lineStarted = true;
            }
        }
    }

    private float _wrapLeft;

    // Greyed text that wraps at the given width: the game's description under a skill's name.
    private static void WrapMuted(UiDraw ui, string text, float width)
    {
        foreach (string paragraph in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            string line = "";
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && ui.MeasureText(longer).Width > width)
                {
                    ui.Text(ui.Palette.TextMuted, line);
                    line = word;
                }
                else
                {
                    line = longer;
                }
            }
            if (line.Length > 0)
            {
                ui.Text(ui.Palette.TextMuted, line);
            }
            else
            {
                ui.Spacing();
            }
        }
    }

    // The room the screen's contents need, in pixels at scale 1, logged when it changes: the screen has a fixed size, and this is
    // what to give it. Width: the widest icon row or card line; height: where the last line ended.
    private void LogContentSize(UiDraw ui, float sectionWidth, float iconSize, float labelWidth)
    {
        // The window's room: its contents' widest item plus the same margin on the right as on the left; down to where the last
        // line ended, plus the top margin again.
        var window = ui.WindowRect;
        float scale = Math.Max(ui.Scale, 0.01f);
        float margin = Math.Max(0f, _contentLeft - window.X);
        UiCursor cursor = ui.Cursor;
        string size = string.Create(CultureInfo.InvariantCulture,
            $"{(_contentRight - window.X + margin) / scale:0} x {(cursor.Y + cursor.ScrollY + margin) / scale:0} needed, first size {ScreenWidth:0} x {ScreenHeight:0} (scale {ui.Scale:0.##})");
        if (size != _loggedContentSize)
        {
            _loggedContentSize = size;
            Log.Info("settings screen contents: " + size);
        }
    }

    // A notch of the mouse wheel over a value of the settings window steps it: up raises, down lowers. Runs on the game's window
    // thread before the game sees the notch, so it only counts the notch for the next frame, and keeps it from the game (the camera)
    // when it was used. Everything else goes on to the game.
    private bool OnKeyOrWheel(KeyPress press)
    {
        // Shift and Ctrl are followed for the clicks; the game gets them as always.
        if (Array.IndexOf(ShiftKeys, press.VirtualKey) >= 0)
        {
            _shiftHeld = press.Down;
            return false;
        }
        if (Array.IndexOf(CtrlKeys, press.VirtualKey) >= 0)
        {
            _ctrlHeld = press.Down;
            return false;
        }
        if (!press.Down || (press.VirtualKey != WheelUpKey && press.VirtualKey != WheelDownKey))
        {
            return false;
        }
        string? key = _hoveredKey;
        if (key == null || Environment.TickCount64 - Interlocked.Read(ref _hoveredAt) > HoverFreshMilliseconds)
        {
            return false;
        }
        if (_wheelKey != key)
        {
            // A notch over another value: the notches still waiting were for the previous one.
            Interlocked.Exchange(ref _wheelNotches, 0);
            _wheelKey = key;
        }
        int steps = StepsFor((press.Mods & KeyMods.Ctrl) != 0 || _ctrlHeld, (press.Mods & KeyMods.Shift) != 0 || _shiftHeld);
        Interlocked.Add(ref _wheelNotches, press.VirtualKey == WheelUpKey ? steps : -steps);
        return true;
    }

    // How many steps one click or notch is worth: Ctrl 100, Shift 10, else 1.
    private static int StepsFor(bool ctrl, bool shift)
    {
        return ctrl ? CtrlSteps : shift ? ShiftSteps : 1;
    }

    // The notches counted since the last frame, as steps of the setting they were for.
    private void ApplyWheelNotches()
    {
        int notches = Interlocked.Exchange(ref _wheelNotches, 0);
        string? key = _wheelKey;
        if (notches == 0 || key == null)
        {
            return;
        }
        SettingInfo setting = SpellCatalog.Setting(key);
        if (!setting.IsToggle)
        {
            Ask(setting, SpellRules.Stepped(setting, ShownValue(setting), notches));
        }
    }

    // A spell's icon as a button: clicking it shows its card. The chosen spell is framed, and a dot marks a spell with a value changed
    // from its default. Before a world has loaded there is no icon to show, so the button shows the spell's initials.
    private void DrawSpellButton(UiDraw ui, WindowSpell spell, int spellIndex, bool selected, uint iconItem, float size)
    {
        string id = "##spell" + spellIndex.ToString(CultureInfo.InvariantCulture);
        UiImage? icon = iconItem != 0 ? Ui.ItemImage(new ItemId(iconItem)) : null;
        string text = spell.Spell == SpellCatalog.GeneralSpell || spell.Spell == SpellCatalog.GemGeneralSpell || spell.Spell == SpellCatalog.ArrowGeneralSpell ? SpellCatalog.GeneralButtonText : Initials(spell.Spell);
        bool clicked = icon != null ? ui.ImageButtonTrimmed(id, icon, size, size) : ui.Button(text + id, size, size);
        if (clicked)
        {
            if (_tab == GemsTab)
            {
                _selectedGem = spellIndex;
            }
            else if (_tab == SkillsTab)
            {
                _selectedSkill = spellIndex;
            }
            else if (_tab == ArrowsTab)
            {
                _selectedArrow = spellIndex;
            }
            else
            {
                _selectedSpell = spellIndex;
            }
        }
        ui.Tooltip(spell.Spell);
        UiItem button = ui.LastItem;
        _contentRight = Math.Max(_contentRight, button.MaxX);
        float edge = 2f * ui.Scale;
        if (selected)
        {
            ui.DrawRect(UiLayer.Window, button.MinX - edge, button.MinY - edge, button.MaxX + edge, button.MaxY + edge, ui.Palette.Accent, 3f * ui.Scale, 1.5f * ui.Scale);
        }
        if (IsChanged(spell))
        {
            float dot = 8f * ui.Scale;
            // On the window's own layer: the plain DrawRect draws over everything, tooltips included.
            ui.DrawRect(UiLayer.Window, button.MaxX - dot + edge, button.MinY - edge, button.MaxX + edge, button.MinY - edge + dot, ui.Palette.Accent, dot / 2f);
        }
    }

    private bool IsChanged(WindowSpell spell)
    {
        foreach (CardLine line in spell.Lines)
        {
            SettingInfo setting = SpellCatalog.Setting(line.Key);
            if (!SpellRules.Same(ShownValue(setting), setting.Default))
            {
                return true;
            }
        }
        return false;
    }

    private static string Initials(string name)
    {
        var initials = new System.Text.StringBuilder();
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1)
        {
            // One word: its first two letters, so "Mason" and "Mage Apprentice" differ.
            return words[0].Length > 1 ? char.ToUpperInvariant(words[0][0]) + words[0].Substring(1, 1) : words[0].ToUpperInvariant();
        }
        foreach (string word in words)
        {
            initials.Append(char.ToUpperInvariant(word[0]));
        }
        return initials.ToString();
    }

    // A text in the middle of a line's height: a slot as tall as the line takes its place, and the text is drawn into it. A text
    // widget would sit at the top of the line, or lower by an amount that depends on what was drawn before it.
    private void DrawRowText(UiDraw ui, string text, float slotWidth, float slotHeight, bool centered, Color? color)
    {
        ui.Space(slotWidth, slotHeight);
        UiItem slot = ui.LastItem;
        float left = centered ? slot.MinX + (float)Math.Floor(Math.Max(0f, slotWidth - ui.MeasureText(text).Width) / 2f) : slot.MinX;
        float top = slot.MinY + (float)Math.Floor((slotHeight - _textHeight) / 2f);
        // On the window's own layer, so other windows and tooltips cover it; the plain DrawText draws over everything.
        ui.DrawText(UiLayer.Window, left, top, text, color ?? ui.Palette.Text);
    }

    // One setting on the current line: a step down, the value, a step up. A toggle is a checkbox in the middle of that room.
    private void DrawControl(UiDraw ui, string key)
    {
        SettingInfo setting = SpellCatalog.Setting(key);
        double shown = ShownValue(setting);
        if (key == SpellCatalog.GeneralAtLeastKey || key == SpellCatalog.GemGeneralAtLeastKey)
        {
            DrawModeSwitch(ui, setting, shown != 0);
            return;
        }
        if (SpellCatalog.SkillGroups.Any(group => group.ModeKey == key))
        {
            DrawModeSwitch(ui, setting, shown != 0, "At Least", "Override");
            return;
        }
        // The same labels repeat on every card, so each setting's widgets get the setting's key as their id.
        using (ui.Id(key))
        {
            if (setting.IsToggle)
            {
                // A checkbox has its own size, known once one was drawn: from then on it is moved to the middle of the room a
                // "- value +" control takes, across and down.
                if (_checkboxHeight > 0)
                {
                    UiCursor cursor = ui.Cursor;
                    float controlWidth = 2f * _rowHeight + 2f * _controlGap + _valueWidth;
                    ui.SetCursor(cursor.X + (float)Math.Floor(Math.Max(0f, controlWidth - _checkboxWidth) / 2f),
                        cursor.Y + (float)Math.Floor(Math.Max(0f, _rowHeight - _checkboxHeight) / 2f));
                }
                bool on = shown != 0;
                if (ui.Checkbox("##toggle", ref on))
                {
                    Ask(setting, on ? 1 : 0);
                }
                else if (ui.ItemClicked(UiMouseButton.Right))
                {
                    Ask(setting, setting.Default);
                }
                UiItem checkbox = ui.LastItem;
                _checkboxWidth = checkbox.Width;
                _checkboxHeight = checkbox.Height;
                Describe(ui, setting);
                return;
            }
            // Square buttons of the line's height: the overlay centers a button's label in a button of a given size.
            int steps = StepsFor(_ctrlHeld, _shiftHeld);
            if (ui.Button("-", _rowHeight, _rowHeight))
            {
                Ask(setting, SpellRules.Stepped(setting, shown, -steps));
            }
            // A right click on -, the value or + puts the setting back to its default.
            bool reset = ui.ItemClicked(UiMouseButton.Right);
            bool hovered = ui.LastItem.Hovered;
            ui.SameLine(0f, _controlGap);
            DrawRowText(ui, setting.Format(shown), _valueWidth, _rowHeight, true, SpellRules.Same(shown, setting.Default) ? null : ui.Palette.Accent);
            hovered |= ui.LastItem.Hovered;
            reset |= ui.ItemClicked(UiMouseButton.Right);
            Describe(ui, setting);
            ui.SameLine(0f, _controlGap);
            if (ui.Button("+", _rowHeight, _rowHeight))
            {
                Ask(setting, SpellRules.Stepped(setting, shown, steps));
            }
            hovered |= ui.LastItem.Hovered;
            reset |= ui.ItemClicked(UiMouseButton.Right);
            if (hovered)
            {
                _hoveredThisFrame = key;
            }
            if (reset)
            {
                Ask(setting, setting.Default);
            }
            // What a gem multiplier or chance gives, right after +.
            string? result = GemResult(key, shown) ?? SkillResult(key, shown);
            if (result != null)
            {
                ui.SameLine(0f, _controlGap);
                DrawRowText(ui, result, ui.MeasureText(result).Width, _rowHeight, false, ui.Palette.TextMuted);
            }
        }
    }

    // Each gem stat by the keys of its multipliers and chance, for the results the window shows.
    private static readonly Dictionary<string, GemStat> GemStatsByKey = SpellCatalog.GemStats
        .SelectMany(stat => stat.Kind == GemStatKind.BaseAndLevel ? new[] { (stat.Key, stat), (stat.PerLevelKey, stat) } : new[] { (stat.Key, stat) })
        .ToDictionary(pair => pair.Item1, pair => pair.stat, StringComparer.Ordinal);

    // What a gem multiplier or chance gives, as the gem's tooltip would show it: "= 6 s", "= +0.5 s" per level, "= 35%". None for a
    // multiplier of a value that grows with the gem's level (it differs at every level), or before a world has loaded.
    private string? GemResult(string key, double shown)
    {
        if (!GemStatsByKey.TryGetValue(key, out GemStat? stat) || !stat.ShowsResult || !_gemOriginals.TryGetValue(stat.Key, out var game))
        {
            return null;
        }
        bool scaled = !double.IsNaN(game.Scale);
        if (key == stat.PerLevelKey)
        {
            return scaled ? "= +" + GemText(stat.Unit, SpellRules.Multiplied(game.Scale, shown)) + " Per Level" : null;
        }
        if (stat.Kind == GemStatKind.Multiply && scaled)
        {
            return null;
        }
        return "= " + GemText(stat.Unit, GemValue(stat, SpellCatalog.Setting(stat.Key), game.Value, shown));
    }

    private static string GemText(GemUnit unit, double value)
    {
        return unit switch
        {
            GemUnit.Seconds => string.Create(CultureInfo.InvariantCulture, $"{value:0.##} s"),
            GemUnit.Milliseconds => string.Create(CultureInfo.InvariantCulture, $"{value / 1000.0:0.##} s"),
            GemUnit.Share => string.Create(CultureInfo.InvariantCulture, $"{value * 100.0:0.#}%"),
            GemUnit.Whole => string.Create(CultureInfo.InvariantCulture, $"{value:0}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{value:0.##}"),
        };
    }

    // The General card's mode as two buttons side by side, the chosen one in the accent color: Kiln has no segmented control.
    private void DrawModeSwitch(UiDraw ui, SettingInfo setting, bool atLeast, string offLabel = "Multiply", string onLabel = "At Least")
    {
        // As wide as the longer label plus the button's own margin, so neither is cut.
        float width = (float)Math.Ceiling(Math.Max(ui.MeasureText(offLabel).Width, ui.MeasureText(onLabel).Width) + 1.2f * _textHeight);
        using (ui.Id(setting.Key))
        {
            if (ModeButton(ui, offLabel, !atLeast, width))
            {
                Ask(setting, 0);
            }
            else if (ui.ItemClicked(UiMouseButton.Right))
            {
                Ask(setting, setting.Default);
            }
            Describe(ui, setting);
            ui.SameLine(0f, _controlGap);
            if (ModeButton(ui, onLabel, atLeast, width))
            {
                Ask(setting, 1);
            }
            else if (ui.ItemClicked(UiMouseButton.Right))
            {
                Ask(setting, setting.Default);
            }
            Describe(ui, setting);
        }
    }

    private bool ModeButton(UiDraw ui, string label, bool chosen, float width)
    {
        if (!chosen)
        {
            return ui.Button(label, width, _rowHeight);
        }
        using (ui.PushColor(UiColorSlot.Button, ui.Palette.Accent))
        {
            return ui.Button(label, width, _rowHeight);
        }
    }

    // The setting's description and default, while the widget drawn last is hovered.
    private void Describe(UiDraw ui, SettingInfo setting)
    {
        string description = _descriptions.TryGetValue(setting.Key, out string? text) ? text : setting.Label;
        ui.Tooltip($"{description} Default: {setting.Format(setting.Default)} (right-click to reset).");
    }

    // What a row shows: the value a click asked for until the settings file holds it, then the file's.
    private double ShownValue(SettingInfo setting)
    {
        double stored = setting.IsToggle ? StoredValue(setting) : SpellRules.Snap(setting, StoredValue(setting));
        lock (_pendingLock)
        {
            if (_pendingValues.TryGetValue(setting.Key, out double pending))
            {
                if (!SpellRules.Same(pending, stored))
                {
                    return pending;
                }
                _pendingValues.Remove(setting.Key);
            }
        }
        return stored;
    }

    // A click on the settings page. The page is drawn on the game's render side, the settings file is written on the world's thread.
    private void Ask(SettingInfo setting, double value)
    {
        lock (_pendingLock)
        {
            _pendingValues[setting.Key] = value;
        }
        Context.Scheduler.Post(() =>
        {
            bool stored = Store(setting, value);
            if (!stored)
            {
                lock (_pendingLock)
                {
                    _pendingValues.Remove(setting.Key);
                }
            }
        });
    }

    // Applying ----------------------------------------------------------------------------------------------------

    private void Apply(string reason)
    {
        if (_settings == null)
        {
            return;
        }
        if (!Content.Ready)
        {
            if (!_waitingForWorldLogged)
            {
                _waitingForWorldLogged = true;
                Log.Info($"{reason}: no world is loaded, the settings apply when one is");
            }
            return;
        }
        _waitingForWorldLogged = false;
        _appliedValues = AppliedValues();
        try
        {
            ApplyAll(reason);
        }
        catch (Exception error)
        {
            Log.Error($"{reason}: stopped by {error.GetType().Name}: {error.Message}");
        }
    }

    private void ApplyAll(string reason)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _valuesInPlace = 0;
        _valuesWritten = 0;
        _valuesRefused = 0;
        _refusalLines = 0;
        FindSpellData();
        FindRowIcons();
        Log.Info($"{reason}: {_spellItems.Count} spell items and {_areaTemplates.Count} area and ball templates found");

        ApplySummons();
        ApplyDurations();
        ApplyDamage();
        ApplyRadii();
        ApplyBallLightning();
        ApplyTickRates();
        ApplyLockOn();
        ApplyChainRadius();
        ApplySummonCaps();
        ApplyCost();
        ApplyCastTime();
        ApplyItemSpells();
        ApplyKeepOlderWisps();
        ApplyPerception();
        ApplyHealth();
        ApplyGems();
        ApplyGemStats();
        ApplySkillStats();
        ApplyArrows();
        Log.Info($"{_valuesInPlace} values in place ({_valuesWritten} written), {_valuesRefused} refused, in {watch.ElapsedMilliseconds} ms");
    }

    // The spell items, and the templates found by name (areas and balls). Looked up at every run: a world load gives new entries.
    private void FindSpellData()
    {
        _spellItems = new List<GameDataEntry>();
        _gemItems = new List<GameDataEntry>();
        _arrowItems = new List<GameDataEntry>();
        _bowItems = new List<GameDataEntry>();
        foreach (GameDataEntry item in Content.ItemData)
        {
            if (SpellCatalog.AnyArrowItem.IsMatch(item.Name))
            {
                _arrowItems.Add(item);
            }
            else if (SpellCatalog.BowItem.IsMatch(item.Name))
            {
                _bowItems.Add(item);
            }
            else if (SpellCatalog.AnySpellItem.IsMatch(item.Name) || SpellCatalog.ItemSpells.Any(spell => spell.Items.IsMatch(item.Name)))
            {
                _spellItems.Add(item);
            }
            else if (SpellCatalog.GemSpells.Any(gem => gem.ItemName == item.Name))
            {
                _gemItems.Add(item);
            }
        }
        FindGemItems();
        var templatePatterns = new List<Regex> { SpellCatalog.BallTemplate, SpellCatalog.ArrowExplosionTemplate, SpellCatalog.ArrowShroudZoneTemplate };
        templatePatterns.AddRange(SpellCatalog.TickRateSpells.Select(spell => spell.TemplateName));
        foreach (RadiusSpell spell in SpellCatalog.RadiusSpells)
        {
            foreach (AreaTemplates templates in spell.Templates)
            {
                templatePatterns.Add(templates.TemplateName);
            }
        }
        _areaTemplates = new List<GameDataEntry>();
        foreach (GameDataEntry template in Content.Templates)
        {
            string name = template.Name;
            // Every pattern's names start with one of these four words; the game has over 12,000 templates.
            if (!name.StartsWith("Explosion_", StringComparison.Ordinal) && !name.StartsWith("Zone_", StringComparison.Ordinal) && !name.StartsWith("Projectile_", StringComparison.Ordinal)
                && !name.StartsWith("Attack_", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (Regex pattern in templatePatterns)
            {
                if (pattern.IsMatch(name))
                {
                    _areaTemplates.Add(template);
                    break;
                }
            }
        }
    }

    // The icon of each spell of the settings window: the first of the spell's items by name, so the lowest tier.
    private void FindRowIcons()
    {
        _rowIconItems = IconItems(SpellCatalog.WindowSpells, _spellItems);
        _rowVariants = RowVariants();
        _gemIconItems = GemIconItems();
        _hiddenGems = HiddenGems();
        _arrowIconItems = IconItems(SpellCatalog.ArrowWindowSpells, _arrowItems);
    }

    // The gem items by their catalog names. Gem of Necromancy (T5_Gem_GemOfNecromancy) was missing from the item list in game
    // (1.2.0, build 26430625) although the game has it: a gem the list misses is looked up by its name.
    private void FindGemItems()
    {
        var byName = new Dictionary<string, GameDataEntry>(StringComparer.Ordinal);
        foreach (GemSpell gem in SpellCatalog.GemSpells)
        {
            GameDataEntry? item = _gemItems.FirstOrDefault(entry => entry.Name == gem.ItemName);
            if (item == null)
            {
                item = Content.ItemData.Get(gem.ItemName);
                if (!_gemLookupLogged)
                {
                    Log.Info(item == null
                        ? $"{gem.ItemName} is in neither the item list nor found by name"
                        : string.Create(CultureInfo.InvariantCulture, $"{gem.ItemName} is not in the item list, found by name as {item.Name} (0x{item.Id:x8})"));
                }
            }
            if (item != null)
            {
                byName[gem.ItemName] = item;
            }
        }
        _gemLookupLogged = true;
        _gemItemsByName = byName;
    }

    // The gem cards whose gem is missing from the world's item list (found by name at most): the game does not hand them out.
    private bool[] HiddenGems()
    {
        var hidden = new bool[SpellCatalog.GemWindowSpells.Count];
        for (int rowIndex = 0; rowIndex < hidden.Length; rowIndex++)
        {
            GemSpell? gem = SpellCatalog.GemSpells.FirstOrDefault(spell => spell.DisplayName == SpellCatalog.GemWindowSpells[rowIndex].Spell);
            hidden[rowIndex] = gem != null && !_gemItems.Any(entry => entry.Name == gem.ItemName);
        }
        return hidden;
    }

    // Each gem card's icon: its gem item's (the General card has none).
    private uint[] GemIconItems()
    {
        var icons = new uint[SpellCatalog.GemWindowSpells.Count];
        for (int rowIndex = 0; rowIndex < icons.Length; rowIndex++)
        {
            GemSpell? gem = SpellCatalog.GemSpells.FirstOrDefault(spell => spell.DisplayName == SpellCatalog.GemWindowSpells[rowIndex].Spell);
            if (gem != null && _gemItemsByName.TryGetValue(gem.ItemName, out GameDataEntry? item))
            {
                icons[rowIndex] = item.Id;
            }
        }
        return icons;
    }

    private static uint[] IconItems(IReadOnlyList<WindowSpell> spells, List<GameDataEntry> items)
    {
        var rowIconItems = new uint[spells.Count];
        for (int rowIndex = 0; rowIndex < rowIconItems.Length; rowIndex++)
        {
            GameDataEntry? first = null;
            Regex? iconItem = spells[rowIndex].IconItem;
            if (iconItem == null)
            {
                continue;
            }
            foreach (GameDataEntry item in items)
            {
                if (iconItem.IsMatch(item.Name) && (first == null || string.CompareOrdinal(item.Name, first.Name) < 0))
                {
                    first = item;
                }
            }
            rowIconItems[rowIndex] = first?.Id ?? 0;
        }
        return rowIconItems;
    }

    private List<GameDataEntry> Items(Regex? itemName)
    {
        if (itemName == null)
        {
            return new List<GameDataEntry>();
        }
        return _spellItems.FindAll(item => itemName.IsMatch(item.Name));
    }

    private List<GameDataEntry> Templates(Regex templateName)
    {
        return _areaTemplates.FindAll(template => templateName.IsMatch(template.Name));
    }

    // Skeletons and Totems Per Cast, Totem Spread, and Shroud Meteor's Meteors Per Drop and Spread: the counts and the spread of each
    // summon cast's spawn event. Skeletons walk off by themselves, so they get a fixed spread that only keeps them from landing on one spot.
    private void ApplySummons()
    {
        foreach (SummonCast cast in SpellCatalog.SummonCasts)
        {
            SettingInfo setting = SpellCatalog.Setting(cast.CountKey);
            double count = Value(cast.CountKey);
            // Totems stand where they land, so they get Totem Spread; skeletons and skull vessels move off by themselves: 1 unit. A cast
            // with its own spread setting (Shroud Meteor) takes it whatever the count, and the game's own spread at its default.
            SettingInfo spreadSetting = SpellCatalog.Setting(cast.SpreadKey ?? SpellCatalog.SummonSpreadKey);
            double spread = cast.SpreadKey != null ? Value(cast.SpreadKey)
                : cast.CountKey == SpellCatalog.TotemsPerCastKey ? Value(SpellCatalog.SummonSpreadKey) : SpellRules.SkeletonSpreadUnits;
            bool ownSpread = cast.SpreadKey != null;
            Begin($"{cast.SequenceName}: {setting.Format(count)} per {(ownSpread ? "drop" : "cast")}, spread {spreadSetting.Format(spread)}");
            GameDataEntry? sequence = Content.Sequences.Get(cast.SequenceName);
            if (sequence == null)
            {
                Note("its cast is not in this world's data");
            }
            else
            {
                // At one per cast the game's own counts and spread come back. The maximum goes first, so the minimum is never above it.
                for (int eventIndex = 0; eventIndex < cast.Events; eventIndex++)
                {
                    string spawnEvent = string.Create(CultureInfo.InvariantCulture, $"events[{cast.EventType}#{eventIndex}]");
                    PutNumber(sequence, spawnEvent + ".maxSpawnCount", game => count > 1 ? count : game, whole: true);
                    PutNumber(sequence, spawnEvent + ".minSpawnCount", game => count > 1 ? count : game, whole: true);
                    PutNumber(sequence, spawnEvent + ".randomSpawnRadius.maxRadius",
                        game => ownSpread ? (spread == spreadSetting.Default ? game : spread) : count > 1 ? spread : game);
                }
            }
            End();
        }
    }

    // Duration: the tooltip's duration line, the lifetime of what the spell places, a zone's debuff where it is the spell's duration, and
    // the totems' combat flags.
    private void ApplyDurations()
    {
        bool invulnerable = Toggle(SpellCatalog.InvulnerableTotemsKey);
        bool ignored = ApplyTotemRelations();
        foreach (DurationSpell spell in SpellCatalog.DurationSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(spell.SettingKey);
            double multiplier = Value(spell.SettingKey);
            List<GameDataEntry> items = Items(spell.ItemName);
            Begin($"{setting.Label} {setting.Format(multiplier)}{(spell.IsTotem ? ", invulnerable totems " + (invulnerable ? "on" : "off") + ", enemies ignore totems " + (ignored ? "on" : "off") : "")}: {items.Count} items");
            var seenTemplates = new HashSet<Guid>();
            foreach (GameDataEntry item in items)
            {
                double tooltipSeconds = PutTooltip(item, DurationTooltipLocaId, multiplier) / 1000.0;
                GameDataEntry? template = PlacedTemplate(item);
                if (template == null || !seenTemplates.Add(template.Guid))
                {
                    continue;
                }
                PutTime(template, LifetimePath, game => SpellRules.LifetimeSeconds(game, tooltipSeconds, multiplier));
                if (spell.ScalesDebuffDuration && Has(template, DebuffDurationPath))
                {
                    PutNumber(template, DebuffDurationPath, game => SpellRules.Multiplied(game, multiplier));
                }
                if (spell.IsTotem)
                {
                    PutFlag(template, ImmunePath, invulnerable, true);
                    PutFlag(template, HandleHitsPath, invulnerable, false);
                    PutName(template, FactionPath, ignored, TotemFaction.ToString());
                }
            }
            End($"{seenTemplates.Count} placed templates");
        }
    }

    // Enemies Ignore Totems, the world's side of it: every enemy faction neutral toward the totems' faction, through Kiln's creature AI
    // service, which answers the game's "would a fight b" check that enemies ask about each target candidate. One way only: the totems'
    // side stays the game's. Kiln drops the table when a world stops, so this runs at every world load. Returns whether totems are
    // ignored, so their faction is only changed when the relations are in place.
    private bool ApplyTotemRelations()
    {
        bool wanted = Toggle(SpellCatalog.EnemiesIgnoreTotemsKey);
        if (!Factions.Available)
        {
            if (wanted)
            {
                Note("Enemies Ignore Totems is on, but Kiln's creature AI service is not available here: totems stay targets");
            }
            return false;
        }
        try
        {
            foreach (Faction enemy in EnemyFactions)
            {
                Factions.Relate(enemy, TotemFaction, wanted ? Relation.Neutral : Relation.Game, mutual: false);
            }
            return wanted;
        }
        catch (Exception error) when (IsRefusal(error) || error is NotSupportedException)
        {
            Note($"Enemies Ignore Totems: Kiln refused the factions' relations ({error.Message}): totems stay targets");
            return false;
        }
    }

    // Damage: the spell item's damage modifier, which the game multiplies into the spell's share of a cast's damage.
    private void ApplyDamage()
    {
        foreach (DamageSpell spell in SpellCatalog.DamageSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(spell.SettingKey);
            double multiplier = Value(spell.SettingKey);
            List<GameDataEntry> items = Items(spell.ItemName);
            Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
            foreach (GameDataEntry item in items)
            {
                PutNumber(item, DamageModifierPath, game => SpellRules.Multiplied(game, multiplier));
            }
            End();
        }
    }

    // Arrows (1.6.1). A hit's damage is (power of the bow + power of the arrow) x their damage kinds, a power being the item's level
    // times its damage factor (dmgMod), so Arrow Damage and the kind's Damage multiply the arrow's factor and leave the bow's share alone.
    // Speed is the bow's launch speed; Lifetime and Gravity are the arrows' projectile templates' (LifeTime, the colliders' gravity
    // factor). The effects are the templates the arrows spawn: poison's debuff time on the poison projectiles, the explosions, the
    // shroud zones and the flare's light.
    private void ApplyArrows()
    {
        double allDamage = Value(SpellCatalog.ArrowDamageKey);
        double poison = Value(SpellCatalog.PoisonArrowPoisonKey);
        Begin($"Arrow Damage {Shown(SpellCatalog.ArrowDamageKey)}, Poison Damage {Shown(SpellCatalog.PoisonArrowPoisonKey)}: {_arrowItems.Count} arrows");
        int ofNoKind = 0;
        foreach (GameDataEntry item in _arrowItems)
        {
            ArrowFamily? family = SpellCatalog.ArrowFamilyOf(item.Name);
            if (family == null)
            {
                ofNoKind++;
            }
            double multiplier = allDamage * (family != null && family.HasDamage ? Value(family.DamageKey) : 1);
            if (Has(item, DamageModifierPath))
            {
                PutNumber(item, DamageModifierPath, game => SpellRules.Multiplied(game, multiplier));
            }
            if (family?.Name == "Poison Arrows" && Has(item, PoisonSharePath))
            {
                PutNumber(item, PoisonSharePath, game => SpellRules.Multiplied(game, poison));
            }
        }
        End(ofNoKind == 0 ? null : $"{ofNoKind} of no kind (All Arrows only)");

        double speed = Value(SpellCatalog.ArrowSpeedKey);
        Begin($"Arrow Speed {Shown(SpellCatalog.ArrowSpeedKey)}: {_bowItems.Count} bows");
        foreach (GameDataEntry launcher in _bowItems.Concat(_arrowItems))
        {
            // Arrows hold 0 (their bow's speed applies); one that has its own speed takes the multiplier too.
            if (Has(launcher, LaunchSpeedPath) && Original(launcher, LaunchSpeedPath) > 0)
            {
                PutNumber(launcher, LaunchSpeedPath, game => SpellRules.Multiplied(game, speed));
            }
        }
        End();

        var projectiles = new List<GameDataEntry>();
        var poisonProjectiles = new List<GameDataEntry>();
        var seen = new HashSet<Guid>();
        foreach (GameDataEntry item in _arrowItems)
        {
            GameDataEntry? projectile = PlacedTemplate(item);
            if (projectile == null || !seen.Add(projectile.Guid))
            {
                continue;
            }
            projectiles.Add(projectile);
            if (SpellCatalog.ArrowFamilyOf(item.Name)?.Name == "Poison Arrows")
            {
                poisonProjectiles.Add(projectile);
            }
        }
        double lifetime = Value(SpellCatalog.ArrowLifetimeKey);
        double gravity = Value(SpellCatalog.ArrowGravityKey);
        Begin($"Arrow Lifetime {Shown(SpellCatalog.ArrowLifetimeKey)}, Gravity {Shown(SpellCatalog.ArrowGravityKey)}: {projectiles.Count} arrow projectiles");
        int gravityFactors = 0;
        foreach (GameDataEntry projectile in projectiles)
        {
            if (Has(projectile, LifetimePath))
            {
                PutTime(projectile, LifetimePath, game => SpellRules.Multiplied(game, lifetime));
            }
            foreach (string path in GravityFactorPaths(projectile))
            {
                gravityFactors++;
                PutNumber(projectile, path, game => game * gravity);
            }
        }
        End($"{gravityFactors} gravity factors");

        double poisonDuration = Value(SpellCatalog.PoisonArrowDurationKey);
        Begin($"Poison Arrows Poison Duration {Shown(SpellCatalog.PoisonArrowDurationKey)}: {poisonProjectiles.Count} projectiles");
        foreach (GameDataEntry projectile in poisonProjectiles)
        {
            if (Has(projectile, DebuffDurationPath))
            {
                PutNumber(projectile, DebuffDurationPath, game => SpellRules.Multiplied(game, poisonDuration));
            }
        }
        End();

        double radius = Value(SpellCatalog.ExplosiveArrowRadiusKey);
        List<GameDataEntry> explosions = Templates(SpellCatalog.ArrowExplosionTemplate);
        Begin($"Explosive Arrows Explosion Radius {Shown(SpellCatalog.ExplosiveArrowRadiusKey)}: {explosions.Count} explosions");
        var explosionArea = new AreaTemplates(SpellCatalog.ArrowExplosionTemplate);
        foreach (GameDataEntry explosion in explosions)
        {
            ApplyArea(explosion, explosionArea, radius, false, false);
        }
        End();

        double terrainDamage = Value(SpellCatalog.ExplosiveArrowTerrainDamageKey);
        double terrainRadius = Value(SpellCatalog.ExplosiveArrowTerrainRadiusKey);
        double structureDamage = Value(SpellCatalog.ExplosiveArrowStructureDamageKey);
        GameDataEntry? crater = Content.Templates.Get(SpellCatalog.ArrowTerraformTemplate);
        List<GameDataEntry> explosiveItems = _arrowItems.FindAll(item => SpellCatalog.ArrowFamilyOf(item.Name)?.Name == "Explosive Arrows");
        Begin($"Explosive Arrows Terrain Damage {Shown(SpellCatalog.ExplosiveArrowTerrainDamageKey)}, Terrain Radius {Shown(SpellCatalog.ExplosiveArrowTerrainRadiusKey)}, Structure Damage {Shown(SpellCatalog.ExplosiveArrowStructureDamageKey)}: {explosiveItems.Count} arrows");
        var craterHolders = new List<GameDataEntry>(explosiveItems);
        if (crater == null)
        {
            Note($"{SpellCatalog.ArrowTerraformTemplate} is not in this world's data");
        }
        else
        {
            craterHolders.Add(crater);
            if (Has(crater, TerraformRangePath))
            {
                PutNumber(crater, TerraformRangePath, game => SpellRules.Multiplied(game, terrainRadius));
            }
        }
        int hardnessValues = 0;
        foreach (GameDataEntry holder in craterHolders)
        {
            foreach (string configPath in TerraformDamagePaths)
            {
                foreach (string hardness in TerrainHardness)
                {
                    string path = configPath + "." + hardness;
                    if (Has(holder, path))
                    {
                        hardnessValues++;
                        PutNumber(holder, path, game => SpellRules.Multiplied(game, terrainDamage), whole: true);
                    }
                }
            }
        }
        foreach (GameDataEntry item in explosiveItems)
        {
            foreach (string path in StructureDamagePaths)
            {
                if (Has(item, path))
                {
                    PutNumber(item, path, game => SpellRules.Multiplied(game, structureDamage), whole: true);
                }
            }
        }
        End($"{hardnessValues} terrain damage values");

        double zoneDamage = Value(SpellCatalog.ShroudArrowZoneDamageKey);
        double zoneDuration = Value(SpellCatalog.ShroudArrowZoneDurationKey);
        double zoneArea = Value(SpellCatalog.ShroudArrowZoneAreaKey);
        List<GameDataEntry> zones = Templates(SpellCatalog.ArrowShroudZoneTemplate);
        Begin($"Shroud Arrows Zone Damage {Shown(SpellCatalog.ShroudArrowZoneDamageKey)}, Duration {Shown(SpellCatalog.ShroudArrowZoneDurationKey)}, Area {Shown(SpellCatalog.ShroudArrowZoneAreaKey)}: {zones.Count} zones");
        var zoneTemplates = new AreaTemplates(SpellCatalog.ArrowShroudZoneTemplate);
        foreach (GameDataEntry zone in zones)
        {
            if (Has(zone, ZoneFlatDamagePath))
            {
                PutNumber(zone, ZoneFlatDamagePath, game => Math.Max(1, SpellRules.Multiplied(game, zoneDamage)), whole: true);
            }
            if (Has(zone, LifetimePath))
            {
                PutTime(zone, LifetimePath, game => SpellRules.Multiplied(game, zoneDuration));
            }
            ApplyArea(zone, zoneTemplates, zoneArea, false, false);
        }
        End();

        double flare = Value(SpellCatalog.FlareArrowDurationKey);
        GameDataEntry? light = Content.Templates.Get(SpellCatalog.ArrowFlareTemplate);
        Begin($"Flare Arrow Light Duration {Shown(SpellCatalog.FlareArrowDurationKey)}");
        if (light == null || !Has(light, LifetimePath))
        {
            Note($"{SpellCatalog.ArrowFlareTemplate} or its LifeTime is not in this world's data");
        }
        else
        {
            PutTime(light, LifetimePath, game => SpellRules.Multiplied(game, flare));
        }
        End();
    }

    private string Shown(string key)
    {
        return SpellCatalog.Setting(key).Format(Value(key));
    }

    // Each collider's gravity factor of a template (an arrow has one collider, 2.038).
    private List<string> GravityFactorPaths(GameDataEntry template)
    {
        var paths = new List<string>();
        try
        {
            foreach (GameDataField field in template.Fields(ColliderComponent))
            {
                if (GravityFactorPath.IsMatch(field.Path))
                {
                    paths.Add(field.Path);
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(template, ColliderComponent, error.Message);
        }
        if (paths.Count > 0)
        {
            return paths;
        }
        for (int colliderIndex = 0; colliderIndex < MaxCollidersTried; colliderIndex++)
        {
            string path = string.Create(CultureInfo.InvariantCulture, $"{ColliderComponent}.colliders[{colliderIndex}].physicsSetup.gravityFactor");
            if (Has(template, path))
            {
                paths.Add(path);
            }
        }
        return paths;
    }

    // Radius: the colliders of the templates that hold the spell's area, with what follows the area (a zone's VFX size, Root's reach, the
    // explosion's scale while its Visual toggle is on), and on the items the tooltip's radius line and the ground cursor.
    private void ApplyRadii()
    {
        foreach (RadiusSpell spell in SpellCatalog.RadiusSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(spell.SettingKey);
            double multiplier = Value(spell.SettingKey);
            bool visual = spell.VisualKey != null && Toggle(spell.VisualKey);
            List<GameDataEntry> items = Items(spell.ItemName);
            Begin($"{setting.Label} {setting.Format(multiplier)}{(spell.VisualKey == null ? "" : ", visual " + (visual ? "on" : "off"))}: {items.Count} items");
            foreach (GameDataEntry item in items)
            {
                PutTooltip(item, RadiusTooltipLocaId, multiplier);
                if (!spell.KeepCursorRange && Has(item, CursorRangePath))
                {
                    PutNumber(item, CursorRangePath, game => SpellRules.Multiplied(game, multiplier));
                }
            }
            int templateCount = 0;
            foreach (AreaTemplates area in spell.Templates)
            {
                foreach (GameDataEntry template in Templates(area.TemplateName))
                {
                    templateCount++;
                    ApplyArea(template, area, multiplier, spell.VisualKey != null, visual);
                }
            }
            End($"{templateCount} templates");
        }
    }

    private void ApplyArea(GameDataEntry template, AreaTemplates area, double multiplier, bool hasVisualToggle, bool visual)
    {
        List<string> radiusPaths = ColliderRadiusPaths(template);
        if (radiusPaths.Count == 0)
        {
            Note($"{template.Name} has no collider with a radius, left alone");
            return;
        }
        // The first collider is the area; it says how many times the template grows, and the rest of the template grows as much.
        double gameRadius = Original(template, radiusPaths[0]);
        double factor = SpellRules.AreaFactor(gameRadius, multiplier, area.SizedToMeters);
        foreach (string radiusPath in radiusPaths)
        {
            PutNumber(template, radiusPath, game => SpellRules.Multiplied(game, factor));
        }
        if (area.VfxSizeIndex >= 0)
        {
            string sizePath = string.Create(CultureInfo.InvariantCulture, $"{VfxParametersPath}[{area.VfxSizeIndex}]");
            // The zone's look follows only where that word really holds the area's radius.
            if (Has(template, sizePath) && SpellRules.Same(SpellRules.FloatFromBits((long)Original(template, sizePath)), gameRadius))
            {
                PutNumber(template, sizePath, bits => SpellRules.BitsFromFloat((float)(SpellRules.FloatFromBits((long)bits) * factor)), whole: true);
            }
            else
            {
                Note($"{template.Name}: VFX word {area.VfxSizeIndex} does not hold its {gameRadius.ToString("0.##", CultureInfo.InvariantCulture)} m area, its look is left alone");
            }
        }
        if (area.HasReach && Has(template, ReachPath))
        {
            PutNumber(template, ReachPath, game => SpellRules.Multiplied(game, factor));
        }
        if (!hasVisualToggle)
        {
            return;
        }
        foreach (string transformPath in TransformPaths)
        {
            foreach (string axis in ScaleAxes)
            {
                string scalePath = transformPath + ".scale." + axis;
                if (Has(template, scalePath))
                {
                    PutNumber(template, scalePath, game => visual ? SpellRules.Multiplied(game, factor) : game);
                }
            }
        }
    }

    // Ball Lightning: the speed its cast gives the ball, the area it hits enemies in (the larger of the ball's two spheres; the small one is
    // the ball itself, against the world), and the wait between two hits.
    private void ApplyBallLightning()
    {
        double speed = Value(SpellCatalog.BallSpeedKey);
        double radius = Value(SpellCatalog.BallRadiusKey);
        double hitRate = Value(SpellCatalog.BallHitRateKey);
        bool throughWalls = Value(SpellCatalog.BallThroughWallsKey) != 0;
        List<GameDataEntry> balls = Templates(SpellCatalog.BallTemplate);
        Begin($"Ball Lightning speed x{speed:0.##}, radius x{radius:0.##}, hit rate x{hitRate:0.##}{(throughWalls ? ", through walls" : "")}: {balls.Count} templates");
        GameDataEntry? cast = Content.Sequences.Get(SpellCatalog.BallCastSequence);
        if (cast == null)
        {
            Note("Ball Lightning's cast is not in this world's data");
        }
        else
        {
            PutNumber(cast, SpawnSpeedPath, game => SpellRules.Multiplied(game, speed));
        }
        foreach (GameDataEntry ball in balls)
        {
            PutThroughWalls(ball, throughWalls);
            string? areaPath = null;
            double areaRadius = 0;
            foreach (string radiusPath in ColliderRadiusPaths(ball))
            {
                double gameRadius = Original(ball, radiusPath);
                if (gameRadius > areaRadius)
                {
                    areaPath = radiusPath;
                    areaRadius = gameRadius;
                }
            }
            if (areaPath == null)
            {
                Note($"{ball.Name} has no collider with a radius, left alone");
                continue;
            }
            PutNumber(ball, areaPath, game => SpellRules.Multiplied(game, radius));
            if (Has(ball, HitWaitPath))
            {
                PutNumber(ball, HitWaitPath, game => SpellRules.Divided(game, hitRate));
            }
        }
        End();
    }

    // Tick Rate: the wait between two hits of a zone or beam that hits enemies again and again (its script forgets whom it hit at each
    // wait). Each hit keeps its damage, so a faster tick deals more damage per second. Zones and beams copy it when they spawn.
    private void ApplyTickRates()
    {
        foreach (TickRateSpell spell in SpellCatalog.TickRateSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(spell.SettingKey);
            double tickRate = Value(spell.SettingKey);
            List<GameDataEntry> templates = Templates(spell.TemplateName);
            Begin($"{setting.Label} {setting.Format(tickRate)}: {templates.Count} templates");
            foreach (GameDataEntry template in templates)
            {
                if (Has(template, HitWaitPath))
                {
                    PutNumber(template, HitWaitPath, game => SpellRules.Divided(game, tickRate));
                }
                else
                {
                    Note($"{template.Name} has no wait between hits, left alone");
                }
            }
            End();
        }
    }

    // Gem Damage: each damage config of the gem item (the gem's program and what it spawns read them from there), base value and
    // scaleFactor both, so the damage is multiplied at every gem level (the game adds the scaleFactor times a curve of the level to the
    // base), and the tooltip rows that show them. A gem impact copies its configs when it starts: a running gem takes new values when
    // its weapon is next equipped or switched to.
    private void ApplyGems()
    {
        foreach (GemSpell gem in SpellCatalog.GemSpells.Where(gem => gem.HasDamage))
        {
            SettingInfo setting = SpellCatalog.Setting(gem.DamageKey);
            double multiplier = Value(gem.DamageKey);
            Begin($"{setting.Label} {setting.Format(multiplier)}");
            GameDataEntry? item = _gemItemsByName.TryGetValue(gem.ItemName, out GameDataEntry? found) ? found : null;
            if (item == null)
            {
                Note($"{gem.ItemName} is not in this world's data");
                End();
                continue;
            }
            var shown = new List<(double Value, double Scale)>();
            foreach (uint config in gem.DamageConfigs)
            {
                string path = "impactValues.0x" + config.ToString("x8", CultureInfo.InvariantCulture);
                if (!Has(item, path))
                {
                    Note($"{gem.ItemName} has no config {path}");
                    continue;
                }
                string scalePath = path + ".scaleFactor";
                shown.Add((Original(item, path), Has(item, scalePath) ? Original(item, scalePath) : double.NaN));
                PutNumber(item, path, game => SpellRules.GemDamage(game, multiplier), whole: true);
                if (Has(item, scalePath))
                {
                    PutNumber(item, scalePath, game => SpellRules.Multiplied(game, multiplier));
                }
            }
            PutGemTooltips(item, shown, multiplier);
            End();
        }
    }

    // A gem's tooltip rows that show its damage: the scaled rows with a damage config's base value and scaleFactor (Kiln lists no
    // loca tag for them). Each gets the same multiplier, so two configs with the same numbers (Meteoric Impact's) can't be mixed up.
    private void PutGemTooltips(GameDataEntry item, List<(double Value, double Scale)> damage, double multiplier)
    {
        try
        {
            IReadOnlyList<TooltipValue> rows = item.TooltipValues(TooltipList);
            for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                if (!rows[rowIndex].IsScaled)
                {
                    continue;
                }
                string rowPath = string.Create(CultureInfo.InvariantCulture, $"{TooltipList}[{rowIndex}]");
                string scalePath = rowPath + ".scaleData.scaleFactor";
                double gameValue = Original(item, rowPath + ".value");
                double gameScale = Has(item, scalePath) ? Original(item, scalePath) : double.NaN;
                if (!damage.Any(config => SpellRules.Same(config.Value, gameValue) && (double.IsNaN(config.Scale) || SpellRules.Same(config.Scale, gameScale))))
                {
                    continue;
                }
                PutNumber(item, rowPath + ".value", game => SpellRules.GemDamage(game, multiplier), whole: true);
                if (!double.IsNaN(gameScale))
                {
                    PutNumber(item, scalePath, game => SpellRules.Multiplied(game, multiplier));
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, TooltipList, error.Message);
        }
    }

    // Gem stats (1.1.6): each stat's config of the gem item, its tooltip row (found by its loca id) and the buffs whose lifetime is the
    // same time. The game's own values are kept for the settings window, which shows what a multiplier gives.
    private void ApplyGemStats()
    {
        var originals = new Dictionary<string, (double Value, double Scale)>(StringComparer.Ordinal);
        foreach (GemStat stat in SpellCatalog.GemStats)
        {
            SettingInfo setting = SpellCatalog.Setting(stat.Key);
            double value = Value(stat.Key);
            double perLevel = stat.Kind == GemStatKind.BaseAndLevel ? Value(stat.PerLevelKey) : 1;
            Begin(stat.Kind == GemStatKind.BaseAndLevel ? $"{setting.Label} {setting.Format(value)}, per level {setting.Format(perLevel)}" : $"{setting.Label} {setting.Format(value)}");
            GemSpell gem = SpellCatalog.GemSpells.First(spell => spell.Name == stat.Gem);
            GameDataEntry? item = _gemItemsByName.TryGetValue(gem.ItemName, out GameDataEntry? found) ? found : null;
            if (item == null)
            {
                Note($"{gem.ItemName} is not in this world's data");
                End();
                continue;
            }
            string path = stat.ConfigPath;
            if (!Has(item, path))
            {
                Note($"{gem.ItemName} has no config {path}");
                End();
                continue;
            }
            string scalePath = path + ".scaleFactor";
            bool scaled = Has(item, scalePath);
            double gameValue = Original(item, path);
            double gameScale = scaled ? Original(item, scalePath) : double.NaN;
            originals[stat.Key] = (gameValue, gameScale);
            Func<double, double> wanted = game => GemValue(stat, setting, game, value);
            Func<double, double> wantedScale = scale => stat.Kind switch
            {
                GemStatKind.Multiply => SpellRules.Multiplied(scale, value),
                GemStatKind.BaseAndLevel => SpellRules.Multiplied(scale, perLevel),
                _ => scale,
            };
            if (stat.Unit == GemUnit.Seconds)
            {
                PutTime(item, path, wanted);
            }
            else
            {
                PutNumber(item, path, wanted, whole: stat.Unit is GemUnit.Whole or GemUnit.Milliseconds);
            }
            if (scaled)
            {
                PutNumber(item, scalePath, wantedScale);
            }
            if (stat.TooltipLocaId != 0)
            {
                PutGemStatTooltip(item, stat, wanted, wantedScale);
            }
            double timerGame = double.NaN;
            foreach (uint buffId in stat.Buffs ?? Array.Empty<uint>())
            {
                GameDataEntry? buff = Content.Buffs.Get(buffId);
                if (buff == null || !Has(buff, BuffLifetimePath))
                {
                    Note(string.Create(CultureInfo.InvariantCulture, $"no buff 0x{buffId:x8} with a {BuffLifetimePath}"));
                    continue;
                }
                if (double.IsNaN(timerGame))
                {
                    timerGame = Original(buff, BuffLifetimePath);
                }
                PutTime(buff, BuffLifetimePath, game => SpellRules.GemSeconds(game, value));
            }
            // Buffs whose program waits for the timer buff to end: the timer's new time plus their own margin over it.
            foreach (uint buffId in stat.HostBuffs ?? Array.Empty<uint>())
            {
                GameDataEntry? buff = Content.Buffs.Get(buffId);
                if (buff == null || !Has(buff, BuffLifetimePath) || double.IsNaN(timerGame))
                {
                    Note(string.Create(CultureInfo.InvariantCulture, $"no buff 0x{buffId:x8} with a {BuffLifetimePath}, or no timer buff"));
                    continue;
                }
                double timer = timerGame;
                PutTime(buff, BuffLifetimePath, game => SpellRules.GemSeconds(timer, value) + Math.Max(0.0, game - timer));
            }
            End();
        }
        _gemOriginals = originals;
    }

    // The Skills tab (1.2.2): writes the skill-tree node configs. The game copies a node's configs into the skill's effect when the
    // effect starts, at world load: Content.OnReady runs this before that, so a change applies after loading the world again. A world
    // load also puts the game's node data back, which is why this runs at every load.
    private void ApplySkillStats()
    {
        var originals = new Dictionary<string, (double Value, double Scale)>(StringComparer.Ordinal);
        var nodes = new Dictionary<string, GameDataEntry?>(StringComparer.Ordinal);
        GameDataEntry? Node(string id)
        {
            if (!nodes.TryGetValue(id, out GameDataEntry? entry))
            {
                try
                {
                    entry = Content.Skills.Get(id);
                }
                catch (Exception error) when (IsRefusal(error) || error is KeyNotFoundException or ArgumentException)
                {
                    entry = null;
                }
                nodes[id] = entry;
            }
            return entry;
        }
        var scriptValues = new Dictionary<(uint Program, string Variable), float>();
        foreach (SkillStat stat in SpellCatalog.SkillStats)
        {
            if (stat.Route != SkillRoute.NodeConfig)
            {
                ApplySkillRoute(stat, originals, scriptValues);
                continue;
            }
            SettingInfo setting = SpellCatalog.Setting(stat.Key);
            double value = SkillValue(stat.Key, Value(stat.Key), Value);
            double perLevel = stat.Kind == SkillStatKind.BaseAndLevel ? Value(stat.PerLevelKey) : 1;
            Begin(stat.Kind == SkillStatKind.BaseAndLevel ? $"{setting.Label} {setting.Format(value)}, per level {setting.Format(perLevel)}" : $"{setting.Label} {setting.Format(value)}");
            foreach (string nodeId in stat.Nodes)
            {
                GameDataEntry? node = Node(nodeId);
                if (node == null)
                {
                    Note($"skill node {nodeId} ({stat.Skill}) is not in this world's data");
                    continue;
                }
                foreach (uint config in stat.Configs)
                {
                    string path = SkillStat.ConfigPath(config);
                    if (!Has(node, path))
                    {
                        Note($"skill node {nodeId} ({stat.Skill}) has no config {path}");
                        continue;
                    }
                    string scalePath = path + ".scaleFactor";
                    bool scaled = Has(node, scalePath);
                    if (!originals.ContainsKey(stat.Key))
                    {
                        originals[stat.Key] = (Original(node, path), scaled ? Original(node, scalePath) : double.NaN);
                    }
                    bool whole = stat.Unit == SkillUnit.Whole;
                    Func<double, double> wanted = game => stat.Kind switch
                    {
                        SkillStatKind.Multiply => SpellRules.Multiplied(game, value),
                        SkillStatKind.BaseAndLevel => SpellRules.Multiplied(game, value),
                        SkillStatKind.FlatAdd => game + Math.Round(value),
                        _ => game,
                    };
                    Func<double, double> wantedScale = scale => stat.Kind switch
                    {
                        SkillStatKind.Multiply => SpellRules.Multiplied(scale, value),
                        SkillStatKind.BaseAndLevel => SpellRules.Multiplied(scale, perLevel),
                        // At its default the game's own per-level amount stays, whatever a later game build makes it.
                        SkillStatKind.SetPerLevel => SpellRules.Same(value, setting.Default) ? scale : Math.Round(value),
                        _ => scale,
                    };
                    if (stat.Unit == SkillUnit.Seconds)
                    {
                        PutTime(node, path, wanted);
                    }
                    else
                    {
                        PutNumber(node, path, wanted, whole);
                    }
                    if (scaled)
                    {
                        PutNumber(node, scalePath, wantedScale);
                    }
                }
            }
            End();
        }
        _skillOriginals = originals;
        _skillScriptValues = scriptValues;
        _skillTextValues = SkillTextValues(Node);
    }

    // Patch #2's bow skills (1.5.3), whose numbers are not in their nodes: Multi Shot's and Multi Shot Spread's chances on the bow's
    // shoot sequences, Echoing Explosives' damage on its explosion's template (both apply to the next shots), and its chance on the
    // explosive arrow's script, set by OnImpactStarting as each explosion starts.
    private void ApplySkillRoute(SkillStat stat, Dictionary<string, (double Value, double Scale)> originals, Dictionary<(uint Program, string Variable), float> scriptValues)
    {
        SettingInfo setting = SpellCatalog.Setting(stat.Key);
        double value = Value(stat.Key);
        Begin($"{setting.Label} {setting.Format(value)}");
        originals[stat.Key] = (stat.GameValue, double.NaN);
        switch (stat.Route)
        {
            case SkillRoute.SequenceChance:
            {
                var skills = new HashSet<Guid>(stat.Nodes.Where(SpellCatalog.SkillNodeGuids.ContainsKey).Select(node => SpellCatalog.SkillNodeGuids[node]));
                int events = 0;
                foreach (string name in stat.Targets!)
                {
                    GameDataEntry? sequence = Content.Sequences.Get(name);
                    if (sequence == null)
                    {
                        Note($"sequence {name} is not in this world's data");
                        continue;
                    }
                    for (int eventIndex = 0; eventIndex < MaxSpawnEventsTried; eventIndex++)
                    {
                        string spawnEvent = string.Create(CultureInfo.InvariantCulture, $"events[SpawnEntityEvent#{eventIndex}]");
                        if (!Has(sequence, spawnEvent + ".chance"))
                        {
                            break;
                        }
                        // The game chance picks the event (only the Multi Shot events of these sequences are below 1); the node, when it
                        // can be read, must be one of the stat's.
                        Guid required = RequiredSkill(sequence, spawnEvent);
                        if ((required != Guid.Empty && !skills.Contains(required)) || !SpellRules.Same(Original(sequence, spawnEvent + ".chance"), stat.GameValue))
                        {
                            continue;
                        }
                        events++;
                        PutNumber(sequence, spawnEvent + ".chance", game => stat.Multiplied(game, value));
                    }
                }
                if (events == 0)
                {
                    Note($"no spawn event of {stat.Skill} found in the bow's shoot sequences");
                }
                break;
            }
            case SkillRoute.TemplateConfig:
                foreach (string name in stat.Targets!)
                {
                    GameDataEntry? template = Content.Templates.Get(name);
                    if (template == null || !Has(template, stat.Field!))
                    {
                        Note($"template {name} or its {stat.Field} is not in this world's data");
                        continue;
                    }
                    originals[stat.Key] = (Original(template, stat.Field!), double.NaN);
                    PutNumber(template, stat.Field!, game => stat.Multiplied(game, value));
                }
                break;
            case SkillRoute.ScriptValue:
                if (!SpellRules.Same(value, setting.Default))
                {
                    foreach (string program in stat.Targets!)
                    {
                        scriptValues[(Abilities.IdOf(Guid.Parse(program)), stat.Field!)] = (float)stat.Multiplied(stat.GameValue, value);
                    }
                }
                break;
        }
        End();
    }

    private const int MaxSpawnEventsTried = 64;

    // The skill node a sequence event needs (its requiredSkill GUID); empty when it needs none or it can't be read. GetJson answers
    // {"value", "original", "writable"}, not the bare value (1.5.3 read the whole object and so matched no event).
    private static Guid RequiredSkill(GameDataEntry sequence, string spawnEvent)
    {
        string path = spawnEvent + ".requiredSkill";
        try
        {
            Guid guid = sequence.Original(path).Guid;
            if (guid != Guid.Empty)
            {
                return guid;
            }
            System.Text.Json.Nodes.JsonNode? node = sequence.GetJson(path)?["original"];
            string text = node is System.Text.Json.Nodes.JsonValue jsonValue && jsonValue.TryGetValue(out string? found) ? found : "";
            return Guid.TryParse(text, out guid) ? guid : Guid.Empty;
        }
        catch (Exception error) when (IsRefusal(error))
        {
            return Guid.Empty;
        }
    }

    // A skill stat's value with its group's: Override takes the group's, At Least the higher of the two.
    private static double SkillValue(string key, double own, Func<string, double> value)
    {
        SkillGroup? group = SpellCatalog.GroupOf(key);
        if (group == null)
        {
            return own;
        }
        double groupValue = value(group.Key);
        return value(group.ModeKey) != 0 ? groupValue : Math.Max(own, groupValue);
    }

    // The numbers of each skill's game description, as the node has them now (with the settings): a level-scaled config at the
    // skill's max level, an attribute-scaled one as its factor.
    private Dictionary<string, double[]> SkillTextValues(Func<string, GameDataEntry?> node)
    {
        var values = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (SkillInfo info in SpellCatalog.SkillInfos)
        {
            GameDataEntry? entry = node(info.Node);
            if (entry == null)
            {
                continue;
            }
            try
            {
                double factor = 1;
                if (info.TextScaleBy != 0)
                {
                    // The description's damage is Damage Per Scale times Base Damage at the skill's level (seen in game: 30 at
                    // level 3 with Base Damage x10).
                    string scaleBy = SkillStat.ConfigPath(info.TextScaleBy);
                    factor = entry.Get(scaleBy).AsDouble + entry.Get(scaleBy + ".scaleFactor").AsDouble * Math.Max(1, info.MaxLevel);
                }
                var numbers = new double[info.TextConfigs.Length];
                for (int index = 0; index < numbers.Length; index++)
                {
                    SkillTextConfig config = info.TextConfigs[index];
                    string path = SkillStat.ConfigPath(config.Config);
                    if (!Has(entry, path))
                    {
                        numbers[index] = double.NaN;
                        continue;
                    }
                    double scale = Has(entry, path + ".scaleFactor") ? entry.Get(path + ".scaleFactor").AsDouble : 0;
                    numbers[index] = config.Source switch
                    {
                        SkillTextSource.Level => entry.Get(path).AsDouble + scale * Math.Max(1, info.MaxLevel),
                        SkillTextSource.Attribute => scale * factor,
                        _ => entry.Get(path).AsDouble,
                    };
                }
                values[info.Skill] = numbers;
            }
            catch (Exception error) when (IsRefusal(error) || error is KeyNotFoundException or ArgumentException or InvalidOperationException)
            {
                Note($"{info.Skill}: description numbers not readable ({error.Message})");
            }
        }
        return values;
    }

    // The skills' game names and descriptions, and the active skills' icons: on the game client's main thread, after a world load
    // and when the game's language changes.
    private void QueueSkillTexts()
    {
        if (Interlocked.Exchange(ref _skillTextsQueued, 1) == 1)
        {
            return;
        }
        try
        {
            Client.Post(LoadSkillTexts);
        }
        catch (Exception error)
        {
            Interlocked.Exchange(ref _skillTextsQueued, 0);
            Log.Info($"skill descriptions are not available here: {error.Message}");
        }
    }

    private void LoadSkillTexts()
    {
        Interlocked.Exchange(ref _skillTextsQueued, 0);
        try
        {
            if (!Content.TextAvailable)
            {
                return;
            }
            var texts = new Dictionary<string, (string Name, string Description)>(StringComparer.Ordinal);
            foreach (SkillInfo info in SpellCatalog.SkillInfos)
            {
                texts[info.Skill] = (Content.Text(info.NameLoca) ?? info.Skill, Content.Text(info.DescriptionLoca) ?? "");
            }
            _skillTexts = texts;
            _skillTextLanguage = Content.TextLanguage;
        }
        catch (Exception error)
        {
            Log.Info($"skill descriptions could not be read: {error.Message}");
        }
        if (_skillIconsTried)
        {
            return;
        }
        _skillIconsTried = true;
        var icons = new Dictionary<string, UiImage>(StringComparer.Ordinal);
        int failed = 0;
        foreach (SkillInfo info in SpellCatalog.SkillInfos.Where(info => info.Icon != null))
        {
            try
            {
                UiImage? image = SkillIcons.Load(info.Icon!);
                if (image != null)
                {
                    icons[info.Skill] = image;
                }
            }
            catch (Exception error)
            {
                if (failed++ == 0)
                {
                    Log.Info($"skill icon of {info.Skill} could not be read: {error.GetType().Name}: {error.Message}");
                }
            }
        }
        _skillIcons = icons;
        Log.Info($"skill icons: {icons.Count} loaded, {failed} failed");
    }

    private const char NumberStart = '\u0001';
    private const char NumberEnd = '\u0002';

    // A skill's game description with its numbers: %k filled in order (between NumberStart and NumberEnd), the game's markup left out.
    private string SkillDescription(SkillInfo info, string text)
    {
        // Patch #2's bow skills write their numbers out ("<b>20%</b>"): the first of each game number becomes the setting's.
        foreach (SkillStat stat in SpellCatalog.SkillStats.Where(stat => stat.Route != SkillRoute.NodeConfig && stat.Skill == info.Skill))
        {
            string game = string.Create(CultureInfo.InvariantCulture, $"<b>{stat.GameValue * 100.0:0.#}%</b>");
            int at = text.IndexOf(game, StringComparison.Ordinal);
            if (at >= 0)
            {
                string now = string.Create(CultureInfo.InvariantCulture, $"{stat.Multiplied(stat.GameValue, Value(stat.Key)) * 100.0:0.#}%");
                text = text.Substring(0, at) + NumberStart + now + NumberEnd + text.Substring(at + game.Length);
            }
        }
        double[] numbers = _skillTextValues.TryGetValue(info.Skill, out double[]? found) ? found : Array.Empty<double>();
        int next = 0;
        var output = new System.Text.StringBuilder();
        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] == '%' && index + 1 < text.Length && text[index + 1] == 'k')
            {
                SkillTextFormat format = next < info.TextConfigs.Length ? info.TextConfigs[next].Format : SkillTextFormat.Number;
                double number = next < numbers.Length ? numbers[next] : double.NaN;
                next++;
                // Marked, so the card draws it bold and green: the parts of the description that follow the settings.
                output.Append(NumberStart).Append(double.IsNaN(number) ? "?" : format switch
                {
                    SkillTextFormat.Percent => string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(number) * 100.0:0.#}%"),
                    SkillTextFormat.Seconds => string.Create(CultureInfo.InvariantCulture, $"{number:0.#}"),
                    _ => string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(number):0.##}"),
                }).Append(NumberEnd);
                index++;
            }
            else if (text[index] == '%' && index + 1 < text.Length && text[index + 1] == '%')
            {
                output.Append('%');
                index++;
            }
            else if (text[index] == '<')
            {
                int close = text.IndexOf('>', index);
                if (close < 0)
                {
                    output.Append(text[index]);
                    continue;
                }
                index = close;
            }
            else
            {
                output.Append(text[index]);
            }
        }
        return output.ToString().Trim();
    }

    // What a skill multiplier, per-level amount or node bonus gives: "= 15% Per Level", "= 0.1 + 5 Per Level", "= 3 Per Node". None
    // before a world has loaded.
    private string? SkillResult(string key, double shown)
    {
        SkillStat? stat = SpellCatalog.SkillStats.FirstOrDefault(skill => skill.Key == key || (skill.Kind == SkillStatKind.BaseAndLevel && skill.PerLevelKey == key));
        if (stat == null || !_skillOriginals.TryGetValue(stat.Key, out var game))
        {
            return null;
        }
        if (key == stat.Key)
        {
            shown = SkillValue(key, shown, other => ShownValue(SpellCatalog.Setting(other)));
        }
        bool scaled = !double.IsNaN(game.Scale);
        switch (stat.Kind)
        {
            case SkillStatKind.Multiply:
                if (!scaled)
                {
                    return "= " + SkillText(stat.Unit, stat.Multiplied(game.Value, shown));
                }
                return SpellRules.Same(game.Value, 0)
                    ? "= " + SkillText(stat.Unit, game.Scale * shown) + " Per Level"
                    : "= " + SkillText(stat.Unit, game.Value * shown) + " + " + SkillText(stat.Unit, game.Scale * shown) + " Per Level";
            case SkillStatKind.BaseAndLevel:
                return key == stat.Key ? "= " + SkillText(stat.Unit, game.Value * shown) : scaled ? "= " + SkillText(stat.Unit, game.Scale * shown) + " Per Level" : null;
            case SkillStatKind.FlatAdd:
                return "= " + SkillText(SkillUnit.Whole, game.Value + Math.Round(shown)) + " Per Node";
            default:
                return null;
        }
    }

    private static string SkillText(SkillUnit unit, double value)
    {
        return unit switch
        {
            SkillUnit.Share => string.Create(CultureInfo.InvariantCulture, $"{value * 100.0:0.#}%"),
            SkillUnit.Seconds => string.Create(CultureInfo.InvariantCulture, $"{value:0.##} s"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{value:0.##}"),
        };
    }

    // A gem stat's value from the game's (in the config's own unit: seconds, milliseconds, a share) and its setting.
    private static double GemValue(GemStat stat, SettingInfo setting, double game, double value)
    {
        switch (stat.Kind)
        {
            case GemStatKind.Multiply:
            case GemStatKind.BaseAndLevel:
                return stat.Unit switch
                {
                    GemUnit.Seconds => SpellRules.GemSeconds(game, value),
                    GemUnit.Milliseconds => SpellRules.GemMilliseconds(game, value),
                    GemUnit.Whole => SpellRules.GemDamage(game, value),
                    _ => SpellRules.Multiplied(game, value),
                };
            case GemStatKind.SetValue:
                // At its default the game's own value stays, whatever a later game build makes it.
                if (SpellRules.Same(value, setting.Default))
                {
                    return game;
                }
                return stat.Unit == GemUnit.Share ? value / 100.0 : value;
            case GemStatKind.ChancePoints:
                return SpellRules.GemChance(game, value);
            case GemStatKind.LevelBonus:
                return SpellRules.GemLevel(game, value);
            default:
                return game;
        }
    }

    // A tooltip row keeps a time in milliseconds and a share in percent, as whole numbers.
    private static double TooltipFactor(GemUnit unit)
    {
        return unit switch
        {
            GemUnit.Seconds => 1000.0,
            GemUnit.Share => 100.0,
            _ => 1.0,
        };
    }

    // The tooltip rows of a gem stat: its value and, on a scaled row, its scaleFactor, in the row's own unit.
    private void PutGemStatTooltip(GameDataEntry item, GemStat stat, Func<double, double> wanted, Func<double, double> wantedScale)
    {
        double factor = TooltipFactor(stat.Unit);
        try
        {
            IReadOnlyList<TooltipValue> rows = item.TooltipValues(TooltipList);
            bool found = false;
            for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                if (rows[rowIndex].LocaId != stat.TooltipLocaId)
                {
                    continue;
                }
                found = true;
                string rowPath = string.Create(CultureInfo.InvariantCulture, $"{TooltipList}[{rowIndex}]");
                PutNumber(item, rowPath + ".value", game => wanted(game / factor) * factor, whole: true);
                string scalePath = rowPath + ".scaleData.scaleFactor";
                if (rows[rowIndex].IsScaled && Has(item, scalePath))
                {
                    PutNumber(item, scalePath, wantedScale);
                }
            }
            if (!found)
            {
                Note(string.Create(CultureInfo.InvariantCulture, $"{item.Name} has no tooltip row {stat.TooltipLocaId}"));
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, TooltipList, error.Message);
        }
    }

    // Sync With Player: a gem's summon takes the player's level (plus the stat's bonus) instead of the gem's. The gem's program copies
    // its configs when the weapon is equipped or switched to; this sets its level config before the program's first step.
    [Subscribe]
    private void OnImpactStarting(ImpactStartingEvent impact)
    {
        try
        {
            if (_skillScriptValues.Count > 0)
            {
                foreach (var entry in _skillScriptValues)
                {
                    if (entry.Key.Program == impact.Impact.ProgramId && !impact.SetFloat(entry.Key.Variable, entry.Value))
                    {
                        Log.Warn($"skill script {entry.Key.Program:x8}: {entry.Key.Variable} could not be set");
                    }
                }
            }
            foreach (GemStat stat in SpellCatalog.GemStats)
            {
                if (stat.Program == null || stat.SpawnTemplate == null || impact.Impact.ProgramId != Abilities.IdOf(Guid.Parse(stat.Program))
                    || Value(stat.SyncKey) == 0)
                {
                    continue;
                }
                Guid? template = impact.Instance.GetGuid(SpawnTemplateConfig);
                if (template != Guid.Parse(stat.SpawnTemplate))
                {
                    continue;
                }
                EntityId player = impact.Impact.Root;
                int level = Progression.Get(player)?.Level ?? 0;
                if (level <= 0)
                {
                    return;
                }
                long wanted = SpellRules.GemLevel(level, Value(stat.Key));
                if (!impact.Set(stat.ConfigPath.Substring("impactValues.".Length), (int)wanted))
                {
                    Log.Warn($"{stat.DisplayName}: the summon's level could not be set");
                }
                return;
            }
        }
        catch (Exception error)
        {
            Log.Warn($"Sync With Player: {error.GetType().Name}: {error.Message}");
        }
    }

    // Mana Cost: the ManaCost config of each card's items (whole, never below 1) and its tooltip line.
    private void ApplyCost()
    {
        foreach (WindowSpell spell in SpellCatalog.WindowSpells)
        {
            if (spell.IconItem == null)
            {
                continue;
            }
            string key = SpellCatalog.CostKey(spell.Spell);
            SettingInfo setting = SpellCatalog.Setting(key);
            double multiplier = Value(key);
            List<GameDataEntry> items = Items(spell.IconItem);
            Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
            foreach (GameDataEntry item in items)
            {
                if (!Has(item, SpellCatalog.ManaCostPath))
                {
                    continue;
                }
                PutNumber(item, SpellCatalog.ManaCostPath, game => SpellRules.ManaCost((long)Math.Round(game), multiplier), whole: true);
                PutTooltip(item, SpellCatalog.ManaCostTooltipLocaId, multiplier);
            }
            End();
        }
    }

    // The Items row: Damage on the items' damage modifier; Duration on the items' time value (config 0x663d391d, which the summoning
    // scripts read as the summon's lifetime), its tooltip line, and the summoned template's LifeTime; Health on the summoned template,
    // as for the summon spells. Their Mana Cost is ApplyCost's.
    private void ApplyItemSpells()
    {
        foreach (ItemSpell spell in SpellCatalog.ItemSpells)
        {
            List<GameDataEntry> items = Items(spell.Items);
            double damage = Value(spell.DamageKey);
            double duration = spell.DurationKey == null ? 1 : Value(spell.DurationKey);
            double health = spell.HealthKey == null ? 1 : Value(spell.HealthKey);
            Begin(string.Create(CultureInfo.InvariantCulture, $"{spell.Name}: damage x{damage:0.##}, duration x{duration:0.##}, health x{health:0.##}, {items.Count} items"));
            var seen = new HashSet<Guid>();
            foreach (GameDataEntry item in items)
            {
                PutNumber(item, DamageModifierPath, game => SpellRules.Multiplied(game, damage));
                if (spell.DurationKey != null)
                {
                    if (Has(item, ItemLifetimeConfigPath))
                    {
                        PutTime(item, ItemLifetimeConfigPath, game => SpellRules.Multiplied(game, duration));
                    }
                    PutTooltip(item, DurationTooltipLocaId, duration);
                }
                GameDataEntry? summon = SummonedTemplate(item, spell);
                if (summon == null || !seen.Add(summon.Guid))
                {
                    continue;
                }
                if (spell.DurationKey != null && Has(summon, LifetimePath))
                {
                    PutTime(summon, LifetimePath, game => SpellRules.Multiplied(game, duration));
                }
                if (spell.HealthKey != null)
                {
                    PutHealth(summon, health);
                }
            }
            End($"{seen.Count} summoned templates");
        }
    }

    // What an item summons: the template its TemplateImpactConfig 0xf6a785cd names, else the card's fixed one (the Fire Wisp scroll's
    // cast spawns it). Null for an item that summons nothing (the meteor shower).
    private GameDataEntry? SummonedTemplate(GameDataEntry item, ItemSpell spell)
    {
        try
        {
            if (Has(item, SpawnTemplateConfigPath))
            {
                ContentValue reference = item.Get(SpawnTemplateConfigPath);
                GameDataEntry? template = reference.Guid != Guid.Empty ? Content.Templates.Get(reference.Guid) : null;
                if (template == null && !string.IsNullOrEmpty(reference.Name))
                {
                    template = Content.Templates.Get(reference.Name);
                }
                if (template != null)
                {
                    return template;
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, SpawnTemplateConfigPath, error.Message);
        }
        return spell.FixedTemplate == null ? null : Content.Templates.Get(spell.FixedTemplate);
    }

    // A summon's health: its base maximum (and starting health) where the template holds one, else its level scaling factor.
    private void PutHealth(GameDataEntry template, double multiplier)
    {
        if (Has(template, HealthMaxBasePath) && Original(template, HealthMaxBasePath) > 0)
        {
            PutNumber(template, HealthMaxBasePath, game => SpellRules.Multiplied(game, multiplier), whole: true);
            if (Has(template, HealthPath) && Original(template, HealthPath) > 0)
            {
                PutNumber(template, HealthPath, game => SpellRules.Multiplied(game, multiplier), whole: true);
            }
        }
        else if (Has(template, HealthScaleFactorPath))
        {
            PutNumber(template, HealthScaleFactorPath, game => SpellRules.Multiplied(game, multiplier));
        }
        else
        {
            Note($"{template.Name} has no health to change");
        }
    }

    // Keep Older Wisps: the Lightning Wisp's script removes the caster's wisps its sphere (20 units around the caster) touches before it
    // spawns the new one. While on, the sphere is made tiny (it still touches the caster, whose collision lets the script go on to
    // the spawn), with a new physics shape key as for Chain Lightning, so no older wisp is in it.
    private void ApplyKeepOlderWisps()
    {
        bool keep = Toggle(SpellCatalog.KeepOlderWispsKey);
        Begin($"Keep Older Wisps {(keep ? "on" : "off")}");
        GameDataEntry? cast = Content.Sequences.Get(SpellCatalog.WispCastSequence);
        if (cast == null)
        {
            Note("Lightning Wisp's cast is not in this world's data");
            End();
            return;
        }
        for (int eventIndex = 0; eventIndex < SpellCatalog.WispCastEvents; eventIndex++)
        {
            string collider = string.Create(CultureInfo.InvariantCulture, $"events[SpawnImpact#{eventIndex}].colliderData");
            string radiusPath = collider + ".dataArray[0].shape.radius";
            if (!Has(cast, radiusPath))
            {
                continue;
            }
            double gameRadius = Original(cast, radiusPath);
            PutNumber(cast, radiusPath, game => keep ? SpellRules.KeptWispSphereRadius : game);
            string? keyPath = NumberPath(cast, new[] { collider + ".joltObjects[0].hash", collider + ".joltObjects[0].hash.value" });
            if (keyPath != null && gameRadius > 0)
            {
                PutNumber(cast, keyPath, game => keep ? SpellRules.ShapeKey((uint)game, SpellRules.KeptWispSphereRadius / gameRadius) : game, whole: true);
            }
        }
        End();
    }

    // Perception (1.1.0, the user's ask): how far a summon notices enemies and goes for them. Its sight (Enemy01BehaviorState: view
    // range, how far it commits to a fight, how far a target may be), the sphere wisps and totems shoot into (20 units: a sphere of 5
    // units or more, against the summon's body colliders under 1.5), and its shots' lifetime: Shot Lifetime where the card has one (the
    // game's 2 s at 5 to 10 units/s fell short of the wisps' 20 units), else the shot's own, times Perception so they still reach.
    private static readonly string[] PerceptionPaths =
    {
        "Enemy01BehaviorState.aggroSetup.viewRange",
        "Enemy01BehaviorState.combatCommitmentSetup.view.range",
        "Enemy01BehaviorState.combatSetup.maxNonPlayerTargetDistance",
    };
    private const double DetectionSphereMinRadius = 5.0;

    private void ApplyPerception()
    {
        foreach (PerceptionSpell spell in SpellCatalog.PerceptionSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(spell.SettingKey);
            double multiplier = Value(spell.SettingKey);
            List<GameDataEntry> items = Items(spell.ItemName);
            Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
            var templates = new List<GameDataEntry>();
            var seen = new HashSet<Guid>();
            foreach (GameDataEntry item in items)
            {
                GameDataEntry? template = spell.ItemSpell != null ? SummonedTemplate(item, spell.ItemSpell) : PlacedTemplate(item);
                if (template != null && seen.Add(template.Guid))
                {
                    templates.Add(template);
                }
            }
            foreach (string name in spell.ExtraTemplates)
            {
                GameDataEntry? extra = Content.Templates.Get(name);
                if (extra == null)
                {
                    Note($"{name} is not in this world's data");
                }
                else if (seen.Add(extra.Guid))
                {
                    templates.Add(extra);
                }
            }
            int spheres = 0;
            foreach (GameDataEntry template in templates)
            {
                foreach (string path in PerceptionPaths)
                {
                    if (Has(template, path))
                    {
                        PutNumber(template, path, game => SpellRules.Multiplied(game, multiplier));
                    }
                }
                foreach (string radiusPath in ColliderRadiusPaths(template))
                {
                    if (Original(template, radiusPath) >= DetectionSphereMinRadius)
                    {
                        spheres++;
                        PutNumber(template, radiusPath, game => SpellRules.Multiplied(game, multiplier));
                    }
                }
            }
            double? shotSeconds = spell.ShotLifetimeKey != null ? Value(spell.ShotLifetimeKey) : null;
            foreach (string shot in spell.Shots)
            {
                GameDataEntry? projectile = Content.Templates.Get(shot);
                if (projectile == null || !Has(projectile, LifetimePath))
                {
                    Note($"{shot} or its LifeTime is not in this world's data");
                    continue;
                }
                PutTime(projectile, LifetimePath, game => SpellRules.Multiplied(shotSeconds ?? game, multiplier));
                if (spell.ThroughWallsKey != null)
                {
                    PutThroughWalls(projectile, Value(spell.ThroughWallsKey) != 0);
                }
            }
            End($"{templates.Count} templates, {spheres} detection spheres{(shotSeconds == null ? "" : $", shots {shotSeconds.Value.ToString("0.#", CultureInfo.InvariantCulture)} s at x1")}");
        }
    }

    // Cast Time: each card's items' Charge Time (config 0x579b2657, what the tooltip calls it: how long the staff is held before the
    // spell can go) with its tooltip line. The cast lock (0x41a7d373) is the cast itself: 1.0.0 to 1.0.4 shortened it too, and a
    // spell whose lock ended before its animation released it did not cast (Chain Lightning under x0.55, Lightning Wisp under x0.3;
    // Light Burst and Ball Lightning even with the lock held at the point found from the cast's events, Shroud Meteor dropping only
    // some meteors). It keeps the game's own value now; the user tested and chose this. Speeding the cast's animation up is out of scope.
    private void ApplyCastTime()
    {
        foreach (string name in SpellCatalog.CastTimeSpellNames)
        {
            WindowSpell? spell = null;
            foreach (WindowSpell candidate in SpellCatalog.WindowSpells)
            {
                if (candidate.Spell == name)
                {
                    spell = candidate;
                }
            }
            if (spell?.IconItem == null)
            {
                continue;
            }
            string key = SpellCatalog.CastTimeKey(name);
            SettingInfo setting = SpellCatalog.Setting(key);
            double multiplier = Value(key);
            List<GameDataEntry> items = Items(spell.IconItem);
            Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
            foreach (GameDataEntry item in items)
            {
                if (Has(item, SpellCatalog.ChargeTimePath))
                {
                    PutNumber(item, SpellCatalog.ChargeTimePath, game => SpellRules.Multiplied(game, multiplier));
                    PutTooltip(item, SpellCatalog.ChargeTimeTooltipLocaId, multiplier);
                }
                // Back to the game's own lock where an earlier version changed it.
                if (Has(item, SpellCatalog.CastLockPath))
                {
                    PutNumber(item, SpellCatalog.CastLockPath, game => game);
                }
            }
            End();
        }
    }

    // Max Totems and Max Skeletons: how many can be out at once before skills add to it. The player's templates carry the game's 1
    // in MaxTotemCount and MaxSkeletonSpellCount (attributes the game's limited_entity_spawn program reads), and a player gets them
    // when it spawns, so a change applies at the next world load.
    private void ApplySummonCaps()
    {
        double totems = Value(SpellCatalog.MaxTotemsKey);
        double skeletons = Value(SpellCatalog.MaxSkeletonsKey);
        Begin($"Max Totems {totems:0}, Max Skeletons {skeletons:0}");
        int found = 0;
        foreach (string name in SpellCatalog.PlayerTemplates)
        {
            GameDataEntry? player = Content.Templates.Get(name);
            if (player == null)
            {
                continue;
            }
            found++;
            if (Has(player, "MaxTotemCount.dataStorage[0]"))
            {
                PutNumber(player, "MaxTotemCount.dataStorage[0]", game => totems, whole: true);
            }
            if (Has(player, "MaxSkeletonSpellCount.dataStorage[0]"))
            {
                PutNumber(player, "MaxSkeletonSpellCount.dataStorage[0]", game => skeletons, whole: true);
            }
        }
        End($"{found} player templates");
    }

    // Health: the health a totem, skeleton or Magic Shield spawns with. In a template's Health attribute, slot 0 is the health it
    // starts with and slot 2 its base maximum (Kiln's notes: Health, Health_Min, Health_Max_Base, Health_Max_Adder, ...): totems
    // 662 in slot 2, the shield 1200 or 1500 in both. Skeletons have neither: their health comes from their level, through
    // EnemyScaling.enemyLevelScaling.healthScaleFactor (2.5), which is multiplied instead. The shield's tooltip line that shows its
    // health follows.
    private void ApplyHealth()
    {
        foreach ((string key, Regex itemName) in SpellCatalog.HealthSpells)
        {
            SettingInfo setting = SpellCatalog.Setting(key);
            double multiplier = Value(key);
            List<GameDataEntry> items = Items(itemName);
            Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
            var seen = new HashSet<Guid>();
            foreach (GameDataEntry item in items)
            {
                GameDataEntry? template = PlacedTemplate(item);
                if (template == null || !seen.Add(template.Guid))
                {
                    continue;
                }
                double gameHealth = Has(template, HealthMaxBasePath) ? Original(template, HealthMaxBasePath) : 0;
                if (gameHealth > 0)
                {
                    PutNumber(template, HealthMaxBasePath, game => SpellRules.Multiplied(game, multiplier), whole: true);
                    if (Has(template, HealthPath) && Original(template, HealthPath) > 0)
                    {
                        PutNumber(template, HealthPath, game => SpellRules.Multiplied(game, multiplier), whole: true);
                    }
                    PutTooltipShowing(item, (long)gameHealth, multiplier);
                }
                else if (Has(template, HealthScaleFactorPath))
                {
                    PutNumber(template, HealthScaleFactorPath, game => SpellRules.Multiplied(game, multiplier));
                }
                else
                {
                    Note($"{template.Name} has no health to change");
                }
            }
            End($"{seen.Count} placed templates");
        }
    }

    // The tooltip line of an item that shows a given value of the game (the shield's health), multiplied like that value.
    private void PutTooltipShowing(GameDataEntry item, long gameValue, double multiplier)
    {
        try
        {
            foreach (TooltipValue row in item.TooltipValues(TooltipList))
            {
                if (row.Raw == gameValue)
                {
                    PutTooltip(item, row.LocaId, multiplier);
                    return;
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, TooltipList, error.Message);
        }
    }

    // Chain Lightning Radius (experimental): the radius of the sphere its cast places on the target, in which its script hits every
    // enemy once, and a new key for that sphere's physics shape. Without a new key the game reuses the shape it built for the old size:
    // the likely reason the Shroudforge mods' attempt (radius only) never widened the area.
    private void ApplyChainRadius()
    {
        SettingInfo setting = SpellCatalog.Setting(SpellCatalog.ChainRadiusKey);
        double multiplier = Value(SpellCatalog.ChainRadiusKey);
        Begin($"{setting.Label} {setting.Format(multiplier)}");
        GameDataEntry? cast = Content.Sequences.Get(SpellCatalog.ChainCastSequence);
        if (cast == null)
        {
            Note("Chain Lightning's cast is not in this world's data");
            End();
            return;
        }
        PutNumber(cast, ChainSpherePath, game => SpellRules.Multiplied(game, multiplier));
        string? keyPath = NumberPath(cast, ChainShapeKeyPaths);
        if (keyPath == null)
        {
            Note($"Chain Lightning's sphere has no shape key Kiln can read ({cast.GetJson(ChainImpactPath + ".joltObjects")?.ToJsonString() ?? "no value"}): its radius is set alone");
            End();
            return;
        }
        PutNumber(cast, keyPath, game => SpellRules.Same(multiplier, 1) ? game : SpellRules.ShapeKey((uint)game, multiplier), whole: true);
        End($"shape key {cast.Original(keyPath)} -> {cast.Get(keyPath)}");
    }

    // The first of the paths that holds a number in the entry (Kiln may name a 32-bit key with or without its inner field).
    private static string? NumberPath(GameDataEntry entry, string[] paths)
    {
        foreach (string path in paths)
        {
            try
            {
                if (entry.GetJson(path) is System.Text.Json.Nodes.JsonObject found && found["value"] is System.Text.Json.Nodes.JsonValue)
                {
                    return path;
                }
            }
            catch (Exception error) when (IsRefusal(error))
            {
            }
        }
        return null;
    }

    // Chain Lightning Lock-On Range: how far away the spell's first target can be.
    private void ApplyLockOn()
    {
        SettingInfo setting = SpellCatalog.Setting(SpellCatalog.ChainLockOnKey);
        double multiplier = Value(SpellCatalog.ChainLockOnKey);
        List<GameDataEntry> items = Items(SpellCatalog.ChainLightningItem);
        Begin($"{setting.Label} {setting.Format(multiplier)}: {items.Count} items");
        foreach (GameDataEntry item in items)
        {
            PutNumber(item, LockOnRangePath, game => SpellRules.Multiplied(game, multiplier));
        }
        End();
    }

    // Kiln's game data ----------------------------------------------------------------------------------------------

    // The template a spell item places: the totem, the zone, the summon itself.
    private GameDataEntry? PlacedTemplate(GameDataEntry item)
    {
        try
        {
            // Kiln gives a reference as the GUID of what it points at, and for some as its name.
            ContentValue placed = item.Get(PlacedTemplatePath);
            GameDataEntry? template = placed.Guid == Guid.Empty ? null : Content.Templates.Get(placed.Guid);
            if (template == null && !string.IsNullOrEmpty(placed.Name))
            {
                template = Content.Templates.Get(placed.Name);
            }
            if (template == null)
            {
                Note($"{item.Name}: the template it places is not in this world's data ({item.GetJson(PlacedTemplatePath)?.ToJsonString() ?? "no value"})");
            }
            return template;
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, PlacedTemplatePath, error.Message);
            return null;
        }
    }

    // The radius of every sphere and capsule of a template, in the template's own order.
    // Shots Through Walls: a shot's colliders stop checking against World and Fluid (terrain, buildings, water) and keep Combat, so
    // they fly through walls and still hit enemies. Each collider's shapes, its combined flags and its Jolt bodies carry the flags.
    private void PutThroughWalls(GameDataEntry shot, bool on)
    {
        var paths = new List<string>();
        try
        {
            foreach (GameDataField field in shot.Fields(ColliderComponent))
            {
                if (CheckAgainstPath.IsMatch(field.Path))
                {
                    paths.Add(field.Path);
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(shot, ColliderComponent, error.Message);
            return;
        }
        if (paths.Count == 0)
        {
            Note($"{shot.Name} has no collider flags");
            return;
        }
        foreach (string path in paths)
        {
            Put(shot, path, () =>
            {
                bool changed = shot.Get(path).Integer != shot.Original(path).Integer;
                if (on && !changed)
                {
                    _valuesWritten++;
                    shot.SetJson(path, "[\"-World\", \"-Fluid\"]");
                }
                else if (!on && changed)
                {
                    _valuesWritten++;
                    shot.Reset(path);
                }
            });
        }
    }

    private List<string> ColliderRadiusPaths(GameDataEntry template)
    {
        var paths = new List<string>();
        try
        {
            foreach (GameDataField field in template.Fields(ColliderComponent))
            {
                if (ColliderRadiusPath.IsMatch(field.Path) && Original(template, field.Path) > 0)
                {
                    paths.Add(field.Path);
                }
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(template, ColliderComponent, error.Message);
        }
        if (paths.Count > 0)
        {
            return paths;
        }
        // Kiln's listing may write a list's places differently from the path it takes: try the documented path, place by place.
        for (int colliderIndex = 0; colliderIndex < MaxCollidersTried; colliderIndex++)
        {
            for (int shapeIndex = 0; shapeIndex < MaxShapesTried; shapeIndex++)
            {
                string path = string.Create(CultureInfo.InvariantCulture, $"{ColliderComponent}.colliders[{colliderIndex}].dataArray[{shapeIndex}].shape.radius");
                if (Has(template, path) && Original(template, path) > 0)
                {
                    paths.Add(path);
                }
            }
        }
        return paths;
    }

    // Whether an entry has a value at a path. Asked before a config value is set: Kiln adds a config an entry doesn't have.
    private static bool Has(GameDataEntry entry, string path)
    {
        try
        {
            System.Text.Json.Nodes.JsonNode? node = entry.GetJson(path);
            return node != null && !(node is System.Text.Json.Nodes.JsonObject found && found.ContainsKey("absent"));
        }
        catch (Exception error) when (IsRefusal(error))
        {
            return false;
        }
    }

    private static double Original(GameDataEntry entry, string path)
    {
        return entry.Original(path).AsDouble;
    }

    // Puts one number in place: the game's own when the settings leave it alone, the wanted one otherwise.
    private void PutNumber(GameDataEntry entry, string path, Func<double, double> wanted, bool whole = false)
    {
        Put(entry, path, () =>
        {
            double game = Original(entry, path);
            double value = wanted(game);
            double current = entry.Get(path).AsDouble;
            // A whole number is compared exactly: a VFX word is a float's 32 bits, where two near numbers are different floats.
            bool Equal(double first, double second) => whole ? Math.Round(first) == Math.Round(second) : SpellRules.Same(first, second);
            // Only a value that changes is written: each write costs the game time, and a settings change rewrote every value.
            if (Equal(value, current))
            {
                return;
            }
            _valuesWritten++;
            if (Equal(value, game))
            {
                entry.Reset(path);
            }
            else if (whole)
            {
                entry.Set(path, (long)Math.Round(value));
            }
            else
            {
                entry.Set(path, value);
            }
        });
    }

    // A keen::Time field of a component, which Kiln reads and writes in seconds.
    private void PutTime(GameDataEntry entry, string path, Func<double, double> wantedSeconds)
    {
        Put(entry, path, () =>
        {
            double game = Original(entry, path);
            double value = wantedSeconds(game);
            if (SpellRules.Same(value, entry.Get(path).AsDouble))
            {
                return;
            }
            _valuesWritten++;
            if (SpellRules.Same(game, value))
            {
                entry.Reset(path);
            }
            else
            {
                entry.Set(path, TimeSpan.FromSeconds(value));
            }
        });
    }

    // An on/off field that takes a given value while a toggle is on, and the game's own while it is off.
    private void PutFlag(GameDataEntry entry, string path, bool toggleOn, bool valueWhileOn)
    {
        Put(entry, path, () =>
        {
            bool wanted = toggleOn ? valueWhileOn : entry.Original(path).Bool;
            if (entry.Get(path).Bool == wanted)
            {
                return;
            }
            _valuesWritten++;
            if (toggleOn && entry.Original(path).Bool != valueWhileOn)
            {
                entry.Set(path, valueWhileOn);
            }
            else
            {
                entry.Reset(path);
            }
        });
    }

    // A field that holds a name (an enum's value) and takes a given one while a toggle is on, and the game's own while it is off.
    private void PutName(GameDataEntry entry, string path, bool toggleOn, string nameWhileOn)
    {
        Put(entry, path, () =>
        {
            if (toggleOn)
            {
                entry.Set(path, nameWhileOn);
            }
            else
            {
                entry.Reset(path);
            }
        });
    }

    // A tooltip line of an item, found by its text id and not by its place. Returns the game's own value of that line, or NaN without one.
    private double PutTooltip(GameDataEntry item, uint locaId, double multiplier)
    {
        try
        {
            IReadOnlyList<TooltipValue> rows = item.TooltipValues(TooltipList);
            for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                if (rows[rowIndex].LocaId != locaId)
                {
                    continue;
                }
                string rowPath = string.Create(CultureInfo.InvariantCulture, $"{TooltipList}[{rowIndex}].value");
                // The rows Kiln lists must be the list's own rows in order, or the index would point at another line.
                if (item.Get(rowPath).AsDouble != rows[rowIndex].Raw)
                {
                    Refuse(item, rowPath, $"it holds {item.Get(rowPath)}, not the {rows[rowIndex].Raw} Kiln lists there");
                    return double.NaN;
                }
                double game = Original(item, rowPath);
                PutNumber(item, rowPath, value => SpellRules.TooltipValue((long)value, multiplier), whole: true);
                return game;
            }
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(item, TooltipList, error.Message);
        }
        return double.NaN;
    }

    private void Put(GameDataEntry entry, string path, Action put)
    {
        try
        {
            put();
            _tally.InPlace++;
            _valuesInPlace++;
            _tally.Example ??= $"{entry.Name} {path} {entry.Original(path)} -> {entry.Get(path)}";
        }
        catch (Exception error) when (IsRefusal(error))
        {
            Refuse(entry, path, error.Message);
        }
    }

    // What Kiln throws for a path or a value it doesn't take.
    private static bool IsRefusal(Exception error)
    {
        return error is ArgumentException or KeyNotFoundException or InvalidOperationException;
    }

    // The log -----------------------------------------------------------------------------------------------------

    private void Begin(string name)
    {
        _tally = new Tally(name);
    }

    // One line per setting: what it is set to, what was found, how many values are in place, and the first of them as an example.
    private void End(string? found = null)
    {
        string line = _tally.Name + (found == null ? "" : ", " + found) + $"; {_tally.InPlace} values in place";
        if (_tally.Refused > 0)
        {
            line += $", {_tally.Refused} refused";
        }
        Log.Info(_tally.Example == null ? line : line + " (" + _tally.Example + ")");
    }

    private void Refuse(GameDataEntry entry, string path, string why)
    {
        _tally.Refused++;
        _valuesRefused++;
        Note($"{entry.Name} {path} refused: {why}");
    }

    private void Note(string message)
    {
        if (_refusalLines < MaxRefusalLines)
        {
            _refusalLines++;
            Log.Warn(message);
        }
    }
}
