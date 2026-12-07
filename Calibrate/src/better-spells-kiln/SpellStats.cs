using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using Kiln;

namespace BetterSpells;

// The Spell Stats window (1.6.0): beside the settings window, the numbers of the chosen spell as Kiln's combat preview works them out
// (CombatPreview.PreviewSpell, Kiln 0.2.0-dev.32.25, KILNX034) for the player's staff, with this mod's settings in place. The preview
// runs on the world's thread (server side, so only in a world this game hosts) and hands the render side one finished StatsResult.
#pragma warning disable KILNX034
public sealed partial class BetterSpellsMod
{
    private const string StatsTitle = "Spell Stats";
    private const string StatsPlacementId = "stats";
    private const float StatsWidth = 300f;
    private const long StatsRefreshMilliseconds = 500;
    private static readonly Regex VariantName = new Regex(@"_lvl(\d+)(_Eternal)?", RegexOptions.CultureInvariant);

    // One spell item of a row (a tier or an Eternal version), with what the window calls it.
    private sealed record SpellVariant(uint Item, string Label, int Level);

    // What one preview gave, ready to draw: a header, the lines (label, value, tooltip) and the effects the hit puts on.
    // Gap: Kiln's reason when it gave no number (the value is then a dash, or this mod's estimate marked with "~").
    private sealed record StatsLine(string Label, string Value, string? Tip, string? Gap = null);

    private sealed record StatsResult(int Row, uint Spell, string? Message, string Staff, IReadOnlyList<StatsLine> Lines,
        IReadOnlyList<StatsLine> Effects);

    private UiWindow? _statsWindow;
    // The spell items of each settings-window row, lowest level first; found with the row icons on the world's thread.
    private volatile SpellVariant[][] _rowVariants = new SpellVariant[SpellCatalog.WindowSpells.Count][];
    // The player's choice of item per row (render side only); a row without one shows the equipped spell's item, else the highest.
    private readonly Dictionary<int, uint> _variantChoice = new Dictionary<int, uint>();
    private volatile StatsResult? _statsResult;
    // The row and chosen item (0: none) the render side asks for, packed, and when it last asked.
    private long _statsRequest = -1;
    private long _statsAskedAt;
    private int _statsQueued;
    // The window was shown by this mod and drew since; closed by the player after that, it stays closed until the settings window
    // opens again.
    private bool _statsShown;
    private volatile bool _statsDrawn;
    private bool _statsDismissed;
    private bool _statsUnavailableLogged;
    // The staff of the last preview that worked: used while the player holds something else.
    private ItemInstanceRef _lastStaff = ItemInstanceRef.None;
    private bool _rangedSlotLogged;
    private readonly HashSet<string> _loggedGaps = new HashSet<string>(StringComparer.Ordinal);

    // Kiln 0.2.0-dev.31.16's docking: on an older Kiln this throws MissingMethodException and the stats window stays away.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void MakeStatsWindow()
    {
        _statsWindow = Ui.Window(StatsTitle, DrawStatsWindow, new UiWindowOptions
        {
            Interactive = true,
            StartOpen = false,
            AutoResize = true,
            Width = StatsWidth,
            PlacementId = StatsPlacementId,
        });
        // Grimoire docks to the right of the settings window, so the stats go to its left.
        UiWindowHandle? settings = Ui.FindWindow(Context.Info.Id, WindowPlacementId);
        if (settings != null)
        {
            _statsWindow.DockTo(settings, DockSide.Left);
        }
    }

    private void TryMakeStatsWindow()
    {
        try
        {
            MakeStatsWindow();
        }
        catch (Exception error) when (error is MissingMethodException or TypeLoadException or InvalidOperationException or ArgumentException)
        {
            Log.Info($"the Spell Stats window is not available here: {error.Message}");
            _statsWindow?.Dispose();
            _statsWindow = null;
        }
    }

