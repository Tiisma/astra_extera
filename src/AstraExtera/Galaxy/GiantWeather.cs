using System.Numerics;

namespace AstraExtera.Galaxy;

/// <summary>
/// View-independent weather inputs derived from the saved giant. Only the live sky
/// uses them. Storm spans are full diameters and longitude starts at the map seam.
/// </summary>
public readonly record struct GiantWeather(
    Vector3 Tint, float Rim, int Bands, double WindTurnsPerDay,
    double StormLongitudeTurns, double StormLatitudeDeg, double StormWidthDeg,
    double StormHeightDeg, Vector3 StormTint)
{
    public static GiantWeather For(GiantAppearance giant, long worldSeed, double homePeriodDays)
    {
        var air = giant.Atmosphere;
        var dark = new Vector3(giant.BandDarkR, giant.BandDarkG, giant.BandDarkB);
        // Legacy skies use the same band mixture as the planet catalog.
        var tint = air is null
            ? new Vector3(giant.BandLightR, giant.BandLightG, giant.BandLightB) * .66f + dark * .34f
            : new Vector3(air.Red, air.Green, air.Blue);

        // Artistic peak jet speeds, expressed as fractions of the intrinsic
        // spin. A synchronous planet still has wind even when its face stands still.
        double shear = air?.Family switch
        {
            AtmosphericFamily.Jovian => .022,
            AtmosphericFamily.Saturnian => .028,
            AtmosphericFamily.MethaneRich => .018,
            AtmosphericFamily.Sulfurous => .016,
            AtmosphericFamily.Hazy => .010,
            AtmosphericFamily.Exotic => .025,
            _ => .020
        };
        var wind = GiantSurfaceMap.IntrinsicTurnsPerDay(giant, homePeriodDays) * shear;

        // Saved storms have no authored longitude. Use a separate seed stream
        // for that and for a small visual eddy where there is no named storm.
        var rng = new SplitMix64(worldSeed ^ 0x57494E44L);
        var storm = giant.Storm;
        return new GiantWeather(tint, air?.Rim ?? .24f, giant.BandCount, wind,
            rng.NextUnit(), storm?.LatitudeDeg ?? rng.NextRange(-30, 30),
            storm?.LongitudeSpanDeg ?? rng.NextRange(6, 10),
            storm?.LatitudeSpanDeg ?? rng.NextRange(3, 5),
            storm is null ? dark : new Vector3(storm.TintR, storm.TintG, storm.TintB));
    }
}
