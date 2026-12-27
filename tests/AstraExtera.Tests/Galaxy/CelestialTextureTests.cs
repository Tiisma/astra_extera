using AstraExtera.Galaxy;
using AstraExtera.Client;
using AstraExtera.Sync;
using AstraTerra.Astronomy;
using Xunit;

namespace AstraExtera.Tests.Galaxy;

/// <summary>
/// The shipped artwork, its manifest, and the compositor that turns a picture plus an authored ring
/// into the face a near body is drawn with.
/// </summary>
public sealed class CelestialTextureTests
{
    /// <summary>Where the mod's own copy of the artwork lives, relative to the repository.</summary>
    private static readonly string AssetRoot = FindAssetRoot();

    [Fact]
    public void The_Shipped_Manifest_Describes_Every_Shipped_Texture()
    {
        var manifest = LoadManifest();

        Assert.Equal(CelestialTextureManifest.CurrentSchemaVersion, manifest.SchemaVersion);
        Assert.NotEmpty(manifest.Giants);
        Assert.NotEmpty(manifest.Moons);
        Assert.NotEmpty(manifest.Rings);

        foreach (var texture in manifest.Textures)
        {
            Assert.True(
                File.Exists(Path.Combine(AssetRoot, "textures", "celestial", texture.File)),
                $"{texture.File} is in the manifest but not shipped");
            Assert.InRange(texture.Red, 0.0f, 1.0f);
            Assert.InRange(texture.Green, 0.0f, 1.0f);
            Assert.InRange(texture.Blue, 0.0f, 1.0f);
            Assert.InRange(texture.DiscFraction, 0.1, 1.0);
        }

        foreach (var ring in manifest.Rings)
        {
            Assert.Equal(64 * 4, ring.RadialRgba!.Length);
            Assert.InRange(ring.BakedOpenness, 0.02, 0.9);
            Assert.InRange(ring.OuterRadiusFraction, 0.2, 0.5);
            Assert.True(ring.InnerRadiusFraction < ring.OuterRadiusFraction);
        }
    }

    /// <summary>
    /// The artwork is fixed and the generator is not, so the match has to be made on colour: a giant
    /// authored with blue methane decks must not come back as Jupiter.
    /// </summary>
    [Fact]
    public void A_Giant_Gets_The_Picture_Nearest_The_Colour_It_Was_Authored()
    {
        var manifest = LoadManifest();
        var blue = manifest.PickGiant(Face(0.55f, 0.70f, 0.95f, 0.15f, 0.35f, 0.72f), 42);
        var tan = manifest.PickGiant(Face(0.95f, 0.88f, 0.72f, 0.62f, 0.40f, 0.24f), 42);

        Assert.NotNull(blue);
        Assert.NotNull(tan);
        Assert.True(blue.Blue > blue.Red, $"{blue.Id} is not a blue world");
        Assert.True(tan.Red > tan.Blue, $"{tan.Id} is not a warm world");
        Assert.NotEqual(blue.Id, tan.Id);

        // Same seed, same save, same world every time.
        Assert.Equal(blue.Id, manifest.PickGiant(Face(0.55f, 0.70f, 0.95f, 0.15f, 0.35f, 0.72f), 42)!.Id);
    }

    [Fact]
    public void A_Sooty_Ring_Does_Not_Come_Back_As_A_Sheet_Of_Ice()
    {
        var manifest = LoadManifest();
        var ice = manifest.PickRing(Ring(RingComposition.Ice, 0.95f, 0.95f, 0.97f), 7);
        var soot = manifest.PickRing(Ring(RingComposition.Soot, 0.40f, 0.36f, 0.34f), 7);

        Assert.NotNull(ice);
        Assert.NotNull(soot);
        Assert.True(ice.Red + ice.Green + ice.Blue > soot.Red + soot.Green + soot.Blue);
        Assert.Null(manifest.PickRing(null, 7));
    }

