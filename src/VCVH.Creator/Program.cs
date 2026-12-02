using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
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
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new CreatorWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
public sealed class CreatorWindow : Window
{
    private readonly TextBlock status = new() { Text = "Ready. Transaction engine in fixture-only mode; live installation locked.", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBox config = new() { Watermark = "Path to collection.json" };
    private readonly TextBox output = new() { Watermark = "Path to output.vcvh.zip" };
    private readonly Button check = new() { Content = "⟳ Check GitHub" };
    private readonly Button update = new() { Content = "↓ Update from Git", IsEnabled = false };
    private readonly Button build = new() { Content = "Build collection package" };
    private readonly Button discover = new() { Content = "Find Master Duel" };
    private string? checkout;
    private bool busy;
    public CreatorWindow()
    {
        Title = "VCVH Installer Builder v0.3.0";
        Width = 760; Height = 520; MinWidth = 540; MinHeight = 400;
        var root = new StackPanel { Margin = new Thickness(24), Spacing = 14 };
        var header = new DockPanel { LastChildFill = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(check); actions.Children.Add(update);
        DockPanel.SetDock(actions,Dock.Right); header.Children.Add(actions);
        header.Children.Add(new TextBlock { Text = "VCVH CREATOR", FontSize = 22, VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(header);
        root.Children.Add(new TextBlock { Text = "Development preview · Source checkout updates · Offline collection packaging", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        root.Children.Add(new TextBlock { Text = "Collection configuration" });
        root.Children.Add(config);
        root.Children.Add(new TextBlock { Text = "Intermediate package output" });
        root.Children.Add(output);
        root.Children.Add(build); root.Children.Add(discover);
        root.Children.Add(new TextBlock { Text = "Status", FontWeight = Avalonia.Media.FontWeight.Bold });
        root.Children.Add(status);
        Content = new ScrollViewer { Content = root };
        check.Click += async (_,_) => await Work(async () =>
        {
            checkout = GitUpdater.FindCheckout() ?? throw new InvalidOperationException("Run the Builder from a cloned repository. ZIP downloads cannot update through Git.");
            var result = await GitUpdater.CheckAsync(checkout);
            status.Text = result.Message + "\nLocal: " + result.LocalCommit[..12] + "  Remote: " + result.RemoteCommit[..12];
            update.IsEnabled = result.UpdateAvailable;
        });
        update.Click += async (_,_) => await Work(async () =>
        {
            if (checkout == null) return;
            status.Text = await GitUpdater.UpdateAsync(checkout);
        });
        build.Click += async (_,_) => await Work(async () =>
        {
            string input = config.Text ?? "", destination = output.Text ?? "";
            await Task.Run(() => CollectionBuilder.Build(input,destination));
            status.Text = "Intermediate package created. This is not a game installer.";
        });
        discover.Click += async (_,_) => await Work(async () =>
        {
            var profiles = await Task.Run(() => GameDiscovery.Discover());
            status.Text = profiles.Count == 0 ? "No validated profile detected." :
                string.Join("\n",profiles.Select(p => p.PlayerRoot));
        });
    }
    private async Task Work(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        check.IsEnabled = update.IsEnabled = build.IsEnabled = discover.IsEnabled = false;
        status.Text = "Working…";
        try { await action(); }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { busy = false; check.IsEnabled = build.IsEnabled = discover.IsEnabled = true; }
    }
}
