using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Godot;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield.Chunks;

public sealed partial class WorldChunks
{
    private StudyRecorder _study;

    private string MapHash()
    {
        var grid = _terrain.Grid;
        var cells = new byte[grid.CellCount * 2];
        _terrain.RegionTypes.CopyTo(cells);
        for (int i = 0; i < grid.CellCount; i++)
        {
            var tile = grid.CellAt(i);
            int flags = _animals.IsWalkable(tile) ? 1 : 0;
            if (_vegetation.HasForage(tile, 0)) flags |= 2;
            if (_vegetation.HasMaterial(HumanResource.Wood, tile)) flags |= 4;
            if (_vegetation.HasMaterial(HumanResource.Stone, tile)) flags |= 8;
            if (_vegetation.HasTreeAtIndex(i)) flags |= 16;
            cells[grid.CellCount + i] = (byte)flags;
        }
        return StudyRecorder.Hash(cells);
    }

    // Call once at tick zero. Refuse to reuse a previous attempt.
    public bool BeginStudy(string directory, string revision, string sdk, string trace, int years)
    {
        if (_study != null || _tick != 0 || _humans.Environment.Study == null || _size != 256
            || years is < 1 or > 250 || trace is not ("full" or "light" or "off")
            || Directory.Exists(directory)) return false;
        Directory.CreateDirectory(directory);
        var settings = RunSettings();
        var manifest = new Dictionary<string, object>
        {
            ["schema"] = 1, ["runId"] = Path.GetFileName(directory), ["revision"] = revision,
            ["assemblyHash"] = StudyRecorder.Hash(File.ReadAllBytes(ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/Kinfield.dll"))),
            ["engine"] = Engine.GetVersionInfo()["string"].AsString(), ["sdk"] = sdk,
            ["runtime"] = System.Environment.Version.ToString(), ["platform"] = System.Environment.OSVersion.ToString(),
            ["architecture"] = RuntimeInformation.ProcessArchitecture.ToString(),
            ["build"] = "Debug", ["renderer"] = DisplayServer.GetName(), ["trace"] = trace, ["years"] = years,
            ["step"] = "1/60", ["yearTicks"] = StudyRecorder.Year, ["food"] = _humans.Environment.Food,
            ["groupFounders"] = GroupFounders, ["legacyHousing"] = LegacyHousing,
            ["streams"] = new { human = unchecked((int)TerrainMath.TextSeed("humans:" + _seed)),
                selection = _humans.Environment.Families.SelectionSeed, study = StudyStreams.Version,
                birthProfile = HumanCharacteristicSeeds.Version },
            ["mapHash"] = MapHash(), ["initialLedgerHash"] = LedgerHash(),
        };
        foreach (var key in settings.Keys) manifest.Add(key.AsString(), settings[key].Obj);
        _study = new(directory, _humans.Environment, manifest, trace);
        try { _study.Start(); return true; }
        catch (Exception error) { return StopFailedStudy(error); }
    }

    public bool StepStudy(int ticks)
    {
        if (_study == null || ticks <= 0) return false;
        try
        {
            for (int i = 0; i < ticks; i++)
            {
                AdvanceSimulation(1.0 / 60);
                _study.AfterTick(_tick);
            }
            return true;
        }
        catch (Exception error) { return StopFailedStudy(error); }
    }

    public void RecordStudyFrame(long intervalUsec) => _study?.Frame(intervalUsec);

    public bool EndStudy()
    {
        if (_study == null) return false;
        try { _study.Complete(); }
        catch (Exception error) { return StopFailedStudy(error); }
        _study.Dispose();
        _study = null;
        return true;
    }

    private bool StopFailedStudy(Exception error)
    {
        GD.PushError(error.ToString());
        _study.Fail(error);
        _study.Dispose();
        _study = null;
        return false;
    }
}
