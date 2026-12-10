using Azure;
using Azure.Identity;
using Microsoft.Extensions.Options;
using Umbraco.Automate.Core.Actions;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Web;
using Umbraco.Community.FrontDoorCache.Automate.Connections;
using Umbraco.Community.FrontDoorCache.Automate.Internal;
using Umbraco.Community.FrontDoorCache.Automate.Settings;
using Umbraco.Extensions;

namespace Umbraco.Community.FrontDoorCache.Automate.Actions;

/// <summary>
/// Resolves every URL for a media item (across all of its cultures) and purges the containing
/// folder of each from the Azure Front Door cache.
/// </summary>
[Action("frontDoorCache.purgeMediaPaths", "Purge Front Door Media Path(s)",
    Description = "Resolves every URL for a media item and purges its containing folder from the Azure Front Door cache.",
    Group = "Azure",
    Icon = "icon-broom",
    ConnectionTypeAlias = "frontDoorCache")]
public sealed class PurgeFrontDoorMediaPathsAction : ActionBase<PurgeFrontDoorMediaPathsSettings, PurgeFrontDoorMediaPathsOutput>
{
    private readonly IOptions<FrontDoorCredentialsOptions> _credentials;
    private readonly IUmbracoContextFactory _umbracoContextFactory;
    private readonly IPublishedUrlProvider _publishedUrlProvider;

    public PurgeFrontDoorMediaPathsAction(
        ActionInfrastructure infrastructure,
        IOptions<FrontDoorCredentialsOptions> credentials,
        IUmbracoContextFactory umbracoContextFactory,
        IPublishedUrlProvider publishedUrlProvider)
        : base(infrastructure)
    {
        _credentials = credentials;
        _umbracoContextFactory = umbracoContextFactory;
        _publishedUrlProvider = publishedUrlProvider;
    }

    public override async Task<ActionResult> ExecuteAsync(ActionContext context, CancellationToken cancellationToken)
    {
        var settings = context.GetSettings<PurgeFrontDoorMediaPathsSettings>();

        if (!Guid.TryParse(settings.MediaKey, out var mediaKey))
        {
            return ActionResult.Failed(
                new ArgumentException($"'{settings.MediaKey}' is not a valid media key."),
                StepRunErrorCategory.Validation);
        }

        var paths = ResolvePaths(mediaKey);
        if (paths.Length == 0)
        {
            return ActionResult.Failed(
                new InvalidOperationException("Could not resolve any URLs for the specified media item. It may not exist, may not be published, or may not be a file."),
                StepRunErrorCategory.InvalidResponse);
        }

        var connection = context.Connection
            ?? throw new InvalidOperationException("A Front Door connection is required.");
        var connectionSettings = connection.GetSettings<FrontDoorConnectionSettings>();

        try
        {
            await FrontDoorClientFactory.PurgeAsync(connectionSettings, _credentials.Value, paths, cancellationToken);
        }
        catch (AuthenticationFailedException ex)
        {
            return ActionResult.Failed(ex, StepRunErrorCategory.Authentication);
        }
        catch (RequestFailedException ex) when (ex.Status is 401 or 403)
        {
            return ActionResult.Failed(ex, StepRunErrorCategory.Authentication);
        }
        catch (RequestFailedException ex) when (ex.Status == 429)
        {
            return ActionResult.Failed(ex, StepRunErrorCategory.RateLimiting);
        }
        catch (RequestFailedException ex)
        {
            return ActionResult.Failed(ex, StepRunErrorCategory.ServiceUnavailable);
        }
        catch (Exception ex)
        {
            return ActionResult.Failed(ex, StepRunErrorCategory.Unknown);
        }

        return Success(new PurgeFrontDoorMediaPathsOutput { PurgedPathCount = paths.Length, Paths = paths });
    }

    private string[] ResolvePaths(Guid mediaKey)
    {
        // Automate runs actions on a background workflow engine, not inside a live HTTP request,
        // so the published content cache has no ambient UmbracoContext to attach to without this.
        using var umbracoContextReference = _umbracoContextFactory.EnsureUmbracoContext();

        var media = umbracoContextReference.UmbracoContext.Media?.GetById(mediaKey);
        if (media == null || !media.HasProperty("umbracoFile"))
        {
            return [];
        }

        var paths = new List<string>();
        foreach (var cultureKey in media.Cultures.Keys)
        {
            // An empty culture key means invariant content; passing null gives us the right URL for it.
            var culture = string.IsNullOrEmpty(cultureKey) ? null : cultureKey;
            var url = media.MediaUrl(_publishedUrlProvider, culture, UrlMode.Absolute);

            // .MediaUrl returns string.Empty if it cannot be resolved by the provider.
            if (string.IsNullOrEmpty(url))
            {
                continue;
            }

            // Purge the containing folder as a wildcard rather than the exact file path: cropped/
            // processed variants of the same media item are served from query-string URLs under the
            // same folder, and would otherwise survive the purge.
            var uri = new UriBuilder(url);
            var folderPath = string.Join('/', uri.Path.Split('/').SkipLast(1));
            paths.Add(folderPath + "/*");
        }

        return paths.Distinct().ToArray();
    }
}
