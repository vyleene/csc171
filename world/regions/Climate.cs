using System;
using Godot;
using Kinfield.People;
using Kinfield.Terrain;

namespace Kinfield;

internal enum Season { Spring, Summer, Autumn, Winter }

internal readonly record struct Climate(Season Season, int Celsius, bool Drought, bool Famine, int ForagePercent)
{
    internal double Exposure => ForagePercent == 0 ? 0 : Math.Max(0, Math.Abs(Celsius - 16) - 10) * 0.005;
    internal bool ColdSnap => Celsius <= -30;
    // Signed fraction of lethal outdoor exposure per second. Seasons last nine seconds.
    internal double ThermalRate => Celsius switch
    {
        <= -30 => -1.0 / 8.5,
        <= -20 => -1.0 / 15,
        <= -10 => -1.0 / 24,
        >= 40 => 1.0 / 8,
        >= 35 => 1.0 / 12,
        _ => 0,
    };
    internal int CropLoss(bool watered) => Famine ? 2 : Drought && !watered ? 1 : 0;

    internal static int Quarter(double seconds) => (int)((seconds + 1e-7) / (HumanLife.SecondsPerYear / 4));

    internal static Climate For(RegionType region, int seed, int quarter)
    {
        if (region == RegionType.BirchWoods) region = RegionType.Forest;
        var season = (Season)(quarter % 4);
        // Temperatures (spring through winter) and annual summer drought risk.
        var (spring, summer, autumn, winter, risk) = region switch
        {
            RegionType.Forest => (15, 24, 13, 3, 22),
            RegionType.Savanna => (28, 36, 30, 23, 45),
            RegionType.Tundra => (-5, 9, -7, -24, 12),
            _ => (0, 0, 0, 0, 0)
        };
        if (risk == 0) return default;
        int temperature = season switch
        {
            Season.Spring => spring, Season.Summer => summer, Season.Autumn => autumn, _ => winter
        };
        // Replay the same summer in autumn without consuming any agent RNG.
        uint roll = TerrainMath.SeedHash(new Vector3I(seed, quarter / 4, (int)region)) % 100;
        bool drought = season == Season.Summer && roll < risk;
        bool famine = season == Season.Autumn && roll < risk / 2;
        if (drought) temperature += 5;
        // Separate winter roll so a drought does not guarantee a cold snap.
        if (region == RegionType.Tundra && season == Season.Winter &&
            TerrainMath.SeedHash(new Vector3I(seed, quarter / 4, ~(int)region)) % 100 < 2)
            temperature = -34;
        int forage = famine ? 20 : drought ? 45 : temperature < -10 ? 50 : temperature < 6 ? 75 : 100;
        return new(season, temperature, drought, famine, forage);
    }
}