    [Fact]
    public void Every_Moon_Picture_Is_A_Real_One_And_The_Same_Moon_Keeps_Its_Own()
    {
        var manifest = LoadManifest();
        var first = manifest.PickMoon(42, 1);
        var second = manifest.PickMoon(42, 2);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal("moon", first.Kind);
        Assert.Equal(first.Id, manifest.PickMoon(42, 1)!.Id);
        Assert.NotEqual(first.Id, manifest.PickMoon(43, 1)!.Id);
    }

    /// <summary>
    /// The whole point of the compositor: a ringed giant's face is wider than its globe, the ring
    /// runs at the tilt the giant was given, and the globe sits in front of half of it.
    /// </summary>
    [Fact]
    public void A_Ringed_Face_Puts_The_Globe_Inside_Its_Rings()
    {
        var manifest = LoadManifest();
        var giant = manifest.Giants.First();
        var ringRecord = manifest.Rings.First();
        var ring = new PlanetRing(1.4, 2.6, 0.85, 0.0, RingComposition.Ice, 0.95f, 0.95f, 0.97f);

        var face = CelestialFaceComposer.Compose(
            Source(giant),
            Source(ringRecord),
            ringRecord,
            ring,
            openness: 0.45,
            rollRadians: 0.0,
            size: 256);

        Assert.Equal(256, face.Size);
        Assert.Equal(256 * 256, face.Pixels.Length);

        // The globe fills its share of the face and no more.
        Assert.Equal(CelestialFaceComposer.FaceMargin / ring.OuterRadiusPlanetRadii, face.DiscFraction, 6);

        var centre = 128;
        var globeRadius = (int)(128 * face.DiscFraction);
        Assert.Equal(255, Alpha(face, centre, centre));
        Assert.Equal(0, Alpha(face, 2, 2));

        // Ring pixels outside the globe, on the ring's long axis.
        var ringPixels = 0;
        for (var x = centre + globeRadius + 4; x < 250; x++)
        {
            if (Alpha(face, x, centre) > 0)
            {
                ringPixels++;
            }
        }

        Assert.True(ringPixels > 0, "the ring drew nothing beyond the globe");

        // Straight up from the centre is inside the globe, then empty sky: an open ring is an
        // ellipse, so it must not reach as far up the face as it does across it.
        Assert.Equal(0, Alpha(face, centre, 4));
    }

    [Fact]
    public void An_Untilted_Ring_Collapses_To_A_Line_And_A_Ringless_Giant_Fills_Its_Face()
    {
        var manifest = LoadManifest();
        var giant = manifest.Giants.First();
        var ringRecord = manifest.Rings.First();
        var ring = new PlanetRing(1.4, 2.6, 0.85, 0.0, RingComposition.Ice, 0.95f, 0.95f, 0.97f);

        var edgeOn = CelestialFaceComposer.Compose(
            Source(giant), Source(ringRecord), ringRecord, ring, openness: 0.0, rollRadians: 0.0, size: 128);
        var open = CelestialFaceComposer.Compose(
            Source(giant), Source(ringRecord), ringRecord, ring, openness: 0.6, rollRadians: 0.0, size: 128);

        Assert.True(Painted(edgeOn) < Painted(open), "an edge-on ring should cover less than an open one");

        var bare = CelestialFaceComposer.Compose(
            Source(giant), null, null, null, openness: 0.0, rollRadians: 0.0, size: 128);
        Assert.Equal(CelestialFaceComposer.FaceMargin, bare.DiscFraction, 6);
        Assert.Equal(255, Alpha(bare, 64, 64));
    }

