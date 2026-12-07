using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kiln;

namespace FocusGain;

/// <summary>
/// Focus Gain on Kiln (2.0.0; Shroudforge Lua mod tool-focus until 1.0.5). Every value is changed through Kiln's game data service as
/// this mod's layer over the game's own value: a setting at its neutral value gives the layer back, and unloading the mod gives back
/// all of them. Applies at every world load and at every settings change, on the tick thread.
/// <list type="bullet">
/// <item>Focus per hit: the Sint32 config 0x49aeed9a (1236200858, the hit programs' SpecialAbilityGain) in each item's impactValues.
/// Felling axes and pickaxes carry 3, weapons 3 to 5. One multiplier per kind (FocusRules.KindOf).</item>
/// <item>Felling Axe Special Range: the spin Attack_Player_Melee_SpecialAbility_WoodAxe_Chop_WhirlAttack hits 7 times with a
/// 3 x 3 x 0.5 m half-size box centred on the player; its x and y (width and height) are scaled, the thickness stays.</item>
/// <item>Special costs: SpecialAbilityCost (0x2de5f1f5) of the cost items Ability_SpecialAbility (weapons' specials, costOverride)
/// and Ability_SpecialAbility_Tools (felling axe and pickaxe specials), 100 each.</item>
/// <item>Focus On Kill: the killer player gets focus through the game's attribute code when an entity dies (server only).</item>
/// </list>
/// </summary>
public sealed class FocusGainMod : Mod
{
    private const string FocusPath = "impactValues.0x49aeed9a";
    private const string CostPath = "impactValues.0x2de5f1f5";
    private const string WeaponCostItem = "Ability_SpecialAbility";
    private const string ToolCostItem = "Ability_SpecialAbility_Tools";
    private const string SlotPath = "equipment.slot";
    private const string AnimationSetPath = "equipment.primaryAnimationSet";
    private const string SpinSequence = "Attack_Player_Melee_SpecialAbility_WoodAxe_Chop_WhirlAttack";
    // The spin's SpawnImpact events (7 in build 26430625); a few more are looked for in case an update adds hits.
    private const int MaxSpinHits = 16;
    private const int MaxRefusalLines = 10;

    private ModConfig<FocusSettings>? _settings;
    private bool _subscribed;
    private readonly object _applyLock = new object();
    private bool _applyQueued;
    private readonly HashSet<string> _pendingChanges = new HashSet<string>(StringComparer.Ordinal);
    private bool _waitingForWorldLogged;
    // The items that give focus per hit, found at each world load (a world load gives new entries).
    private List<(GameDataEntry Item, GearKind Kind)> _focusItems = new List<(GameDataEntry, GearKind)>();
    private int _refusalLines;
    private int _written;
    private int _refused;
    private int _killLines;

    public override void OnLoad()
    {
        _settings = Config.Register<FocusSettings>(ConfigKind.Common, null);
        if (!Content.Available || !Content.GameDataAvailable)
        {
            Log.Warn($"loaded {Context.Info.Version}, but it can't change focus here: Kiln's content and game data services are not both available");
            return;
        }
        _settings.Changed += OnSettingsChanged;
        _subscribed = true;
        // Runs at every world load, after Kiln has put the game's data in place.
        Content.OnReady(_ =>
        {
            _focusItems.Clear();
            Apply("world loaded");
        });
        Log.Info($"loaded {Context.Info.Version}: settings in the Kiln menu (Mods, {Context.Info.Name})");
    }

    public override void OnUnload()
    {
        if (_subscribed && _settings != null)
        {
            _settings.Changed -= OnSettingsChanged;
            _subscribed = false;
        }
    }

    // Settings ------------------------------------------------------------------------------------------------------------------

