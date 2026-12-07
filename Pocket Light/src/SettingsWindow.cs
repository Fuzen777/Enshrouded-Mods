using System;
using System.Collections.Generic;
using Kiln;

namespace PocketLight;

/// <summary>
/// Pocket Light's own settings window (Open Settings, Shift+F5 by default): every setting, with swatches for the color. It writes through the mod's
/// config (TrySet on Kiln's scheduler), so the Kiln menu, the file and the light follow at once. Kiln remembers where the window was and how big.
/// Escape closes it.
/// </summary>
internal sealed class SettingsWindow : IDisposable
{
    private const string Title = "Pocket Light";
    private const string PlacementId = "settings";
    private const float DefaultWidth = 520f;
    private const float DefaultHeight = 640f;

    // The widgets' smaller size, for a dense tool window.
    private static readonly UiWidgetOptions Compact = new() { Compact = true };

    private readonly ModConfig<LightSettings> _settings;
    private readonly Scheduler _scheduler;
    private readonly Logger _log;
    private readonly UiWindow _window;

    // Values shown before the config has them: a slider being dragged (written when the drag ends) and changes on their way to the config.
    private readonly object _pendingLock = new();
    private readonly Dictionary<string, object> _pending = [];
    // The color text while it is being typed, which may not be a color yet.
    private string _colorText = LightRules.DefaultColor;
    private bool _colorEditing;

    public SettingsWindow(ModConfig<LightSettings> settings, Scheduler scheduler, Logger log)
    {
        _settings = settings;
        _scheduler = scheduler;
        _log = log;
        _window = Ui.Window(Title, Draw, new UiWindowOptions
        {
            Interactive = true,
            StartOpen = false,
            Width = DefaultWidth,
            Height = DefaultHeight,
            PlacementId = PlacementId,
            RememberPlacement = true,
            // The world behind stays sharp: the window is for tuning the light while looking at it.
            Backdrop = false,
        });
    }

    public void Toggle()
    {
        if (_window.Open)
        {
            _window.Hide();
        }
        else
        {
            _window.Show();
        }
    }

    public void Show() => _window.Show();

    public void Dispose() => _window.Dispose();

    // The render thread, each frame the window is open.
    private void Draw(UiDraw ui)
    {
        if (ui.KeyPressed(UiKey.Escape, claim: true))
        {
            _window.Hide();
            return;
        }
        LightSettings current = _settings.Value;
        if (!UiWidgets.Available)
        {
            ui.TextWrapped("Kiln's widgets are not available here. The same settings are in the Kiln menu.");
            return;
        }

        // Where the content starts on screen once scrolled back to the top: the scrollbar's rail starts there.
        UiCursor start = ui.Cursor;
        float contentTop = start.ScreenY + start.ScrollY;

        ui.SectionDivider("Light");
        Toggle(ui, "Light On", LightRules.LightOnKey, current.LightOn);
        Slider(ui, "Brightness", LightRules.BrightnessKey, current.Brightness, LightRules.MinBrightness, LightRules.MaxBrightness, LightRules.BrightnessStep, "%.0f");
        Slider(ui, "Radius", LightRules.RadiusKey, current.RadiusMeters, LightRules.MinRadiusMeters, LightRules.MaxRadiusMeters, LightRules.RadiusStepMeters, "%.0f m");
        Slider(ui, "Flicker", LightRules.FlickerKey, current.Flicker, LightRules.MinFlicker, LightRules.MaxFlicker, LightRules.FlickerStep, "%.1f");
        Slider(ui, "Far Fade", LightRules.FarFadeKey, current.FarFadeMeters, LightRules.MinFarFadeMeters, LightRules.MaxFarFadeMeters, LightRules.FarFadeStepMeters, "%.0f m");

        ui.SectionDivider("Color");
        DrawColor(ui, current.Color);

        ui.SectionDivider("Position");
        Slider(ui, "Height", LightRules.HeightKey, current.HeightMeters, LightRules.MinHeightMeters, LightRules.MaxHeightMeters, LightRules.PositionStepMeters, "%.1f m");
        Slider(ui, "Forward", LightRules.ForwardKey, current.ForwardMeters, LightRules.MinForwardMeters, LightRules.MaxForwardMeters, LightRules.PositionStepMeters, "%.1f m");

        ui.SectionDivider("Extras");
        Toggle(ui, "Area Light", LightRules.AreaLightKey, current.AreaLight);
        ui.Tooltip("25 soft lights round you, fixed to the world");
        Slider(ui, "Area Height", LightRules.AreaHeightKey, current.AreaHeightMeters, LightRules.MinAreaHeightMeters, LightRules.MaxAreaHeightMeters, LightRules.AreaHeightStepMeters, "%.1f m");
        Slider(ui, "Area Brightness", LightRules.AreaBrightnessKey, current.AreaBrightness, LightRules.MinAreaBrightnessPercent, LightRules.MaxAreaBrightnessPercent, LightRules.AreaBrightnessStepPercent, "%.0f%%");
        Toggle(ui, "Dusk to Dawn", LightRules.DuskToDawnKey, current.DuskToDawn);
        ui.Tooltip("On at dusk, off once it is light again");
        Toggle(ui, "Off in Shroud", LightRules.OffInShroudKey, current.OffInShroud);
        ui.Tooltip("Off on entering the Shroud, on again on leaving");
        Toggle(ui, "Off in Bases", LightRules.OffInBasesKey, current.OffInBases);
        ui.Tooltip("Off on entering a base, on again on leaving");

        DrawScrollbar(ui, contentTop);
    }

