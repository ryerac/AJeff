using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;

namespace JeffDock.App.Icons;

internal sealed class IconLibraryCatalog
{
    private const string ResourcePrefix = "assets/icons/packs/";
    internal static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".svg",
    };

    private readonly IReadOnlyList<IconLibraryItem> _bundledIcons;
    private readonly HashSet<string> _bundledPackIds;
    private readonly string _userPacksDirectory;

    public IReadOnlyList<IconLibraryItem> Icons { get; private set; }

    /// <param name="userPacksDirectory">
    /// Where imported packs live, one directory per pack. Defaults to
    /// %APPDATA%\JeffDock\IconPacks.
    /// </param>
    public IconLibraryCatalog(string? userPacksDirectory = null)
    {
        _userPacksDirectory = userPacksDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "JeffDock",
            "IconPacks");
        _bundledIcons = LoadIcons(ReadBundledPackFiles(typeof(IconLibraryCatalog).Assembly));
        _bundledPackIds = _bundledIcons.Select(icon => icon.PackId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Icons = _bundledIcons;
        ReloadUserPacks();
    }

    public IconLibraryItem? FindIcon(string iconId)
    {
        return Icons.FirstOrDefault(icon => string.Equals(icon.Id, iconId, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Installs a .jeffpack archive, replacing any earlier version of the same pack.</summary>
    public InstalledIconPack ImportPack(string archivePath)
    {
        var pack = IconPackInstaller.Install(archivePath, _userPacksDirectory, _bundledPackIds);
        ReloadUserPacks();
        return pack;
    }

    private void ReloadUserPacks()
    {
        var userIcons = LoadIcons(ReadUserPackFiles(_userPacksDirectory))
            .Where(icon => !_bundledPackIds.Contains(icon.PackId));
        Icons = Sort(_bundledIcons.Concat(userIcons));
    }

    /// <param name="files">Pack files keyed by "pack/category/file" path.</param>
    private static IReadOnlyList<IconLibraryItem> LoadIcons(Dictionary<string, byte[]> files)
    {
        var manifests = files
            .Where(file => GetPathParts(file.Key) is [_, var name] && name.Equals("pack.json", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(
                file => GetPathParts(file.Key)[0],
                file => IconPackManifest.Read(file.Value),
                StringComparer.OrdinalIgnoreCase);

        return Sort(files
            .Where(file => ImageExtensions.Contains(Path.GetExtension(file.Key)))
            .Select(file => CreateItem(file.Key, file.Value, manifests))
            .Where(item => item is not null)
            .Cast<IconLibraryItem>());
    }

    private static IReadOnlyList<IconLibraryItem> Sort(IEnumerable<IconLibraryItem> icons)
    {
        return icons
            .OrderBy(item => item.PackName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static Dictionary<string, byte[]> ReadUserPackFiles(string directory)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(directory))
            {
                return result;
            }

            foreach (var packDirectory in Directory.EnumerateDirectories(directory))
            {
                var packName = Path.GetFileName(packDirectory);
                if (packName.StartsWith('.'))
                {
                    continue; // An import that was interrupted part-way.
                }

                foreach (var file in Directory.EnumerateFiles(packDirectory, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(packDirectory, file).Replace('\\', '/');
                    if (ImageExtensions.Contains(Path.GetExtension(file))
                        || relative.Equals("pack.json", StringComparison.OrdinalIgnoreCase))
                    {
                        result[$"{packName}/{relative}"] = File.ReadAllBytes(file);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Imported packs are optional; an unreadable folder must not stop the app starting.
        }

        return result;
    }

    private static Dictionary<string, byte[]> ReadBundledPackFiles(Assembly assembly)
    {
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var resourceName in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".g.resources", StringComparison.OrdinalIgnoreCase)))
        {
            using var resourceStream = assembly.GetManifestResourceStream(resourceName);
            if (resourceStream is null)
            {
                continue;
            }

            using var reader = new ResourceReader(resourceStream);
            foreach (DictionaryEntry entry in reader)
            {
                if (entry.Key is not string key || !key.StartsWith(ResourcePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var bytes = entry.Value switch
                {
                    byte[] value => value,
                    Stream value => ReadAllBytes(value),
                    _ => null,
                };

                if (bytes is not null)
                {
                    result[key.Replace('\\', '/')[ResourcePrefix.Length..]] = bytes;
                }
            }
        }

        return result;
    }

    private static byte[] ReadAllBytes(Stream stream)
    {
        if (stream.CanSeek)
        {
            stream.Position = 0;
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static IconLibraryItem? CreateItem(
        string path,
        byte[] imageBytes,
        IReadOnlyDictionary<string, IconPackManifest> manifests)
    {
        var parts = GetPathParts(path);
        if (parts.Length < 3)
        {
            return null;
        }

        var packDirectory = parts[0];
        var category = string.Join(" / ", parts.Skip(1).SkipLast(1).Select(ToDisplayName));
        var fileId = Path.GetFileNameWithoutExtension(parts[^1]);
        var manifest = manifests.GetValueOrDefault(packDirectory);
        var packId = manifest?.Id ?? packDirectory.ToLowerInvariant();
        var packName = manifest?.Name ?? ToDisplayName(packDirectory);

        try
        {
            var isVector = Path.GetExtension(path).Equals(".svg", StringComparison.OrdinalIgnoreCase);
            var previewBytes = isVector
                ? SvgIconRenderer.RenderPng(imageBytes, "#FFFFFF", null, size: 72)
                : imageBytes;
            var preview = SvgIconRenderer.ToBitmapSource(previewBytes);

            return new IconLibraryItem(
                $"{packId}/{string.Join('/', parts.Skip(1).SkipLast(1)).ToLowerInvariant()}/{fileId.ToLowerInvariant()}",
                packId,
                packName,
                category,
                ToDisplayName(fileId),
                imageBytes,
                preview,
                isVector);
        }
        catch
        {
            return null;
        }
    }

    private static string[] GetPathParts(string path)
    {
        return path.Split('/', StringSplitOptions.RemoveEmptyEntries);
    }

    private static string ToDisplayName(string value)
    {
        var words = value.Replace('-', ' ').Replace('_', ' ');
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(words);
    }
}
