using System;
using System.Threading;
using Kiln;

namespace AutoDoorsKiln;

// The settings window (Shift+F7, or the button on the mod's page of the Kiln menu): every setting in groups, distances in metres
// with - and + buttons, the on/off switch at the top. It is drawn on the render thread; a change is shown at once from a copy
// of the settings and written on the tick thread, where the mod reads them.
public sealed partial class AutoDoorsMod
{
    private const string ScreenTitle = "Auto Doors";
    private const float ScreenWidth = 470f;
    private const float ScreenHeight = 650f;
    private const int ShiftSteps = 5;
    private static readonly DoorSettings DefaultSettings = new();

    private UiScreen? _screen;
    private DoorSettings _draft = new();
    private int _pendingWrites;
    private double _lastTickAt = -10;

    private void CreateSettingsScreen()
    {
        _screen = Ui.Screen(ScreenTitle, DrawSettingsScreen,
            new UiScreenOptions { Width = ScreenWidth, Height = ScreenHeight, DimBackground = false, CloseButton = true, CloseOnEscape = true });
        _bindings.Add(_screen);
        _bindings.Add(KeyBindings.Register("auto-doors-kiln.settings", "Shift+F7", () => _screen?.Toggle(),
            "Auto Doors: Settings Window", Context.Info.Name));
        if (Ui.AddConfigPage(Context.Info.Id, DrawConfigPage) is { } page) _bindings.Add(page);
    }

    // Under Kiln's own controls on the mod's page of the Kiln menu.
    private void DrawConfigPage(UiDraw ui)
    {
        if (ui.Button("Open Settings Window", 0, 0)) _screen?.Open();
        ui.SameLine(0, -1);
        ui.TextDisabled("Shift + F7 In Game");
    }

