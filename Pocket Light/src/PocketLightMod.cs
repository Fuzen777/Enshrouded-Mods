using System;
using System.Numerics;
using System.Threading;
using Kiln;

namespace PocketLight;

/// <summary>
/// A light that follows the player's character with nothing to equip. It plays the game's own light-only effect (a point light, no flame) on the
/// local player's character (Kiln attaches it, so it moves with the character), with the settings' brightness, radius, color, flicker and far fade.
/// Area Light adds a grid of steady lights fixed to the world round the player; Dusk to Dawn switches the light by the world's clock. The Toggle
/// Light key switches it; the settings apply while playing.
/// Side "client": it runs in the player's game only, and other players don't see the light.
/// </summary>
public sealed class PocketLightMod : Mod
{
    // The game's light-only effect (the one Radiance uses): a point light with no flame, whose parameters carry intensity, radius, color, flicker,
    // shadows and how far it is seen.
    private static readonly VfxId LightOnly = VfxId.Of(new Guid("826ea0d6-2181-4fea-8aba-3491cd40c39d"));
    // That effect's parameters, by the names the game gives them (the two distance ones recovered from their hashes, 0x698087fc and 0x3e69575b).
    private const string RadiusParameter = "light_radius";
    private const string BrightnessParameter = "light_intensity";
    private const string ColorParameter = "light_color";
    private const string FlickerParameter = "light_flicker_speed";
    private const string FarFadeParameter = "distance_fade_far_start";
    // The area light's own effect, built by Kiln from blocks\area-light.json: a point light and nothing else, so no glow sprite shows where each
    // light stands (the game's light-only effect draws one). Its radius is 60 m, scaled down per play; color and brightness are per-play factors.
    private static readonly VfxId KilnAreaLight = VfxId.Named("pocket-light", "area_light");
    private const float KilnAreaRadiusMeters = 60f;
    private const float KilnAreaBrightness = 60f;
    private const string KilnColorParameter = "color";
    private const string KilnBrightnessParameter = "brightness";

    private const string WindowBindingId = "pocket-light.window";
    private const string WindowDefaultKey = "Shift+F5";

    private const string ToggleBindingId = "pocket-light.toggle";
    private const string ToggleDefaultKey = "K";
    // A light that went out by itself (a respawn, a new world) is started again at most this often, changed settings restart it at most this often.
    private const long LostLightWaitMilliseconds = 1000;
    private const long ChangedSettingsWaitMilliseconds = 200;
    private const long ClockReadWaitMilliseconds = 1000;
    private const int MaxDiagnosticLines = 20;

    private ModConfig<LightSettings>? _settings;
    private KeyBinding? _toggleKey;
    private KeyBinding? _windowKey;
    private SettingsWindow? _window;
    private IDisposable? _settingsPage;
    private bool _subscribed;
    private bool _lightOn;
    // The file's Light On as last seen, to tell a change made in the Kiln menu or the file from our own.
    private bool _seenLightOn;
    private int _pendingWrites;
    private VfxHandle _light;
    private EntityId _lightOwner;
    private LightLook _lightLook;
    private long _nextStartAt;
    private int _diagnosticLines;
    private bool _effectMissingLogged;

    // The area light: one handle per grid spot, the spots they stand on, the height and look they were placed with.
    private readonly VfxHandle[] _areaLights = new VfxHandle[LightRules.AreaSide * LightRules.AreaSide];
    private GridSpot[] _areaSpots = [];
    private double _areaY;
    private AreaLook _areaLook;
    private long _nextAreaAt;
    private bool _areaPositionLogged;
    // Which effect the grid is made of: Kiln's own light, unless it failed in this game (then the game's light-only effect, with its glow sprite).
    private bool _areaOnKiln;
    private bool _kilnAreaFailed;
    private bool _areaEffectLogged;

    // Dusk to Dawn: dark or not at the last reading of the clock (null: not read yet in this world), and that world's session.
    private bool? _wasDark;
    // Off in Shroud and Off in Bases: what each switch saw last, for this world session; read at most this often.
    private ZoneSwitch _shroud = ZoneSwitch.Unknown;
    private ZoneSwitch _base = ZoneSwitch.Unknown;
    private uint _zoneSession;
    private long _nextZoneReadAt;
    private long _zoneUnknownSince;
    private bool _zoneUnknownLogged;
    private const long ZoneReadWaitMilliseconds = 250;
    private const long ZoneUnknownLogMilliseconds = 15000;
    private uint _duskSession;
    private long _nextClockReadAt;
    private bool _clockMissingLogged;

