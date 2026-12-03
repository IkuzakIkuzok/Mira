namespace Mira;

internal static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        ApplicationConfiguration.Initialize();
        var settings = PlotSettings.Load(Path.Combine(AppContext.BaseDirectory, PlotSettings.FileName));
        Application.Run(new MainForm(args.FirstOrDefault(), settings));
    }
}