    /// <summary>
    /// The two halves of a ring meet along its major axis. Together they have to add back up to the
    /// whole ring -- no seam down the middle, and no double-drawn band either.
    /// </summary>
    [Fact]
    public void The_Two_Halves_Of_A_Ring_Add_Back_Up_To_One_Ring()
    {
        var manifest = LoadManifest();
        var giant = manifest.Giants.First();
        var ringRecord = manifest.Rings.First();
        var ring = new PlanetRing(1.4, 2.8, 0.9, 0.0, RingComposition.Ice, 0.95f, 0.95f, 0.97f);

        var face = CelestialFaceComposer.Compose(
            Source(giant), Source(ringRecord), ringRecord, ring, openness: 0.5, rollRadians: 0.4, size: 256);

        // Walk the ring's major axis out from the globe on both sides: the ring is there on both,
        // and neither side is a row of half-transparent pixels where the split ran.
        var centre = 128;
        var globeRadius = (int)(128 * face.DiscFraction);
        var above = 0;
        var below = 0;
        for (var radius = globeRadius + 6; radius < 120; radius++)
        {
            var dx = Math.Cos(0.4) * radius;
            var dy = Math.Sin(0.4) * radius;
            if (Alpha(face, (int)(centre + dx), (int)(centre + dy)) > 40)
            {
                above++;
            }

            if (Alpha(face, (int)(centre - dx), (int)(centre - dy)) > 40)
            {
                below++;
            }
        }

        Assert.True(above > 0 && below > 0, $"the ring is missing on one side: {above} vs {below}");
    }

    /// <summary>
    /// The game filters this texture when it draws it, and filtering mixes colour without regard to
    /// alpha. A transparent black pixel beside the planet's rim therefore gets blended into the rim
    /// and draws a dark line round the planet, which is exactly what it did.
    /// </summary>
    [Fact]
    public void Nothing_Transparent_Beside_The_Planet_Is_Left_Black_To_Bleed_Into_It()
    {
        var manifest = LoadManifest();
        var face = CelestialFaceComposer.Compose(
            Source(manifest.Giants.First()),
            ring: null,
            ringRecord: null,
            authoredRing: null,
            openness: 0.0,
            rollRadians: 0.0,
            size: 256);

        // Walk out along a row until the globe ends, then check the first transparent pixels past
        // it carry the globe's colour rather than black.
        var centre = 128;
        var edge = 0;
        for (var x = centre; x < 256; x++)
        {
            if (Alpha(face, x, centre) == 0)
            {
                edge = x;
                break;
            }
        }

        Assert.True(edge > centre, "the globe never ended");
        for (var x = edge; x < Math.Min(edge + 3, 256); x++)
        {
            var pixel = face.Pixels[(centre * face.Size) + x];
            Assert.Equal(0, CelestialFaceComposer.Alpha(pixel));
            Assert.True(
                CelestialFaceComposer.Red(pixel) > 20,
                $"the pixel at {x} is transparent black, and will bleed a dark rim into the planet");
        }
    }

    [Fact]
    public void A_Body_With_No_Artwork_Still_Gets_A_Face()
    {
        var flat = CelestialFaceComposer.Flat(64, 0.8f, 0.5f, 0.2f);

        Assert.Equal(255, Alpha(flat, 32, 32));
        Assert.Equal(204, CelestialFaceComposer.Red(flat.Pixels[(32 * 64) + 32]));
        Assert.Equal(0, Alpha(flat, 0, 0));
    }

    /// <summary>
    /// Writes a real composed face out where it can be looked at. Asserting a picture is pretty is
    /// not a thing a test can do, so this only checks it was drawn at all.
    /// </summary>
    [Fact]
    public void A_Composed_Face_Can_Be_Written_Out_For_Inspection()
    {
        var manifest = LoadManifest();
        var giant = manifest.PickGiant(Face(0.95f, 0.88f, 0.72f, 0.62f, 0.40f, 0.24f), 42)!;
        var ringRecord = manifest.PickRing(Ring(RingComposition.Ice, 0.95f, 0.95f, 0.97f), 42)!;
        var ring = new PlanetRing(1.35, 2.9, 0.9, 2.1, RingComposition.Ice, 0.95f, 0.95f, 0.97f);

        var face = CelestialFaceComposer.Compose(
            Source(giant), Source(ringRecord), ringRecord, ring, openness: 0.42, rollRadians: -0.35, size: 512);

        var output = Environment.GetEnvironmentVariable("ASTRAEXTERA_FACE_DUMP");
        if (!string.IsNullOrEmpty(output))
        {
            WriteRgbPng(output, face);

            // The view a moon world actually gets: inside the ring plane, where the whole system
            // compresses into a line and any aliasing in the sampling shows up as dashes.
            WriteRgbPng(
                Path.ChangeExtension(output, null) + "-edge-on.png",
                CelestialFaceComposer.Compose(
                    Source(giant), Source(ringRecord), ringRecord, ring, openness: 0.025, rollRadians: -0.35, size: 512));
        }

        Assert.True(Painted(face) > 20_000, "the composed face came out nearly empty");
    }

