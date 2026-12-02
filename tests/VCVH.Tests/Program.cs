using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using VCVH.Core;

var root = Path.Combine(Path.GetTempPath(), "vcvh-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    int passed = 0;
    void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        passed++;
        Console.WriteLine("PASS: " + name);
    }
    void Reject(Action action, string name)
    {
        try { action(); }
        catch (InvalidDataException) { Check(true, name); return; }
        throw new Exception("FAIL: did not reject " + name);
    }
    void Zip(string name, params (string Path, byte[] Bytes)[] entries)
    {
        using var zip = ZipFile.Open(Path.Combine(root, name), ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            using var s = zip.CreateEntry(entry.Path).Open();
            s.Write(entry.Bytes);
        }
    }
    string sha = new string('a',40);
    Check(GitUpdater.ParseRemoteHead(sha + "\trefs/heads/main\n") == sha, "parse valid Git remote main");
    Reject(() => GitUpdater.ParseRemoteHead(sha + "\trefs/heads/other"), "reject unexpected branch");
    Reject(() => GitUpdater.ParseRemoteHead("not-a-sha\trefs/heads/main"), "reject invalid Git SHA");
    Check(CreatorUpdate.ValidBuildId("0123456789ab-01234567"), "valid updater build id");
    Check(!CreatorUpdate.ValidBuildId("../escape") && !CreatorUpdate.ValidBuildId("0123456789ab-01234567\n"), "reject unsafe updater build id");
    Check(UnityFsInspector.Decode(new byte[]{0x50,65,66,67,68,69},5,2).SequenceEqual("ABCDE"u8.ToArray()),"LZ4 literal block");
    Check(UnityFsInspector.Decode(new byte[]{0x10,65,1,0,0x50,66,67,68,69,70},10,2).SequenceEqual("AAAAABCDEF"u8.ToArray()),"LZ4 overlapping match");
    Reject(()=>UnityFsInspector.Decode(new byte[]{0x00,0,0},4,2),"reject zero LZ4 offset");
    Reject(()=>UnityFsInspector.Decode(new byte[]{0x50,65},5,2),"reject truncated literals");
    // Complete synthetic UnityFS archive with uncompressed block table at the end.
    using(var table=new MemoryStream())
    {
        void W32(Stream s,uint v){Span<byte>b=stackalloc byte[4];BinaryPrimitives.WriteUInt32BigEndian(b,v);s.Write(b);}
        void W64(Stream s,ulong v){Span<byte>b=stackalloc byte[8];BinaryPrimitives.WriteUInt64BigEndian(b,v);s.Write(b);}
        void W16(Stream s,ushort v){Span<byte>b=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(b,v);s.Write(b);}
        table.Write(new byte[16]);W32(table,1);W32(table,5);W32(table,5);W16(table,0);
        W32(table,1);W64(table,0);W64(table,5);W32(table,0);table.Write("CAB-fixture\0"u8);
        using var full=new MemoryStream();
        full.Write("UnityFS\0"u8);W32(full,8);full.Write("5.x.x\0"u8);full.Write("6000.3.18f1\0"u8);
        W64(full,(ulong)(64+5+table.Length));W32(full,(uint)table.Length);W32(full,(uint)table.Length);W32(full,0xc0);
        while(full.Length<64)full.WriteByte(0);
        full.Write("ABCDE"u8);full.Write(table.ToArray());
        var report=UnityFsInspector.Inspect(full);
        Check(report.BlocksVerified&&report.ExpandedBytes==5&&report.Nodes.Single().Name=="CAB-fixture","inspect complete UnityFS fixture");
        full.SetLength(full.Length-1);
        Reject(()=>UnityFsInspector.Inspect(full),"reject truncated UnityFS container");
    }
    // Modern serialized v22 fixture: two types, two named objects, one tiny type tree.
    using(var m=new MemoryStream())
    {
        using var w=new BinaryWriter(m,System.Text.Encoding.UTF8,true);
        w.Write("6000.3.18f1\0"u8);w.Write(19);w.Write((byte)1);w.Write(2);
        foreach(int type in new[]{28,49})
        {
            w.Write(type);w.Write((byte)0);w.Write((short)-1);w.Write(new byte[16]);
            w.Write(1);w.Write(0);w.Write(new byte[32]);w.Write(0);
        }
        w.Write(2);
        while(m.Position%4!=0)w.Write((byte)0);
        w.Write(100L);w.Write(0L);w.Write(8u);w.Write(0);
        w.Write(101L);w.Write(8L);w.Write(8u);w.Write(1);
        byte[] metadata=m.ToArray();int dataOffset=(48+metadata.Length+15)&~15;
        byte[] asset=new byte[dataOffset+16];
        BinaryPrimitives.WriteUInt32BigEndian(asset.AsSpan(8,4),22);
        BinaryPrimitives.WriteUInt32BigEndian(asset.AsSpan(20,4),(uint)metadata.Length);
        BinaryPrimitives.WriteUInt64BigEndian(asset.AsSpan(24,8),(ulong)asset.Length);
        BinaryPrimitives.WriteUInt64BigEndian(asset.AsSpan(32,8),(ulong)dataOffset);
        metadata.CopyTo(asset,48);
        BinaryPrimitives.WriteInt32LittleEndian(asset.AsSpan(dataOffset,4),4);
        "art1"u8.CopyTo(asset.AsSpan(dataOffset+4));
        BinaryPrimitives.WriteInt32LittleEndian(asset.AsSpan(dataOffset+8,4),4);
        "text"u8.CopyTo(asset.AsSpan(dataOffset+12));
        using var file=new MemoryStream(asset);
        var inspected=UnityObjectInspector.InspectSerialized(file,0,asset.Length,"CAB-test");
        Check(inspected.Objects.Length==2&&inspected.Objects[0].ClassName=="Texture2D"&&inspected.Objects[1].Name=="text","parse v22 object index and names");
        BinaryPrimitives.WriteUInt64BigEndian(asset.AsSpan(32,8),ulong.MaxValue);
        Reject(()=>UnityObjectInspector.InspectSerialized(file,0,asset.Length,"CAB-test"),"reject invalid serialized data extent");
    }
    byte[] png = new byte[33]; // Synthetic IHDR header; not a decodable PNG.
    new byte[]{137,80,78,71,13,10,26,10}.CopyTo(png,0);
    BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(8,4),13);
    "IHDR"u8.CopyTo(png.AsSpan(12,4));
    BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16,4),704);
    BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20,4),1024);
    var manifest = """{"formatVersion":1,"cards":[{"cardId":100,"name":"Synthetic card","bundle":"12345678","artId":100,"overframeBaseId":100,"appliedPng":"cards/100/applied.png","hasEditLayer":true,"editLayer":{"subjectPng":"cards/100/subject.png","subjectMaskPng":"cards/100/subject-mask.png","backgroundPng":"cards/100/background.png"}}]}""";
    Zip("cards.overframes", ("manifest.json",System.Text.Encoding.UTF8.GetBytes(manifest)), ("cards/100/applied.png",png),("cards/100/subject.png",new byte[]{1}),("cards/100/subject-mask.png",new byte[]{2}),("cards/100/background.png",new byte[]{3}),("README.txt","old readme"u8.ToArray()));
    // Synthetic header only; deliberately not a complete Unity AssetBundle.
    byte[] unity = new byte[64];
    "UnityFS\0"u8.CopyTo(unity);
    BinaryPrimitives.WriteUInt32BigEndian(unity.AsSpan(8,4),8);
    "5.x.x\0"u8.CopyTo(unity.AsSpan(12));
    "6000.3.18f1\0"u8.CopyTo(unity.AsSpan(18));
    BinaryPrimitives.WriteUInt64BigEndian(unity.AsSpan(30,8),(ulong)unity.Length);
    BinaryPrimitives.WriteUInt32BigEndian(unity.AsSpan(38,4),4);
    BinaryPrimitives.WriteUInt32BigEndian(unity.AsSpan(42,4),8);
    Zip("animations.zip", ("0000/ab/abcdef12",unity), ("Installation.txt","old readme"u8.ToArray()));
    Zip("bad-header.zip", ("0000/ab/abcdef12",new byte[]{1,2,3}));
    Reject(() => { using var a = new PublicArchive(Path.Combine(root,"bad-header.zip")); a.ReadAnimations(); }, "reject truncated UnityFS header");
    byte[] wrongSize = (byte[])unity.Clone();
    BinaryPrimitives.WriteUInt64BigEndian(wrongSize.AsSpan(30,8),999);
    Zip("bad-size.zip", ("0000/ab/abcdef12",wrongSize));
    Reject(() => { using var a = new PublicArchive(Path.Combine(root,"bad-size.zip")); a.ReadAnimations(); }, "reject mismatched UnityFS size");
    Zip("traversal.zip", ("../bad",new byte[]{1}));
    Reject(() => { using var a = new PublicArchive(Path.Combine(root,"traversal.zip")); }, "reject traversal");
    Zip("duplicate.zip", ("0000/ab/abcdef12",new byte[]{1}), ("0000/AB/ABCDEF12",new byte[]{2}));
    Reject(() => { using var a = new PublicArchive(Path.Combine(root,"duplicate.zip")); }, "reject case-insensitive duplicates");
    Zip("unknown.zip", ("0000/ab/abcdef12",new byte[]{1}), ("0000/unexpected.bin",new byte[]{1}));
    Reject(() => { using var a = new PublicArchive(Path.Combine(root,"unknown.zip")); a.ReadAnimations(); }, "reject unknown asset layout");
    using (var a = new PublicArchive(Path.Combine(root,"cards.overframes")))
        Check(a.ReadOverframes().Single().CardId == 100, "read final canvas and card id");
    using (var a = new PublicArchive(Path.Combine(root,"animations.zip")))
        Check(a.ReadAnimations().Single().Bundle == "abcdef12", "read animation bundle id");
    File.WriteAllText(Path.Combine(root,"notes.txt"),"VCVH custom notes");
    var config = new CollectionConfig { Name="Synthetic", Overframes="cards.overframes", Animations="animations.zip",
        Readme="notes.txt", InstallAnimationsByDefault=false };
    var configPath = Path.Combine(root,"config.json");
    File.WriteAllText(configPath,JsonSerializer.Serialize(config,PackageRules.Json));
    var output = Path.Combine(root,"output.vcvh.zip");
    CollectionBuilder.Build(configPath,output);
    using (var zip = ZipFile.OpenRead(output))
    {
        using var m = zip.GetEntry("manifest.json")!.Open();
        using var doc = JsonDocument.Parse(m);
        Check(!doc.RootElement.GetProperty("installAnimationsByDefault").GetBoolean(), "optional animation default retained");
        Check(zip.Entries.Count == 4, "only final assets, custom README and manifest");
        Check(zip.GetEntry("Installation.txt") is null, "exclude old installation instructions");
        using var animation = zip.GetEntry("animations/ab/abcdef12")!.Open();
        Check(SHA256.HashData(animation).SequenceEqual(SHA256.HashData(unity)), "animation bytes unchanged");
        Check(!zip.Entries.Any(e => e.FullName.Contains("subject") || e.FullName.Contains("background")), "exclude editable layers");
        Check(doc.RootElement.GetProperty("cards")[0].GetProperty("overframeBaseId").GetInt32() == 100, "preserve base art id");
        using var art = zip.GetEntry("overframes/100.png")!.Open();
        Check(SHA256.HashData(art).SequenceEqual(SHA256.HashData(png)), "PNG bytes unchanged");
        var declared = doc.RootElement.GetProperty("cards")[0].GetProperty("image").GetProperty("sha256").GetString();
        Check(declared == Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant(), "payload hash matches");
    }
    string steam = Path.Combine(root, "Steam");
    string second = Path.Combine(root, "Second Library");
    Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
    Directory.CreateDirectory(Path.Combine(second,"steamapps"));
    File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),
        "\"libraryfolders\" { \"1\" { \"path\" \"" + second.Replace("\\","\\\\") + "\" } }");
    File.WriteAllText(Path.Combine(second,"steamapps","appmanifest_1449850.acf"),
        "\"AppState\" { \"installdir\" \"Fixture Duel\" }");
    string install = Path.Combine(second,"steamapps","common","Fixture Duel");
    string player = Path.Combine(install,"LocalData","fixture-player");
    Directory.CreateDirectory(Path.Combine(install,"masterduel_Data"));
    File.WriteAllText(Path.Combine(install,"masterduel_Data","data.unity3d"),"fixture");
    Directory.CreateDirectory(Path.Combine(player,"0000","ab"));
    Directory.CreateDirectory(Path.Combine(install,"LocalData","00000000","0000"));
    var profiles = GameDiscovery.Discover(new[]{steam});
    Check(profiles.Count == 1 && profiles[0].PlayerRoot == player, "discover secondary Steam library and ignore default profile");
    Reject(() => GameDiscovery.ValidateProfile(Path.Combine(player,"0000")), "reject wrong player path");
    string existingAnimation = Path.Combine(player,"0000","ab","abcdef12");
    File.WriteAllBytes(existingAnimation,unity);
    var plan = Preflight.Inspect(output,player);
    Check(!plan.CanInstall && !plan.AnimationsSelected && plan.Items.Length == 1, "read-only plan respects optional animation default");
    var fullPlan = Preflight.Inspect(output,player,true);
    Check(fullPlan.Items.Length == 2 && fullPlan.Items.Any(i => i.Status == "identical"), "identify identical installed animation");
    Check(File.ReadAllBytes(existingAnimation).SequenceEqual(unity), "preflight does not modify game fixture");
    var tampered = Path.Combine(root,"tampered.zip");
    File.Copy(output,tampered);
    using (var modified = ZipFile.Open(tampered,ZipArchiveMode.Update))
    {
        modified.GetEntry("animations/ab/abcdef12")!.Delete();
        using var altered = modified.CreateEntry("animations/ab/abcdef12").Open();
        altered.Write(new byte[unity.Length]);
    }
    Reject(() => Preflight.Inspect(tampered,player,false),"reject tampering even in unchecked animation component");
    Reject(() => CollectionBuilder.Build(configPath,output),"no overwrite");
    Zip("overlap.zip",("0000/12/12345678",unity));
    config.Animations="overlap.zip";
    File.WriteAllText(configPath,JsonSerializer.Serialize(config,PackageRules.Json));
    Reject(() => CollectionBuilder.Build(configPath,Path.Combine(root,"blocked.zip")),"reject overlapping asset IDs");
    Check(!File.Exists(Path.Combine(root,"blocked.zip")), "no partial output");
    var choices=ComponentCatalog.Choices(new[]{new ComponentInput("cards","cards.overframes","required"),new ComponentInput("sleeves","","optional-on"),new ComponentInput("animations","animations.zip","optional-off")});
    Check(choices.Length==2 && choices.All(x=>x.Id!="sleeves"),"empty categories hidden");
    Check(ComponentCatalog.InitialSelection(choices).SequenceEqual(new[]{"cards"}) && ComponentCatalog.ShowSelection(choices),"component default choices");
    Check(!ComponentCatalog.ShowSelection(choices.Take(1)),"skip selection when all required");
    Zip("sleeves.zip",("0000/33/33333333",unity));
    var cosmeticConfig=new CollectionConfig{Name="Cosmetic fixture",Cosmetics=new(){new("sleeves","sleeves.zip","optional-on")},ReadmeText="custom credits"};
    string cosmeticOutput=Path.Combine(root,"cosmetic.vcvh.zip");
    CollectionBuilder.Build(cosmeticConfig,root,cosmeticOutput);
    using(var z=ZipFile.OpenRead(cosmeticOutput))
    {
        using var m=z.GetEntry("manifest.json")!.Open();
        using var doc=JsonDocument.Parse(m);
        var wizard=WizardDescription.Read(doc.RootElement);
        Check(wizard.Components.Length==1 && wizard.Components[0].Id=="sleeves","cosmetics-only manifest");
        Check(z.GetEntry("cosmetics/sleeves/33/33333333")!=null && z.GetEntry("README.txt")!=null,"cosmetic payload and custom README");
    }
    Check(!Preflight.Inspect(cosmeticOutput,player).CanInstall,"cosmetics remain read-only");
    Zip("normal-cards.zip",("Collection/44/44444444",unity),("Collection/55/55555555",unity),
        ("Collection/creator.txt",System.Text.Encoding.UTF8.GetBytes("Visit my page\n44444444 Example Card\n55555555 Second Card\n99999999 Not in archive")));
    using(var z=new PublicArchive(Path.Combine(root,"normal-cards.zip")))
    {
        var assets=z.ReadBundleZip();
        Check(assets.Count==2&&z.ReadBundleNames(assets).Count==2,"arbitrary wrapper and matching card names");
    }
    Zip("direct.zip",("44/44444444",unity));
    using(var z=new PublicArchive(Path.Combine(root,"direct.zip")))Check(z.ReadBundleZip().Count==1,"direct bundle root");
    Zip("two-roots.zip",("A/44/44444444",unity),("B/55/55555555",unity));
    Reject(()=>{using var z=new PublicArchive(Path.Combine(root,"two-roots.zip"));z.ReadBundleZip();},"reject ambiguous roots");
    var standard=new CollectionConfig{Name="Standard cards",Cosmetics=new(){new("standard-cards","normal-cards.zip","optional-on")},ReadmeText="My collection credits",IncludeImportedCardList=true};
    string standardOutput=Path.Combine(root,"standard.vcvh.zip");
    CollectionBuilder.Build(standard,root,standardOutput);
    using(var z=ZipFile.OpenRead(standardOutput))
    {
        using var m=z.GetEntry("manifest.json")!.Open();using var doc=JsonDocument.Parse(m);
        var wizard=WizardDescription.Read(doc.RootElement);
        Check(wizard.Components.Single().Id=="standard-cards","standard cards separate from overframes");
        using var reader=new StreamReader(z.GetEntry("README.txt")!.Open());string notes=reader.ReadToEnd();
        Check(notes.Contains("My collection credits")&&notes.Contains("44444444 Example Card")&&!notes.Contains("99999999")&&!notes.Contains("Visit my page"),"merge matched names only");
        Check(z.Entries.Count==4&&z.GetEntry("Collection/creator.txt")==null,"exclude original notes");
    }
    Check(!Preflight.Inspect(standardOutput,player).CanInstall,"standard cards remain read-only");
    standard.IncludeImportedCardList=false;
    string noList=Path.Combine(root,"no-list.vcvh.zip");CollectionBuilder.Build(standard,root,noList);
    using(var z=ZipFile.OpenRead(noList))
    using(var reader=new StreamReader(z.GetEntry("README.txt")!.Open()))
        Check(reader.ReadToEnd()=="My collection credits","creator can omit imported names");
    var defaults=new CollectionConfig{Name="Default thanks fixture",Cosmetics=new(){new("standard-cards","normal-cards.zip","optional-on")},PixivProfile="https://www.pixiv.net/en/users/123"};
    string thanksOutput=Path.Combine(root,"thanks.vcvh.zip");
    CollectionBuilder.Build(defaults,root,thanksOutput);
    using(var z=ZipFile.OpenRead(thanksOutput))
    {
        using var reader=new StreamReader(z.GetEntry("README.txt")!.Open());
        string thanks=reader.ReadToEnd();
        Check(thanks.Contains(CreatorBranding.DefaultThanks)&&thanks.Contains(defaults.PixivProfile)&&!thanks.Contains("44444444"),"default short credits and optional profile, no imported codes");
        using var manifestStream=z.GetEntry("manifest.json")!.Open();using var doc=JsonDocument.Parse(manifestStream);
        Check(WizardDescription.Read(doc.RootElement).PixivProfile==defaults.PixivProfile,"validated profile available to finish wizard");
    }
    Check(CreatorBranding.FinishText("",null)==CreatorBranding.DefaultThanks,"empty message falls back to default");
    Reject(()=>CreatorBranding.ValidatePixiv("https://www.pixiv.net.example.com/users/123"),"reject unrelated profile domain");
    Reject(()=>CreatorBranding.ValidatePixiv("file:///tmp/test"),"reject non-HTTPS profile");
    string fixture=Path.Combine(root,"transaction-fixture");
    SafeInstallationEngine.InitializeFixture(fixture);
    string aTarget=Path.Combine(fixture,"assets","11","11111111");
    string bTarget=Path.Combine(fixture,"assets","22","22222222");
    Directory.CreateDirectory(Path.GetDirectoryName(aTarget)!);
    byte[] oldA="original"u8.ToArray();
    byte[] newA="replacement"u8.ToArray();
    byte[] newB="new asset"u8.ToArray();
    File.WriteAllBytes(aTarget,oldA);
    string aSource=Path.Combine(root,"new-a");
    string bSource=Path.Combine(root,"new-b");
    File.WriteAllBytes(aSource,newA); File.WriteAllBytes(bSource,newB);
    string H(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    var operations=new PreparedAsset[]{
        new("11111111",aSource,H(oldA),H(newA)),
        new("22222222",bSource,null,H(newB))
    };
    bool failed=false;
    try { SafeInstallationEngine.ApplyFixture(fixture,operations,n=>{if(n==1) throw new IOException("Synthetic failure");}); }
    catch(InvalidOperationException) { failed=true; }
    Check(failed && File.ReadAllBytes(aTarget).SequenceEqual(oldA) && !File.Exists(bTarget),"rollback restores original after injected failure");
    var committed=SafeInstallationEngine.ApplyFixture(fixture,operations);
    Check(committed.State=="Committed" && File.ReadAllBytes(aTarget).SequenceEqual(newA) &&
        File.ReadAllBytes(bTarget).SequenceEqual(newB),"transaction verifies installed bytes");
    File.WriteAllText(aTarget,"later external edit");
    var recovered=SafeInstallationEngine.RecoverFixture(fixture,committed.Id);
    Check(recovered.State=="RecoveryRequired" && recovered.Conflicts.Length==1 &&
        File.ReadAllText(aTarget)=="later external edit" && !File.Exists(bTarget),"conditional undo preserves later edits");
    File.WriteAllBytes(aTarget,newA);
    Check(SafeInstallationEngine.RecoverFixture(fixture,committed.Id).State=="RolledBack" &&
        File.ReadAllBytes(aTarget).SequenceEqual(oldA),"recovery can be retried");
    Reject(()=>SafeInstallationEngine.ApplyFixture(fixture,new[]{operations[0] with {ExpectedOldHash=null}}),"reject stale preflight");
    Reject(()=>SafeInstallationEngine.ApplyFixture(player,operations),"refuse live-like game directory");
    var gate=RegistrationMerge.Additive(new OverframeRegistration[]{new(10,10),new(20,20)},
        new OverframeRegistration[]{new(20,20),new(30,30)});
    Check(gate.Select(x=>x.ArtId).SequenceEqual(new[]{10,20,30}),"additive logical gate merge retains unrelated rows");
    Reject(()=>RegistrationMerge.Additive(gate,new OverframeRegistration[]{new(20,99)}),"reject conflicting base art registration");
    Console.WriteLine($"{passed} checks passed.");
    return 0;
}
finally { Directory.Delete(root,true); }
