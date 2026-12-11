using Umbraco.Automate.Core.Settings;

namespace Umbraco.Community.FrontDoorCache.Automate.Actions;

/// <summary>
/// Settings for the <see cref="PurgeFrontDoorMediaPathsAction"/>.
/// </summary>
public sealed class PurgeFrontDoorMediaPathsSettings
{
    /// <summary>
    /// Gets or sets the key of the media item whose URL(s) should be purged.
    /// </summary>
    [Field(
        Label = "Media Key",
        Description = "The key of the media item to purge, e.g. ${trigger.media.key}. Every URL for the item (across all cultures) is resolved and its containing folder is purged.",
        SupportsBindings = true,
        SortOrder = 10)]
    public string MediaKey { get; set; } = string.Empty;
}
