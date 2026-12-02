using System.Diagnostics;
using System.Text.RegularExpressions;

namespace VCVH.Core;

public sealed record GitUpdateState(string LocalCommit, string RemoteCommit, bool UpdateAvailable, string Message);
public static class GitUpdater
{
    public const string Repository = "https://github.com/dragon122177/Installer-VHVC.git";
    public static string? FindCheckout()
    {
        foreach (string start in new[]{ Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (DirectoryInfo? d = new(start); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName,".git")) &&
                    File.Exists(Path.Combine(d.FullName,"src","VCVH.Core","VCVH.Core.csproj")))
                    return d.FullName;
        }
        return null;
    }

    public static bool IsCommit(string sha) => Regex.IsMatch(sha, @"\A[0-9a-f]{40}\z", RegexOptions.CultureInvariant);
    public static string ParseRemoteHead(string output)
    {
        var lines = output.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 1) throw new InvalidDataException("Unexpected remote response.");
        var parts = lines[0].Trim().Split('\t');
        if (parts.Length != 2 || !IsCommit(parts[0]) || parts[1] != "refs/heads/main")
            throw new InvalidDataException("Invalid main branch response.");
        return parts[0];
    }

    public static async Task<GitUpdateState> CheckAsync(string checkout, CancellationToken cancellation = default)
    {
        var local = await ValidateCheckout(checkout, cancellation);
        string remote = ParseRemoteHead(await Run(checkout, cancellation,"ls-remote","--exit-code",Repository,"refs/heads/main"));
        return new(local,remote,local != remote,local == remote
            ? "Source checkout is up to date." : "Remote main differs. A fast-forward update can be attempted.");
    }

    public static async Task<string> UpdateAsync(string checkout, CancellationToken cancellation = default)
    {
        var candidate=await FetchCandidateAsync(checkout,cancellation);
        await AdvanceAsync(checkout,candidate.Local,candidate.Target,cancellation);
        return "Source updated to "+candidate.Target[..12]+". No new code was executed.";
    }

    internal static async Task<(string Local,string Target)> FetchCandidateAsync(string checkout,CancellationToken cancellation)
    {
        string local=await ValidateCheckout(checkout,cancellation);
        await RequireClean(checkout,cancellation);
        await Run(checkout,cancellation,"fetch","--no-tags","--no-recurse-submodules",Repository,"refs/heads/main");
        string target=(await Run(checkout,cancellation,"rev-parse","--verify","FETCH_HEAD^{commit}")).Trim();
        if(!IsCommit(target))throw new InvalidDataException("Invalid fetched commit.");
        await Run(checkout,cancellation,"merge-base","--is-ancestor",local,target);
        return (local,target);
    }

    internal static async Task AdvanceAsync(string checkout,string local,string target,CancellationToken cancellation)
    {
        if(!IsCommit(local)||!IsCommit(target))throw new InvalidDataException("Invalid update commit.");
        if(await ValidateCheckout(checkout,cancellation)!=local)
            throw new InvalidOperationException("Checkout changed during update.");
        await RequireClean(checkout,cancellation);
        await Run(checkout,cancellation,"merge-base","--is-ancestor",local,target);
        if(local!=target)await Run(checkout,cancellation,"merge","--ff-only","--no-overwrite-ignore",target);
    }

    internal static async Task<string> ValidateCheckout(string checkout, CancellationToken cancellation)
    {
        if (!Directory.Exists(Path.Combine(checkout,".git")) ||
            !File.Exists(Path.Combine(checkout,"src","VCVH.Core","VCVH.Core.csproj")))
            throw new InvalidOperationException("A local VCVH source checkout is required.");
        var origin = (await Run(checkout,cancellation,"config","--get","remote.origin.url")).Trim();
        if (origin != Repository && origin != Repository[..^4] &&
            origin != "git@github.com:dragon122177/Installer-VHVC.git")
            throw new InvalidOperationException("Origin is not the VCVH repository.");
        if ((await Run(checkout,cancellation,"branch","--show-current")).Trim() != "main")
            throw new InvalidOperationException("Select the main branch before updating.");
        string local = (await Run(checkout,cancellation,"rev-parse","--verify","HEAD")).Trim();
        if (!IsCommit(local)) throw new InvalidDataException("Invalid local commit.");
        return local;
    }

    private static async Task RequireClean(string checkout,CancellationToken cancellation)
    {
        if (!string.IsNullOrWhiteSpace(await Run(checkout,cancellation,"status","--porcelain","--untracked-files=all")))
            throw new InvalidOperationException("Local changes or untracked files exist. Back them up or commit them before updating.");
        foreach (string marker in new[]{"MERGE_HEAD","CHERRY_PICK_HEAD","REVERT_HEAD","rebase-merge","rebase-apply"})
        {
            string path = Path.Combine(checkout,".git",marker);
            if (File.Exists(path) || Directory.Exists(path))
                throw new InvalidOperationException("A Git operation is already in progress.");
        }
    }

    internal static async Task<string> Run(string checkout,CancellationToken cancellation, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = checkout, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Git.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            // Do not terminate a merge mid-write: it has no network access and should complete.
            if (args[0] == "merge") await process.WaitForExitAsync();
            else { try { process.Kill(entireProcessTree:true); } catch (InvalidOperationException) { } throw; }
        }
        string stdout = await output;
        string stderr = await error;
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Git " + args[0] + " failed: " + stderr.Trim());
        return stdout;
    }
}
