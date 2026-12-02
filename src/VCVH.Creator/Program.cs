using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Themes.Fluent;
using VCVH.Core;

namespace VCVH.Creator;
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<CreatorApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public sealed class CreatorApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow=new CreatorWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
public sealed class CreatorWindow : Window
{
    private readonly TextBox name=new(){Watermark="Collection name"};
    private readonly TextBox version=new(){Text="1.0.0"};
    private readonly ComboBox variant=new(){ItemsSource=new[]{"SFW","NSFW"},SelectedIndex=0};
    private readonly ComboBox region=new(){ItemsSource=new[]{"universal","tcg","ocg"},SelectedIndex=0};
    private readonly TextBox readme=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=110,Text=CreatorBranding.DefaultThanks,Watermark="Optional custom thank-you message"};
    private readonly TextBlock status=new(){Text="Development preview — game installation locked.",TextWrapping=TextWrapping.Wrap};
    private readonly StackPanel preview=new(){Spacing=10};
    private readonly StackPanel editor=new(){Spacing=10};
    private readonly Image coverPreview=new(){Height=160,Stretch=Stretch.Uniform};
    private Bitmap? coverBitmap;
    private string? cover,icon,checkout;
    private readonly TextBlock coverLabel=new(){Text="No cover selected"},iconLabel=new(){Text="No icon selected"};
    private readonly Dictionary<string,(TextBox Path,ComboBox Mode)> rows=new();
    private readonly TextBox pixiv=new(){Watermark="https://www.pixiv.net/en/users/…"};
    private readonly CheckBox importCardList=new(){Content="Include card names and codes (optional)",IsChecked=false};
    private readonly CheckBox en=new(){Content="English",IsChecked=true},es=new(){Content="Español"},ja=new(){Content="日本語"};
    private readonly CheckBox win=new(){Content="Windows x64",IsChecked=true},linux=new(){Content="Linux / Steam Deck",IsChecked=true};
    private readonly Button check=new(){Content="Check GitHub"},update=new(){Content="⟳ Update from Git"},build=new(){Content="Generate collection package"},discover=new(){Content="Find Master Duel"};
    private bool busy,allowClose;
    private string? lastPackage;
    private readonly Button generatePreview=new(){Content="Generate preview executable (EXE / Linux)",IsEnabled=false};
    public CreatorWindow()
    {
        Title="VCVH Installer Builder v0.4.6"; Width=1140; Height=800; MinWidth=800; MinHeight=550;
        var main=new DockPanel{Margin=new Thickness(18)};
        var header=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};
        actions.Children.Add(check);actions.Children.Add(update);
        DockPanel.SetDock(actions,Dock.Right);header.Children.Add(actions);
        header.Children.Add(new TextBlock{Text="VCVH  /  INSTALLER BUILDER",FontSize=22,FontWeight=FontWeight.Bold});
        DockPanel.SetDock(header,Dock.Top);main.Children.Add(header);
        var footer=new StackPanel{Spacing=6,Margin=new Thickness(0,12,0,0)};
        footer.Children.Add(status);footer.Children.Add(build);footer.Children.Add(generatePreview);
        DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
        var grid=new Grid{ColumnDefinitions=new ColumnDefinitions("3*,2*")};
        grid.Children.Add(new ScrollViewer{Content=editor,Margin=new Thickness(0,0,16,0)});
        var right=new ScrollViewer{Content=preview};
        Grid.SetColumn(right,1);grid.Children.Add(right);main.Children.Add(grid);Content=main;
        Section("Collection information");
        editor.Children.Add(Field("Collection name",name));editor.Children.Add(Field("Version",version));
        editor.Children.Add(Field("Edition",variant));editor.Children.Add(Field("Region (not validated yet)",region));
        Section("Branding");
        editor.Children.Add(BrandRow("Choose cover",coverLabel,async ()=>
        {
            var path=await Pick("Cover image",new[]{"*.png","*.jpg","*.jpeg"});
            if(path==null)return;
            var bitmap=new Bitmap(path);coverBitmap?.Dispose();coverBitmap=bitmap;coverPreview.Source=bitmap;
            cover=path;coverLabel.Text=System.IO.Path.GetFileName(path);Refresh();
        },()=>{cover=null;coverPreview.Source=null;coverBitmap?.Dispose();coverBitmap=null;coverLabel.Text="No cover selected";Refresh();}));
        editor.Children.Add(BrandRow("Choose installer icon",iconLabel,async ()=>
        {
            var path=await Pick("Installer icon",new[]{"*.ico","*.png"});
            if(path==null)return;icon=path;iconLabel.Text=System.IO.Path.GetFileName(path);
        },()=>{icon=null;iconLabel.Text="No icon selected";}));
        Section("Collection contents — choose only what you need");
        editor.Children.Add(new TextBlock{Text="Overframes (.overframes) and standard cards (.zip) are separate. Leave any category empty to exclude it. ZIP resources are structurally checked; installation remains locked.",TextWrapping=TextWrapping.Wrap});
        foreach(var def in ComponentCatalog.All) AddComponent(def);
        var inspect=new Button{Content="Deep inspect animation bundles (read-only)"};
        var diagnostics=new StackPanel{Spacing=6};
        diagnostics.Children.Add(inspect);
        inspect.Click+=async (_,_)=>await Work(async ()=>
        {
            var input=Inputs().FirstOrDefault(x=>x.Id=="animations")??throw new InvalidOperationException("Select a Card Animations ZIP first.");
            var results=await Task.Run(()=>UnityFsInspector.InspectZip(input.Source));
            status.Text=$"Verified {results.Count} UnityFS bundles: metadata and compressed blocks decoded. No files installed.";
        });
        var objectInspect=new Button{Content="Inspect Unity objects (read-only)"};
        diagnostics.Children.Add(objectInspect);
        objectInspect.Click+=async (_,_)=>await Work(async ()=>
        {
            var input=Inputs().FirstOrDefault(x=>x.Id=="animations")??throw new InvalidOperationException("Select a Card Animations ZIP first.");
            var result=await Task.Run(()=>UnityObjectInspector.InspectZip(input.Source));
            var all=result.SelectMany(x=>x.Files).SelectMany(x=>x.Objects).ToArray();
            status.Text=$"{result.Length} bundles / {all.Length} objects: "+string.Join(", ",all.GroupBy(x=>x.ClassName).Select(x=>$"{x.Key}: {x.Count()}"))+". No files installed.";
        });
        editor.Children.Add(new Expander{Header="Advanced diagnostics",Content=diagnostics,IsExpanded=false});
        Section("Finish message / credits");
        editor.Children.Add(new TextBlock{Text="One short message is included in every collection. Original ZIP notes are excluded.",TextWrapping=TextWrapping.Wrap});
        editor.Children.Add(readme);
        editor.Children.Add(Field("Pixiv profile (saved locally)",pixiv));
        var saveProfile=new Button{Content="Save profile for future collections"};
        saveProfile.Click+=async (_,_)=>await Work(()=>
        {
            CreatorBranding.SaveProfile(pixiv.Text);
            status.Text="Pixiv profile saved locally.";return Task.CompletedTask;
        });
        editor.Children.Add(saveProfile);
        var resetThanks=new Button{Content="Restore default thank-you message"};
        resetThanks.Click+=(_,_)=>readme.Text=CreatorBranding.DefaultThanks;
        editor.Children.Add(resetThanks);editor.Children.Add(importCardList);
        try{pixiv.Text=CreatorBranding.LoadProfile();}catch(Exception ex){status.Text="Profile setting could not be read: "+ex.Message;}
        pixiv.TextChanged+=(_,_)=>Refresh();
        Section("Languages (package metadata)");editor.Children.Add(en);editor.Children.Add(es);editor.Children.Add(ja);
        Section("Target platforms (package metadata)");editor.Children.Add(win);editor.Children.Add(linux);
        editor.Children.Add(discover);
        name.TextChanged+=(_,_)=>Refresh();version.TextChanged+=(_,_)=>Refresh();variant.SelectionChanged+=(_,_)=>Refresh();
        readme.TextChanged+=(_,_)=>Refresh();
        check.Click+=async (_,_)=>await Work(async ()=>
        {
            checkout=GitUpdater.FindCheckout()??throw new InvalidOperationException("Local Git clone required.");
            var state=await GitUpdater.CheckAsync(checkout);status.Text=state.Message;
        });
        update.Click+=async (_,_)=>await Work(async ()=>
        {
            checkout=GitUpdater.FindCheckout()??throw new InvalidOperationException("Local Git clone and .NET 8 SDK required.");
            var draft=new CreatorDraft(Config(),lastPackage);
            var progress=new Progress<string>(message=>status.Text=message);
            var built=await CreatorUpdate.BuildLatestAsync(checkout,progress);
            await CreatorUpdate.RelaunchAsync(built,checkout,draft,progress);
            allowClose=true;Close();
        });
        discover.Click+=async (_,_)=>await Work(async ()=>
        {
            var profiles=await Task.Run(()=>GameDiscovery.Discover());
            status.Text=profiles.Count==0?"No validated game profile found.":string.Join("\n",profiles.Select(p=>p.PlayerRoot));
        });
        build.Click+=async (_,_)=>await Work(async ()=>
        {
            var cfg=Config();
            if(!Inputs().Any())throw new InvalidDataException("Select at least one component.");
            var destination=await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title="Save intermediate collection package",SuggestedFileName="collection.vcvh.zip",
                FileTypeChoices=new[]{new FilePickerFileType("VCVH collection"){Patterns=new[]{"*.vcvh.zip"}}}
            });
            string? path=destination?.TryGetLocalPath();if(path==null){status.Text="Cancelled.";return;}
            await Task.Run(()=>CollectionBuilder.Build(cfg,Environment.CurrentDirectory,path));
            lastPackage=path;
            status.Text="Collection package created: "+path+" — not a game installer.";
        });
        generatePreview.Click+=async (_,_)=>await Work(async ()=>
        {
            var cfg=Config();
            if(!Inputs().Any())throw new InvalidDataException("Select at least one component.");
            var folders=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{Title="Choose preview build output folder",AllowMultiple=false});
            string? path=folders.FirstOrDefault()?.TryGetLocalPath();
            if(path==null){status.Text="Cancelled.";return;}
            status.Text="Building standalone development preview. No game writes.";
            string scratch=Path.Combine(Path.GetTempPath(),"vcvh-collection-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch);
            try
            {
                string fresh=Path.Combine(scratch,"collection.vcvh.zip");
                await Task.Run(()=>CollectionBuilder.Build(cfg,Environment.CurrentDirectory,fresh));
                var outputs=await PreviewPublisher.PublishAsync(fresh,path);
                status.Text="Preview builds:\n"+string.Join("\n",outputs);
            }
            finally{Directory.Delete(scratch,true);}
        });
        Closing+=(_,e)=>{if(busy&&!allowClose){e.Cancel=true;status.Text="Operation in progress. Please let it finish.";}};
        Closed+=(_,_)=>coverBitmap?.Dispose();Refresh();
        Opened+=(_,_)=>ResumeUpdate();
        ToolTip.SetTip(update,"Fetch official source, run tests, build and restart. Your current draft is restored.");
    }
    private void ResumeUpdate()
    {
        string? path=Environment.GetEnvironmentVariable(CreatorUpdate.ResumeVariable);
        string? ready=Environment.GetEnvironmentVariable(CreatorUpdate.ReadyVariable);
        if(string.IsNullOrEmpty(path)||string.IsNullOrEmpty(ready))return;
        Environment.SetEnvironmentVariable(CreatorUpdate.ResumeVariable,null);
        Environment.SetEnvironmentVariable(CreatorUpdate.ReadyVariable,null);
        try
        {
            var draft=System.Text.Json.JsonSerializer.Deserialize<CreatorDraft>(File.ReadAllText(path),PackageRules.Json)
                ??throw new InvalidDataException("Missing update draft.");
            var cfg=draft.Configuration;
            name.Text=cfg.Name;version.Text=cfg.Version;variant.SelectedItem=cfg.Variant;region.SelectedItem=cfg.Region;readme.Text=cfg.ReadmeText??CreatorBranding.DefaultThanks;pixiv.Text=cfg.PixivProfile??pixiv.Text;importCardList.IsChecked=cfg.IncludeImportedCardList;
            foreach(var row in rows.Values)row.Path.Text="";
            void SetRow(string id,string? source,string mode)
            {
                if(source==null)return;
                rows[id].Path.Text=source;
                rows[id].Mode.SelectedIndex=mode=="required"?0:mode=="optional-off"?2:1;
            }
            SetRow("cards",cfg.Overframes,cfg.CardsMode);
            SetRow("animations",cfg.Animations,!cfg.AnimationsOptional?"required":cfg.InstallAnimationsByDefault?"optional-on":"optional-off");
            foreach(var component in cfg.Cosmetics)SetRow(component.Id,component.Source,component.Mode);
            cover=cfg.Cover;icon=cfg.Icon;
            if(cover!=null)
            {
                coverBitmap=new Bitmap(cover);coverPreview.Source=coverBitmap;coverLabel.Text=Path.GetFileName(cover);
            }
            if(icon!=null)iconLabel.Text=Path.GetFileName(icon);
            en.IsChecked=cfg.Languages.Contains("en");es.IsChecked=cfg.Languages.Contains("es");ja.IsChecked=cfg.Languages.Contains("ja");
            win.IsChecked=cfg.Platforms.Contains("win-x64");linux.IsChecked=cfg.Platforms.Contains("linux-x64");
            lastPackage=draft.LastPackage!=null&&File.Exists(draft.LastPackage)?draft.LastPackage:null;
            Refresh();
            status.Text="Update complete. Collection draft restored.";
            File.WriteAllText(ready,"ready");
        }
        catch(Exception ex){status.Text="Draft recovery failed: "+ex.Message+" — "+path;}
    }
    private void Section(string text)=>editor.Children.Add(new TextBlock{Text=text,FontSize=17,FontWeight=FontWeight.Bold,Margin=new Thickness(0,10,0,0)});
    private static StackPanel Field(string label,Control field)
    {
        var p=new StackPanel{Spacing=4};p.Children.Add(new TextBlock{Text=label});p.Children.Add(field);return p;
    }
    private Control BrandRow(string title,TextBlock label,Func<Task> select,Action clear)
    {
        var box=new StackPanel{Spacing=4};box.Children.Add(label);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
        var browse=new Button{Content=title};var remove=new Button{Content="Clear"};
        browse.Click+=async (_,_)=>await Work(select);remove.Click+=(_,_)=>clear();
        buttons.Children.Add(browse);buttons.Children.Add(remove);box.Children.Add(buttons);return box;
    }
    private async Task<string?> Pick(string title,string[] patterns)
    {
        var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{Title=title,AllowMultiple=false,
            FileTypeFilter=new[]{new FilePickerFileType(title){Patterns=patterns}}});
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    private void AddComponent(ComponentDefinition def)
    {
        var path=new TextBox{Watermark="No file selected",IsReadOnly=true};
        var mode=new ComboBox{ItemsSource=new[]{"Required","Optional — enabled","Optional — disabled"},SelectedIndex=1};
        rows.Add(def.Id,(path,mode));
        var info=new TextBlock{Text="Not included",FontSize=12,TextWrapping=TextWrapping.Wrap};
        var row=new StackPanel{Spacing=4};row.Children.Add(new TextBlock{Text=def.Label,FontWeight=FontWeight.SemiBold});row.Children.Add(path);row.Children.Add(info);
        var controls=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};
        var browse=new Button{Content="Browse…"};var clear=new Button{Content="Clear"};
        controls.Children.Add(browse);controls.Children.Add(clear);controls.Children.Add(mode);row.Children.Add(controls);
        editor.Children.Add(row);
        browse.Click+=async (_,_)=>await Work(async ()=>
        {
            string? chosen=await Pick(def.Label,new[]{"*"+def.Extension});
            if(chosen==null)return;
            var summary=await Task.Run(()=>
            {
                using var archive=new PublicArchive(chosen);
                if(def.Id=="cards")return archive.ReadOverframes().Count+" overframes";
                var assets=archive.ReadBundleZip();
                var names=def.Id=="standard-cards"?archive.ReadBundleNames(assets).Count:0;
                return assets.Count+" bundles"+(names>0?" · "+names+" card names found":"");
            });
            path.Text=chosen;info.Text=summary;status.Text=def.Label+" imported. Original file unchanged.";
        });
        clear.Click+=(_,_)=>{path.Text="";info.Text="Not included";};
        path.TextChanged+=(_,_)=>{info.Text=string.IsNullOrWhiteSpace(path.Text)?"Not included":"Selected file";Refresh();};mode.SelectionChanged+=(_,_)=>Refresh();
    }
    private ComponentInput[] Inputs()=>rows.Where(x=>!string.IsNullOrWhiteSpace(x.Value.Path.Text))
        .Select(x=>new ComponentInput(x.Key,x.Value.Path.Text!,x.Value.Mode.SelectedIndex switch{0=>"required",2=>"optional-off",_=>"optional-on"})).ToArray();
    private CollectionConfig Config()
    {
        var inputs=Inputs();var cards=inputs.FirstOrDefault(x=>x.Id=="cards");var anim=inputs.FirstOrDefault(x=>x.Id=="animations");
        return new CollectionConfig{Name=name.Text??"",Version=version.Text??"",Variant=(string)variant.SelectedItem!,Region=(string)region.SelectedItem!,
            Overframes=cards?.Source,CardsMode=cards?.Mode??"required",Animations=anim?.Source,AnimationsOptional=anim?.Mode!="required",
            InstallAnimationsByDefault=anim?.Mode!="optional-off",Cosmetics=inputs.Where(x=>x.Id is not ("cards" or "animations")).ToList(),
            Cover=cover,Icon=icon,ReadmeText=readme.Text,IncludeImportedCardList=importCardList.IsChecked==true,PixivProfile=CreatorBranding.ValidatePixiv(pixiv.Text),Languages=new[]{(en,"en"),(es,"es"),(ja,"ja")}.Where(x=>x.Item1.IsChecked==true).Select(x=>x.Item2).ToArray(),
            Platforms=new[]{(win,"win-x64"),(linux,"linux-x64")}.Where(x=>x.Item1.IsChecked==true).Select(x=>x.Item2).ToArray()};
    }
    private void Refresh()
    {
        preview.Children.Clear();
        preview.Children.Add(new TextBlock{Text="PUBLIC WIZARD / LIVE PREVIEW",FontSize=16,FontWeight=FontWeight.Bold});
        if(cover!=null)preview.Children.Add(coverPreview);
        preview.Children.Add(new TextBlock{Text=string.IsNullOrWhiteSpace(name.Text)?"Your collection":name.Text,FontSize=25,TextWrapping=TextWrapping.Wrap});
        preview.Children.Add(new TextBlock{Text=$"Version {version.Text} · {variant.SelectedItem}"});
        var choices=ComponentCatalog.Choices(Inputs());
        if(choices.Length==0)preview.Children.Add(new TextBlock{Text="No content selected",TextWrapping=TextWrapping.Wrap});
        else
        {
            preview.Children.Add(new TextBlock{Text=ComponentCatalog.ShowSelection(choices)?"Select components":"Included components",FontWeight=FontWeight.Bold});
            foreach(var choice in choices)
                preview.Children.Add(new CheckBox{Content=choice.Label+(choice.Mode=="required"?" (required)":""),IsChecked=choice.Mode!="optional-off",IsEnabled=choice.Mode!="required"});
            preview.Children.Add(new TextBlock{Text="Game location → Review → Install → Finish",TextWrapping=TextWrapping.Wrap});
        }
        preview.Children.Add(new TextBlock{Text="Finish / Thank you",FontWeight=FontWeight.Bold});
        string finish;
        try{finish=CreatorBranding.FinishText(readme.Text,pixiv.Text);}
        catch(InvalidDataException){finish=CreatorBranding.FinishText(readme.Text,null)+"\n\nInvalid Pixiv URL — fix before building.";}
        preview.Children.Add(new TextBlock{Text=finish,TextWrapping=TextWrapping.Wrap});
        preview.Children.Add(new TextBlock{Text="Preview only. Standalone preview executable generation uses the current collection settings; live installation is disabled.",TextWrapping=TextWrapping.Wrap});
        if(!busy){build.IsEnabled=choices.Length>0;generatePreview.IsEnabled=choices.Length>0;}
    }
    private async Task Work(Func<Task> action)
    {
        if(busy)return;busy=true;editor.IsEnabled=check.IsEnabled=update.IsEnabled=build.IsEnabled=generatePreview.IsEnabled=false;
        status.Text="Working…";
        try{await action();}catch(Exception ex){status.Text=ex.Message;}
        finally{busy=false;editor.IsEnabled=check.IsEnabled=update.IsEnabled=true;Refresh();}
    }
}