    // Render thread. Changes go through Change: the copy shows them at once, the tick thread stores them.
    private void Change(Action<DoorSettings> edit)
    {
        edit(_draft);
        Interlocked.Increment(ref _pendingWrites);
        Context.Scheduler.Post(() =>
        {
            try
            {
                if (_settings == null) return;
                edit(_settings.Value);
                _settings.Save();
            }
            catch (Exception ex)
            {
                Log.Warn($"auto doors: saving a setting failed: {ex.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _pendingWrites);
            }
        });
    }

    private void DrawSettingsScreen(UiDraw ui)
    {
        // The stored values, unless a change is still on its way (then the copy already holds it).
        if (Volatile.Read(ref _pendingWrites) == 0) _draft = S.Clone();
        var s = _draft;
        bool shift = (ui.HeldMods & KeyMods.Shift) != 0;

        bool on = s.Enabled;
        if (ui.Checkbox("Mod Enabled", ref on)) Change(x => x.Enabled = on);
        ui.Tooltip("Doors open and close by themselves. Off: every door stays as it is until you use it.");
        if (Now - _lastTickAt > 2) ui.TextDisabled("No World Loaded");

        ui.Spacing();
        ui.Separator("Where");
        Toggle(ui, "Bases Only", s.OnlyInsideBases, (x, v) => x.OnlyInsideBases = v,
            "Only doors inside a flame altar's area open and close by themselves. Off: doors everywhere do. Door modes, their key and the label are for doors in your base either way.");
        Toggle(ui, "Bypass Locked Doors", s.BypassLockedDoors, (x, v) => x.BypassLockedDoors = v,
            "Doors that need a lockpick or a key open by themselves too, which unlocks them for good. Off: they stay shut until you pick or unlock them.");

        ui.Spacing();
        ui.Separator("Who Opens Doors");
        Toggle(ui, "Players", s.OpenForPlayers, (x, v) => x.OpenForPlayers = v, "You and the players in your world.");
        Toggle(ui, "Survivors", s.OpenForSurvivors, (x, v) => x.OpenForSurvivors = v, "Survivors and workshop NPCs as they walk about the base.");
        Toggle(ui, "Build Camera", s.OpenForBuildCamera, (x, v) => x.OpenForBuildCamera = v, "The free camera of build mode, swinging the door away from it.");
        Toggle(ui, "Animals", s.OpenForAnimals, (x, v) => x.OpenForAnimals = v, "Farm animals and pets. They may wander out.");
        Toggle(ui, "Line of Sight", s.LineOfSight, (x, v) => x.LineOfSight = v,
            "A door opens only for someone who can see it, not through a wall, a floor or another closed door. The build camera opens doors without it.");

        ui.Spacing();
        ui.Separator("Distances");
        var metres = (Func<double, string>)(m => $"{m:0.0} m");
        int steps = shift ? ShiftSteps : 1;
        double step = steps * DoorRules.Step;
        Number(ui, "open", "Open Distance", s.OpenDistance, DefaultSettings.OpenDistance, metres, step, x => x.OpenDistance, (x, v) =>
        {
            x.OpenDistance = Math.Clamp(v, DoorRules.MinDistance, DoorRules.MaxOpenDistance);
            x.CloseDistance = Math.Max(x.CloseDistance, x.OpenDistance);
        }, "How close someone has to come, along the ground, for a door to open.");
        Number(ui, "close", "Close Distance", s.CloseDistance, DefaultSettings.CloseDistance, metres, step, x => x.CloseDistance,
            (x, v) => x.CloseDistance = Math.Clamp(v, x.OpenDistance, DoorRules.MaxCloseDistance),
            "A door closes once everyone is farther than this. Never less than the open distance.");
        Number(ui, "height", "Height Reach", s.HeightReach, DefaultSettings.HeightReach, metres, step, x => x.HeightReach,
            (x, v) => x.HeightReach = Math.Clamp(v, DoorRules.MinHeightReach, DoorRules.MaxHeightReach),
            "Someone farther than this above or below a door, on another floor, neither opens it nor keeps it open.");
        Number(ui, "delay", "Close Delay", s.CloseDelaySeconds, 0, sec => $"{sec:0} s", steps, x => x.CloseDelaySeconds,
            (x, v) => x.CloseDelaySeconds = (int)Math.Clamp(Math.Round(v), 0, 30),
            "How long a door stays open after everyone has left.");

        ui.Spacing();
        ui.Separator("Doors Used By Hand");
        Toggle(ui, "Respect Hand Toggles", s.RespectHandToggles, (x, v) => x.RespectHandToggles = v,
            "A door you open or close by hand stays that way while you are near it, then works on its own again once everyone has left.");
        Toggle(ui, "Close Doors Opened By Hand", s.CloseDoorsOpenedByHand, (x, v) => x.CloseDoorsOpenedByHand = v,
            "A door someone opened by hand closes too once everyone has left. Off: only doors the mod opened close by themselves.");

        ui.Spacing();
        ui.Separator("On Screen");
        Toggle(ui, "Door Label", s.DoorLabel, (x, v) => x.DoorLabel = v,
            "Looking at a door in your base shows its mode under the crosshair (Players, Players & Survivors or Manual); nothing for Everyone.");
        Toggle(ui, "Messages", s.Toasts, (x, v) => x.Toasts = v, "A message on screen when the Door Mode key changes a door's mode.");

        ui.Spacing();
        ui.Separator("Debug");
        Toggle(ui, "Timing Log", s.TimingLog, (x, v) => x.TimingLog = v, "Writes each part's time to kiln.log every 30 s.");

        ui.Spacing();
        ui.Separator();
        ui.TextDisabled("Door Mode: Shift + Middle Mouse / LB + Y");
        ui.TextDisabled("Settings: Shift + F7");
        ui.Spacing();
        if (ui.Button("Defaults", 0, 0))
        {
            Change(x =>
            {
                var d = new DoorSettings { Enabled = x.Enabled };
                x.OpenDistance = d.OpenDistance; x.CloseDistance = d.CloseDistance; x.HeightReach = d.HeightReach;
                x.CloseDelaySeconds = d.CloseDelaySeconds; x.OnlyInsideBases = d.OnlyInsideBases; x.BypassLockedDoors = d.BypassLockedDoors;
                x.OpenForPlayers = d.OpenForPlayers; x.OpenForSurvivors = d.OpenForSurvivors; x.OpenForBuildCamera = d.OpenForBuildCamera;
                x.OpenForAnimals = d.OpenForAnimals; x.LineOfSight = d.LineOfSight; x.CloseDoorsOpenedByHand = d.CloseDoorsOpenedByHand;
                x.RespectHandToggles = d.RespectHandToggles; x.DoorLabel = d.DoorLabel; x.Toasts = d.Toasts;
                x.TimingLog = d.TimingLog;
            });
        }
        ui.Tooltip("Every setting back to its default, except on/off. Door modes are kept.");
        ui.SameLine(0, -1);
        if (ui.Button("Close", 0, 0)) ui.CloseScreen();
    }

    private void Toggle(UiDraw ui, string label, bool value, Action<DoorSettings, bool> set, string tip)
    {
        bool v = value;
        if (ui.Checkbox(label, ref v)) Change(x => set(x, v));
        ui.Tooltip(tip);
    }

    // [-] value [+] label: the value in the look's accent colour while it is not the default.
    // A value with [-] and [+] buttons. Values move on a grid of 0.1 (rounded, so repeated steps don't drift).
    private void Number(UiDraw ui, string id, string label, double value, double def, Func<double, string> format, double step,
        Func<DoorSettings, double> get, Action<DoorSettings, double> set, string tip)
    {
        tip += $" Hold Shift for {ShiftSteps} steps at a time.";
        using var scope = ui.Id(id);
        float size = (float)Math.Ceiling(ui.MeasureText("X", 0).Height * 1.5f);
        float gap = (float)Math.Ceiling(size * 0.3f);
        float valueWidth = ui.MeasureText("10.0 m", 0).Width + 2 * gap;
        float left = ui.Cursor.X;
        if (ui.Button("-", size, size)) Change(x => set(x, Math.Round(get(x) - step, 1)));
        ui.Tooltip(tip);
        string text = format(value);
        ui.SameLine(left + size + gap + (float)Math.Floor((valueWidth - ui.MeasureText(text, 0).Width) / 2), -1);
        if (Math.Abs(value - def) < 0.001) ui.Text(text); else ui.Text(ui.Palette.Accent, text);
        ui.Tooltip(tip);
        ui.SameLine(left + size + 2 * gap + valueWidth, -1);
        if (ui.Button("+", size, size)) Change(x => set(x, Math.Round(get(x) + step, 1)));
        ui.Tooltip(tip);
        ui.SameLine(0, 2 * gap);
        ui.Text(label);
        ui.Tooltip(tip);
    }
}