    // A setting changed in the Kiln menu or in the file. Kiln's game data may only be changed on the world's own thread.
    private void OnSettingsChanged(ConfigChangedEvent change)
    {
        lock (_applyLock)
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
            lock (_applyLock)
            {
                reason = "settings changed (" + string.Join(", ", _pendingChanges) + ")";
                _pendingChanges.Clear();
                _applyQueued = false;
            }
            Apply(reason);
        });
    }

    private FocusSettings Settings => _settings?.Value ?? new FocusSettings();

    private double Multiplier(GearKind kind)
    {
        FocusSettings settings = Settings;
        double value = kind switch
        {
            GearKind.FellingAxe => settings.FellingAxeFocusMultiplier,
            GearKind.Pickaxe => settings.PickaxeFocusMultiplier,
            GearKind.Bow => settings.BowFocusMultiplier,
            GearKind.Magic => settings.MagicFocusMultiplier,
            GearKind.Unarmed => settings.UnarmedFocusMultiplier,
            _ => settings.MeleeFocusMultiplier,
        };
        return FocusRules.Clamp(value, FocusRules.MinMultiplier, FocusRules.MaxMultiplier);
    }

    // Applying ------------------------------------------------------------------------------------------------------------------

    private void Apply(string reason)
    {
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
        _refusalLines = 0;
        _written = 0;
        _refused = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            ApplyFocus();
            ApplySpinRange();
            ApplyCosts();
        }
        catch (Exception error)
        {
            Log.Error($"{reason}: stopped by {error.GetType().Name}: {error.Message}");
            return;
        }
        Log.Info($"{reason}: {_written} values written, {_refused} refused, in {watch.ElapsedMilliseconds} ms");
    }

    private void FindFocusItems()
    {
        var found = new List<(GameDataEntry, GearKind)>();
        foreach (GameDataEntry item in Content.ItemData)
        {
            if (!Has(item, FocusPath))
            {
                continue;
            }
            string? slot = NameAt(item, SlotPath);
            string? animationSet = NameAt(item, AnimationSetPath);
            found.Add((item, FocusRules.KindOf(item.Name, slot, animationSet)));
        }
        _focusItems = found;
    }

    private void ApplyFocus()
    {
        if (_focusItems.Count == 0)
        {
            FindFocusItems();
        }
        // Per kind: how many items, and each game value with what it became.
        var lines = new SortedDictionary<GearKind, SortedDictionary<long, (long Now, int Count)>>();
        foreach ((GameDataEntry item, GearKind kind) in _focusItems)
        {
            double multiplier = Multiplier(kind);
            long game = 0;
            long now = 0;
            bool done = Put(item, FocusPath, () =>
            {
                game = item.Original(FocusPath).Integer;
                now = FocusRules.Focus(game, multiplier);
                PutWhole(item, FocusPath, game, now);
            });
            if (!done)
            {
                continue;
            }
            if (!lines.TryGetValue(kind, out var values))
            {
                values = new SortedDictionary<long, (long, int)>();
                lines[kind] = values;
            }
            values[game] = values.TryGetValue(game, out var seen) ? (now, seen.Count + 1) : (now, 1);
        }
        var parts = new List<string>();
        foreach (var (kind, values) in lines)
        {
            int count = values.Values.Sum(value => value.Count);
            string changes = string.Join(", ", values.Select(value => $"{value.Key} -> {value.Value.Now}"));
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{FocusRules.Label(kind)} x{Multiplier(kind):0.##} ({count} items: {changes})"));
        }
        Log.Info("focus per hit: " + (parts.Count == 0 ? "no items with focus per hit found" : string.Join("; ", parts)));
    }

    // The felling axe spin: every box hit's width and height times the setting, and a new physics shape key for that size.
    private void ApplySpinRange()
    {
        double multiplier = FocusRules.Clamp(Settings.FellingAxeSpecialRange, FocusRules.MinRange, FocusRules.MaxRange);
        GameDataEntry? spin = Content.Sequences.Get(SpinSequence);
        if (spin == null)
        {
            Log.Warn($"felling axe special range: {SpinSequence} is not in this world's data");
            return;
        }
        int hits = 0;
        double gameReach = double.NaN;
        double newReach = double.NaN;
        for (int index = 0; index < MaxSpinHits; index++)
        {
            string collider = string.Create(CultureInfo.InvariantCulture, $"events[SpawnImpact#{index}].colliderData");
            string halfSize = collider + ".dataArray[0].shape.halfSize";
            if (!Has(spin, halfSize + ".x"))
            {
                if (index == 0)
                {
                    Log.Warn("felling axe special range: the spin has no box hit");
                }
                break;
            }
            foreach (string axis in new[] { ".x", ".y" })
            {
                string path = halfSize + axis;
                Put(spin, path, () =>
                {
                    double game = spin.Original(path).AsDouble;
                    PutNumber(spin, path, game, game * multiplier);
                    if (axis == ".x" && double.IsNaN(gameReach))
                    {
                        gameReach = game;
                        newReach = game * multiplier;
                    }
                });
            }
            // After the size, so the game never sees a new key with the old size.
            string? keyPath = FirstPresent(spin, collider + ".joltObjects[0].hash.value", collider + ".joltObjects[0].hash");
            if (keyPath != null)
            {
                Put(spin, keyPath, () =>
                {
                    long game = spin.Original(keyPath).Integer;
                    PutWhole(spin, keyPath, game, FocusRules.ShapeKey((uint)game, multiplier));
                });
            }
            hits++;
        }
        Log.Info(string.Create(CultureInfo.InvariantCulture,
            $"felling axe special range x{multiplier:0.##}: {hits} box hits, reach {gameReach:0.##} m -> {newReach:0.##} m"));
    }

    private void ApplyCosts()
    {
        PutCost(WeaponCostItem, Settings.WeaponSpecialCostMultiplier, "weapon specials");
        PutCost(ToolCostItem, Settings.ToolSpecialCostMultiplier, "tool specials");
    }

    private void PutCost(string itemName, double multiplier, string label)
    {
        multiplier = FocusRules.Clamp(multiplier, FocusRules.MinCost, FocusRules.MaxCost);
        GameDataEntry? item = Content.ItemData.Get(itemName);
        if (item == null || !Has(item, CostPath))
        {
            Log.Warn($"{label}: {itemName} or its SpecialAbilityCost is not in this world's data");
            return;
        }
        long game = 0;
        long now = 0;
        Put(item, CostPath, () =>
        {
            game = item.Original(CostPath).Integer;
            now = FocusRules.Cost(game, multiplier);
            PutWhole(item, CostPath, game, now);
        });
        Log.Info(string.Create(CultureInfo.InvariantCulture, $"{label} cost x{multiplier:0.##}: {game} -> {now} focus"));
    }

    // Focus On Kill -------------------------------------------------------------------------------------------------------------

    [Subscribe]
    private void OnDeath(EntityDeathEvent death)
    {
        try
        {
            int focus = Math.Clamp(Settings.FocusOnKill, 0, FocusRules.MaxFocusOnKill);
            if (focus <= 0 || death.IsPlayer || !death.Killer.IsPlayer || !Lifecycle.IsServerRunning || !Players.IsPlayer(death.Killer))
            {
                return;
            }
            bool added = Abilities.Attributes.Add(death.Killer, AbilityResource.SpecialAbility, focus);
            if (_killLines < 3)
            {
                _killLines++;
                Log.Info(added
                    ? $"focus on kill: +{focus} for player {death.Killer.Value} (now {Abilities.Attributes.Get(death.Killer, AbilityResource.SpecialAbility)?.ToString() ?? "?"})"
                    : $"focus on kill: player {death.Killer.Value} has no focus attribute");
            }
        }
        catch (Exception error)
        {
            if (_killLines < 3)
            {
                _killLines++;
                Log.Warn($"focus on kill: {error.GetType().Name}: {error.Message}");
            }
        }
    }

    // Game data helpers ---------------------------------------------------------------------------------------------------------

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

    private static string? FirstPresent(GameDataEntry entry, params string[] paths)
    {
        return paths.FirstOrDefault(path => Has(entry, path));
    }

    private static string? NameAt(GameDataEntry entry, string path)
    {
        try
        {
            ContentValue value = entry.Original(path);
            return value.Name ?? value.ToString();
        }
        catch (Exception error) when (IsRefusal(error))
        {
            return null;
        }
    }

    // A whole number: the game's own when the setting leaves it alone (the layer is taken off), the wanted one otherwise. Only a
    // value that changes is written.
    private void PutWhole(GameDataEntry entry, string path, long game, long wanted)
    {
        if (entry.Get(path).Integer == wanted)
        {
            return;
        }
        _written++;
        if (wanted == game)
        {
            entry.Reset(path);
        }
        else
        {
            entry.Set(path, wanted);
        }
    }

    private void PutNumber(GameDataEntry entry, string path, double game, double wanted)
    {
        if (FocusRules.Same(entry.Get(path).AsDouble, wanted))
        {
            return;
        }
        _written++;
        if (FocusRules.Same(wanted, game))
        {
            entry.Reset(path);
        }
        else
        {
            entry.Set(path, wanted);
        }
    }

    private bool Put(GameDataEntry entry, string path, Action put)
    {
        try
        {
            put();
            return true;
        }
        catch (Exception error) when (IsRefusal(error))
        {
            _refused++;
            if (_refusalLines < MaxRefusalLines)
            {
                _refusalLines++;
                Log.Warn($"{entry.Name} {path} refused: {error.Message}");
            }
            return false;
        }
    }

    // What Kiln throws for a path or a value it doesn't take.
    private static bool IsRefusal(Exception error)
    {
        return error is ArgumentException or KeyNotFoundException or InvalidOperationException;
    }
}
