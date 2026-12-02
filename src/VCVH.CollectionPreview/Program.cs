using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using VCVH.Core;

namespace VCVH.CollectionPreview;
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<PreviewApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public sealed class PreviewApp : Application
{
    public override void Initialize()=>Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("VCVH.Collection.zip")
                    ?? throw new InvalidDataException("No embedded collection. Generate this preview from the Creator.");
                using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
                var manifest=zip.GetEntry("manifest.json")??throw new InvalidDataException("Missing manifest.");
                PackageRules.Require(manifest.Length<=4*1024*1024,"Manifest too large.");
                using var input=manifest.Open();using var doc=JsonDocument.Parse(input);
                var root=doc.RootElement;
                PackageRules.Require(root.GetProperty("formatVersion").GetInt32()==2,"Unsupported collection.");
                var descriptor=WizardDescription.Read(root);
                Bitmap? cover=null;string? readme=null;
                if(descriptor.CoverPath!=null)
                {
                    var entry=zip.GetEntry(descriptor.CoverPath)??throw new InvalidDataException("Missing cover.");
                    PackageRules.Require(entry.Length<=16*1024*1024,"Cover too large.");
                    using var img=entry.Open();using var ms=new MemoryStream();img.CopyTo(ms);ms.Position=0;cover=new Bitmap(ms);
                }
                if(descriptor.ReadmePath!=null)
                {
                    var entry=zip.GetEntry(descriptor.ReadmePath)??throw new InvalidDataException("Missing README.");
                    PackageRules.Require(entry.Length<=1024*1024,"README too large.");
                    using var reader=new StreamReader(entry.Open());readme=reader.ReadToEnd();
                }
                desktop.MainWindow=new WizardWindow(descriptor,cover,readme);
            }
            catch(Exception ex)
            {
                desktop.MainWindow=new Window{Title="VCVH Preview — error",Width=540,Height=240,
                    Content=new TextBlock{Text=ex.Message,Margin=new Thickness(20),TextWrapping=TextWrapping.Wrap}};
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
public sealed class WizardWindow : Window
{
    private readonly WizardDescription data;
    private readonly Bitmap? cover;
    private readonly string? notes;
    private readonly HashSet<string> selected;
    private readonly StackPanel panel=new(){Spacing=12};
    private readonly Button back=new(){Content="Back"},next=new(){Content="Next"};
    private readonly string[] steps;
    private int index;
    public WizardWindow(WizardDescription data,Bitmap? cover,string? notes)
    {
        this.data=data;this.cover=cover;this.notes=notes;
        selected=new(ComponentCatalog.InitialSelection(data.Components));
        steps=ComponentCatalog.ShowSelection(data.Components)?new[]{"Welcome","Select components","Review","Finish"}:new[]{"Welcome","Review","Finish"};
        Title=data.Name+" — VCVH Installer PREVIEW";Width=680;Height=600;MinWidth=480;MinHeight=420;
        var root=new DockPanel{Margin=new Thickness(22)};
        var warning=new TextBlock{Text="DEVELOPMENT PREVIEW — DOES NOT INSTALL OR MODIFY MASTER DUEL",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.Bold};
        DockPanel.SetDock(warning,Dock.Top);root.Children.Add(warning);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=10};
        footer.Children.Add(back);footer.Children.Add(next);DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);
        root.Children.Add(new ScrollViewer{Content=panel});Content=root;
        back.Click+=(_,_)=>{if(index>0){index--;Render();}};
        next.Click+=(_,_)=>{if(index==steps.Length-1){Close();return;}if(steps[index]=="Select components"&&selected.Count==0)return;index++;Render();};
        Closed+=(_,_)=>cover?.Dispose();Render();
    }
    private void Add(string text,double size=15)=>panel.Children.Add(new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap});
    private void Render()
    {
        panel.Children.Clear();Add(steps[index],24);
        switch(steps[index])
        {
            case "Welcome":
                if(cover!=null)panel.Children.Add(new Image{Source=cover,Height=220,Stretch=Stretch.Uniform});
                Add(data.Name,28);Add($"Version {data.Version} · {data.Variant}");Add("VCVH Mods");break;
            case "Select components":
                Add("Choose what you would like to install in the future release.");
                foreach(var item in data.Components)
                {
                    var checkbox=new CheckBox{Content=item.Label+(item.Mode=="required"?" (required)":""),IsChecked=selected.Contains(item.Id),IsEnabled=item.Mode!="required"};
                    checkbox.IsCheckedChanged+=(_,_)=>{if(checkbox.IsChecked==true)selected.Add(item.Id);else selected.Remove(item.Id);next.IsEnabled=selected.Count>0;};
                    panel.Children.Add(checkbox);
                }
                break;
            case "Review":
                foreach(var item in data.Components.Where(x=>selected.Contains(x.Id)))Add(item.Label);
                Add("Game location, conflict analysis and installation are disabled in this preview.");break;
            case "Finish":
                Add("Preview complete. No files were installed.");
                Add(notes??CreatorBranding.DefaultThanks);
                if(data.PixivProfile is string profile)
                {
                    var visit=new Button{Content="Visit VCVH on Pixiv"};
                    visit.Click+=(_,_) =>
                    {
                        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(profile){UseShellExecute=true});}
                        catch(Exception){Add("Could not open browser. You can copy the profile URL from the message.");}
                    };
                    panel.Children.Add(visit);
                }
                break;
        }
        back.IsEnabled=index>0;next.IsEnabled=steps[index]!="Select components"||selected.Count>0;
        next.Content=index==steps.Length-1?"Finish":"Next";
    }
}
