using System.Text.Json;
using VCVH.Core;

try
{
    if (args.Length == 2 && args[0] == "inspect-objects")
    {
        using var stream=File.OpenRead(args[1]);
        Console.WriteLine(JsonSerializer.Serialize(UnityObjectInspector.InspectBundle(stream,Path.GetFileName(args[1])),PackageRules.Json));
        return 0;
    }
    if (args.Length == 2 && args[0] == "inspect-objects-zip")
    {
        Console.WriteLine(JsonSerializer.Serialize(UnityObjectInspector.InspectZip(args[1]),PackageRules.Json));
        return 0;
    }
    if (args.Length == 2 && args[0] == "inspect-unity")
    {
        using var stream=File.OpenRead(args[1]);
        Console.WriteLine(JsonSerializer.Serialize(UnityFsInspector.Inspect(stream),PackageRules.Json));
        return 0;
    }
    if (args.Length == 2 && args[0] == "inspect-unity-zip")
    {
        Console.WriteLine(JsonSerializer.Serialize(UnityFsInspector.InspectZip(args[1]),PackageRules.Json));
        return 0;
    }
    if (args.Length == 3 && args[0] == "inspect")
    {
        using var archive = new PublicArchive(args[2]);
        object result = args[1] switch
        {
            "overframes" => archive.ReadOverframes(),
            "animations" => archive.ReadAnimations(),
            _ => throw new ArgumentException("Unknown package type.")
        };
        Console.WriteLine(JsonSerializer.Serialize(result, PackageRules.Json));
        return 0;
    }
    if (args.Length == 3 && args[0] == "build")
    {
        CollectionBuilder.Build(args[1], args[2]);
        Console.WriteLine("Intermediate collection package created: " + args[2]);
        return 0;
    }
    if (args.Length == 1 && args[0] == "discover")
    {
        Console.WriteLine(JsonSerializer.Serialize(GameDiscovery.Discover(), PackageRules.Json));
        return 0;
    }
    if ((args.Length == 3 || args.Length == 4) && args[0] == "preflight")
    {
        bool? animations = args.Length == 3 ? null : args[3] switch
        {
            "--with-animations" => true,
            "--without-animations" => false,
            _ => throw new ArgumentException("Unknown component option.")
        };
        Console.WriteLine(JsonSerializer.Serialize(Preflight.Inspect(args[1], args[2], animations), PackageRules.Json));
        return 0; // Report generated; CanInstall remains false.
    }
    if (args.Length == 2 && args[0] == "git-update")
    {
        string checkout = GitUpdater.FindCheckout() ?? throw new InvalidOperationException("Local Git checkout required.");
        if (args[1] == "check")
            Console.WriteLine(JsonSerializer.Serialize(await GitUpdater.CheckAsync(checkout),PackageRules.Json));
        else if (args[1] == "apply")
            Console.WriteLine(await GitUpdater.UpdateAsync(checkout));
        else throw new ArgumentException("Use check or apply.");
        return 0;
    }
    Console.Error.WriteLine("Usage: inspect overframes|animations <file> OR build <config.json> <output.vcvh.zip> OR discover OR preflight <package.vcvh.zip> <player-folder> [--with-animations|--without-animations] OR git-update check|apply OR inspect-unity <bundle> OR inspect-unity-zip <zip> OR inspect-objects <bundle> OR inspect-objects-zip <zip>");
    return 2;
}
catch (Exception error)
{
    Console.Error.WriteLine("VCVH Builder: " + error.Message);
    return 1;
}
