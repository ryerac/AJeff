using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace JeffDock.App.Icons;

internal sealed record InstalledIconPack(string Id, string Name);

internal sealed class IconPackManifest
{
    public string? Id { get; init; }
    public string? Name { get; init; }

    public static IconPackManifest Read(byte[] bytes)
    {
        try
        {
            return JsonSerializer.Deserialize<IconPackManifest>(bytes, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            }) ?? new IconPackManifest();
        }
        catch (JsonException)
        {
            return new IconPackManifest();
        }
    }
}

/// <summary>
/// Installs a .jeffpack archive: a zip with pack.json at its root and one
/// directory of images per category.
/// </summary>
internal static partial class IconPackInstaller
{
    public const string FileExtension = ".jeffpack";

    private const int MaxFiles = 10_000;
    private const long MaxTotalBytes = 256L * 1024 * 1024;

    private static readonly HashSet<string> RootFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".txt", ".md",
    };

    public static InstalledIconPack Install(
        string archivePath,
        string packsDirectory,
        IReadOnlyCollection<string> reservedPackIds)
    {
        using var archive = ZipFile.OpenRead(archivePath);

        var manifestEntry = archive.GetEntry("pack.json")
            ?? throw new InvalidDataException("This is not an icon pack: it has no pack.json at its top level.");
        var manifest = IconPackManifest.Read(ReadEntry(manifestEntry, MaxTotalBytes));
        var id = manifest.Id?.Trim() ?? string.Empty;
        if (!PackIdPattern().IsMatch(id))
        {
            throw new InvalidDataException(
                "The pack's pack.json needs an \"id\" made of lowercase letters, digits, and hyphens.");
        }

        if (reservedPackIds.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The pack uses the id \"{id}\", which belongs to a bundled pack.");
        }

        var files = archive.Entries
            .Select(entry => (Entry: entry, Parts: GetWantedPathParts(entry.FullName)))
            .Where(file => file.Parts is not null)
            .ToList();
        if (!files.Any(file => file.Parts!.Length >= 2))
        {
            throw new InvalidDataException("The pack contains no icons. Icons must be inside category folders.");
        }

        if (files.Count > MaxFiles)
        {
            throw new InvalidDataException($"The pack contains more than {MaxFiles:N0} files.");
        }

        Directory.CreateDirectory(packsDirectory);
        var staging = Path.Combine(packsDirectory, $".importing-{Guid.NewGuid():N}");
        var target = Path.Combine(packsDirectory, id);
        try
        {
            var remaining = MaxTotalBytes;
            foreach (var (entry, parts) in files)
            {
                var bytes = ReadEntry(entry, remaining);
                remaining -= bytes.Length;
                var destination = Path.Combine([staging, .. parts!]);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.WriteAllBytes(destination, bytes);
            }

            if (Directory.Exists(target))
            {
                Directory.Delete(target, recursive: true);
            }

            Directory.Move(staging, target);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }

        return new InstalledIconPack(id, string.IsNullOrWhiteSpace(manifest.Name) ? id : manifest.Name.Trim());
    }

    /// <summary>
    /// Returns the path segments of an archive entry that should be extracted,
    /// or null for directories and files a pack has no use for.
    /// </summary>
    private static string[]? GetWantedPathParts(string entryName)
    {
        var normalized = entryName.Replace('\\', '/');
        if (normalized.EndsWith('/'))
        {
            return null;
        }

        var parts = normalized.Split('/');
        var invalidCharacters = Path.GetInvalidFileNameChars();
        if (parts.Any(part => part.Length == 0
                              || part.StartsWith('.')
                              || part.EndsWith('.')
                              || part.EndsWith(' ')
                              || part.IndexOfAny(invalidCharacters) >= 0))
        {
            throw new InvalidDataException($"The pack contains an unsafe file path: {entryName}");
        }

        var extension = Path.GetExtension(parts[^1]);
        var wanted = parts.Length == 1
            ? RootFileExtensions.Contains(extension)
            : IconLibraryCatalog.ImageExtensions.Contains(extension);
        return wanted ? parts : null;
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry, long limit)
    {
        using var source = entry.Open();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (memory.Length + read > limit)
            {
                throw new InvalidDataException("The pack is too large to import.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex PackIdPattern();
}