    // The game look hides the window's own scrollbar, so nothing showed that more settings were below. A thin rail with a thumb on the
    // window's right edge, while the content is taller than the window: the thumb's length is the visible share, its place the scroll.
    private static void DrawScrollbar(UiDraw ui, float contentTop)
    {
        UiCursor end = ui.Cursor;
        if (end.ScrollMaxY <= 0f)
        {
            return;
        }
        (float x, float y, float width, float height) = ui.WindowRect;
        float edge = 6f * ui.Scale;
        float railWidth = 4f * ui.Scale;
        float railRight = x + width - edge;
        float railTop = Math.Max(contentTop, y);
        float railBottom = y + height - edge;
        float railHeight = railBottom - railTop;
        if (railHeight <= railWidth * 4f)
        {
            return;
        }
        float visible = railHeight / (railHeight + end.ScrollMaxY);
        float thumbHeight = Math.Max(railWidth * 4f, railHeight * visible);
        float thumbTop = railTop + (railHeight - thumbHeight) * Math.Clamp(end.ScrollY / end.ScrollMaxY, 0f, 1f);
        Color muted = ui.Palette.TextMuted;
        ui.DrawRect(UiLayer.Window, railRight - railWidth, railTop, railRight, railBottom, new Color(muted.R, muted.G, muted.B, 60), railWidth / 2f);
        ui.DrawRect(UiLayer.Window, railRight - railWidth, thumbTop, railRight, thumbTop + thumbHeight, ui.Palette.Accent, railWidth / 2f);
    }

    private void Toggle(UiDraw ui, string label, string key, bool current)
    {
        bool on = Shown(key, current);
        if (ui.Toggle(label, ref on, Compact))
        {
            Ask(key, on);
        }
    }

    // A slider on its step. A drag is written once, when it ends; a click, a key or a typed value at once.
    private void Slider(UiDraw ui, string label, string key, double current, double minimum, double maximum, double step, string format)
    {
        float value = (float)Shown(key, current);
        bool changed = ui.ValueSlider(label, ref value, (float)minimum, (float)maximum, (float)step, format, Compact);
        UiWidgetState slider = ui.LastWidget;
        double onStep = LightRules.OnStep(value, minimum, maximum, step);
        if (changed)
        {
            Hold(key, onStep);
        }
        if ((changed && !slider.Active) || slider.GestureEnd)
        {
            Ask(key, onStep);
        }
    }

