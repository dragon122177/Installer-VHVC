using System.Diagnostics;
using System.Text.Json;

namespace VCVH.Core;

public sealed record CreatorBuild(string Commit,string Executable,string Log);
public sealed record CreatorDraft(CollectionConfig Configuration,string? LastPackage);
public static class CreatorUpdate
{
    public const string ResumeVariable="VCVH_CREATOR_RESUME";
    public const string ReadyVariable="VCVH_CREATOR_READY";

    public static string Runtime()
    {
        if(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture!=System.Runtime.InteropServices.Architecture.X64)
            throw new PlatformNotSupportedException("Creator self-update currently supports x64 only.");
        return OperatingSystem.IsWindows()?"win-x64":OperatingSystem.IsLinux()?"linux-x64":
            throw new PlatformNotSupportedException("Creator self-update supports Windows/Linux.");
    }

    // Explicit user action only. Build in an isolated worktree and a new output directory.
    // Existing binaries are never replaced, even if build or restart fails.
    public static async Task<CreatorBuild> BuildLatestAsync(string checkout,IProgress<string>? progress=null)
    {
        string rid=Runtime();
        string artifactRoot=Path.Combine(checkout,"artifacts","creator-updates");
        Directory.CreateDirectory(artifactRoot);
        using var updateLock=new FileStream(Path.Combine(artifactRoot,"update.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        progress?.Report("Fetching candidate without changing the current checkout…");
        var candidate=await GitUpdater.FetchCandidateAsync(checkout,CancellationToken.None);
        string sha=candidate.Target;
        string id=sha[..12]+"-"+Guid.NewGuid().ToString("N")[..8];
        string scratch=Path.Combine(Path.GetTempPath(),"vcvh-update-"+Guid.NewGuid().ToString("N"));
        string output=Path.Combine(artifactRoot,id);
        Directory.CreateDirectory(output);
        string log=Path.Combine(output,"update.log");
        bool attached=false;
        try
        {
            progress?.Report("Creating isolated build workspace…");
            await GitUpdater.Run(checkout,CancellationToken.None,"worktree","add","--detach",scratch,sha);
            attached=true;
            progress?.Report("Running regression checks…");
            await Dotnet(scratch,log,"run","--project","tests/VCVH.Tests","--configuration","Release");
            progress?.Report("Compiling and publishing the new Creator…");
            await Dotnet(scratch,log,"publish","src/VCVH.Creator","-c","Release","-r",rid,"--self-contained","true",
                "-p:PublishSingleFile=true","-p:IncludeNativeLibrariesForSelfExtract=true","-p:PublishTrimmed=false","-o",output);
            string exe=Path.Combine(output,"VCVH.Creator"+(rid=="win-x64"?".exe":""));
            PackageRules.Require(File.Exists(exe),"Expected Creator executable missing.");
            progress?.Report("Build passed. Advancing the clean source checkout…");
            await GitUpdater.AdvanceAsync(checkout,candidate.Local,candidate.Target,CancellationToken.None);
            File.WriteAllText(Path.Combine(output,"vcvh-source-commit.txt"),sha);
            return new(sha,exe,log);
        }
        catch(Exception ex)
        {
            throw new InvalidOperationException("Update build failed. Current application was not replaced. Source may already be advanced. Log: "+log,ex);
        }
        finally
        {
            if(attached)
            {
                try{await GitUpdater.Run(checkout,CancellationToken.None,"worktree","remove","--force",scratch);}
                catch(Exception ex){File.AppendAllText(log,"\nTemporary worktree cleanup failed: "+ex.Message+"\n");}
            }
        }
    }

    public static bool ValidBuildId(string id) =>
        System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[0-9a-f]{12}-[0-9a-f]{8}\z");
    private static void MarkActive(string checkout,string executable)
    {
        string id=Path.GetFileName(Path.GetDirectoryName(executable)!);
        PackageRules.Require(ValidBuildId(id),"Unexpected update build ID.");
        string root=Path.Combine(checkout,"artifacts","creator-updates");
        string pointer=Path.Combine(root,"active.txt");
        string temp=Path.Combine(root,"active-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllText(temp,id+"\n",new System.Text.UTF8Encoding(false));
            File.Move(temp,pointer,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }

    private static async Task Dotnet(string directory,string log,params string[] args)
    {
        var start=new ProcessStartInfo("dotnet"){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in args)start.ArgumentList.Add(arg);
        using var proc=Process.Start(start)??throw new InvalidOperationException("Cannot start .NET 8 SDK.");
        var stdout=proc.StandardOutput.ReadToEndAsync();
        var stderr=proc.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(20));
        try{await proc.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){try{proc.Kill(true);}catch(InvalidOperationException){} throw;}
        await File.AppendAllTextAsync(log,"\n> dotnet "+string.Join(" ",args)+"\n"+await stdout+"\n"+await stderr);
        if(proc.ExitCode!=0)throw new InvalidOperationException("Build/check command failed: "+args[0]);
    }

    public static async Task RelaunchAsync(CreatorBuild build,string checkout,CreatorDraft draft,IProgress<string>? progress=null)
    {
        string folder=Path.GetDirectoryName(build.Executable)!;
        string resume=Path.Combine(folder,"resume-"+Guid.NewGuid().ToString("N")+".json");
        string ready=resume+".ready";
        // The draft stays in the local ignored artifacts directory and is never sent to GitHub.
        using(var s=new FileStream(resume,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {JsonSerializer.Serialize(s,draft,PackageRules.Json);s.Flush(true);}
        var start=new ProcessStartInfo(build.Executable){WorkingDirectory=checkout,UseShellExecute=false};
        start.Environment[ResumeVariable]=resume;
        start.Environment[ReadyVariable]=ready;
        progress?.Report("Starting new version and restoring your current collection…");
        using var child=Process.Start(start)??throw new InvalidOperationException("Could not start the new application.");
        for(int i=0;i<120;i++)
        {
            if(child.HasExited)throw new InvalidOperationException("New application exited. Current version remains open. Draft: "+resume);
            if(File.Exists(ready))
            {
                // Give the child a short interval to finish startup before closing the old window.
                await Task.Delay(350);
                if(child.HasExited)throw new InvalidOperationException("New application exited during startup.");
                MarkActive(checkout,build.Executable);
                try{File.Delete(ready);File.Delete(resume);}catch(IOException){}
                return;
            }
            await Task.Delay(250);
        }
        throw new InvalidOperationException("New version did not confirm startup. Old version remains open; check the new window and draft: "+resume);
    }
}
