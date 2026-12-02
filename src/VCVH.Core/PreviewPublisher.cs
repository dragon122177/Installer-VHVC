using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;

namespace VCVH.Core;
public static class PreviewPublisher
{
    public static string FindProject()
    {
        foreach(string start in new[]{Environment.CurrentDirectory,AppContext.BaseDirectory})
            for(DirectoryInfo? d=new(start);d!=null;d=d.Parent)
            {
                string project=Path.Combine(d.FullName,"src","VCVH.CollectionPreview","VCVH.CollectionPreview.csproj");
                if(File.Exists(project))return project;
            }
        throw new InvalidOperationException("Source checkout and .NET 8 SDK required to generate a preview executable.");
    }
    public static async Task<string[]> PublishAsync(string packagePath,string outputRoot)
    {
        string project=FindProject();
        using var archive=new PublicArchive(packagePath);
        var manifest=archive.Get("manifest.json");
        PackageRules.Require(manifest.Length<=4*1024*1024,"Manifest too large.");
        using var input=manifest.Open();using var doc=JsonDocument.Parse(input);
        var root=doc.RootElement;
        PackageRules.Require(root.GetProperty("formatVersion").GetInt32()==2,"Create a v2 package first.");
        var data=WizardDescription.Read(root);
        PackageRules.Require(data.Platforms.Length>0 && data.Platforms.Distinct().Count()==data.Platforms.Length &&
            data.Platforms.All(x=>x is "win-x64" or "linux-x64"),"Invalid target platforms.");
        // Use unique staging and output directories; do not overwrite prior builds.
        string id=Guid.NewGuid().ToString("N");
        string staging=Path.Combine(Path.GetTempPath(),"vcvh-preview-"+id);
        string output=Path.Combine(Path.GetFullPath(outputRoot),"VCVH-Preview-"+id[..8]);
        Directory.CreateDirectory(staging);
        Directory.CreateDirectory(output);
        try
        {
            string embedded=Path.Combine(staging,"collection.zip");
            File.Copy(packagePath,embedded,false);
            string? icon=null;
            if(root.TryGetProperty("icon",out var iconData)&&iconData.ValueKind!=JsonValueKind.Null&&iconData.GetProperty("path").GetString()=="branding/icon.ico")
            {
                var entry=archive.Get("branding/icon.ico");
                PackageRules.Require(entry.Length<=4*1024*1024,"Icon too large.");
                icon=Path.Combine(staging,"collection.ico");
                entry.ExtractToFile(icon);
            }
            var results=new List<string>();
            foreach(var rid in data.Platforms)
            {
                string dest=Path.Combine(output,rid);
                var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                foreach(string arg in new[]{"publish",project,"-c","Release","-r",rid,"--self-contained","true","-p:PublishSingleFile=true",
                    "-p:IncludeNativeLibrariesForSelfExtract=true","-p:PublishTrimmed=false","-p:CollectionPackage="+embedded,"-o",dest})
                    start.ArgumentList.Add(arg);
                if(icon!=null&&rid=="win-x64")start.ArgumentList.Add("-p:CollectionIcon="+icon);
                using var proc=Process.Start(start)??throw new InvalidOperationException("Cannot start .NET SDK.");
                var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();
                await proc.WaitForExitAsync();string log=await stdout+"\n"+await stderr;
                File.WriteAllText(Path.Combine(output,rid+".build.log"),log);
                if(proc.ExitCode!=0)throw new InvalidOperationException("Preview publish failed. See "+Path.Combine(output,rid+".build.log"));
                string executable=Path.Combine(dest,"VCVH.CollectionPreview"+(rid=="win-x64"?".exe":""));
                PackageRules.Require(File.Exists(executable),"Expected preview binary not generated.");
                results.Add(executable);
            }
            return results.ToArray();
        }
        finally {Directory.Delete(staging,true);}
    }
}