    public override void OnLoad()
    {
        _settings = Config.Register<LightSettings>(ConfigKind.Client, null);
        _lightOn = _seenLightOn = _settings.Value.LightOn;
        if (!Client.Available || !Client.IsClient || !Vfx.Available)
        {
            Log.Warn($"loaded {Context.Info.Version}, but it can't light anything here: Kiln's client and effect services are not both available");
            return;
        }
        _toggleKey = KeyBindings.Register(ToggleBindingId, ToggleDefaultKey, null, "Toggle Light", Context.Info.Name);
        if (Ui.Available)
        {
            _window = new SettingsWindow(_settings, Context.Scheduler, Log);
            _windowKey = KeyBindings.Register(WindowBindingId, WindowDefaultKey, _window.Toggle, "Open Settings", Context.Info.Name);
            _settingsPage = Ui.AddConfigPage(Context.Info.Id, DrawSettingsPage);
        }
        Client.Tick += OnClientTick;
        _subscribed = true;
        Log.Info($"loaded {Context.Info.Version}: {_toggleKey.Key} switches the light, which starts {(_lightOn ? "on" : "off")}{(_windowKey == null ? ", no settings window (Kiln's UI is not available)" : $"; {_windowKey.Key} opens the settings window")}");
    }

    public override void OnUnload()
    {
        if (_subscribed)
        {
            Client.Tick -= OnClientTick;
            _subscribed = false;
        }
        StopLight();
        StopArea();
        _toggleKey?.Dispose();
        _toggleKey = null;
        _windowKey?.Dispose();
        _windowKey = null;
        _settingsPage?.Dispose();
        _settingsPage = null;
        _window?.Dispose();
        _window = null;
    }

    // Under Kiln's own controls on the mod's page in the Kiln menu: the way to the settings window.
    private void DrawSettingsPage(UiDraw ui)
    {
        if (ui.Button("Open Settings Window"))
        {
            _window?.Show();
        }
        ui.SameLine();
        ui.TextDisabled($"or {_windowKey?.Key}");
    }

    // The game's main thread, about 60 times a second while in a world.
    private void OnClientTick(in TickInfo _)
    {
        LightSettings? settings = _settings?.Value;
        if (settings == null)
        {
            return;
        }
        if (Volatile.Read(ref _pendingWrites) == 0)
        {
            if (settings.LightOn != _seenLightOn)
            {
                _lightOn = settings.LightOn;
            }
            _seenLightOn = settings.LightOn;
        }
        int presses = _toggleKey?.TakePresses() ?? 0;
        if (LightRules.AfterPresses(_lightOn, presses) != _lightOn)
        {
            _lightOn = !_lightOn;
            Remember(_lightOn);
            Note($"light switched {(_lightOn ? "on" : "off")}");
        }

        EntityId player = Client.LocalPlayer;
        FollowZones(settings, player);
        FollowClock(settings, player);
        if (!_lightOn || player.IsNone)
        {
            StopLight();
            StopArea();
            return;
        }
        LightLook look = LightRules.Look(settings.Brightness, settings.RadiusMeters, settings.Color, settings.HeightMeters, settings.ForwardMeters,
            settings.Flicker, settings.FarFadeMeters);
        long now = Environment.TickCount64;
        if (!Vfx.IsKnown(LightOnly))
        {
            // The game's effects aren't listed until a world has run for a moment.
            if (!_effectMissingLogged)
            {
                _effectMissingLogged = true;
                Log.Info("waiting for the game to list its light effect");
            }
            return;
        }
        UpdateLight(player, look, now);
        if (settings.AreaLight && look.Brightness > 0f)
        {
            UpdateArea(player, LightRules.Area(look, settings.AreaHeightMeters, settings.AreaBrightness), now);
        }
        else
        {
            StopArea();
        }
    }

    private void UpdateLight(EntityId player, LightLook look, long now)
    {
        bool running = !_light.IsNone && _lightOwner == player && Vfx.IsPlaying(_light);
        if ((running && look == _lightLook) || now < _nextStartAt)
        {
            return;
        }
        bool lost = !_light.IsNone && !running;
        if (lost)
        {
            VfxInfo? ended = Vfx.Info(_light);
            Note($"the light went out ({(ended == null ? "no details" : ended.State + ", " + ended.Reason)}), starting it again");
        }
        StopLight();
        StartLight(player, look);
        _nextStartAt = now + (lost ? LostLightWaitMilliseconds : ChangedSettingsWaitMilliseconds);
    }

    private void StartLight(EntityId player, LightLook look)
    {
        VfxParams parameters = LightParameters(look.Brightness, look.RadiusMeters, look.Red, look.Green, look.Blue, look.Flicker, look.FarFadeMeters);
        // The character's own axes: y up, z the way it faces.
        var position = new Offset(new Vector3(0f, look.HeightMeters, look.ForwardMeters));
        _light = Vfx.PlayOn(LightOnly, player, Slot.Root, position, parameters);
        _lightOwner = player;
        _lightLook = look;
        if (_light.IsNone)
        {
            Note("Kiln did not start the light");
            return;
        }
        Note($"light on character {player.Value}: brightness {look.Brightness:0.#}, radius {look.RadiusMeters:0.#} m, color #{look.Red:x2}{look.Green:x2}{look.Blue:x2}, {look.HeightMeters:0.##} m up and {look.ForwardMeters:0.##} m forward, flicker {look.Flicker:0.##}, far fade {look.FarFadeMeters:0} m");
    }

    private static VfxParams LightParameters(float brightness, float radiusMeters, byte red, byte green, byte blue, float flicker, float farFadeMeters)
    {
        return new VfxParams()
            .Set(BrightnessParameter, brightness)
            .Set(RadiusParameter, radiusMeters)
            .Set(ColorParameter, new Color(red, green, blue))
            .Set(FlickerParameter, flicker)
            .Set(FarFadeParameter, farFadeMeters);
    }

    private void StopLight()
    {
        if (_light.IsNone)
        {
            return;
        }
        Vfx.Stop(_light, immediate: true);
        _light = VfxHandle.None;
    }

    // The area light: 25 steady lights on the world grid round the player. They are placed again only when the player reaches another grid
    // point or another floor: the lights whose spot is still in the grid stay, the others move to the new spots.
    private void UpdateArea(EntityId player, AreaLook look, long now)
    {
        if (now < _nextAreaAt)
        {
            return;
        }
        WorldPosition? feet = PlayerPosition(player);
        if (feet == null)
        {
            return;
        }
        GridSpot[] spots = LightRules.GridSpots(feet.Value.X, feet.Value.Z);
        double y = feet.Value.Y + look.HeightMeters;
        bool placed = _areaSpots.Length == spots.Length;
        bool allRunning = placed;
        for (int i = 0; placed && i < _areaLights.Length; i++)
        {
            allRunning &= !_areaLights[i].IsNone && Vfx.IsPlaying(_areaLights[i]);
        }
        bool sameFloor = Math.Abs(y - _areaY) < LightRules.AreaReplaceHeightMeters;
        bool sameSpots = placed && spots.AsSpan().SequenceEqual(_areaSpots);
        if (allRunning && look == _areaLook && sameFloor && sameSpots)
        {
            return;
        }
        if (allRunning && look == _areaLook && sameFloor && Vfx.MoveAvailable && MoveArea(spots))
        {
            _nextAreaAt = now + ChangedSettingsWaitMilliseconds;
            return;
        }
        if (placed && !allRunning)
        {
            CheckKilnArea();
            Note("an area light went out, placing the area light again");
        }
        StopArea();
        _areaOnKiln = !_kilnAreaFailed && Vfx.IsKnown(KilnAreaLight);
        if (!_areaEffectLogged)
        {
            _areaEffectLogged = true;
            Log.Info(_areaOnKiln
                ? "Area Light uses Kiln's own light effect (no glow sprite)"
                : "Area Light: Kiln's own light effect is not known in this game (blocks/area-light.json missing?); using the game's light-only effect, which shows a small glow at each light");
        }
        for (int i = 0; i < spots.Length; i++)
        {
            _areaLights[i] = PlayAreaLight(SpotPosition(spots[i], y), look);
        }
        _areaSpots = spots;
        _areaY = y;
        _areaLook = look;
        _nextAreaAt = now + (placed && !allRunning ? LostLightWaitMilliseconds : ChangedSettingsWaitMilliseconds);
        Note($"area light round grid point ({spots[spots.Length / 2].X * LightRules.AreaSpacingMeters:0}, {spots[spots.Length / 2].Z * LightRules.AreaSpacingMeters:0}) at {y:0.#} m: {spots.Length} lights of brightness {look.Brightness:0.#}, radius {look.RadiusMeters:0.#} m");
    }

    // One light of the grid: Kiln's own light (60 m, scaled to the radius; white, tinted and brightened per play) or the game's light-only effect.
    private VfxHandle PlayAreaLight(WorldPosition at, AreaLook look)
    {
        if (_areaOnKiln)
        {
            VfxParams kilnParameters = new VfxParams()
                .Set(KilnColorParameter, new Color(look.Red, look.Green, look.Blue))
                .Set(KilnBrightnessParameter, look.Brightness / KilnAreaBrightness);
            return Vfx.PlayAt(KilnAreaLight, at, scale: look.RadiusMeters / KilnAreaRadiusMeters, parameters: kilnParameters, lifetime: Vfx.UntilStopped);
        }
        return Vfx.PlayAt(LightOnly, at,
            parameters: LightParameters(look.Brightness, look.RadiusMeters, look.Red, look.Green, look.Blue, 0f, look.FarFadeMeters),
            lifetime: Vfx.UntilStopped);
    }

    // After area lights went out: when Kiln's own light failed to start, the grid falls back to the game's effect for this session.
    private void CheckKilnArea()
    {
        if (!_areaOnKiln || _kilnAreaFailed)
        {
            return;
        }
        foreach (VfxHandle light in _areaLights)
        {
            VfxInfo? ended = light.IsNone ? null : Vfx.Info(light);
            if (light.IsNone || ended is { State: VfxState.Failed })
            {
                _kilnAreaFailed = true;
                Log.Warn($"Area Light: Kiln's own light effect failed ({(ended == null ? "not started" : ended.Reason.ToString())}); using the game's light-only effect, which shows a small glow at each light");
                return;
            }
        }
    }

    // Moves the lights that left the grid to its new spots, without restarting any. False when the game refused a move (the caller then places
    // the grid again).
    private bool MoveArea(GridSpot[] spots)
    {
        int[] assigned = LightRules.Reassign(_areaSpots, spots);
        var moved = new GridSpot[spots.Length];
        for (int i = 0; i < _areaLights.Length; i++)
        {
            moved[i] = spots[assigned[i]];
            if (moved[i] == _areaSpots[i])
            {
                continue;
            }
            VfxMoveResult result = Vfx.Move(_areaLights[i], SpotPosition(moved[i], _areaY));
            if (result is not (VfxMoveResult.Moved or VfxMoveResult.Sent))
            {
                Note($"the game refused to move an area light ({result}), placing the area light again");
                return false;
            }
        }
        _areaSpots = moved;
        return true;
    }

    private static WorldPosition SpotPosition(GridSpot spot, double y)
    {
        return new WorldPosition(spot.X * LightRules.AreaSpacingMeters, y, spot.Z * LightRules.AreaSpacingMeters);
    }

    // The local player's feet in the client's world, or null when Kiln can't say (logged once).
    private WorldPosition? PlayerPosition(EntityId player)
    {
        string? why = null;
        try
        {
            if (ClientItems.ReadsAvailable)
            {
                return ClientItems.Position(player);
            }
            why = "Kiln's client reads are not available";
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException)
        {
            why = error.Message;
        }
        if (!_areaPositionLogged)
        {
            _areaPositionLogged = true;
            Log.Warn($"Area Light can't find your character: {why}");
        }
        return null;
    }

    private void StopArea()
    {
        for (int i = 0; i < _areaLights.Length; i++)
        {
            if (!_areaLights[i].IsNone)
            {
                Vfx.Stop(_areaLights[i], immediate: true);
                _areaLights[i] = VfxHandle.None;
            }
        }
        _areaSpots = [];
    }

    // Dusk to Dawn: on as dusk starts, off as dawn ends, by the world's clock. It changes the light only when the clock crosses one of those two
    // moments, and once on entering a world, so the Toggle Light key still works in between.
    private void FollowClock(LightSettings settings, EntityId player)
    {
        if (!settings.DuskToDawn || player.IsNone)
        {
            _wasDark = null;
            return;
        }
        uint session = Client.ClientWorldSession;
        if (session != _duskSession)
        {
            _duskSession = session;
            _wasDark = null;
        }
        long now = Environment.TickCount64;
        if (now < _nextClockReadAt)
        {
            return;
        }
        _nextClockReadAt = now + ClockReadWaitMilliseconds;
        if (!ClientTime.Available || !ClientTime.TryGetState(out ClientDayTime clock))
        {
            if (!_clockMissingLogged)
            {
                _clockMissingLogged = true;
                Log.Info($"Dusk to Dawn: the world's clock can't be read yet ({ClientTime.WhyNot()}); the light is left as it is");
            }
            return;
        }
        bool dark = LightRules.IsDark(clock.Hours, clock.DayStart, clock.NightStart);
        if (dark == _wasDark)
        {
            return;
        }
        _wasDark = dark;
        // Dusk inside the Shroud or a base with its switch on: the light stays off, and leaving turns it on.
        if (dark && !_lightOn && (HoldsOff(settings.OffInShroud, ref _shroud) | HoldsOff(settings.OffInBases, ref _base)))
        {
            Note($"Dusk to Dawn at {clock.Clock}: dusk, the light goes on once you leave the Shroud or the base");
            return;
        }
        if (dark != _lightOn)
        {
            _lightOn = dark;
            Remember(_lightOn);
            Note($"Dusk to Dawn at {clock.Clock}: {(dark ? "dusk, the light goes on" : "it is light again, the light goes off")}");
        }
    }

    // A zone switch that keeps the light off while the player is inside: it then turns the light on when they leave.
    private static bool HoldsOff(bool enabled, ref ZoneSwitch zone)
    {
        if (!enabled || zone.WasInside != true)
        {
            return false;
        }
        zone = zone with { SwitchedOff = true };
        return true;
    }

    // Off in Shroud and Off in Bases, from the local player's states (the game's InFog, and Kiln's flame altar zones). A switch turned off, a new
    // world or no player starts it over, so the first reading in a world counts as entering.
    private void FollowZones(LightSettings settings, EntityId player)
    {
        uint session = Client.ClientWorldSession;
        if (player.IsNone || session != _zoneSession)
        {
            _zoneSession = session;
            _shroud = _base = ZoneSwitch.Unknown;
            _zoneUnknownSince = 0;
        }
        if (player.IsNone)
        {
            return;
        }
        if (!settings.OffInShroud)
        {
            _shroud = ZoneSwitch.Unknown;
        }
        if (!settings.OffInBases)
        {
            _base = ZoneSwitch.Unknown;
        }
        if (!settings.OffInShroud && !settings.OffInBases)
        {
            return;
        }
        long now = Environment.TickCount64;
        if (now < _nextZoneReadAt)
        {
            return;
        }
        _nextZoneReadAt = now + ZoneReadWaitMilliseconds;
        bool known = true;
        if (settings.OffInShroud)
        {
            _shroud = FollowZone(_shroud, player, PlayerStateId.InShroud, "the Shroud", ref known);
        }
        if (settings.OffInBases)
        {
            _base = FollowZone(_base, player, PlayerStateId.InBase, "a base", ref known);
        }
        if (known)
        {
            _zoneUnknownSince = 0;
        }
        else if (_zoneUnknownSince == 0)
        {
            _zoneUnknownSince = now;
        }
        else if (!_zoneUnknownLogged && now - _zoneUnknownSince > ZoneUnknownLogMilliseconds)
        {
            _zoneUnknownLogged = true;
            Log.Warn($"Off in Shroud / Off in Bases: Kiln can't tell here whether you are in the Shroud or a base ({(PlayerStates.Available ? "the state reads unknown" : "player states are not available")}); the light is left as it is");
        }
    }

    private ZoneSwitch FollowZone(ZoneSwitch zone, EntityId player, PlayerStateId state, string where, ref bool known)
    {
        bool? inside = null;
        try
        {
            inside = PlayerStates.Available ? PlayerStates.Check(player, state) : null;
        }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException)
        {
            inside = null;
        }
        known &= inside != null;
        ZoneSwitch next = LightRules.FollowZone(zone, inside, _lightOn, out ZoneChange change);
        if (change != ZoneChange.None)
        {
            _lightOn = change == ZoneChange.TurnOn;
            Remember(_lightOn);
            Note(_lightOn ? $"left {where}: the light goes back on" : $"entered {where}: the light goes off");
        }
        return next;
    }

    // Writes Light On to the settings file, so the light starts as it was left. Kiln changes settings on its own thread; if that never
    // runs here (in a world someone else hosts), the switch still holds for this session.
    private void Remember(bool lightOn)
    {
        ModConfig<LightSettings>? settings = _settings;
        if (settings == null)
        {
            return;
        }
        Interlocked.Increment(ref _pendingWrites);
        Context.Scheduler.Post(() =>
        {
            try
            {
                if (!settings.TrySet(LightRules.LightOnKey, lightOn, out string error))
                {
                    Log.Warn($"could not save Light On: {error}");
                }
            }
            catch (InvalidOperationException error)
            {
                Log.Warn($"could not save Light On: {error.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _pendingWrites);
            }
        });
    }

    private void Note(string message)
    {
        if (_diagnosticLines >= MaxDiagnosticLines)
        {
            return;
        }
        _diagnosticLines++;
        Log.Info(message);
    }
}
