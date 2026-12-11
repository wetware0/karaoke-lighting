namespace KaraokeLightingStudio;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? initialShowPath = args.FirstOrDefault();
        Application.Run(new StudioForm(initialShowPath));
    }
}
