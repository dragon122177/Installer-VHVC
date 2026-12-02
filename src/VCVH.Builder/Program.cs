using System.Text.Json;
using VCVH.Core;

try
{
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
    Console.Error.WriteLine("Usage: inspect overframes|animations <file> OR build <config.json> <output.vcvh.zip>");
    return 2;
}
catch (Exception error)
{
    Console.Error.WriteLine("VCVH Builder: " + error.Message);
    return 1;
}
