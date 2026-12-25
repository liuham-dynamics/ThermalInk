using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using EscPos.NET.Emitters;
using Xunit;

namespace EscPos.NET.GoldenTests;

/// <summary>
/// Locks the current ImageSharp-based image output before PR-1 replaces it.
/// Run once with UPDATE_GOLDEN=1 to regenerate tests/golden/image-baseline.json,
/// then run normally: any change to emitted ESC/POS image bytes fails this test.
/// </summary>
public class GoldenImageTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [Fact]
    public void ImageOutputMatchesBaseline()
    {
        var repoRoot = FindRepoRoot();
        var imagesDir = Path.Combine(repoRoot, "samples", "EscPos.NET.ConsoleTest", "images");
        var baselinePath = Path.Combine(repoRoot, "tests", "golden", "image-baseline.json");
        var update = string.Equals(Environment.GetEnvironmentVariable("UPDATE_GOLDEN"), "1", StringComparison.Ordinal);

        var emitter = new EPSON();
        var results = new SortedDictionary<string, GoldenEntry>(StringComparer.Ordinal);

        foreach (var c in BuildCases())
        {
            var input = File.ReadAllBytes(Path.Combine(imagesDir, c.Image));
            var output = c.Method == "BufferImage"
                ? emitter.BufferImage(input, c.MaxWidth, c.IsLegacy, c.Color)
                : emitter.PrintImage(input, c.IsHiDpi, c.IsLegacy, c.MaxWidth, c.Color);

            results[c.Name] = new GoldenEntry
            {
                Length = output.Length,
                Sha256 = Convert.ToHexString(SHA256.HashData(output)).ToLowerInvariant(),
            };
        }

        if (update)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(baselinePath)!);
            File.WriteAllText(baselinePath, JsonSerializer.Serialize(results, JsonOptions) + Environment.NewLine);
            return;
        }

        Assert.True(File.Exists(baselinePath), $"Missing golden baseline: {baselinePath}");
        var baseline = JsonSerializer.Deserialize<SortedDictionary<string, GoldenEntry>>(
            File.ReadAllText(baselinePath), JsonOptions) ?? new SortedDictionary<string, GoldenEntry>(StringComparer.Ordinal);

        var failures = new List<string>();

        foreach (var expected in baseline)
        {
            if (!results.TryGetValue(expected.Key, out var actual))
            {
                failures.Add($"{expected.Key}: case missing from current output");
                continue;
            }

            if (actual.Length != expected.Value.Length || actual.Sha256 != expected.Value.Sha256)
            {
                failures.Add(
                    $"{expected.Key}: expected {expected.Value.Length} bytes / {expected.Value.Sha256}, " +
                    $"got {actual.Length} bytes / {actual.Sha256}");
            }
        }

        foreach (var actual in results)
        {
            if (!baseline.ContainsKey(actual.Key))
            {
                failures.Add($"{actual.Key}: case not present in baseline (run with UPDATE_GOLDEN=1 after review)");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "EscPos.NET.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate EscPos.NET.sln above " + AppContext.BaseDirectory);
    }

    private static List<ImageCase> BuildCases()
    {
        var files = new[]
        {
            "abe-lincoln.png", "kitten.jpg", "pd-logo-100.png", "pd-logo-200.png", "pd-logo-300.bmp",
            "pd-logo-300.gif", "pd-logo-300.jpg", "pd-logo-300.png", "pd-logo-400.png", "pd-logo-500.png",
            "pd-logo-600.png", "pd-logo.png", "Portal_Companion_Cube.jpg",
        };

        var cases = new List<ImageCase>();

        // Default-size prints for every image in both density and legacy modes.
        foreach (var file in files)
        {
            foreach (var hiDpi in new[] { true, false })
            {
                foreach (var legacy in new[] { false, true })
                {
                    cases.Add(ImageCase.Print(file, hiDpi, legacy, -1, 1));
                }
            }
        }

        // Resize cases exercised by ConsoleTest (including byte-width remainders 296..303).
        foreach (var legacy in new[] { false, true })
        {
            foreach (var (file, maxWidth) in new[]
            {
                ("pd-logo-600.png", 300), ("abe-lincoln.png", 300),
                ("pd-logo-300.png", 296), ("pd-logo-300.png", 297), ("pd-logo-300.png", 298), ("pd-logo-300.png", 299),
                ("pd-logo-300.png", 300), ("pd-logo-300.png", 301), ("pd-logo-300.png", 302), ("pd-logo-300.png", 303),
                ("kitten.jpg", 500), ("Portal_Companion_Cube.jpg", 500),
            })
            {
                cases.Add(ImageCase.Print(file, true, legacy, maxWidth, 1));
            }
        }

        // Colour parameter coverage (supported values 1..3).
        foreach (var legacy in new[] { false, true })
        {
            foreach (var color in new[] { 2, 3 })
            {
                cases.Add(ImageCase.Print("pd-logo-300.png", true, legacy, -1, color));
            }
        }

        // BufferImage output directly (without density + print-buffer commands).
        foreach (var legacy in new[] { false, true })
        {
            cases.Add(ImageCase.Buffer("pd-logo-300.png", legacy, -1, 1));
        }

        return cases;
    }

    private sealed record ImageCase(
        string Name,
        string Image,
        string Method,
        bool IsHiDpi,
        bool IsLegacy,
        int MaxWidth,
        int Color)
    {
        public static ImageCase Print(string image, bool hiDpi, bool legacy, int maxWidth, int color) =>
            new($"Print|{image}|hiDpi={hiDpi}|legacy={legacy}|maxWidth={maxWidth}|color={color}",
                image, "PrintImage", hiDpi, legacy, maxWidth, color);

        public static ImageCase Buffer(string image, bool legacy, int maxWidth, int color) =>
            new($"Buffer|{image}|legacy={legacy}|maxWidth={maxWidth}|color={color}",
                image, "BufferImage", false, legacy, maxWidth, color);
    }

    private sealed class GoldenEntry
    {
        public int Length { get; set; }

        public string Sha256 { get; set; } = string.Empty;
    }
}
