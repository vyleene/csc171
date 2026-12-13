using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Godot;
using Kinfield.People;
using Profile = Godot.Collections.Dictionary;

namespace Kinfield.Chunks;

public sealed partial class WorldChunks
{
    // Version the simulation rules along with the format. Each player action takes
    // place after exactly Tick steps, including multiple placements while paused.
    private const int SaveVersion = 2;
    private readonly record struct Step(long Tick, double Delta);
    private readonly record struct Placement(long Tick, int Species, int X, int Y);
    private sealed record Save(int Version, string Seed, int Size, bool Genetics, long Ticks,
        Step[] Steps, Placement[] Placements, string LedgerHash, float X, float Y, float Zoom,
        int Speed, bool Paused, int Following, int Year);

    private string _seed;
    private int _size;
    private bool _genetics;
    private long _tick;
    private readonly List<Step> _steps = [];
    private readonly List<Placement> _placements = [];
    private Save _pendingSave;
    private volatile int _progress;
    private volatile bool _cancel;

    private void ResetHistory(string seed, Vector2I size, bool genetics)
    {
        _seed = seed;
        _size = size.X;
        _genetics = genetics;
        _tick = 0;
        _steps.Clear();
        _placements.Clear();
    }

    private string LedgerHash()
    {
        using var text = new StringWriter();
        Population.WriteCsv(text);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    public bool SaveGame(string path, Vector2 camera, float zoom, int speed, bool paused, int following)
    {
        if (Population == null) return false;
        try
        {
            int version = _humans.Environment.LegacyTraits ? 1 : SaveVersion;
            var save = new Save(version, _seed, _size, _genetics, _tick, [.. _steps], [.. _placements],
                LedgerHash(), camera.X, camera.Y, zoom, speed, paused, following, _humans.WorldYear());
            var data = JsonSerializer.SerializeToUtf8Bytes(save);
            // Only replace the previous save after a complete, flushed write.
            using (var file = File.Create(path + ".tmp"))
            {
                file.Write(SHA256.HashData(data));
                file.Write(data);
                file.Flush(true);
            }
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            GD.PushWarning(error.Message);
            return false;
        }
    }

    // Read just the replay instructions on the title screen. World generation and
    // simulation run later on the worker, once the player chooses Continue.
    public Profile ReadSave(string path)
    {
        _pendingSave = null;
        if (!File.Exists(path)) return new();
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            const int header = SHA256.HashSizeInBytes;
            if (bytes.Length <= header || !bytes.AsSpan(0, header).SequenceEqual(SHA256.HashData(bytes.AsSpan(header))))
                return new();
            var save = JsonSerializer.Deserialize<Save>(bytes.AsSpan(header));
            if (save is not { Version: 1 or SaveVersion, Size: 128 or 256 or 512, Speed: 1 or 2 or 4,
                    Ticks: >= 0, Steps: not null, Placements: not null, Zoom: > 0 }
                || string.IsNullOrWhiteSpace(save.Seed)
                || (save.Ticks > 0 && (save.Steps.Length == 0 || save.Steps[0].Tick != 0)))
                return new();
            _pendingSave = save;
            _progress = 0;
            _cancel = false;
            return new()
            {
                ["seed"] = save.Seed, ["year"] = save.Year, ["size"] = save.Size, ["ga"] = save.Genetics,
                ["camera"] = new Vector2(save.X, save.Y), ["zoom"] = save.Zoom,
                ["speed"] = save.Speed, ["paused"] = save.Paused, ["following"] = save.Following,
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning(error.Message);
            return new();
        }
    }

    public int RestoreProgress() => _progress;
    public void CancelRestore() => _cancel = true;

    public Rect2I RestoreGame()
    {
        var save = _pendingSave;
        if (save == null) return default;
        var bounds = GenerateForMode(save.Seed, new(save.Size, save.Size),
            save.Genetics ? GeneticMode.GA : GeneticMode.NonGA, legacyTraits: save.Version == 1);
        int step = 0, placement = 0;
        // Use the regular entry points so another save retains the whole history.
        while (!_cancel)
        {
            while (placement < save.Placements.Length && save.Placements[placement].Tick == _tick)
            {
                var action = save.Placements[placement++];
                if (!TryPlaceEntity(action.Species, new(action.X, action.Y))) return default;
            }
            if (_tick == save.Ticks)
            {
                if (placement != save.Placements.Length || LedgerHash() != save.LedgerHash) return default;
                _progress = 100;
                return bounds;
            }
            if (step + 1 < save.Steps.Length && save.Steps[step + 1].Tick == _tick) step++;
            AdvanceSimulation(save.Steps[step].Delta);
            if ((_tick & 127) == 0) _progress = (int)(100.0 * _tick / save.Ticks);
        }
        return default;
    }
}
