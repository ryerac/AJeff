using System.IO;
using System.IO.Compression;
using System.Text;
using JeffDock.App.Icons;

namespace JeffDock.App.Tests;

public sealed class IconPackTests : IDisposable
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private const string Manifest = """{ "id": "test-pack", "name": "Test Pack", "version": "1.0.0" }""";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "AJeffTests", Guid.NewGuid().ToString("N"));
    private string PacksDirectory => Path.Combine(_directory, "IconPacks");

    [Fact]
    public void ImportedPackIsListedReplacedOnReimportAndFoundAgainOnNextStart()
    {
        var catalog = new IconLibraryCatalog(PacksDirectory);
        var bundledCount = catalog.Icons.Count;
        Assert.DoesNotContain(catalog.Icons, icon => icon.PackId == "test-pack");

        var pack = catalog.ImportPack(CreatePack(
            ("pack.json", Encoding.UTF8.GetBytes(Manifest)),
            ("icons.json", "{}"u8.ToArray()),
            ("lights/high-beam_on.png", Png),
            ("lights/high-beam_off.png", Png),
            ("lights/notes.exe", Png)));

        Assert.Equal(new InstalledIconPack("test-pack", "Test Pack"), pack);
        Assert.Equal(bundledCount + 2, catalog.Icons.Count);
        var icon = Assert.IsType<IconLibraryItem>(catalog.FindIcon("test-pack/lights/high-beam_on"));
        Assert.Equal("Test Pack", icon.PackName);
        Assert.Equal("Lights", icon.Category);
        Assert.False(icon.IsVector);
        Assert.Equal(Png, icon.ImageBytes);
        Assert.False(File.Exists(Path.Combine(PacksDirectory, "test-pack", "lights", "notes.exe")));
        Assert.True(File.Exists(Path.Combine(PacksDirectory, "test-pack", "icons.json")));

        catalog.ImportPack(CreatePack(
            ("pack.json", Encoding.UTF8.GetBytes(Manifest)),
            ("radio/next.png", Png)));

        Assert.Null(catalog.FindIcon("test-pack/lights/high-beam_on"));
        Assert.NotNull(catalog.FindIcon("test-pack/radio/next"));
        Assert.Equal(bundledCount + 1, catalog.Icons.Count);

        var restarted = new IconLibraryCatalog(PacksDirectory);
        Assert.NotNull(restarted.FindIcon("test-pack/radio/next"));
        Assert.Equal(bundledCount + 1, restarted.Icons.Count);
    }

    [Fact]
    public void InvalidPacksAreRejectedWithoutLeavingFilesBehind()
    {
        var manifest = Encoding.UTF8.GetBytes(Manifest);

        AssertRejected("no pack.json", ("lights/beam.png", Png));
        AssertRejected("\"id\"", ("pack.json", """{ "id": "Bad Id" }"""u8.ToArray()), ("lights/beam.png", Png));
        AssertRejected("\"id\"", ("pack.json", "not json"u8.ToArray()), ("lights/beam.png", Png));
        AssertRejected("bundled pack", ("pack.json", """{ "id": "core" }"""u8.ToArray()), ("lights/beam.png", Png));
        AssertRejected("no icons", ("pack.json", manifest), ("beam.png", Png));
        AssertRejected("unsafe file path", ("pack.json", manifest), ("lights/beam.png", Png), ("../escaped.png", Png));
        AssertRejected("unsafe file path", ("pack.json", manifest), ("lights/beam.png", Png), ("C:/escaped.png", Png));

        Assert.False(File.Exists(Path.Combine(_directory, "escaped.png")));
        Assert.True(!Directory.Exists(PacksDirectory) || Directory.GetFileSystemEntries(PacksDirectory).Length == 0);

        var notAZip = Path.Combine(_directory, "plain.jeffpack");
        File.WriteAllText(notAZip, "hello");
        Assert.Throws<InvalidDataException>(() => IconPackInstaller.Install(notAZip, PacksDirectory, ["core"]));
    }

    private void AssertRejected(string expectedMessagePart, params (string Path, byte[] Content)[] entries)
    {
        var exception = Assert.Throws<InvalidDataException>(
            () => IconPackInstaller.Install(CreatePack(entries), PacksDirectory, ["core"]));
        Assert.Contains(expectedMessagePart, exception.Message);
    }

    private string CreatePack(params (string Path, byte[] Content)[] entries)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, $"{Guid.NewGuid():N}.jeffpack");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entryPath, content) in entries)
        {
            using var stream = archive.CreateEntry(entryPath).Open();
            stream.Write(content);
        }

        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
