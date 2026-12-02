using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VCVH.Core;

public sealed record GameProfile(string InstallRoot, string PlayerRoot, string AssetRoot);
public sealed record PlanItem(string Component, string Bundle, string Target, string Status, string? CurrentSha256);
public sealed record InstallPlan(string Collection, string Region, bool AnimationsSelected,
    bool GameRunning, bool CanInstall, string[] Blockers, PlanItem[] Items);

public static class GameDiscovery
{
    public const string AppId = "1449850";
    private static readonly StringComparer Paths = OperatingSystem.IsWindows() ?
        StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static IReadOnlyList<GameProfile> Discover(IEnumerable<string>? steamRoots = null)
    {
        var result = new List<GameProfile>();
        var seen = new HashSet<string>(Paths);
        foreach (var library in Libraries(steamRoots ?? DefaultRoots()))
        {
            string steamApps = Path.Combine(library, "steamapps");
            string acf = Path.Combine(steamApps, $"appmanifest_{AppId}.acf");
            string? name = ReadValue(acf, "installdir");
            if (name == null || name is "." or ".." || name.IndexOfAny(new[]{'/', '\\', ':'}) >= 0)
                continue;
            string install = Path.Combine(steamApps, "common", name);
            string local = Path.Combine(install, "LocalData");
            if (!Directory.Exists(local)) continue;
            try
            {
                foreach (var player in Directory.EnumerateDirectories(local))
                {
                    try
                    {
                        var profile = ValidateProfile(player);
                        if (seen.Add(profile.PlayerRoot)) result.Add(profile);
                    }
                    catch (InvalidDataException) { }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return result.OrderBy(p => p.PlayerRoot, Paths).ToArray();
    }

    public static GameProfile ValidateProfile(string playerPath)
    {
        string player = Path.TrimEndingDirectorySeparator(Path.GetFullPath(playerPath));
        var local = Directory.GetParent(player);
        var install = local?.Parent;
        PackageRules.Require(local != null && install != null &&
            local.Name.Equals("LocalData", StringComparison.Ordinal) &&
            !string.Equals(Path.GetFileName(player), "00000000", StringComparison.Ordinal),
            "Select the actual LocalData player folder, not 0000 or the default profile.");
        PackageRules.Require(File.Exists(Path.Combine(install!.FullName, "masterduel_Data", "data.unity3d")) &&
            Directory.Exists(Path.Combine(player, "0000")), "Not a validated Master Duel player directory.");
        return new(install.FullName, player, Path.Combine(player, "0000"));
    }

    public static bool IsGameRunning()
    {
        foreach (var process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.ProcessName.Equals("masterduel", StringComparison.OrdinalIgnoreCase) ||
                        process.ProcessName.Equals("masterduel.exe", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (InvalidOperationException) { }
            }
        }
        return false;
    }

    private static IEnumerable<string> DefaultRoots()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            string? registryPath = null;
            try { registryPath = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string; }
            catch (UnauthorizedAccessException) { }
            if (!string.IsNullOrWhiteSpace(registryPath)) yield return registryPath;
            foreach (var variable in new[]{"ProgramFiles(x86)", "ProgramFiles"})
            {
                string? value = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrEmpty(value)) yield return Path.Combine(value, "Steam");
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            yield return Path.Combine(home, ".steam", "steam");
            yield return Path.Combine(home, ".local", "share", "Steam");
            yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
            yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".steam", "steam");
        }
    }

