using System.Security.Cryptography;
using System.Text.Json;

namespace VCVH.Core;

// This engine is intentionally enabled only for a synthetic fixture workspace.
// Live-game adapters must supply validated prepared bundles and a verified gate merge.
public sealed record PreparedAsset(string Bundle, string Source, string? ExpectedOldHash, string NewHash);
public sealed record JournalItem(string Bundle, string? OldHash, string NewHash);
public sealed record InstallJournal(string Id, string State, JournalItem[] Items);
public sealed record RecoveryReport(string State, string[] Conflicts);

public static class SafeInstallationEngine
{
    public const string FixtureMarker = ".vcvh-synthetic-fixture";
    private const string MarkerContent = "VCVH synthetic transaction test v1";
    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    private static string? Current(string path) => File.Exists(path) ? Hash(path) : null;
    private static bool ValidHash(string? hash) =>
        hash is not null && hash.Length == 64 && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    public static void InitializeFixture(string path)
    {
        string root = Path.GetFullPath(path);
        // Require a brand-new directory; never add the marker to existing game data.
        PackageRules.Require(!Directory.Exists(root) && !File.Exists(root), "Fixture must be a new directory.");
        for (var d = new DirectoryInfo(root).Parent; d != null; d = d.Parent)
            PackageRules.Require(!d.Name.Equals("LocalData",StringComparison.OrdinalIgnoreCase) &&
                !Directory.Exists(Path.Combine(d.FullName,"masterduel_Data")), "Game paths are not allowed.");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,FixtureMarker),MarkerContent);
        Directory.CreateDirectory(Path.Combine(root,"assets"));
        Directory.CreateDirectory(Path.Combine(root,"transactions"));
    }

    private static string ValidateRoot(string path)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        for (var d = new DirectoryInfo(root); d != null; d = d.Parent)
        {
            PackageRules.Require(!d.Name.Equals("LocalData",StringComparison.OrdinalIgnoreCase) &&
                !Directory.Exists(Path.Combine(d.FullName,"masterduel_Data")), "Live game paths are disabled.");
            if (d.Exists) RejectLink(d.FullName);
        }
        string marker = Path.Combine(root,FixtureMarker);
        RejectLink(marker);
        PackageRules.Require(File.Exists(marker) && File.ReadAllText(marker) == MarkerContent, "Synthetic fixture required.");
        RejectLink(Path.Combine(root,"assets"));
        RejectLink(Path.Combine(root,"transactions"));
        return root;
    }

    private static void RejectLink(string path)
    {
        var info = new FileInfo(path);
        PackageRules.Require(info.LinkTarget is null, "Symbolic link not allowed: " + path);
        if (File.Exists(path) || Directory.Exists(path))
            PackageRules.Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "Reparse point not allowed: " + path);
    }
    private static string Target(string root,string bundle)
    {
        PackageRules.Require(PackageRules.IsBundle(bundle) && bundle == bundle.ToLowerInvariant(), "Invalid bundle ID.");
        string dir = Path.Combine(root,"assets",bundle[..2]);
        RejectLink(dir);
        string target = Path.Combine(dir,bundle);
        RejectLink(target);
        return target;
    }
    private static string TxPath(string root,string id)
    {
        PackageRules.Require(Guid.TryParseExact(id,"N",out _), "Invalid transaction ID.");
        string path = Path.Combine(root,"transactions",id);
        RejectLink(path);
        return path;
    }
    private static FileStream Lock(string root)
    {
        string path = Path.Combine(root,"transaction.lock");
        RejectLink(path);
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    private static void Save(string tx,InstallJournal journal)
    {
        string path = Path.Combine(tx,"journal.json");
        string temp = Path.Combine(tx,"journal-" + Guid.NewGuid().ToString("N") + ".tmp");
        using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(stream,journal,PackageRules.Json);
            stream.Flush(true);
        }
        File.Move(temp,path,true);
    }
    private static InstallJournal Load(string tx)
    {
        string path = Path.Combine(tx,"journal.json");
        RejectLink(path);
        var journal = JsonSerializer.Deserialize<InstallJournal>(File.ReadAllText(path),PackageRules.Json)
            ?? throw new InvalidDataException("Missing journal.");
        PackageRules.Require(journal.Id == Path.GetFileName(tx) && journal.Items.Length > 0 &&
            journal.Items.Select(x=>x.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count() == journal.Items.Length &&
            journal.Items.All(x=>PackageRules.IsBundle(x.Bundle) && ValidHash(x.NewHash) &&
                (x.OldHash is null || ValidHash(x.OldHash))), "Invalid journal.");
        return journal;
    }
    private static string Blob(string tx,string type,string bundle)
    {
        string dir = Path.Combine(tx,type);
        RejectLink(dir);
        string path = Path.Combine(dir,bundle);
        RejectLink(path);
        return path;
    }

    private static void CopyVerified(string source,string dest,string expected)
    {
        using (var from = File.OpenRead(source))
        using (var to = new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            from.CopyTo(to);
            to.Flush(true);
        }
        PackageRules.Require(Hash(dest)==expected,"Staged bytes do not match expected hash.");
    }

    private static void Replace(string target,string source,string? expectedOld,string expectedNew)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temp = target + ".vcvh-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            CopyVerified(source,temp,expectedNew);
            PackageRules.Require(Current(target)==expectedOld,"Target changed since preflight.");
            File.Move(temp,target,overwrite:expectedOld is not null);
            PackageRules.Require(Hash(target)==expectedNew,"Post-write verification failed.");
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static InstallJournal ApplyFixture(string workspace,IReadOnlyList<PreparedAsset> assets,
        Action<int>? testAfterWrite = null)
    {
        string root = ValidateRoot(workspace);
        using var handle = Lock(root);
        foreach (string prior in Directory.EnumerateDirectories(Path.Combine(root,"transactions")))
        {
            RejectLink(prior);
            if (File.Exists(Path.Combine(prior,"journal.json")))
            {
                var j = Load(prior);
                PackageRules.Require(j.State is "Committed" or "RolledBack",
                    "Unfinished transaction requires recovery: " + j.Id);
            }
        }
        PackageRules.Require(assets.Count > 0 && assets.Count <= 20000 &&
            assets.Select(a=>a.Bundle).Distinct(StringComparer.OrdinalIgnoreCase).Count()==assets.Count,
            "Empty or duplicate transaction.");
        var selected = new List<PreparedAsset>();
        foreach (var a in assets)
        {
            PackageRules.Require(ValidHash(a.NewHash) && (a.ExpectedOldHash is null || ValidHash(a.ExpectedOldHash)),
                "Invalid expected hash.");
            string target = Target(root,a.Bundle);
            PackageRules.Require(Current(target)==a.ExpectedOldHash,"Stale preflight for " + a.Bundle);
            PackageRules.Require(Hash(a.Source)==a.NewHash,"Payload hash mismatch.");
            if (a.NewHash!=a.ExpectedOldHash) selected.Add(a);
        }
        PackageRules.Require(selected.Count>0,"No changes required.");
        string id = Guid.NewGuid().ToString("N");
        string tx = TxPath(root,id);
        Directory.CreateDirectory(Path.Combine(tx,"old"));
        Directory.CreateDirectory(Path.Combine(tx,"new"));
        var journal = new InstallJournal(id,"Prepared",selected.Select(a=>new JournalItem(a.Bundle,a.ExpectedOldHash,a.NewHash)).ToArray());
        // All backups and staged inputs must be durable before the first target write.
        foreach (var a in selected)
        {
            CopyVerified(a.Source,Blob(tx,"new",a.Bundle),a.NewHash);
            if (a.ExpectedOldHash is not null)
                CopyVerified(Target(root,a.Bundle),Blob(tx,"old",a.Bundle),a.ExpectedOldHash);
        }
        Save(tx,journal);
        try
        {
            journal = journal with { State="Applying" }; Save(tx,journal);
            int count=0;
            foreach (var a in journal.Items)
            {
                Replace(Target(root,a.Bundle),Blob(tx,"new",a.Bundle),a.OldHash,a.NewHash);
                testAfterWrite?.Invoke(++count);
            }
            journal=journal with { State="Committed" }; Save(tx,journal);
            return journal;
        }
        catch (Exception failure)
        {
            try { Restore(root,tx,journal); }
            catch (Exception recoveryFailure)
            {
                throw new AggregateException("Apply failed; recovery requires attention. Transaction: "+id,failure,recoveryFailure);
            }
            throw new InvalidOperationException("Apply failed; conditional rollback attempted. Transaction: "+id,failure);
        }
    }

    public static RecoveryReport RecoverFixture(string workspace,string id)
    {
        string root=ValidateRoot(workspace);
        using var handle=Lock(root);
        string tx=TxPath(root,id);
        return Restore(root,tx,Load(tx));
    }

    private static RecoveryReport Restore(string root,string tx,InstallJournal journal)
    {
        // Also supports conditional undo of a committed fixture transaction.
        var conflicts=new List<string>();
        Save(tx,journal with { State="Recovering" });
        foreach (var item in journal.Items.Reverse())
        {
            try
            {
                string target=Target(root,item.Bundle);
                string? current=Current(target);
                if (current==item.OldHash) continue;
                if (current!=item.NewHash) { conflicts.Add(item.Bundle+": changed by another writer"); continue; }
                if (item.OldHash is null)
                {
                    if (Current(target)!=item.NewHash) throw new InvalidDataException("Target changed before deletion.");
                    File.Delete(target);
                }
                else
                    Replace(target,Blob(tx,"old",item.Bundle),item.NewHash,item.OldHash);
                PackageRules.Require(Current(target)==item.OldHash,"Recovery verification failed.");
            }
            catch (Exception e) { conflicts.Add(item.Bundle+": "+e.Message); }
        }
        string state=conflicts.Count==0 ? "RolledBack" : "RecoveryRequired";
        Save(tx,journal with { State=state });
        return new(state,conflicts.ToArray());
    }
}

// Logical merge only: not a decoder or encoder for the game's binary TextAsset.
public sealed record OverframeRegistration(int ArtId,int BaseArtId);
public static class RegistrationMerge
{
    public static IReadOnlyList<OverframeRegistration> Additive(
        IEnumerable<OverframeRegistration> current,IEnumerable<OverframeRegistration> additions)
    {
        var result=current.ToList();
        PackageRules.Require(result.All(x=>x.ArtId>0 && x.BaseArtId>0),"Invalid existing registration.");
        var byId=new Dictionary<int,int>();
        foreach(var row in result)
        {
            PackageRules.Require(!byId.ContainsKey(row.ArtId),"Duplicate existing art ID; inspect gate.");
            byId.Add(row.ArtId,row.BaseArtId);
        }
        foreach(var row in additions)
        {
            PackageRules.Require(row.ArtId>0 && row.BaseArtId>0,"Invalid new registration.");
            if(byId.TryGetValue(row.ArtId,out int existing))
            {
                PackageRules.Require(existing==row.BaseArtId,"Registration conflict: "+row.ArtId);
                continue;
            }
            byId.Add(row.ArtId,row.BaseArtId);
            result.Add(row);
        }
        return result;
    }
}
