using System;
using System.IO;
using System.Security.Cryptography;
using Godot;
using Kinfield.Entities;
using Kinfield.Regions;
using Kinfield.Terrain;
using Profile = Godot.Collections.Dictionary;

namespace Kinfield.Chunks;

public sealed partial class WorldChunks
{
    private const int SaveVersion = 29;
    private const int HashSize = SHA256.HashSizeInBytes;
    private sealed record Snapshot(TerrainKernel Terrain, VegetationKernel Vegetation,
        WorldAnimals Animals, WorldHumans Humans, PopulationLedger Ledger, bool Started);
    private sealed record Pending(byte[] Bytes, int Offset, string Seed, int Size, int Year, int Version);

    private string _seed;
    private bool _started;
    private Pending _pendingSave;
    private volatile int _progress;
    private volatile bool _cancel;

    public bool SaveGame(string path, Vector2 camera, float zoom, int speed, bool paused, int following)
    {
        if (Population == null) return false;
        try
        {
            using var data = new MemoryStream();
            data.Position = HashSize;
            using var writer = new BinaryWriter(data);
            writer.Write(SaveVersion);
            writer.Write(_seed);
            writer.Write(_terrain.Grid.Size.X);
            writer.Write(_humans.WorldYear());
            writer.Write(camera.X);
            writer.Write(camera.Y);
            writer.Write(zoom);
            writer.Write(speed);
            writer.Write(paused);
            writer.Write(following);
            var snapshot = new Snapshot(_terrain, _vegetation, _animals, _humans, Population, _started);
            new SnapshotCodec(null, writer, _terrain.Grid.Size.X, () => { }, SaveVersion).Transfer(snapshot);
            writer.Flush();
            var bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
            SHA256.HashData(bytes[HashSize..], bytes[..HashSize]);
            using (var file = File.Create(path + ".tmp"))
            {
                file.Write(bytes);
                file.Flush(true);
            }
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception error)
        {
            GD.PushWarning(error.ToString());
            return false;
        }
    }

    // Validate the file and show metadata now; decode the graph only on Continue.
    public Profile ReadSave(string path)
    {
        _pendingSave = null;
        if (!File.Exists(path)) return new();
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length <= HashSize || !bytes.AsSpan(0, HashSize).SequenceEqual(SHA256.HashData(bytes.AsSpan(HashSize))))
                return new();
            using var data = new MemoryStream(bytes) { Position = HashSize };
            using var reader = new BinaryReader(data);
            int version = reader.ReadInt32();
            if (version is < 19 or > SaveVersion) return new();
            string seed = reader.ReadString();
            int size = reader.ReadInt32(), year = reader.ReadInt32();
            Vector2 camera = new(reader.ReadSingle(), reader.ReadSingle());
            float zoom = reader.ReadSingle();
            int speed = reader.ReadInt32();
            bool paused = reader.ReadBoolean();
            int following = reader.ReadInt32();
            if (size is not (128 or 256 or 512) || speed is not (1 or 2 or 4) || year < 1
                || !camera.IsFinite() || !float.IsFinite(zoom) || zoom <= 0 || string.IsNullOrWhiteSpace(seed)
                || data.Position == data.Length) return new();
            _pendingSave = new(bytes, (int)data.Position, seed, size, year, version);
            _progress = 0;
            _cancel = false;
            return new()
            {
                ["seed"] = seed, ["year"] = year, ["size"] = size,
                ["camera"] = camera, ["zoom"] = zoom, ["speed"] = speed,
                ["paused"] = paused, ["following"] = following,
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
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
        try
        {
            using var data = new MemoryStream(save.Bytes) { Position = save.Offset };
            using var reader = new BinaryReader(data);
            void Checkpoint()
            {
                if (_cancel) throw new OperationCanceledException();
                _progress = (int)(99 * data.Position / data.Length);
            }
            Checkpoint();
            var codec = new SnapshotCodec(reader, null, save.Size, Checkpoint, save.Version);
            var snapshot = codec.Transfer<Snapshot>(null);
            if (data.Position != data.Length || snapshot.Terrain.Grid.Size != Vector2I.One * save.Size
                || snapshot.Humans.WorldYear() != save.Year || snapshot.Humans.Environment.Ledger != snapshot.Ledger)
                return default;

            if (save.Version == 19)
                foreach (var human in snapshot.Humans.Environment.Humans)
                    human.UpgradeLegacyProfile(snapshot.Humans.SimulationSeconds());
            foreach (var human in snapshot.Humans.Environment.Humans)
                human.RestoreTraitLimits(save.Version < 21);
            if (save.Version < 21) snapshot.Humans.UpgradeTraitHistory();
            if (save.Version < 24)
                foreach (var village in snapshot.Humans.Environment.Villages)
                    village.Jobs.UpgradeJobSlots();
            if (save.Version < 23) snapshot.Vegetation.UpgradeSaplingTimers();

            // Only reconnect runtime services. Never seed populations or advance time here.
            var tiles = new RegionTilePlanner(snapshot.Terrain, save.Seed, _profiles);
            snapshot.Vegetation.ConfigurePalettes(_palettes, _profiles.Count);
            snapshot.Vegetation.BindClimate(snapshot.Terrain);
            snapshot.Animals.Bind();
            snapshot.Humans.Bind(snapshot.Terrain, snapshot.Vegetation);
            if (snapshot.Started)
                snapshot.Vegetation.BindRegrowth(snapshot.Humans.RegrowthSiteOpen, snapshot.Animals.RestorePerch);
            Checkpoint();
            _seed = save.Seed;
            _terrain = snapshot.Terrain;
            _tiles = tiles;
            _vegetation = snapshot.Vegetation;
            _animals = snapshot.Animals;
            _humans = snapshot.Humans;
            Population = snapshot.Ledger;
            _started = snapshot.Started;
            _pendingSave = null;
            _progress = 100;
            return _terrain.Grid.Bounds;
        }
        catch (OperationCanceledException) { return default; }
        catch (Exception error)
        {
            GD.PushWarning(error.ToString());
            return default;
        }
    }
}
