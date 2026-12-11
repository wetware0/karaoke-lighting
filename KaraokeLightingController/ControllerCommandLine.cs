namespace KaraokeLightingController;

internal static class ControllerCommandLine
{
    public static bool IsShutdown(IReadOnlyList<string> args)
    {
        return args.Count > 0 &&
            args[0].Equals("shutdown", StringComparison.OrdinalIgnoreCase);
    }
}
