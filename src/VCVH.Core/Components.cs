using System.Text.Json;

namespace VCVH.Core;

public sealed record ComponentDefinition(string Id,string Label,string Extension);
public sealed record ComponentInput(string Id,string Source,string Mode);
public sealed record ComponentChoice(string Id,string Label,string Mode,int Count);
public sealed record CosmeticPayload(string Category,string Bundle,PayloadFile Asset);
public static class ComponentCatalog
{
    public static readonly IReadOnlyList<ComponentDefinition> All = new ComponentDefinition[]
    {
        new("cards","Overframes",".overframes"),
        new("standard-cards","Standard Card Artwork",".zip"),
        new("animations","Card Animations",".zip"),
        new("sleeves","Card Sleeves",".zip"),
        new("icons","Profile Icons",".zip"),
        new("fields","Duel Fields",".zip"),
        new("field-parts","Field Parts",".zip"),
        new("mates","Mates",".zip"),
        new("mate-bases","Mate Bases",".zip"),
        new("frames","Profile Frames",".zip"),
        new("wallpapers","Wallpapers",".zip")
    };
    public static bool ValidMode(string mode) => mode is "required" or "optional-on" or "optional-off";
    public static ComponentDefinition Get(string id) => All.FirstOrDefault(x=>x.Id==id)
        ?? throw new InvalidDataException("Unknown component: "+id);
    public static ComponentChoice[] Choices(IEnumerable<ComponentInput> inputs)
    {
        var list=inputs.ToArray();
        PackageRules.Require(list.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==list.Length,"Duplicate component category.");
        var choices=new List<ComponentChoice>();
        foreach(var item in list)
        {
            var def=Get(item.Id);
            if(string.IsNullOrWhiteSpace(item.Source)) continue;
            PackageRules.Require(ValidMode(item.Mode),"Invalid component mode.");
            choices.Add(new(def.Id,def.Label,item.Mode,0));
        }
        // No empty rows in exported manifests or public previews.
        return choices.ToArray();
    }
    public static string[] InitialSelection(IEnumerable<ComponentChoice> choices) =>
        choices.Where(x=>x.Mode!="optional-off").Select(x=>x.Id).ToArray();
    public static bool ShowSelection(IEnumerable<ComponentChoice> choices) =>
        choices.Any(x=>x.Mode!="required");
}

public sealed record WizardDescription(string Name,string Version,string Variant,string Region,
    ComponentChoice[] Components,string? CoverPath,string? ReadmePath,string[] Languages,string[] Platforms)
{
    public string? PixivProfile { get; init; }
    public static WizardDescription Read(JsonElement root)
    {
        var list=root.GetProperty("components").Deserialize<ComponentChoice[]>(PackageRules.Json)
            ?? throw new InvalidDataException("Missing components.");
        PackageRules.Require(list.Length>0 && list.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==list.Length &&
            list.All(x=>ComponentCatalog.ValidMode(x.Mode)&&x.Count>0&&(ComponentCatalog.Get(x.Id).Label==x.Label || (x.Id=="cards"&&x.Label=="Card Artwork"))),
            "Invalid component manifest.");
        list=list.Select(x=>x with {Label=ComponentCatalog.Get(x.Id).Label}).ToArray();
        string? PathFor(string key)=>root.TryGetProperty(key,out var p)&&p.ValueKind!=JsonValueKind.Null
            ? p.GetProperty("path").GetString():null;
        return new(root.GetProperty("name").GetString()??"",root.GetProperty("version").GetString()??"",
            root.GetProperty("variant").GetString()??"",root.GetProperty("region").GetString()??"",list,PathFor("cover"),PathFor("readme"),
            root.GetProperty("languages").Deserialize<string[]>()??Array.Empty<string>(),
            root.GetProperty("platforms").Deserialize<string[]>()??Array.Empty<string>())
        {PixivProfile=CreatorBranding.ValidatePixiv(root.TryGetProperty("pixivProfile",out var profile)?profile.GetString():null)};
    }
}