    // The color: its text, a preview of it, and a row of swatches (Kiln draws them as plain buttons in the swatch's color).
    private void DrawColor(UiDraw ui, string current)
    {
        string shown = Shown(LightRules.ColorKey, current);
        if (!_colorEditing)
        {
            _colorText = shown;
        }
        bool valid = LightRules.TryParseColor(_colorText, out byte red, out byte green, out byte blue);
        if (ui.TextBox("Color", ref _colorText, "#rrggbb", 16, new UiWidgetOptions { Compact = true, Error = valid ? null : "Use #rrggbb" }))
        {
            if (LightRules.TryParseColor(_colorText, out red, out green, out blue))
            {
                Ask(LightRules.ColorKey, LightRules.FormatColor(red, green, blue));
            }
        }
        UiWidgetState box = ui.LastWidget;
        _colorEditing = box.Focused || box.Active;
        float side = Math.Max(box.Height, 16f * ui.Scale);

        // The preview, the height of the text box, on its right.
        if (!LightRules.TryParseColor(shown, out red, out green, out blue))
        {
            LightRules.TryParseColor(LightRules.DefaultColor, out red, out green, out blue);
        }
        ui.SameLine(0f, 8f * ui.Scale);
        ui.Space(side, side);
        UiItem preview = ui.LastItem;
        ui.DrawRect(UiLayer.Window, preview.MinX, preview.MinY, preview.MaxX, preview.MaxY, new Color(red, green, blue), 4f * ui.Scale);
        ui.Tooltip("Current Color");

        int chosen = LightRules.PresetOf(shown);
        float swatch = Math.Max(24f * ui.Scale, side * 0.8f);
        float gap = 6f * ui.Scale;
        for (int i = 0; i < LightRules.ColorPresets.Length; i++)
        {
            ColorPreset preset = LightRules.ColorPresets[i];
            LightRules.TryParseColor(preset.Hex, out byte presetRed, out byte presetGreen, out byte presetBlue);
            var color = new Color(presetRed, presetGreen, presetBlue);
            if (i > 0)
            {
                ui.SameLine(0f, gap);
            }
            bool clicked;
            using (ui.PushColor(UiColorSlot.Button, color))
            using (ui.PushColor(UiColorSlot.ButtonHovered, color))
            using (ui.PushColor(UiColorSlot.ButtonActive, color))
            {
                clicked = ui.Button("##swatch" + i, swatch, swatch);
            }
            UiItem button = ui.LastItem;
            ui.Tooltip(preset.Name);
            if (i == chosen || button.Hovered)
            {
                float edge = 2f * ui.Scale;
                ui.DrawRect(UiLayer.Window, button.MinX - edge, button.MinY - edge, button.MaxX + edge, button.MaxY + edge,
                    i == chosen ? ui.Palette.Accent : ui.Palette.TextMuted, 3f * ui.Scale, 1.5f * ui.Scale);
            }
            if (clicked)
            {
                _colorEditing = false;
                Ask(LightRules.ColorKey, preset.Hex);
            }
        }
    }

    private T Shown<T>(string key, T current)
    {
        lock (_pendingLock)
        {
            return _pending.TryGetValue(key, out object? value) && value is T held ? held : current;
        }
    }

    private void Hold(string key, object value)
    {
        lock (_pendingLock)
        {
            _pending[key] = value;
        }
    }

    // Writes a value through the config on Kiln's scheduler; it is shown as asked until the config has it (or refused it).
    private void Ask(string key, object value)
    {
        Hold(key, value);
        _scheduler.Post(() =>
        {
            try
            {
                if (!_settings.TrySet(key, value, out string error))
                {
                    _log.Warn($"settings window: {key} not saved: {error}");
                }
            }
            catch (InvalidOperationException error)
            {
                _log.Warn($"settings window: {key} not saved: {error.Message}");
            }
            finally
            {
                lock (_pendingLock)
                {
                    if (_pending.TryGetValue(key, out object? held) && Equals(held, value))
                    {
                        _pending.Remove(key);
                    }
                }
            }
        });
    }
}
