using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VCVH.Core;

public sealed class CollectionConfig
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Variant { get; set; } = "SFW";
    public string Region { get; set; } = "universal";
    public string? Overframes { get; set; }
    public string? Animations { get; set; }
    public bool AnimationsOptional { get; set; } = true;
    public bool InstallAnimationsByDefault { get; set; } = true;
    public string? Cover { get; set; }
    public string? Icon { get; set; }
    public string? Readme { get; set; }
    public string? ReadmeText { get; set; }
    public string CardsMode { get; set; } = "required";
    public List<ComponentInput> Cosmetics { get; set; } = new();
    public string[] Languages { get; set; } = new[]{"en"};
    public string[] Platforms { get; set; } = new[]{"win-x64","linux-x64"};
}

public sealed record CardArt(int CardId, string Name, int? ArtId, int? OverframeBaseId,
    string? Bundle, string AppliedPng);
public sealed record AnimationAsset(string Bundle, string Source);
public sealed record PayloadFile(string Path, string Sha256, long Size);
public sealed record PackagedCard(int CardId, string Name, int? ArtId, int? OverframeBaseId,
    string? Bundle, PayloadFile Image);
public sealed record PackagedAnimation(string Bundle, PayloadFile Asset);

public static class PackageRules
{
    public const long MaxEntryBytes = 256L * 1024 * 1024;
    public const long MaxArchiveBytes = 2L * 1024 * 1024 * 1024;
    public const int MaxEntries = 20000;
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
    public static bool IsBundle(string value) =>
        Regex.IsMatch(value, @"\A[0-9a-fA-F]{8}\z");
    public static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}