    // Called by the settings window's draw (render side) each frame: shows the stats window while a spell's card is shown on the
    // Spells tab, hides it otherwise.
    private void FollowSettingsWindow(bool spellShown, int row)
    {
        UiWindow? stats = _statsWindow;
        if (stats == null)
        {
            return;
        }
        if (!spellShown)
        {
            if (stats.Open)
            {
                stats.Hide();
            }
            _statsShown = false;
            return;
        }
        uint choice = _variantChoice.TryGetValue(row, out uint chosen) ? chosen : 0;
        Interlocked.Exchange(ref _statsRequest, ((long)row << 32) | choice);
        if (stats.Open || _statsDismissed)
        {
            return;
        }
        if (_statsShown && _statsDrawn)
        {
            // It was open and is not: the player closed it.
            _statsDismissed = true;
            return;
        }
        if (!_statsShown)
        {
            _statsShown = true;
            _statsDrawn = false;
            stats.Show();
        }
    }

    // The settings window closed: the stats close with it and may open again next time.
    private void HideStatsWindow()
    {
        _statsWindow?.Hide();
        _statsShown = false;
        _statsDismissed = false;
    }

    private void DrawStatsWindow(UiDraw ui)
    {
        _statsDrawn = true;
        if (ui.KeyPressed(UiKey.Escape, claim: true))
        {
            HideWindow();
            return;
        }
        if (_window?.Open != true)
        {
            HideStatsWindow();
            return;
        }
        long request = Interlocked.Read(ref _statsRequest);
        int row = (int)(request >> 32);
        if (request < 0 || row < 0 || row >= SpellCatalog.WindowSpells.Count)
        {
            return;
        }
        AskForStats();
        WindowSpell spell = SpellCatalog.WindowSpells[row];
        float rowHeight = RowHeight * ui.Scale;
        float textHeight = ui.MeasureText("X").Height;
        float gap = textHeight * 0.35f;

        StatsResult? result = _statsResult;
        bool current = result != null && result.Row == row;
        uint icon = current && result!.Spell != 0 ? result.Spell : row < _rowIconItems.Length ? _rowIconItems[row] : 0;
        if (icon != 0)
        {
            ui.ItemIconTrimmed(new ItemId(icon), rowHeight);
            ui.SameLine(0f, gap);
        }
        DrawRowText(ui, spell.Spell, ui.MeasureText(spell.Spell).Width, rowHeight, false, null);

        SpellVariant[]? variants = row < _rowVariants.Length ? _rowVariants[row] : null;
        if (variants != null && variants.Length > 1)
        {
            int index = current ? Array.FindIndex(variants, variant => variant.Item == result!.Spell) : -1;
            int shownIndex = Math.Max(index, 0);
            ui.NextItemWidth(-1f);
            if (ui.Combo("##statsVariant", ref shownIndex, variants.Select(variant => variant.Label).ToArray()) && shownIndex != index)
            {
                _variantChoice[row] = variants[shownIndex].Item;
                Interlocked.Exchange(ref _statsRequest, ((long)row << 32) | variants[shownIndex].Item);
                Interlocked.Exchange(ref _statsAskedAt, 0);
                AskForStats();
            }
            ui.Tooltip("The spell's level to show. Without a choice, the equipped spell's when it is this one, else the highest.");
        }
        ui.Separator();
        if (!current)
        {
            ui.TextDisabled("Working out the numbers...");
            return;
        }
        if (result!.Message != null)
        {
            ui.TextWrapped(result.Message);
            return;
        }
        ui.TextDisabled(result.Staff);
        float labelWidth = 0f;
        foreach (StatsLine line in result.Lines.Concat(result.Effects))
        {
            labelWidth = Math.Max(labelWidth, ui.MeasureText(line.Label).Width);
        }
        labelWidth += textHeight;
        foreach (StatsLine line in result.Lines)
        {
            DrawStatsLine(ui, line, labelWidth, rowHeight, gap);
        }
        if (result.Effects.Count > 0)
        {
            ui.Separator("Effects");
            foreach (StatsLine line in result.Effects)
            {
                DrawStatsLine(ui, line, labelWidth, rowHeight, gap);
            }
        }
        if (_options?.Debug == true)
        {
            DrawKilnReasons(ui, result);
        }
        ui.Separator();
        ui.TextDisabled("On a target without armour or weakness.");
        ui.Tooltip("Kiln's combat preview: your staff, gear, skills and effects, with this mod's settings. A dash is a number Kiln can't work out exactly, and a ~ is Calibrate's own estimate in its place; hover either for why.");
    }

