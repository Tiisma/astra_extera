using System.Numerics;

namespace AstraExtera.Galaxy;

public enum AtmosphericFamily { Jovian, Saturnian, MethaneRich, Sulfurous, Hazy, Exotic }

/// <summary>Stored with the placement. No client or future palette change rerolls a saved globe.</summary>
public sealed record GiantAtmosphere(
    AtmosphericFamily Family, string TextureId, float Red, float Green, float Blue,
    float Saturation, float Contrast, float Rim)
{
    public string Label => Family == AtmosphericFamily.MethaneRich ? "Methane-rich" : Family.ToString();

    // The server needs colour measurements, never a bitmap. Load the same manifest as the client.
    private static readonly CelestialTextureManifest Artwork = ReadArtwork();

    private static CelestialTextureManifest ReadArtwork()
    {
        using var stream = typeof(GiantAtmosphere).Assembly.GetManifestResourceStream("celestial-textures.json")!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return CelestialTextureManifest.FromUtf8(buffer.ToArray());
    }

    // Work on a copy of the generator. Art choices must never move a moon or change a ring.
    public static GiantAppearance Author(GiantAppearance giant, SplitMix64 rng)
    {
        var family = rng.NextInt(100) switch
        {
            < 30 => AtmosphericFamily.Jovian,
            < 50 => AtmosphericFamily.Saturnian,
            < 65 => AtmosphericFamily.MethaneRich,
            < 80 => AtmosphericFamily.Sulfurous,
            < 90 => AtmosphericFamily.Hazy,
            _ => AtmosphericFamily.Exotic
        };
        ReadOnlySpan<int> pool = family switch
        {
            AtmosphericFamily.Jovian => [1, 11, 12, 10, 3],
            AtmosphericFamily.Saturnian => [10, 12, 3, 1, 6],
            AtmosphericFamily.MethaneRich => [5, 2, 8, 4, 6],
            AtmosphericFamily.Sulfurous => [7, 1, 12, 11],
            AtmosphericFamily.Hazy => [6, 9, 5, 11, 4],
            _ => [2, 5, 3, 8, 9]
        };
        var number = pool[rng.NextInt(pool.Length)];
        var id = FormattableString.Invariant($"gas-giant-{number:00}");
        var texture = Artwork.Giants.Single(t => t.Id == id);
        var original = new Vector3(texture.Red, texture.Green, texture.Blue);
        var (target, saturation) = family switch
        {
            AtmosphericFamily.Saturnian => (new Vector3(.86f,.74f,.49f), .36f),
            AtmosphericFamily.Sulfurous => (new Vector3(.84f,.40f,.21f), 1.22f),
            AtmosphericFamily.Hazy => (new Vector3(.68f,.74f,.79f), .24f),
            AtmosphericFamily.Exotic => (number switch
            {
                5 => new Vector3(.32f,.77f,.57f),
                3 or 9 => new Vector3(.79f,.39f,.63f),
                _ => new Vector3(.56f,.39f,.84f)
            }, .46f),
            _ => (original, 1f)
        };
        float Drift() => (float)rng.NextRange(-.045, .045);
        var tint = Vector3.Clamp(target + new Vector3(Drift(), Drift(), Drift()), new(.08f), new(.94f));
        var atmosphere = new GiantAtmosphere(family, id, tint.X, tint.Y, tint.Z,
            saturation + Drift(), (float)rng.NextRange(.90, 1.12), (float)rng.NextRange(.18, .38));
        // Preserve the 66:34 mixture used for the sky catalog and the chart's two band colours.
        var span = Vector3.Min(Vector3.One - tint, tint * .51f) * .8f;
        var light = tint + span;
        var dark = tint - span * (66f / 34f);
        return giant with
        {
            Atmosphere = atmosphere,
            BandLightR = light.X, BandLightG = light.Y, BandLightB = light.Z,
            BandDarkR = dark.X, BandDarkG = dark.Y, BandDarkB = dark.Z,
            Storm = giant.Storm is { } storm
                ? storm with { TintR = dark.X, TintG = dark.Y, TintB = dark.Z } : null
        };
    }

    /// <summary>Keep local cloud detail around the authored mean. Leave the source and alpha alone.</summary>
    public CelestialSource Apply(CelestialSource source, CelestialTexture texture)
    {
        var pixels = new int[source.Pixels.Length];
        var mean = new Vector3(texture.Red, texture.Green, texture.Blue);
        var tint = new Vector3(Red, Green, Blue);
        var radius = source.Size * (float)source.DiscFraction * .5f;
        for (var i = 0; i < pixels.Length; i++)
        {
            var value = source.Pixels[i];
            var rgb = new Vector3(CelestialFaceComposer.Red(value), CelestialFaceComposer.Green(value),
                CelestialFaceComposer.Blue(value)) / 255f;
            var detail = rgb - mean;
            var luma = Vector3.Dot(detail, new Vector3(.2126f, .7152f, .0722f));
            var colour = tint + Vector3.Lerp(new Vector3(luma), detail, Saturation) * Contrast;
            var x = (i % source.Size + .5f - source.Size * .5f) / radius;
            var y = (i / source.Size + .5f - source.Size * .5f) / radius;
            var limb = Math.Clamp((x*x + y*y - .81f) / .19f, 0f, 1f);
            colour = Vector3.Lerp(colour, Vector3.Lerp(tint, Vector3.One, .75f), Rim * limb * limb);
            colour = Vector3.Clamp(colour, Vector3.Zero, Vector3.One) * 255f;
            pixels[i] = CelestialFaceComposer.Pack((int)colour.X, (int)colour.Y, (int)colour.Z,
                CelestialFaceComposer.Alpha(value));
        }
        return source with { Pixels = pixels };
    }
}
