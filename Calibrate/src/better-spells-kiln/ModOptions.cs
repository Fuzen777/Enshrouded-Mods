using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Kiln;

namespace BetterSpells;

/// <summary>
/// The mod's own options from the Settings tab, in the mod's data folder (kiln\data\&lt;mod id&gt;\options.json). They change only what
/// the windows show, never a spell, so they stay out of the settings file (better-spells.json) and its tests.
/// </summary>
internal sealed class ModOptions
{
    public sealed class Data
    {
        // Spell Stats lists Kiln's reason for each number it can't work out.
        public bool Debug { get; set; }
    }

    private readonly string _path;
    private readonly Logger _log;
    private volatile Data _data = new Data();
    private readonly object _writeLock = new object();

    public ModOptions(string directory, Logger log)
    {
        _path = Path.Combine(directory, "options.json");
        _log = log;
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Data>(File.ReadAllText(_path)) is { } read)
            {
                _data = read;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _log.Warn($"options not read ({_path}): {error.Message}");
        }
    }

    public bool Debug
    {
        get => _data.Debug;
        set
        {
            if (_data.Debug == value)
            {
                return;
            }
            var data = new Data { Debug = value };
            _data = data;
            Save(data);
        }
    }

    // Off the render thread: the file is small, but a disk can stall.
    private void Save(Data data)
    {
        Task.Run(() =>
        {
            lock (_writeLock)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    File.WriteAllText(_path, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    _log.Warn($"options not saved ({_path}): {error.Message}");
                }
            }
        });
    }
}