    // Debug Mode (Settings tab): Kiln's reason for each dash, the lines with the same reason together.
    private static void DrawKilnReasons(UiDraw ui, StatsResult result)
    {
        var reasons = result.Lines.Concat(result.Effects).Where(line => line.Gap != null)
            .GroupBy(line => line.Gap!, StringComparer.Ordinal).ToList();
        if (reasons.Count == 0)
        {
            return;
        }
        ui.Separator("Kiln Reasons");
        foreach (var reason in reasons)
        {
            string why = reason.Key.StartsWith(KilnCantPrefix, StringComparison.Ordinal) ? reason.Key[KilnCantPrefix.Length..] : reason.Key;
            ui.TextWrapped(string.Join(", ", reason.Select(line => line.Label)) + ": " + why);
        }
    }

    private void DrawStatsLine(UiDraw ui, StatsLine line, float labelWidth, float rowHeight, float gap)
    {
        DrawRowText(ui, line.Label, labelWidth, rowHeight, false, ui.Palette.TextMuted);
        ui.SameLine(0f, gap);
        DrawRowText(ui, line.Value, Math.Max(ui.MeasureText(line.Value).Width, 1f), rowHeight, false, null);
        if (line.Tip != null)
        {
            ui.Tooltip(line.Tip);
        }
    }