public sealed class PublicArchive : IDisposable
{
    private readonly ZipArchive archive;
    private readonly Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.OrdinalIgnoreCase);
    public PublicArchive(string path)
    {
        archive = ZipFile.OpenRead(path);
        try
        {
            PackageRules.Require(archive.Entries.Count <= PackageRules.MaxEntries, "Too many ZIP entries.");
            long total = 0;
            var allNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName;
                bool directory = name.EndsWith('/');
                var key = directory ? name[..^1] : name;
                ValidatePath(key);
                PackageRules.Require(allNames.Add(key), $"Duplicate ZIP path: {name}");
                int unixType = (entry.ExternalAttributes >> 16) & 0xf000;
                PackageRules.Require(unixType == 0 || unixType == 0x8000 || unixType == 0x4000,
                    $"Unsupported ZIP entry type: {name}");
                if (directory)
                {
                    PackageRules.Require(entry.Length == 0, $"Invalid directory: {name}");
                    continue;
                }
                PackageRules.Require(entry.Length >= 0 && entry.Length <= PackageRules.MaxEntryBytes,
                    $"ZIP entry too large: {name}");
                total = checked(total + entry.Length);
                PackageRules.Require(total <= PackageRules.MaxArchiveBytes, "ZIP content exceeds limit.");
                entries.Add(key, entry);
            }
            foreach (var key in entries.Keys)
            {
                var slash = key.IndexOf('/');
                while (slash >= 0)
                {
                    PackageRules.Require(!entries.ContainsKey(key[..slash]), $"File/directory collision: {key}");
                    slash = key.IndexOf('/', slash + 1);
                }
            }
        }
        catch { archive.Dispose(); throw; }
    }

    public static void ValidatePath(string path)
    {
        PackageRules.Require(path.Length > 0 && path.Length <= 512 &&
            !path.Contains('\\') && !path.Contains(':') &&
            !path.Any(char.IsControl) &&
            path.Split('/').All(p => p.Length > 0 && p != "." && p != ".." &&
                !p.EndsWith('.') && !p.EndsWith(' ')),
            $"Unsafe archive path: {path}");
    }

    public IEnumerable<string> Names => entries.Keys;
    public ZipArchiveEntry Get(string path)
    {
        ValidatePath(path);
        return entries.TryGetValue(path, out var entry)
            ? entry : throw new InvalidDataException($"Missing archive entry: {path}");
    }

    public IReadOnlyList<CardArt> ReadOverframes()
    {
        var entry = Get("manifest.json");
        PackageRules.Require(entry.Length <= 4 * 1024 * 1024, "Overframe manifest is too large.");
        using var stream = entry.Open();
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        PackageRules.Require(root.GetProperty("formatVersion").GetInt32() == 1,
            "Unsupported overframes manifest version.");
        var cards = new List<CardArt>();
        var cardIds = new HashSet<int>();
        var artIds = new HashSet<int>();
        var bundles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in root.GetProperty("cards").EnumerateArray())
        {
            int id = card.GetProperty("cardId").GetInt32();
            string name = card.GetProperty("name").GetString() ?? "";
            string? bundle = OptionalString(card, "bundle");
            int? artId = OptionalInt(card, "artId");
            int? baseId = OptionalInt(card, "overframeBaseId");
            string? image = OptionalString(card, "appliedPng");
            PackageRules.Require(id > 0 && cardIds.Add(id), $"Invalid or duplicate card id: {id}");
            PackageRules.Require(!string.IsNullOrWhiteSpace(name) && name.Length <= 500, $"Invalid card name: {id}");
            PackageRules.Require(bundle is null || (PackageRules.IsBundle(bundle) && bundles.Add(bundle)),
                $"Invalid or duplicate bundle: {id}");
            PackageRules.Require(artId is null || (artId > 0 && artIds.Add(artId.Value)),
                $"Invalid or duplicate art id: {id}");
            PackageRules.Require(baseId is null || baseId > 0, $"Invalid base art id: {id}");
            PackageRules.Require(!string.IsNullOrWhiteSpace(image) &&
                image.StartsWith($"cards/{id}/", StringComparison.Ordinal) &&
                image.EndsWith(".png", StringComparison.OrdinalIgnoreCase),
                $"Card {id} has no supported final PNG (editable-layer-only packages are not supported).");
            var png = Get(image!);
            ValidateCanvas(png);
            cards.Add(new(id, name, artId, baseId, bundle?.ToLowerInvariant(), image!));
        }
        PackageRules.Require(cards.Count > 0, "No overframes found.");
        return cards;
    }

    public IReadOnlyList<AnimationAsset> ReadAnimations()
    {
        // Public animation ZIP contract verified against a creator export: 0000/ab/abcdef12.
        // Instructions outside the asset root are intentionally not packaged.
        var roots = entries.Keys.Select(name => name.Split('/'))
            .Where(p => p.Length >= 3 && p[^3] == "0000")
            .Select(p => string.Join("/", p.Take(p.Length - 2)))
            .Distinct(StringComparer.Ordinal).ToArray();
        PackageRules.Require(roots.Length == 1, "Expected exactly one 0000 asset root.");
        var prefix = roots[0] + "/";
        var assets = new List<AnimationAsset>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in entries.Keys.Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            var relative = name[prefix.Length..].Split('/');
            PackageRules.Require(relative.Length == 2 && PackageRules.IsBundle(relative[1]) &&
                relative[0].Equals(relative[1][..2], StringComparison.OrdinalIgnoreCase),
                $"Unexpected animation asset path: {name}");
            var bundle = relative[1].ToLowerInvariant();
            PackageRules.Require(seen.Add(bundle) && Get(name).Length > 0, $"Invalid or duplicate animation asset: {name}");
            ValidateUnityFsHeader(Get(name));
            assets.Add(new(bundle, name));
        }
        PackageRules.Require(assets.Count > 0, "No animation assets found.");
        return assets.OrderBy(a => a.Bundle, StringComparer.Ordinal).ToArray();
    }

    private static void ValidateUnityFsHeader(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        try
        {
            Span<byte> magic = stackalloc byte[8];
            stream.ReadExactly(magic);
            PackageRules.Require(magic.SequenceEqual("UnityFS\0"u8), $"Not a UnityFS bundle: {entry.FullName}");
            Span<byte> version = stackalloc byte[4];
            stream.ReadExactly(version);
            uint format = BinaryPrimitives.ReadUInt32BigEndian(version);
            PackageRules.Require(format is 6 or 7 or 8, $"Unsupported UnityFS header version: {format}");
            ReadHeaderString(stream);
            ReadHeaderString(stream);
            Span<byte> sizes = stackalloc byte[20];
            stream.ReadExactly(sizes);
            ulong declared = BinaryPrimitives.ReadUInt64BigEndian(sizes[..8]);
            uint compressed = BinaryPrimitives.ReadUInt32BigEndian(sizes[8..12]);
            uint uncompressed = BinaryPrimitives.ReadUInt32BigEndian(sizes[12..16]);
            PackageRules.Require(declared == (ulong)entry.Length && compressed > 0 &&
                compressed < declared && uncompressed > 0, $"Invalid UnityFS sizes: {entry.FullName}");
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException($"Truncated UnityFS header: {entry.FullName}", ex);
        }
        // A header check is not validation of Unity objects or shared asset compatibility.
    }

    private static void ReadHeaderString(Stream stream)
    {
        for (int i = 0; i < 256; i++)
        {
            int value = stream.ReadByte();
            if (value < 0) throw new EndOfStreamException();
            if (value == 0) return;
        }
        throw new InvalidDataException("Invalid UnityFS header string.");
    }

    private static string? OptionalString(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;
    private static int? OptionalInt(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetInt32() : null;

    private static void ValidateCanvas(ZipArchiveEntry entry)
    {
        PackageRules.Require(entry.Length >= 33, $"Truncated PNG: {entry.FullName}");
        using var s = entry.Open();
        Span<byte> header = stackalloc byte[24];
        s.ReadExactly(header);
        PackageRules.Require(header[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) &&
            BinaryPrimitives.ReadUInt32BigEndian(header[8..12]) == 13 &&
            header[12..16].SequenceEqual("IHDR"u8) &&
            BinaryPrimitives.ReadUInt32BigEndian(header[16..20]) == 704 &&
            BinaryPrimitives.ReadUInt32BigEndian(header[20..24]) == 1024,
            $"Expected 704x1024 PNG: {entry.FullName}");
        // Header validation only. A real decoder and target-specific checks are required before installation.
    }
    public void Dispose() => archive.Dispose();
}

public static class CollectionBuilder
{
    public static void Build(string configPath, string outputPath)
    {
        var configFile = Path.GetFullPath(configPath);
        PackageRules.Require(new FileInfo(configFile).Length <= 1024 * 1024, "Configuration too large.");
        var config = JsonSerializer.Deserialize<CollectionConfig>(File.ReadAllText(configFile), PackageRules.Json)
            ?? throw new InvalidDataException("Missing configuration.");
        Build(config,Path.GetDirectoryName(configFile)!,outputPath);
    }
    public static void Build(CollectionConfig config,string baseDirectory,string outputPath)
    {
        PackageRules.Require(!string.IsNullOrWhiteSpace(config.Name) && config.Name.Length <= 200 &&
            !string.IsNullOrWhiteSpace(config.Version) && config.Version.Length <= 64, "Name and version are required.");
        PackageRules.Require(config.Variant is "SFW" or "NSFW", "Variant must be SFW or NSFW.");
        PackageRules.Require(config.Region is "universal" or "tcg" or "ocg", "Invalid region.");
        PackageRules.Require(config.Overframes is not null || config.Animations is not null || config.Cosmetics.Count>0, "No content selected.");
        PackageRules.Require(ComponentCatalog.ValidMode(config.CardsMode),"Invalid cards mode.");
        PackageRules.Require(config.Languages.Length>0 && config.Languages.Distinct().Count()==config.Languages.Length && config.Languages.All(x=>x is "en" or "es" or "ja"),"Invalid languages.");
        PackageRules.Require(config.Platforms.Length>0 && config.Platforms.Distinct().Count()==config.Platforms.Length && config.Platforms.All(x=>x is "win-x64" or "linux-x64"),"Invalid platforms.");
        PackageRules.Require(config.Cosmetics.All(x=>x.Id is not ("cards" or "animations") && !string.IsNullOrWhiteSpace(x.Source)),"Invalid cosmetic component.");
        var choices=ComponentCatalog.Choices(config.Cosmetics);
        string Resolve(string p) => Path.GetFullPath(p, Path.GetFullPath(baseDirectory));
        using var overframes = config.Overframes is null ? null : new PublicArchive(Resolve(config.Overframes));
        using var animations = config.Animations is null ? null : new PublicArchive(Resolve(config.Animations));
        var cards = overframes?.ReadOverframes() ?? Array.Empty<CardArt>();
        var assets = animations?.ReadAnimations() ?? Array.Empty<AnimationAsset>();
        var overlaps = cards.Where(c => c.Bundle != null).Select(c => c.Bundle!)
            .Intersect(assets.Select(a => a.Bundle), StringComparer.OrdinalIgnoreCase).ToArray();
        PackageRules.Require(overlaps.Length == 0,
            "Overframe/animation bundle overlap requires a verified merge adapter: " + string.Join(", ", overlaps));
        string output = Path.GetFullPath(outputPath);
        PackageRules.Require(!File.Exists(output), "Output already exists; choose a new filename.");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var packagedCards = cards.Select(c => new PackagedCard(c.CardId, c.Name, c.ArtId,
                    c.OverframeBaseId, c.Bundle, CopyEntry(zip, $"overframes/{c.CardId}.png", overframes!.Get(c.AppliedPng)))).ToArray();
                var packagedAnimations = assets.Select(a => new PackagedAnimation(a.Bundle,
                    CopyEntry(zip, $"animations/{a.Bundle[..2]}/{a.Bundle}", animations!.Get(a.Source)))).ToArray();
                var used=new HashSet<string>(cards.Where(x=>x.Bundle!=null).Select(x=>x.Bundle!).Concat(assets.Select(x=>x.Bundle)),StringComparer.OrdinalIgnoreCase);
                var cosmeticAssets=new List<CosmeticPayload>();
                foreach(var input in config.Cosmetics)
                {
                    using var source=new PublicArchive(Resolve(input.Source));
                    foreach(var asset in source.ReadAnimations())
                    {
                        PackageRules.Require(used.Add(asset.Bundle),"Bundle overlap between components: "+asset.Bundle);
                        cosmeticAssets.Add(new(input.Id,asset.Bundle,CopyEntry(zip,$"cosmetics/{input.Id}/{asset.Bundle[..2]}/{asset.Bundle}",source.Get(asset.Source))));
                    }
                }
                var components=new List<ComponentChoice>();
                if(cards.Count>0) components.Add(new("cards","Card Artwork",config.CardsMode,cards.Count));
                if(assets.Count>0) components.Add(new("animations","Card Animations",!config.AnimationsOptional?"required":config.InstallAnimationsByDefault?"optional-on":"optional-off",assets.Count));
                components.AddRange(choices.Select(x=>x with {Count=cosmeticAssets.Count(a=>a.Category==x.Id)}));
                PackageRules.Require(components.Count>0,"No component payloads.");
                var cover = AddOptional(zip, config.Cover, "branding/cover", new[]{".png",".jpg",".jpeg"}, 16*1024*1024, Resolve);
                var icon = AddOptional(zip, config.Icon, "branding/icon", new[]{".png",".ico"}, 4*1024*1024, Resolve);
                var readme = AddOptional(zip, config.Readme, "README", new[]{".txt",".md"}, 1024*1024, Resolve);
                if(config.ReadmeText is not null)
                {
                    PackageRules.Require(config.Readme is null,"Choose a README file or text, not both.");
                    byte[] bytes=System.Text.Encoding.UTF8.GetBytes(config.ReadmeText);
                    PackageRules.Require(bytes.Length<=1024*1024,"README too large.");
                    if(bytes.Length>0)
                    {
                        using var text=new MemoryStream(bytes);
                        readme=Copy(zip,"README.txt",text,bytes.Length);
                    }
                }
                var manifest = new
                {
                    formatVersion = 2, builderVersion = "0.4.2", author = "VCVH",
                    config.Name, config.Version, config.Variant, config.Region,
                    animationsOptional = assets.Count > 0 && config.AnimationsOptional,
                    installAnimationsByDefault = assets.Count > 0 &&
                        (!config.AnimationsOptional || config.InstallAnimationsByDefault),
                    cards = packagedCards, animations = packagedAnimations, cosmetics=cosmeticAssets, components, config.Languages, config.Platforms, cover, icon, readme
                };
                using var manifestStream = zip.CreateEntry("manifest.json").Open();
                JsonSerializer.Serialize(manifestStream, manifest, PackageRules.Json);
            }
            using (var validated = new PublicArchive(temp)) { }
            File.Move(temp, output, overwrite: false);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static PayloadFile CopyEntry(ZipArchive zip, string path, ZipArchiveEntry source)
    {
        using var input = source.Open();
        return Copy(zip, path, input, source.Length);
    }

    private static PayloadFile? AddOptional(ZipArchive zip, string? source, string target,
        string[] extensions, long limit, Func<string,string> resolve)
    {
        if (source is null) return null;
        string path = resolve(source);
        string extension = Path.GetExtension(path).ToLowerInvariant();
        PackageRules.Require(extensions.Contains(extension), $"Unsupported file extension: {source}");
        using var input = File.OpenRead(path);
        PackageRules.Require(input.Length > 0 && input.Length <= limit, $"Invalid file size: {source}");
        return Copy(zip, target + extension, input, input.Length);
    }

    private static PayloadFile Copy(ZipArchive zip, string path, Stream source, long expected)
    {
        using var dest = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long total = 0;
        int n;
        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += n;
            PackageRules.Require(total <= expected, $"Source exceeds declared size: {path}");
            hash.AppendData(buffer, 0, n);
            dest.Write(buffer, 0, n);
        }
        PackageRules.Require(total == expected, $"Source size mismatch: {path}");
        return new(path, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), total);
    }
}
