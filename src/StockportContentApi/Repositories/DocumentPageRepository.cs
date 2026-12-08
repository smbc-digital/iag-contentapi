namespace StockportContentApi.Repositories;

public interface IDocumentPageRepository
{
    Task<HttpResponse> GetDocumentPage(string documentPageSlug, string tagId);
    Task RemoveCache(string documentPageSlug);
}

public class DocumentPageRepository(ContentfulConfig config,
                                    IContentfulClientManager contentfulClientManager,
                                    IContentfulFactory<ContentfulDocumentPage, DocumentPage> contentfulFactory,
                                    ICache cache,
                                    IOptions<RedisExpiryConfiguration> redisExpiryConfiguration) : BaseRepository, IDocumentPageRepository
{
    private readonly ICache _cache = cache;
    private readonly IContentfulClient _client = contentfulClientManager.GetClient(config);
    private readonly IContentfulFactory<ContentfulDocumentPage, DocumentPage> _contentfulFactory = contentfulFactory;
    private readonly int _cacheDurationMinutes = redisExpiryConfiguration.Value.DocumentPage;

    public async Task<HttpResponse> GetDocumentPage(string documentPageSlug, string tagId)
    {
        ContentfulDocumentPage entry = await _cache.GetFromCacheOrDirectlyAsync($"documentPage-{documentPageSlug}",
            () => GetDocumentPageEntry(documentPageSlug, tagId), _cacheDurationMinutes);

        DocumentPage documentPage = entry is null
            ? null
            : _contentfulFactory.ToModel(entry);

        return documentPage is null
            ? HttpResponse.Failure(HttpStatusCode.NotFound, $"No document page found for '{documentPageSlug}'")
            : HttpResponse.Successful(documentPage);
    }

    public Task RemoveCache(string documentPageSlug) =>
        _cache.RemoveItemFromCache($"documentPage-{documentPageSlug}");

    internal async Task<ContentfulDocumentPage> GetDocumentPageEntry(string documentPageSlug, string tagId)
    {
        QueryBuilder<ContentfulDocumentPage> builder = new QueryBuilder<ContentfulDocumentPage>()
            .ContentTypeIs("documentPage")
            .FieldEquals("fields.slug", documentPageSlug)
            .Include(3);

        ContentfulCollection<ContentfulDocumentPage> entries = await _client.GetEntries(builder);
        ContentfulDocumentPage entry = entries.FirstOrDefault();

        return entry;
    }
}