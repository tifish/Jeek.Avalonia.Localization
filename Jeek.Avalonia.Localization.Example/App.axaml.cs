using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Jeek.Avalonia.Localization.Example;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Configure any built-in localizer: TabLocalizer (TSV), CsvLocalizer, JsonLocalizer, ResXLocalizer, or CompositeLocalizer.
        Localizer.SetLocalizer(new TabLocalizer { FallbackLanguage = "en" });
        Localizer.Language = "en";

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();

        base.OnFrameworkInitializationCompleted();
    }
}