    private static void WriteRgbPng(string path, CelestialFace face)
    {
        var rgb = new byte[face.Size * face.Size * 3];
        for (var i = 0; i < face.Pixels.Length; i++)
        {
            var pixel = face.Pixels[i];
            var alpha = CelestialFaceComposer.Alpha(pixel) / 255.0;
            rgb[i * 3] = (byte)(CelestialFaceComposer.Red(pixel) * alpha + (11 * (1 - alpha)));
            rgb[(i * 3) + 1] = (byte)(CelestialFaceComposer.Green(pixel) * alpha + (16 * (1 - alpha)));
            rgb[(i * 3) + 2] = (byte)(CelestialFaceComposer.Blue(pixel) * alpha + (32 * (1 - alpha)));
        }

        File.WriteAllBytes(path, RgbPng.Encode(face.Size, face.Size, rgb));
    }

    [Fact]
    public void Every_manifest_colour_is_the_alpha_weighted_mean_of_the_shipped_png()
    {
        foreach (var texture in LoadManifest().Textures)
        {
            var pixels = Source(texture).Pixels;
            long red = 0, green = 0, blue = 0, weight = 0;
            foreach (var pixel in pixels)
            {
                var alpha = CelestialFaceComposer.Alpha(pixel);
                weight += alpha;
                red += alpha * CelestialFaceComposer.Red(pixel);
                green += alpha * CelestialFaceComposer.Green(pixel);
                blue += alpha * CelestialFaceComposer.Blue(pixel);
            }
            Assert.True(weight > 0);
            Assert.InRange(Math.Abs(texture.Red - red / (255.0 * weight)), 0, .000051);
            Assert.InRange(Math.Abs(texture.Green - green / (255.0 * weight)), 0, .000051);
            Assert.InRange(Math.Abs(texture.Blue - blue / (255.0 * weight)), 0, .000051);
        }
    }

    [Fact]
    public void Saved_globes_keep_their_original_lookup_but_new_worlds_reach_the_full_library()
    {
        var manifest = LoadManifest();
        var legacy = Face(.95f, .895f, .8f, .63f, .39f, .24f);
        Assert.Equal("gas-giant-09", manifest.SavedGlobe(legacy, 42)!.Id);
        var ids = new HashSet<string>();
        var families = new Dictionary<AtmosphericFamily, int>();
        for (var seed = 1; seed <= 1200; seed++)
        {
            var placement = GalaxyGenerator.Generate(seed, new GalaxyConstraints(WorldKindConstraint.Moon));
            var appearance = placement.System.ParentGiantAppearance!;
            var air = Assert.IsType<GiantAtmosphere>(appearance.Atmosphere);
            var selected = manifest.SavedGlobe(appearance, seed);
            Assert.Equal(air.TextureId, selected!.Id);
            ids.Add(selected.Id);
            families[air.Family] = families.GetValueOrDefault(air.Family) + 1;
            if (seed > 30) continue;
            var restored = GalaxyPlacementCodec.FromUtf8(GalaxyPlacementCodec.ToUtf8(placement));
            Assert.Equal(appearance, restored.System.ParentGiantAppearance);
            Assert.Equal(air, GalaxyGenerator.Generate(seed, new GalaxyConstraints(WorldKindConstraint.Moon))
                .System.ParentGiantAppearance!.Atmosphere);
            var catalog = LocalSystemSky.Author(placement);
            for (var i = 0; i < catalog.Planets.Count; i++)
            {
                if (placement.System.Companions[i].Appearance?.Atmosphere is not { } tint) continue;
                Assert.Equal(tint.Red, catalog.Planets[i].TintR, 5);
                Assert.Equal(tint.Green, catalog.Planets[i].TintG, 5);
                Assert.Equal(tint.Blue, catalog.Planets[i].TintB, 5);
            }
        }
        Assert.Equal(12, ids.Count);
        Assert.Equal(6, families.Count);
        Assert.All(families.Values, count => Assert.InRange(count, 60, 440));
    }

