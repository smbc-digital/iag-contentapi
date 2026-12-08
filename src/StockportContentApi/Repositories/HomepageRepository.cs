namespace StockportContentApi.Repositories;

public interface IHomepageRepository
{
    Task<HttpResponse> Get(string tagId);
    Task RemoveCache(string tagId);
}

public class HomepageRepository(ContentfulConfig config,
                                IContentfulClientManager clientManager,
                                IHomepageContentfulFactory homepageFactory,
                                ICache cache,
                                IOptions<RedisExpiryConfiguration> redisExpiryConfiguration) : IHomepageRepository
{
    private readonly IContentfulClient _client = clientManager.GetClient(config);
    private readonly IHomepageContentfulFactory _homepageFactory = homepageFactory;
    private readonly ICache _cache = cache;
    private readonly int _cacheDurationMinutes = redisExpiryConfiguration.Value.Homepage;

    public async Task<HttpResponse> Get(string tagId)
    {
        Homepage homepage = await _cache.GetFromCacheOrDirectlyWithLockingAsync(
            $"{config.BusinessId}-homepage-mapped-{tagId}",
            () => GetHomepageFromSource(tagId),
            _cacheDurationMinutes,
            "Contentful");

        return homepage is null
            ? HttpResponse.Failure(HttpStatusCode.NotFound, "No homepage found")
            : HttpResponse.Successful(_homepageFactory.FilterForCurrentDate(homepage));
    }

    public Task RemoveCache(string tagId) =>
        _cache.RemoveItemFromCache($"{config.BusinessId}-homepage-mapped-{tagId}");

    private async Task<Homepage> GetHomepageFromSource(string tagId)
    {
        QueryBuilder<ContentfulHomepage> builder = new QueryBuilder<ContentfulHomepage>()
            .ContentTypeIs("homepage")
            .FieldExists("metadata.tags")
            .FieldEquals("metadata.tags.sys.id[in]", tagId)
            .Include(2);
        
        ContentfulCollection<ContentfulHomepage> entries = await _client.GetEntries(builder);
        ContentfulHomepage entry = entries.FirstOrDefault();

        return entry is null
            ? null
            : _homepageFactory.ToCacheModel(entry);
    }
}