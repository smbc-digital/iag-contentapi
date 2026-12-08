namespace StockportContentApi.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
public class CacheController(ICache cache,
                            ILogger<CacheController> logger,
                            Func<string, string, IArticleRepository> articleRepository,
                            Func<string, IAtoZRepository> aToZRepository,
                            Func<string, IContactUsAreaRepository> contactUsAreaRepository,
                            Func<string, IDirectoryRepository> directoryRepository,
                            Func<string, IDocumentPageRepository> documentPageRepository,
                            Func<string, string, IEventRepository> eventRepository,
                            Func<string, string, IEventCategoryRepository> eventCategoryRepository,
                            Func<string, IHomepageRepository> homepageRepository,
                            Func<string, INewsRepository> newsRepository) : Controller
{
    private readonly ICache _cache = cache;
    private readonly ILogger<CacheController> _logger = logger;
    private readonly Func<string, string, IArticleRepository> _articleRepository = articleRepository;
    private readonly Func<string, IAtoZRepository> _aToZRepository = aToZRepository;
    private readonly Func<string, IContactUsAreaRepository> _contactUsAreaRepository = contactUsAreaRepository;
    private readonly Func<string, IDirectoryRepository> _directoryRepository = directoryRepository;
    private readonly Func<string, IDocumentPageRepository> _documentPageRepository = documentPageRepository;
    private readonly Func<string, string, IEventRepository> _eventRepository = eventRepository;
    private readonly Func<string, string, IEventCategoryRepository> _eventCategoryRepository = eventCategoryRepository;
    private readonly Func<string, IHomepageRepository> _homepageRepository = homepageRepository;
    private readonly Func<string, INewsRepository> _newsRepository = newsRepository;

    private IArticleRepository CreateArticleRepository(string businessId) =>
        _articleRepository(businessId, businessId);

    private IEventRepository CreateEventRepository(string businessId) =>
        _eventRepository(businessId, businessId);

    private IEventCategoryRepository CreateEventCategoryRepository(string businessId) =>
        _eventCategoryRepository(businessId, businessId);

    [ApiExplorerSettings(IgnoreApi = true)]
    [HttpGet]
    [HttpDelete]
    [Route("{businessId}/clearcache/{cacheKey}")]
    [Route("v1/{businessId}/clearcache/{cacheKey}")]
    public async Task<IActionResult> ClearCache(string cacheKey)
    {
        try
        {
            await _cache.RemoveItemFromCache(cacheKey);
        }
        catch (CacheException)
        {
            _logger.LogError("Error deleting key from cache");
            return StatusCode(500);
        }

        return Ok();
    }

    [HttpDelete]
    [Route("{businessId}/articles/{articleSlug}/cache")]
    [Route("v1/{businessId}/articles/{articleSlug}/cache")]
    public async Task<IActionResult> ClearArticleCache(string articleSlug, string businessId)
    {
        await CreateArticleRepository(businessId).RemoveArticleCache(articleSlug);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/atoz/cache")]
    [Route("v1/{businessId}/atoz/cache")]
    public async Task<IActionResult> ClearAllAtoZCache(string businessId)
    {
        await _aToZRepository(businessId).RemoveAllCache();
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/atoz/cache/{contentType}/{letter?}")]
    [Route("v1/{businessId}/atoz/cache/{contentType}/{letter?}")]
    public async Task<IActionResult> ClearAtoZCache(string contentType, string businessId, string letter = null)
    {
        await _aToZRepository(businessId).RemoveCache(contentType, letter);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/contactusarea/cache")]
    [Route("v1/{businessId}/contactusarea/cache")]
    public async Task<IActionResult> ClearContactUsAreaCache(string businessId)
    {
        await _contactUsAreaRepository(businessId).RemoveCache();
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/directories/cache")]
    [Route("v1/{businessId}/directories/cache")]
    public async Task<IActionResult> ClearAllDirectoryEntriesCache(string businessId)
    {
        await _directoryRepository(businessId).RemoveAllDirectoryEntriesCache();
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/directory/{slug}/cache")]
    [Route("v1/{businessId}/directory/{slug}/cache")]
    public async Task<IActionResult> ClearDirectoryCache(string slug, string businessId)
    {
        await _directoryRepository(businessId).RemoveDirectoryCache(slug);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/document-page/{documentPageSlug}/cache")]
    [Route("v1/{businessId}/document-page/{documentPageSlug}/cache")]
    public async Task<IActionResult> ClearDocumentPageCache(string documentPageSlug, string businessId)
    {
        await _documentPageRepository(businessId).RemoveCache(documentPageSlug);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/events/cache")]
    [Route("v1/{businessId}/events/cache")]
    public async Task<IActionResult> ClearEventsCache(string businessId)
    {
        IEventRepository repository = CreateEventRepository(businessId);
        IEventCategoryRepository categoryRepository = CreateEventCategoryRepository(businessId);
        await Task.WhenAll(
            repository.RemoveEventHomepageCache(),
            repository.RemoveAllEventsCache(),
            repository.RemoveContentfulEventCategoriesCache(),
            categoryRepository.RemoveCache());

        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/homepage/cache")]
    [Route("v1/{businessId}/homepage/cache")]
    public async Task<IActionResult> ClearHomepageCache(string businessId)
    {
        await _homepageRepository(businessId).RemoveCache(businessId);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/news/cache")]
    [Route("v1/{businessId}/news/cache")]
    public async Task<IActionResult> ClearNewsCache(string businessId)
    {
        await _newsRepository(businessId).RemoveCache();
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/news/cache/latest-tag/{tag}")]
    [Route("v1/{businessId}/news/cache/latest-tag/{tag}")]
    public async Task<IActionResult> ClearLatestNewsTagCache(string tag, string businessId)
    {
        await _newsRepository(businessId).RemoveLatestNewsTagCache(tag);
        return NoContent();
    }

    [HttpDelete]
    [Route("{businessId}/news/cache/latest-category/{category}")]
    [Route("v1/{businessId}/news/cache/latest-category/{category}")]
    public async Task<IActionResult> ClearLatestNewsCategoryCache(string category, string businessId)
    {
        await _newsRepository(businessId).RemoveLatestNewsCategoryCache(category);
        return NoContent();
    }
}