    [Fact]
    public void Grading_preserves_coverage_and_leaves_the_cached_png_untouched()
    {
        var manifest = LoadManifest();
        var rng = new SplitMix64(888);
        var appearance = GiantAppearances.Sample(ref rng, CompanionRole.ShepherdGiant, 180);
        var texture = manifest.SavedGlobe(appearance, 888)!;
        var source = Source(texture);
        var original = source.Pixels.ToArray();
        var processed = appearance.Atmosphere!.Apply(source, texture);
        Assert.Equal(original, source.Pixels);
        Assert.NotEqual(original, processed.Pixels);
        Assert.Equal(original.Select(CelestialFaceComposer.Alpha), processed.Pixels.Select(CelestialFaceComposer.Alpha));
        var noRim = (appearance.Atmosphere with { Rim = 0 }).Apply(source, texture);
        Assert.NotEqual(noRim.Pixels, processed.Pixels);
        var center = source.Size * (source.Size + 1) / 2;
        Assert.Equal(noRim.Pixels[center], processed.Pixels[center]);
    }

    [Fact]
    public void Spin_is_relative_to_the_locking_orbit_and_preserves_retrograde_motion()
    {
        var giant = GalaxyGenerator.Generate(369).System.ParentGiantAppearance!
            with { RotationPeriodHours = 12, Retrograde = false };
        Assert.Equal(0, GiantSurfaceMap.TurnsPerDay(giant, .5));
        Assert.Equal(3, GiantSurfaceMap.TurnsPerDay(giant, 2));
        Assert.Equal(-5, GiantSurfaceMap.TurnsPerDay(giant with { Retrograde = true }, 2));
        Assert.Equal(0, GiantSurfaceMap.TurnsPerDay(giant with { RotationPeriodHours = 0 }, 1));
    }

