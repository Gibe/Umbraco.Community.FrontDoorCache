namespace Umbraco.Community.FrontDoorCache.Automate.Actions;

/// <summary>
/// Output produced by the <see cref="PurgeFrontDoorMediaPathsAction"/>.
/// </summary>
public sealed class PurgeFrontDoorMediaPathsOutput
{
    /// <summary>
    /// Gets the number of folder paths that were resolved for the media item and submitted for purging.
    /// </summary>
    public int PurgedPathCount { get; init; }

    /// <summary>
    /// Gets the paths that were resolved for the media item and submitted for purging.
    /// </summary>
    public string[] Paths { get; init; } = [];
}
