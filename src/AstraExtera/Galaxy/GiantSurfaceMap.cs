using System.Numerics;

namespace AstraExtera.Galaxy;

/// <summary>Unlit, north-first longitude map for a rotating parent giant. Built once per sky.</summary>
public static class GiantSurfaceMap
{
    public const int Width = 1024;
    public const int Height = Width / 2;

    // A day on the locked moon advances the observer by one complete orbit. The
    // saved spin period is in Earth hours and can run opposite to that orbit.
    public static double TurnsPerDay(GiantAppearance giant, double homePeriodDays)
    {
        var spin = IntrinsicTurnsPerDay(giant, homePeriodDays);
        return spin == 0 ? 0 : spin - 1;
    }

    internal static double IntrinsicTurnsPerDay(GiantAppearance giant, double homePeriodDays)
    {
        if (!double.IsFinite(giant.RotationPeriodHours) || giant.RotationPeriodHours <= 0) return 0;
        var days = double.IsFinite(homePeriodDays) && homePeriodDays > 0 ? homePeriodDays : 1;
        return (giant.Retrograde ? -24 : 24) * days / giant.RotationPeriodHours;
    }

    public static int[] Build(CelestialSource source, CelestialTexture texture, GiantAppearance giant, long seed)
    {
        // The rim is view dependent. It must never turn across the face with the clouds.
        var globe = giant.Atmosphere is { } air ? (air with { Rim = 0 }).Apply(source, texture) : source;
        var pixels = new int[Width * Height];
        // The source sheets have transparent cut-outs and colour bleed at the
        // limb. The inner 95% is fully covered across all twelve shipped discs.
        var radius = .5f * globe.Size * (float)globe.DiscFraction * .95f;
        var scan = new Vector3[globe.Size];
        var centre = .5f * (globe.Size - 1);
        var rng = new SplitMix64(seed);
        var phase = (float)rng.NextRange(0, Math.Tau);
        Span<float> east = stackalloc float[Width];
        Span<float> front = stackalloc float[Width];
        for (int x = 0; x < Width; x++)
        {
            float longitude = MathF.Tau * ((x + .5f) / Width - .5f);
            east[x] = MathF.Sin(longitude);
            // Cross-fade before reaching the foreshortened edge of the supplied disc.
            front[x] = Smooth((1.36f - Math.Abs(longitude)) / .46f);
        }

        for (int y = 0; y < Height; y++)
        {
            float latitude = MathF.PI * (.5f - (y + .5f) / Height);
            var (sin, cos) = MathF.SinCos(latitude);
            ReadLatitude(globe, centre - radius * sin, scan);
            float span = radius * cos;
            var pole = Sample(scan, centre);
            var longitudeWeight = Smooth((cos - .02f) / .20f);

            // The disc has only one hemisphere. Continue its belts with overlapping
            // strips of the same latitude. Different windings and shear keep the
            // unseen side from containing a mirrored copy of the front's storms.
            float shiftA = .17f * MathF.Sin(9 * latitude + phase) + .035f * MathF.Sin(23 * latitude);
            float shiftB = .11f * MathF.Cos(13 * latitude - phase) + .31f;
            for (int x = 0; x < Width; x++)
            {
                float u = (x + .5f) / Width;
                Vector3 colour = default;
                if (front[x] < 1)
                {
                    var a = Strip(scan, centre, span, 2 * u + shiftA);
                    var b = Strip(scan, centre, span, 3 * u + shiftB);
                    colour = Vector3.Lerp(a, b, .4f);
                }
                if (front[x] > 0)
                {
                    var original = Sample(scan, centre + span * east[x]);
                    colour = Vector3.Lerp(colour, original, front[x]);
                }
                colour = Vector3.Lerp(pole, colour, longitudeWeight) + new Vector3(.5f);
                pixels[y * Width + x] = CelestialFaceComposer.Pack((int)colour.X, (int)colour.Y, (int)colour.Z, 255);
            }
        }
        return pixels;
    }

    private static Vector3 Strip(Vector3[] scan, float centre, float span, float turns)
    {
        // Two overlapping half-width samples. At each wrap the discontinuous
        // sample has zero weight and zero slope, including at the dateline.
        float t = turns - MathF.Floor(turns);
        float first = 1.8f * (t - .5f);
        float second = first < 0 ? first + .9f : first - .9f;
        return Vector3.Lerp(Sample(scan, centre + span * first),
            Sample(scan, centre + span * second), Smooth(Math.Abs(2 * t - 1)));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // All the samples along a parallel use the same two rows. Interpolate
    // between those rows once, leaving only a linear lookup per longitude.
    private static void ReadLatitude(CelestialSource source, float y, Vector3[] scan)
    {
        static Vector3 Rgb(int value) => new(value & 255, value >> 8 & 255, value >> 16 & 255);
        y = Math.Clamp(y, 0, source.Size - 1);
        int top = (int)y * source.Size, bottom = Math.Min((int)y + 1, source.Size - 1) * source.Size;
        for (int i = 0; i < scan.Length; i++)
        {
            scan[i] = Vector3.Lerp(Rgb(source.Pixels[top + i]), Rgb(source.Pixels[bottom + i]), y - (int)y);
        }
    }

    private static Vector3 Sample(Vector3[] scan, float x)
    {
        x = Math.Clamp(x, 0, scan.Length - 1);
        return Vector3.Lerp(scan[(int)x], scan[Math.Min((int)x + 1, scan.Length - 1)], x - (int)x);
    }
}