    [Fact]
    public void Every_family_has_an_opaque_wrap_without_a_painted_rim()
    {
        var rng = new SplitMix64(542);
        var seen = new HashSet<AtmosphericFamily>();
        var manifest = LoadManifest();
        for (int seed = 1; seed <= 200 && seen.Count < 6; seed++)
        {
            var giant = GiantAppearances.Sample(ref rng, CompanionRole.ShepherdGiant, 180);
            var air = giant.Atmosphere!;
            if (!seen.Add(air.Family)) continue;
            var art = manifest.SavedGlobe(giant, seed)!;
            var source = Source(art);
            var map = GiantSurfaceMap.Build(source, art, giant, seed);
            const int w = GiantSurfaceMap.Width, h = GiantSurfaceMap.Height;
            Assert.Equal(w * h, map.Length);
            Assert.True(Array.TrueForAll(map, p => CelestialFaceComposer.Alpha(p) == 255));
            Assert.True(map.AsSpan(0, w).IndexOfAnyExcept(map[0]) < 0);
            Assert.True(map.AsSpan((h - 1) * w).IndexOfAnyExcept(map[^1]) < 0);

            // Compare the dateline with ordinary adjacent columns, including
            // naturally fine detail in the belts.
            static int Delta(int a, int b) => Math.Abs((a & 255) - (b & 255))
                + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a >> 16 & 255) - (b >> 16 & 255));
            double seam = 0, nearby = 0;
            for (int y = 0; y < h; y++)
            {
                var i = y * w;
                seam += Delta(map[i], map[i + w - 1]);
                nearby += Delta(map[i], map[i + 1]) + Delta(map[i + w - 2], map[i + w - 1]);
            }
            Assert.True(seam <= nearby + h, $"Visible seam in {art.Id}");
            if (seen.Count != 1) continue;
            var anotherRim = giant with { Atmosphere = air with { Rim = 1 } };
            Assert.True(map.SequenceEqual(GiantSurfaceMap.Build(source, art, anotherRim, seed)));
            Assert.False(map.SequenceEqual(GiantSurfaceMap.Build(source, art, giant, seed + 1)));
        }
        Assert.Equal(6, seen.Count);
    }

    [Fact]
    public void Seed_369_supplies_a_clock_and_map_only_to_the_live_parent()
    {
        var property = typeof(NearBodyFace).GetProperty("SurfaceMap");
        if (property is null) return; // Older renderers use the existing disc.
        var placement = GalaxyGenerator.Generate(369);
        var catalog = NearBodyExport.Build(placement, new Artwork());
        var giant = catalog.Bodies.Single(b => b.Kind == NearBodyKind.ParentPlanet);
        var surface = property.GetValue(giant.Face);
        Assert.NotNull(surface);
        T Field<T>(string name) => Assert.IsType<T>(surface.GetType().GetProperty(name)!.GetValue(surface));
        Assert.Equal(GiantSurfaceMap.Width, Field<int>("Width"));
        Assert.Equal(GiantSurfaceMap.Height, Field<int>("Height"));
        Assert.Equal(1.0368697564479503, Field<double>("TurnsPerDay"), 9);
        Assert.Equal(0, Field<double>("InitialTurns"));
        Assert.All(catalog.Bodies.Where(b => b.Kind == NearBodyKind.Moon), b => Assert.Null(property.GetValue(b.Face)));
        var portrait = Assert.IsType<NearBodyFace>(typeof(NearBodyEntry).GetProperty("Portrait")!.GetValue(giant));
        Assert.Null(property.GetValue(portrait));
        var light = NearBodyLightExport.BuildLightSource(placement)!;
        var geometry = Assert.IsType<NearBodyCatalog>(typeof(NearBodyLightSource)
            .GetProperty("EclipseGeometry")!.GetValue(light));
        Assert.All(geometry.Bodies, b => Assert.Null(property.GetValue(b.Face)));
    }

    [Fact]
    public void Each_weather_family_preserves_the_saved_palette_and_uses_intrinsic_spin()
    {
        var giant = GalaxyGenerator.Generate(369).System.ParentGiantAppearance!
            with { RotationPeriodHours = 12, Retrograde = false };
        var speeds = new HashSet<double>();
        foreach (var family in Enum.GetValues<AtmosphericFamily>())
        {
            var air = giant.Atmosphere! with { Family = family };
            var parent = giant with { Atmosphere = air };
            var weather = GiantWeather.For(parent, 369, .5);
            Assert.Equal(0, GiantSurfaceMap.TurnsPerDay(parent, .5));
            Assert.InRange(weather.WindTurnsPerDay, .01, .03);
            speeds.Add(weather.WindTurnsPerDay);
            Assert.Equal(-2 * weather.WindTurnsPerDay,
                GiantWeather.For(parent with { Retrograde = true }, 369, 1).WindTurnsPerDay);
            Assert.Equal((air.Red, air.Green, air.Blue, air.Rim),
                (weather.Tint.X, weather.Tint.Y, weather.Tint.Z, weather.Rim));
            Assert.Equal(parent.BandCount, weather.Bands);
        }
        Assert.Equal(6, speeds.Count);
    }

    [Fact]
    public void Legacy_weather_uses_the_band_mix_and_keeps_the_full_named_storm()
    {
        var storm = new PlanetStorm("Eye", -23, 28, 13, 220, .85f, .21f, .14f);
        var parent = Face(.8f, .6f, .4f, .4f, .2f, .1f) with { Storm = storm };
        var weather = GiantWeather.For(parent, 8, 1);
        Assert.Equal(.664f, weather.Tint.X, 5);
        Assert.Equal(.464f, weather.Tint.Y, 5);
        Assert.Equal(.298f, weather.Tint.Z, 5);
        Assert.Equal((storm.LatitudeDeg, storm.LongitudeSpanDeg, storm.LatitudeSpanDeg),
            (weather.StormLatitudeDeg, weather.StormWidthDeg, weather.StormHeightDeg));
        Assert.Equal((storm.TintR, storm.TintG, storm.TintB),
            (weather.StormTint.X, weather.StormTint.Y, weather.StormTint.Z));
        Assert.Equal(weather, GiantWeather.For(parent, 8, 1));
        Assert.NotEqual(weather.StormLongitudeTurns, GiantWeather.For(parent, 9, 1).StormLongitudeTurns);
    }

    [Fact]
    public void Seed_369_gets_a_small_visual_eddy_without_adding_a_storm_to_the_save()
    {
        var placement = GalaxyGenerator.Generate(369);
        var parent = placement.System.ParentGiantAppearance!;
        var weather = GiantWeather.For(parent, 369, 1);
        Assert.Null(parent.Storm);
        Assert.InRange(weather.StormWidthDeg, 6, 10);
        Assert.InRange(weather.StormHeightDeg, 3, 5);
        Assert.Equal(.7948709684227065, weather.StormLongitudeTurns, 10);
        Assert.Equal(.044811134641854905, weather.WindTurnsPerDay, 10);
        var property = typeof(NearBodyFace).GetProperty("Weather");
        if (property is null) return; // The dependency floor still gets the static face.
        var catalog = NearBodyExport.Build(placement, new Artwork());
        var giant = catalog.Bodies.Single(b => b.Kind == NearBodyKind.ParentPlanet);
        var value = property.GetValue(giant.Face);
        Assert.NotNull(value);
        T Field<T>(string name) => Assert.IsType<T>(value.GetType().GetProperty(name)!.GetValue(value));
        Assert.Equal(weather.Bands, Field<int>("Bands"));
        Assert.Equal(weather.Rim, Field<float>("Rim"));
        Assert.Equal(weather.WindTurnsPerDay, Field<double>("WindTurnsPerDay"));
        Assert.Equal(weather.StormLongitudeTurns, Field<double>("StormLongitudeTurns"));
        Assert.Equal(weather.StormLatitudeDeg, Field<double>("StormLatitudeDeg"));
        Assert.Equal(weather.StormWidthDeg, Field<double>("StormWidthDeg"));
        Assert.Equal(weather.StormHeightDeg, Field<double>("StormHeightDeg"));
        Assert.Equal((weather.Tint.X, weather.Tint.Y, weather.Tint.Z),
            (Field<float>("Red"), Field<float>("Green"), Field<float>("Blue")));
        Assert.Equal((weather.StormTint.X, weather.StormTint.Y, weather.StormTint.Z),
            (Field<float>("StormRed"), Field<float>("StormGreen"), Field<float>("StormBlue")));
        Assert.All(catalog.Bodies.Where(b => b.Kind == NearBodyKind.Moon), b => Assert.Null(property.GetValue(b.Face)));
    }

    private sealed class Artwork : ICelestialTextures
    {
        public CelestialTextureManifest Manifest { get; } = LoadManifest();
        public CelestialSource? Load(CelestialTexture? texture) => texture is null ? null : Source(texture);
    }

    [Fact]
    public void Shipped_globe_and_eclipse_source_agree_with_or_without_the_separate_ring_api()
    {
        var placement = GalaxyGenerator.Generate(123, new GalaxyConstraints(WorldKindConstraint.Moon,
            ParentGiantRings: PresenceConstraint.Required));
        var parent = placement.System.ParentGiantAppearance!;
        var catalog = NearBodyExport.Build(placement, new Artwork());
        var giant = catalog.Bodies.Single(b => b.Kind == NearBodyKind.ParentPlanet);
        var light = NearBodyLightExport.BuildLightSource(placement)!;
        var expected = NearSky.AngularDiameterDeg(LocalSystem.GiantRadiusEarthRadii(
            placement.System.ParentGiantMassEarth!.Value), placement.System.MoonOrbitalDistanceEarthRadii!.Value);
        Assert.Equal(expected, light.AngularDiameterDeg, 8);
        var angle = Math.Atan(Math.Tan(giant.AngularDiameterDeg * Math.PI / 360) * giant.Face.DiscFraction);
        Assert.Equal(expected, angle * 360 / Math.PI, 8);
        Assert.Contains(giant.Face.RgbaPixels, p => CelestialFaceComposer.Alpha(p) == 255);
        if (typeof(NearBodyFace).GetProperty("Ring") is { } ring)
        {
            Assert.NotNull(ring.GetValue(giant.Face));
            Assert.Equal(CelestialFaceComposer.FaceMargin, giant.Face.DiscFraction);
            var portrait = Assert.IsType<NearBodyFace>(typeof(NearBodyEntry).GetProperty("Portrait")!.GetValue(giant));
            Assert.Equal(parent.Atmosphere!.Label, typeof(NearBodyFace).GetProperty("Atmosphere")!.GetValue(portrait));
            var geometry = Assert.IsType<NearBodyCatalog>(typeof(NearBodyLightSource).GetProperty("EclipseGeometry")!.GetValue(light));
            Assert.Equal(catalog.Bodies.Count, geometry.Bodies.Count);
            Assert.All(geometry.Bodies, b => Assert.Empty(b.Face.RgbaPixels));
            Assert.NotNull(ring.GetValue(geometry.Bodies[0].Face));
        }
        else
        {
            Assert.Equal(CelestialFaceComposer.FaceMargin / parent.Ring!.OuterRadiusPlanetRadii, giant.Face.DiscFraction, 8);
        }
    }

    [Fact]
    public void Seed_369_uses_the_same_sparse_ice_bands_for_the_sky_and_server_eclipses()
    {
        var placement = GalaxyGenerator.Generate(369);
        var art = LoadManifest().PickRing(placement.System.ParentGiantAppearance!.Ring, 369)!;
        Assert.Equal("ring-12", art.Id);
        var alpha = art.RadialRgba!.Where((_, i) => i % 4 == 3).ToArray();
        Assert.InRange(alpha.Average(x => (double)x) / 255, .35, .5);
        Assert.True(alpha.Min() < 20 && alpha.Max() > 180);

        // The older dependency floor has no separate ring API.
        if (typeof(NearBodyFace).GetMethod("WithRingProfile") is null) return;
        var catalog = NearBodyExport.Build(placement, new Artwork());
        var light = NearBodyLightExport.BuildLightSource(placement)!;
        var geometry = Assert.IsType<NearBodyCatalog>(typeof(NearBodyLightSource)
            .GetProperty("EclipseGeometry")!.GetValue(light));
        static int[] Profile(NearBodyCatalog bodies)
        {
            var ring = typeof(NearBodyFace).GetProperty("Ring")!.GetValue(bodies.Bodies[0].Face)!;
            return Assert.IsType<int[]>(ring.GetType().GetProperty("RadialRgba")!.GetValue(ring));
        }
        Assert.Equal(Profile(catalog), Profile(geometry));
        Assert.Equal(alpha, Profile(geometry).Select(pixel => (byte)(pixel >>> 24)));
    }

    private static int Painted(CelestialFace face)
        => face.Pixels.Count(static pixel => CelestialFaceComposer.Alpha(pixel) > 8);

    private static int Alpha(CelestialFace face, int x, int y)
        => CelestialFaceComposer.Alpha(face.Pixels[(y * face.Size) + x]);

    private static CelestialSource Source(CelestialTexture texture)
    {
        var (size, pixels) = PngReader.ReadSquare(Path.Combine(AssetRoot, "textures", "celestial", texture.File));
        return new CelestialSource(size, pixels, texture.DiscFraction);
    }

    private static CelestialTextureManifest LoadManifest()
        => CelestialTextureManifest.FromUtf8(
            File.ReadAllBytes(Path.Combine(AssetRoot, "config", "celestial-textures.json")));

    private static GiantAppearance Face(float lightR, float lightG, float lightB, float darkR, float darkG, float darkB)
        => new(15.0, false, 10.0, 60.0, 9, lightR, lightG, lightB, darkR, darkG, darkB, null, null);

    private static PlanetRing Ring(RingComposition composition, float red, float green, float blue)
        => new(1.3, 2.4, 0.7, 0.0, composition, red, green, blue);

    private static string FindAssetRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "assets", "astraextera");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find assets/astraextera above the test output.");
    }
}
