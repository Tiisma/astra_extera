using AstraExtera.Galaxy;
using AstraTerra.Astronomy;

namespace AstraExtera.Sync;

/// <summary>Optional rendering extensions. Keep the mod loadable on the declared AstraTerra 0.13 floor.</summary>
internal static class PlanetRendering
{
    private static readonly System.Reflection.MethodInfo? WithSurfaceMap =
        typeof(NearBodyFace).GetMethod("WithSurfaceMap", [typeof(int), typeof(int), typeof(int[]), typeof(double), typeof(double)]);
    private static readonly System.Reflection.MethodInfo? WithRing = typeof(NearBodyFace).GetMethod("WithRing",
        [typeof(NearBodyFace), .. Enumerable.Repeat(typeof(double), 9)]);
    private static readonly System.Reflection.MethodInfo? WithRingProfile =
        typeof(NearBodyFace).GetMethod("WithRingProfile", [typeof(byte[])]);
    internal static readonly System.Reflection.PropertyInfo? Portrait = typeof(PlanetEntry).GetProperty("Portrait");
    internal static readonly System.Reflection.PropertyInfo? ParentPortrait = typeof(NearBodyEntry).GetProperty("Portrait");
    internal static readonly System.Reflection.PropertyInfo? EclipseGeometry = typeof(NearBodyLightSource).GetProperty("EclipseGeometry");
    internal static bool SeparateRings => WithRing is not null;

    internal static NearBodyFace AddSurfaceMap(NearBodyFace face, GiantAppearance giant, CelestialSource source,
        CelestialTexture texture, long seed, double homePeriodDays)
    {
        if (WithSurfaceMap is null) return face;
        var pixels = GiantSurfaceMap.Build(source, texture, giant, seed);
        // At day zero the observer faces the supplied disc's central meridian.
        return (NearBodyFace)WithSurfaceMap.Invoke(face, [GiantSurfaceMap.Width, GiantSurfaceMap.Height,
            pixels, GiantSurfaceMap.TurnsPerDay(giant, homePeriodDays), 0d])!;
    }

    internal static NearBodyFace AddRing(NearBodyFace face, GiantAppearance? appearance, double openness,
        CelestialSource? pixels = null, CelestialTexture? art = null)
    {
        if (WithRing is null || appearance?.Ring is not { } ring) return face;
        // Geometry-only calls on the server never load the PNG.
        var texture = new NearBodyFace(pixels?.Size ?? 0, pixels?.Pixels ?? [], 1);
        var ringed = (NearBodyFace)WithRing.Invoke(face, [texture, art?.InnerRadiusFraction ?? 0d,
            art?.OuterRadiusFraction ?? 0d, art?.BakedOpenness ?? 0d, ring.InnerRadiusPlanetRadii,
            ring.OuterRadiusPlanetRadii, ring.DivisionRadiusPlanetRadii, ring.OpticalDepth, openness,
            GiantAppearances.RingRollRadians(appearance)])!;
        return WithRingProfile is not null && art?.RadialRgba is { Length: > 0 } profile
            ? (NearBodyFace)WithRingProfile.Invoke(ringed, [profile])!
            : ringed;
    }
}