    private static IEnumerable<string> Libraries(IEnumerable<string> roots)
    {
        var seen = new HashSet<string>(Paths);
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            string full = Path.GetFullPath(root);
            if (seen.Add(full)) yield return full;
            string? vdf = ReadSmallFile(Path.Combine(full, "steamapps", "libraryfolders.vdf"));
            if (vdf == null) continue;
            foreach (Match match in Regex.Matches(vdf, "\"path\"\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase))
            {
                string path = Unescape(match.Groups[1].Value);
                if (!Path.IsPathFullyQualified(path)) continue;
                path = Path.GetFullPath(path);
                if (seen.Add(path)) yield return path;
            }
        }
    }

    private static string? ReadValue(string path, string key)
    {
        string? content = ReadSmallFile(path);
        if (content == null) return null;
        Match match = Regex.Match(content, "\"" + Regex.Escape(key) + "\"\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.IgnoreCase);
        return match.Success ? Unescape(match.Groups[1].Value) : null;
    }

    private static string Unescape(string value) => value.Replace("\\\"", "\"").Replace("\\\\", "\\");
    private static string? ReadSmallFile(string path)
    {
        try
        {
            return File.Exists(path) && new FileInfo(path).Length <= 4 * 1024 * 1024 ? File.ReadAllText(path) : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}

public static class Preflight
{
    public static InstallPlan Inspect(string packagePath, string playerPath, bool? animations = null)
    {
        var profile = GameDiscovery.ValidateProfile(playerPath);
        using var archive = new PublicArchive(packagePath);
        var manifest = archive.Get("manifest.json");
        PackageRules.Require(manifest.Length <= 4 * 1024 * 1024, "Manifest exceeds limit.");
        using var stream = manifest.Open();
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        PackageRules.Require((root.GetProperty("formatVersion").GetInt32() is 1 or 2) &&
            root.GetProperty("author").GetString() == "VCVH", "Unsupported VCVH package.");
        string title = root.GetProperty("name").GetString() ?? "";
        string region = root.GetProperty("region").GetString() ?? "";
        PackageRules.Require(region is "universal" or "tcg" or "ocg", "Invalid region.");
        var cards = root.GetProperty("cards").EnumerateArray().ToArray();
        var anims = root.GetProperty("animations").EnumerateArray().ToArray();
        bool optional = root.GetProperty("animationsOptional").GetBoolean();
        bool selected = anims.Length > 0 && (!optional || (animations ?? root.GetProperty("installAnimationsByDefault").GetBoolean()));
        if (animations == false && anims.Length > 0 && !optional)
            throw new InvalidDataException("This package requires animations.");
        var cosmetics = root.TryGetProperty("cosmetics",out var cosmeticList) ? cosmeticList.EnumerateArray().ToArray() : Array.Empty<JsonElement>();
        var descriptor = root.GetProperty("formatVersion").GetInt32()==2 ? WizardDescription.Read(root) : null;
        var items = new List<PlanItem>();
        var blockers = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manifest.json" };
        bool running = GameDiscovery.IsGameRunning();
        if (running) blockers.Add("Close Master Duel before installing.");
        if (cards.Length > 0) blockers.Add("Overframe texture writer and shared registration merge not implemented.");
        if (selected) blockers.Add("Animation dependency and shared asset merge not implemented.");
        if (cards.Length == 0 && anims.Length == 0 && cosmetics.Length==0) throw new InvalidDataException("Empty collection.");
        blockers.Add("TCG/OCG mapping not yet verified; region is informational only.");
        if(cosmetics.Length>0) blockers.Add("Standard-card and cosmetic component mappings not yet verified.");
        if(descriptor!=null && descriptor.Components.Any(x=>x.Id!="animations" && x.Mode!="required")) blockers.Add("Optional card/cosmetic selections are preview-only in this preflight.");
        foreach (var card in cards)
        {
            int id = card.GetProperty("cardId").GetInt32();
            PackageRules.Require(id > 0, "Invalid card ID.");
            string hash = VerifyPayload(archive, card.GetProperty("image"), $"overframes/{id}.png", paths);
            string? bundle = card.GetProperty("bundle").GetString();
            if (string.IsNullOrWhiteSpace(bundle))
            {
                blockers.Add($"Card {id} has no bundle mapping.");
                continue;
            }
            items.Add(Target(profile, used, "overframe", bundle, hash));
        }
        foreach (var anim in anims)
        {
            string bundle = anim.GetProperty("bundle").GetString() ?? "";
            PackageRules.Require(PackageRules.IsBundle(bundle), "Invalid animation bundle.");
            string hash = VerifyPayload(archive, anim.GetProperty("asset"), $"animations/{bundle[..2]}/{bundle}", paths);
            if (selected) items.Add(Target(profile, used, "animation", bundle, hash));
        }
        foreach(var cosmetic in cosmetics)
        {
            string category=cosmetic.GetProperty("category").GetString()??"";
            ComponentCatalog.Get(category);
            PackageRules.Require(category is not ("cards" or "animations"),"Invalid cosmetic category.");
            string bundle=cosmetic.GetProperty("bundle").GetString()??"";
            PackageRules.Require(PackageRules.IsBundle(bundle),"Invalid cosmetic bundle.");
            string hash=VerifyPayload(archive,cosmetic.GetProperty("asset"),$"cosmetics/{category}/{bundle[..2]}/{bundle}",paths);
            items.Add(Target(profile,used,category,bundle,hash));
        }
        if(descriptor!=null)
        {
            var actual=new Dictionary<string,int>();
            if(cards.Length>0) actual.Add("cards",cards.Length);
            if(anims.Length>0) actual.Add("animations",anims.Length);
            foreach(var group in cosmetics.GroupBy(x=>x.GetProperty("category").GetString()!)) actual.Add(group.Key,group.Count());
            PackageRules.Require(actual.Count==descriptor.Components.Length && descriptor.Components.All(x=>actual.TryGetValue(x.Id,out int count)&&count==x.Count),"Component manifest does not match payloads.");
        }
        foreach (string key in new[]{"cover", "icon", "readme"})
        {
            if (!root.TryGetProperty(key, out var payload) || payload.ValueKind == JsonValueKind.Null) continue;
            string path = payload.GetProperty("path").GetString() ?? "";
            string[] allowed = key switch
            {
                "cover" => new[]{"branding/cover.png","branding/cover.jpg","branding/cover.jpeg"},
                "icon" => new[]{"branding/icon.ico","branding/icon.png"},
                _ => new[]{"README.txt","README.md"}
            };
            PackageRules.Require(allowed.Contains(path), "Unexpected branding path.");
            VerifyPayload(archive, payload, path, paths);
        }
        PackageRules.Require(archive.Names.All(paths.Contains), "Unexpected package entries.");
        return new(title, region, selected, running, false, blockers.Distinct().ToArray(), items.ToArray());
    }

    private static string VerifyPayload(PublicArchive archive, JsonElement payload, string expectedPath, HashSet<string> paths)
    {
        string path = payload.GetProperty("path").GetString() ?? "";
        PackageRules.Require(path == expectedPath && paths.Add(path), "Invalid or duplicate payload path.");
        var entry = archive.Get(path);
        PackageRules.Require(entry.Length == payload.GetProperty("size").GetInt64(), "Payload length mismatch.");
        using var input = entry.Open();
        string actual = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        PackageRules.Require(actual == payload.GetProperty("sha256").GetString(), $"Payload integrity failure: {path}");
        return actual;
    }

    private static PlanItem Target(GameProfile profile, HashSet<string> used, string component, string bundle, string hash)
    {
        PackageRules.Require(PackageRules.IsBundle(bundle) && used.Add(bundle), "Invalid or conflicting bundle target.");
        bundle = bundle.ToLowerInvariant();
        string target = Path.Combine(profile.AssetRoot, bundle[..2], bundle);
        string shipped = Path.Combine(profile.InstallRoot, "masterduel_Data", "StreamingAssets", "AssetBundle", bundle[..2], bundle);
        // This is only a read-only report. Existing different bytes are not proof of a mod.
        if (!File.Exists(target))
            return new(component, bundle, target, File.Exists(shipped) ? "base-asset-only" : "missing", null);
        using var file = File.OpenRead(target);
        string existing = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        return new(component, bundle, target,
            component != "overframe" && existing == hash ? "identical" : "existing-needs-inspection", existing);
    }
}