    // Render side: asks the world's thread for a fresh preview at most every half second while the window is drawn.
    private void AskForStats()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _statsAskedAt) < StatsRefreshMilliseconds || Interlocked.Exchange(ref _statsQueued, 1) == 1)
        {
            return;
        }
        Interlocked.Exchange(ref _statsAskedAt, now);
        Context.Scheduler.Post(() =>
        {
            try
            {
                long request = Interlocked.Read(ref _statsRequest);
                _statsResult = ComputeStats((int)(request >> 32), (uint)(request & 0xffffffff));
            }
            catch (Exception error) when (error is MissingMethodException or TypeLoadException)
            {
                int row = (int)(Interlocked.Read(ref _statsRequest) >> 32);
                _statsResult = Note(row, 0, "This Kiln has no spell preview yet: update Kiln (0.2.0-dev.32.25 or newer).");
                if (!_statsUnavailableLogged)
                {
                    _statsUnavailableLogged = true;
                    Log.Info($"the Spell Stats window has no numbers on this Kiln: {error.Message}");
                }
            }
            catch (Exception error)
            {
                int row = (int)(Interlocked.Read(ref _statsRequest) >> 32);
                _statsResult = Note(row, 0, "The numbers could not be worked out (see kiln.log).");
                if (!_statsUnavailableLogged)
                {
                    _statsUnavailableLogged = true;
                    Log.Warn($"Spell Stats: {error}");
                }
            }
            finally
            {
                Interlocked.Exchange(ref _statsQueued, 0);
            }
        });
    }

    private static StatsResult Note(int row, uint spell, string message) =>
        new StatsResult(row, spell, message, "", Array.Empty<StatsLine>(), Array.Empty<StatsLine>());

    // World's thread. Only Kiln 0.2.0-dev.32.25 members are used from here on.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private StatsResult ComputeStats(int row, uint chosen)
    {
        SpellVariant[]? variants = row >= 0 && row < _rowVariants.Length ? _rowVariants[row] : null;
        if (variants == null || variants.Length == 0)
        {
            return Note(row, 0, "No spell item found for this card.");
        }
        if (!Client.IsHosting)
        {
            return Note(row, variants[^1].Item, "Spell stats are only worked out in a world you host (single player or as the host).");
        }
        EntityId player = Client.LocalPlayer;
        if (player.IsNone)
        {
            return Note(row, variants[^1].Item, "Waiting for your character.");
        }
        uint spell = chosen;
        if (spell == 0 || !variants.Any(variant => variant.Item == spell))
        {
            uint equipped = Kiln.Items.Equipped(player, EquipmentSlot.Spell).Item.Value;
            spell = variants.Any(variant => variant.Item == equipped) ? equipped : variants[^1].Item;
        }

        CombatPreviewContext? context = CombatPreview.Context(player);
        if (context == null)
        {
            return Note(row, spell, "Your character can't be read right now.");
        }
        // The staff in hand, else the equipped ranged weapon (the staff the hotbar would draw), else the last one that worked.
        ItemInstanceRef held = Kiln.Items.Held(player);
        ItemInstanceRef equippedStaff = EquippedRanged(player);
        SpellCombatPreview? preview = null;
        foreach (ItemInstanceRef staff in new[] { held, equippedStaff, _lastStaff })
        {
            if (staff.IsNone)
            {
                continue;
            }
            SpellCombatPreview attempt = Preview(player, staff, spell, ref context);
            if (attempt.Ok)
            {
                _lastStaff = staff;
                preview = attempt;
                break;
            }
            if (attempt.Status is SpellPreviewStatus.StaleStaff or SpellPreviewStatus.NotOwned && staff == _lastStaff)
            {
                _lastStaff = ItemInstanceRef.None;
            }
            if (attempt.Status is not (SpellPreviewStatus.NotAStaff or SpellPreviewStatus.StaleStaff or SpellPreviewStatus.NotOwned))
            {
                return Note(row, spell, attempt.Reason ?? attempt.Status.ToString());
            }
        }
        if (preview == null)
        {
            return Note(row, spell, "Equip or hold a staff to see this spell's numbers with it.");
        }
        StatsResult result = WithEstimates(Describe(row, preview), preview);
        LogGaps(preview, result);
        return result;
    }

    private ItemInstanceRef EquippedRanged(EntityId player)
    {
        try
        {
            return Kiln.Items.Equipped(player, EquipmentSlot.RangedWeapon);
        }
        catch (KilnUnavailableException error)
        {
            if (!_rangedSlotLogged)
            {
                _rangedSlotLogged = true;
                Log.Info($"Spell Stats: the equipped ranged weapon can't be read: {error.Message}");
            }
            return ItemInstanceRef.None;
        }
    }

    // Each distinct set of reasons Kiln gave for numbers it left out, once per spell item and staff, so a dash can be explained.
    private void LogGaps(SpellCombatPreview p, StatsResult result)
    {
        var gaps = result.Lines.Concat(result.Effects).Where(line => line.Gap != null)
            .Select(line => line.Label + ": " + line.Gap).ToList();
        if (gaps.Count == 0)
        {
            return;
        }
        string message = $"Spell Stats: {p.SpellDisplayName} ({p.Spell}) with {p.StaffDisplayName}: " + string.Join(" | ", gaps);
        if (_loggedGaps.Count < 200 && _loggedGaps.Add(message))
        {
            Log.Info(message);
        }
    }

    private static SpellCombatPreview Preview(EntityId player, ItemInstanceRef staff, uint spell, ref CombatPreviewContext context)
    {
        SpellCombatPreview preview = CombatPreview.PreviewSpell(player, staff, new ItemId(spell), 0, SpellTargetProfile.Neutral, context.Revision);
        if (preview.Status == SpellPreviewStatus.StaleContext)
        {
            context = CombatPreview.Context(player) ?? context;
            preview = CombatPreview.PreviewSpell(player, staff, new ItemId(spell), 0, SpellTargetProfile.Neutral, context.Revision);
        }
        return preview;
    }

    private static StatsResult Describe(int row, SpellCombatPreview p)
    {
        var lines = new List<StatsLine>
        {
            Range("Hit", p.Hit, p.HitMax),
            Range("Critical Hit", p.CritDamage, p.CritDamageMax),
            Value("Crit Chance", p.CritProbability, value => value.ToString("P0", CultureInfo.InvariantCulture)),
            Value("Hits Per Cast", p.HitsPerCast, value => value.ToString("0.##", CultureInfo.InvariantCulture)),
            Value("Damage Per Cast", p.ExpectedDamagePerCycle, value => value.ToString("0", CultureInfo.InvariantCulture)),
            Value("Charge Time", p.ChargeTime, Seconds),
            Value("Fire Time", p.FireTime, Seconds),
            Value("Damage Per Second", p.DamagePerSecond, value => value.ToString("0", CultureInfo.InvariantCulture)),
        };
        if (p.HitDamage.Count > 0)
        {
            string parts = string.Join(", ", p.HitDamage.Where(part => part.Damage > 0)
                .Select(part => string.Create(CultureInfo.InvariantCulture, $"{part.Kind} {part.Damage:0}")));
            lines.Add(new StatsLine("Base Damage", parts.Length == 0 ? "-" : parts,
                "The hit's damage by kind before your attributes and critical hits: the staff's power plus the spell's, times their shares."));
        }
        var effects = new List<StatsLine>();
        foreach (SpellAppliedEffect effect in p.Applied)
        {
            string kind = effect.Kind switch
            {
                SpellAppliedEffectKind.Periodic => "Damage over time",
                SpellAppliedEffectKind.Buff => "On you",
                _ => "On the target",
            };
            string value = effect.Duration.Known ? Seconds(effect.Duration.Value!.Value) : "-";
            if (effect.DamagePerTick.Known && effect.TickInterval.Known)
            {
                value += string.Create(CultureInfo.InvariantCulture, $", {effect.DamagePerTick.Value:0} every {Seconds(effect.TickInterval.Value!.Value)}");
            }
            string tip = effect.Duration.Known ? kind + "." : $"{kind}. Duration: {effect.Duration.Why}.";
            effects.Add(new StatsLine(effect.DisplayName, value, tip, effect.Duration.Known ? null : Why(effect.Duration)));
        }
        string staff = string.Create(CultureInfo.InvariantCulture, $"{p.SpellDisplayName} (Level {p.SpellLevel}) with {p.StaffDisplayName} (Level {p.StaffLevel})");
        return new StatsResult(row, p.Spell.Value, null, staff, lines, effects);
    }

    // World's thread. Where Kiln gave no number for Hit, Charge Time or Fire Time, this mod's own estimate, marked "~": the hit's base
    // damage (Kiln's own, before attributes, critical hits and resistances), and the longer of the staff's and the spell item's own
    // Charge Time (config 0x579b2657) and cast time (0x41a7d373), with this mod's Cast Time in place but without perks, skills or
    // effects that change them (Kiln's cast builder takes the longer one and multiplies it by the caster's modifier).
    private static StatsResult WithEstimates(StatsResult result, SpellCombatPreview p)
    {
        if (result.Message != null)
        {
            return result;
        }
        double baseDamage = p.BaseHitDamage.Known ? p.BaseHitDamage.Value!.Value : p.HitDamage.Sum(part => (double)part.Damage);
        double? charge = ItemTime(p, SpellCatalog.ChargeTimePath);
        double? fire = ItemTime(p, SpellCatalog.CastLockPath);
        CritStats? crit = ReadCrit(p.Actor);
        double? critChance = crit is { } c ? Math.Clamp(c.ChanceFor(false, false, true, false), 0, 1) : null;
        double? critFactor = crit is { } f && f.DamageMod > 0 ? f.DamageMod : null;
        var lines = result.Lines.Select(line =>
        {
            if (line.Value != "-" || line.Gap == null)
            {
                return line;
            }
            return line.Label switch
            {
                "Hit" when baseDamage > 0 => Estimate(line, baseDamage.ToString("0", CultureInfo.InvariantCulture),
                    "The hit's base damage (staff and spell), before your attributes, critical hits and the target."),
                "Charge Time" when charge != null => Estimate(line, Seconds(charge.Value),
                    "The longer of the staff's and the spell's own Charge Time, with this mod's Cast Time, before perks, skills and effects."),
                "Crit Chance" when critChance != null => Estimate(line, critChance.Value.ToString("P0", CultureInfo.InvariantCulture),
                    "Your character's critical chance for a magic hit, as the game has it now (gear, skills and effects; a staff's perks only while it is held)."),
                "Critical Hit" when critFactor != null && baseDamage > 0 => Estimate(line, (baseDamage * critFactor.Value).ToString("0", CultureInfo.InvariantCulture),
                    "The hit's base damage times your character's critical damage factor, before your attributes and the target."),
                "Fire Time" when fire != null => Estimate(line, Seconds(fire.Value),
                    "The longer of the staff's and the spell's own cast time, before perks, skills and effects."),
                _ => line,
            };
        }).ToList();
        return result with { Lines = lines };
    }

    private static CritStats? ReadCrit(EntityId actor)
    {
        try
        {
            return Abilities.Crit(actor);
        }
        catch (KilnUnavailableException)
        {
            return null;
        }
    }

    private static StatsLine Estimate(StatsLine line, string value, string what) =>
        line with { Value = "~" + value, Tip = "Calibrate's estimate: " + what + " Kiln can't work it out exactly: " + line.Gap!.Replace(KilnCantPrefix, "") };

    // The longer of the staff's and the spell item's value of a time config, in seconds; null when neither has it.
    private static double? ItemTime(SpellCombatPreview p, string path)
    {
        double? longest = null;
        foreach (uint id in new[] { p.Staff.Item.Value, p.Spell.Value })
        {
            GameDataEntry? entry = id == 0 ? null : Content.ItemData.Get(id);
            if (entry == null || !Has(entry, path))
            {
                continue;
            }
            double seconds = entry.Get(path).AsDouble;
            if (seconds > 0 && double.IsFinite(seconds))
            {
                longest = Math.Max(longest ?? 0, seconds);
            }
        }
        return longest;
    }

    private static string Seconds(double value) => value.ToString("0.##", CultureInfo.InvariantCulture) + " s";

    private static StatsLine Value(string label, PreviewValue value, Func<double, string> format) =>
        value.Known ? new StatsLine(label, format(value.Value!.Value), null) : new StatsLine(label, "-", Why(value), Why(value));

    private static StatsLine Range(string label, PreviewValue low, PreviewValue high)
    {
        if (!low.Known)
        {
            return new StatsLine(label, "-", Why(low), Why(low));
        }
        string text = low.Value!.Value.ToString("0", CultureInfo.InvariantCulture);
        if (high.Known && Math.Round(high.Value!.Value) != Math.Round(low.Value.Value))
        {
            text += " - " + high.Value.Value.ToString("0", CultureInfo.InvariantCulture);
        }
        return new StatsLine(label, text, null);
    }

    private const string KilnCantPrefix = "Kiln can't work this out exactly: ";

    private static string Why(PreviewValue value) =>
        value.Gap == PreviewGap.NotApplicable ? "Does not apply to this spell." : KilnCantPrefix + (value.Why ?? "no reason given") + ".";

    // World's thread, with the row icons: each row's spell items by level (an Eternal one after the plain one of its level).
    private SpellVariant[][] RowVariants()
    {
        var rows = new SpellVariant[SpellCatalog.WindowSpells.Count][];
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            Regex? pattern = SpellCatalog.WindowSpells[rowIndex].IconItem;
            if (pattern == null)
            {
                rows[rowIndex] = Array.Empty<SpellVariant>();
                continue;
            }
            rows[rowIndex] = _spellItems.Where(item => pattern.IsMatch(item.Name))
                .Select(item => Variant(item.Id, item.Name))
                .OrderBy(variant => variant.Level).ThenBy(variant => variant.Label, StringComparer.Ordinal)
                .ToArray();
        }
        return rows;
    }

    internal static (string Label, int Level) VariantLabel(string itemName)
    {
        Match match = VariantName.Match(itemName);
        if (!match.Success)
        {
            return (itemName, int.MaxValue);
        }
        int level = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        return ("Level " + level.ToString(CultureInfo.InvariantCulture) + (match.Groups[2].Success ? " Eternal" : ""), level);
    }

    private static SpellVariant Variant(uint item, string name)
    {
        (string label, int level) = VariantLabel(name);
        return new SpellVariant(item, label, level);
    }
}
#pragma warning restore KILNX034
