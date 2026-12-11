using KaraokeLightingController;

namespace KaraokeLightingStudio;

public sealed record StudioShowDocument(
    string ShowPath,
    string CuePath,
    bool HasCueFile,
    PreparedLightShow Show)
{
    public static async Task<StudioShowDocument> LoadAsync(
        string showPath,
        CancellationToken cancellationToken = default)
    {
        string fullPath = Path.GetFullPath(showPath);
        string cuePath = ShowLibrary.CuePathForShow(fullPath);
        PreparedLightShow? show = await ShowLibrary.LoadAsync(fullPath, cancellationToken);
        if (show is null)
        {
            throw new InvalidDataException(
                $"The file is missing, unreadable, or does not use show schema version {ShowLibrary.CurrentShowSchemaVersion}.");
        }

        return new StudioShowDocument(fullPath, cuePath, File.Exists(cuePath), show);
    }
}
