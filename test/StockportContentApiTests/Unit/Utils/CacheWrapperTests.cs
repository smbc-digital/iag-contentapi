namespace StockportContentApiTests.Unit.Utils;

public class CacheTests
{
    private readonly Cache _cacheWrapper;
    private readonly Mock<IDistributedCacheWrapper> _distributedCacheWrapper = new();
    private readonly Mock<ILogger<ICache>> _logger = new();

    public CacheTests() =>
        _cacheWrapper = new(_distributedCacheWrapper.Object, _logger.Object, true);

    [Fact]
    public void ShouldCallContentfulIfCacheIsEmpty()
    {
        // Arrange
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.Empty);

        // Act
        string result = _cacheWrapper.GetFromCacheOrDirectly("test-key", TestFallbackMethod);

        // Assert
        Assert.Equal("Contentful Data", result);
    }

    [Fact]
    public void ShouldNotCallContentfulIfCacheIsFull()
    {
        // Arrange
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("\"Cache Data\"");

        // Act
        string result = _cacheWrapper.GetFromCacheOrDirectly("test-key", TestFallbackMethod);

        // Assert
        Assert.Equal("Cache Data", result);
    }

    private string TestFallbackMethod() =>
        "Contentful Data";

    [Fact]
    public async Task ShouldCallContentfulIfCacheIsEmptyAsync()
    {
        // Arrange
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.Empty);

        // Act
        string result = await _cacheWrapper.GetFromCacheOrDirectlyAsync("test-key", TestFallbackMethodAsync);

        // Assert
        Assert.Equal("Contentful Data", result);
        LogTesting.Assert(
            _logger,
            LogLevel.Information,
            "Cache miss or bypass for test-key; retrieving from Contentful");
    }

    [Fact]
    public async Task ShouldLogDataSourceWhenCacheMissRequiresFallback()
    {
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.Empty);

        await _cacheWrapper.GetFromCacheOrDirectlyWithLockingAsync(
            "homepage-tag",
            TestFallbackMethodAsync,
            10,
            "Contentful");

        LogTesting.Assert(
            _logger,
            LogLevel.Information,
            "Cache miss or bypass for homepage-tag; retrieving from Contentful");
    }

    [Fact]
    public async Task ShouldNotCallContentfulIfCacheIsFullAsync()
    {
        // Arrange
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("\"Cache Data\"");

        // Act
        string result = await _cacheWrapper.GetFromCacheOrDirectlyAsync("test-key", TestFallbackMethodAsync);

        // Assert
        Assert.Equal("Cache Data", result);
        LogTesting.Assert(_logger, LogLevel.Information, "Cache hit for test-key");
    }

    [Fact]
    public async Task ShouldRestoreCarouselContentPropertiesFromCache()
    {
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("{\"Title\":\"Title\",\"Slug\":\"slug\",\"Teaser\":\"Teaser\",\"Image\":\"image.jpg\",\"SunriseDate\":\"2024-01-02T03:04:05\",\"SunsetDate\":\"2024-02-03T04:05:06\",\"Url\":\"/page\"}");

        CarouselContent result = await _cacheWrapper.GetFromCacheOrDirectlyAsync(
            "carousel-key",
            () => Task.FromResult(new CarouselContent()),
            60);

        Assert.Equal("Title", result.Title);
        Assert.Equal("slug", result.Slug);
        Assert.Equal("Teaser", result.Teaser);
        Assert.Equal("image.jpg", result.Image);
        Assert.Equal(new DateTime(2024, 1, 2, 3, 4, 5), result.SunriseDate);
        Assert.Equal(new DateTime(2024, 2, 3, 4, 5, 6), result.SunsetDate);
        Assert.Equal("/page", result.Url);
    }

    public async Task<string> TestFallbackMethodAsync() =>
        await Task.FromResult("Contentful Data");

    [Fact]
    public async Task ShouldOnlyCallFallbackOnceForConcurrentRequestsToSameKey()
    {
        string cachedData = string.Empty;
        int fallbackCalls = 0;

        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.GetString(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => cachedData);
        _distributedCacheWrapper
            .Setup(distributedCacheWrapper => distributedCacheWrapper.SetString(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>()))
            .Callback<string, string, int>((_, value, _) => cachedData = value);

        async Task<string> Fallback()
        {
            Interlocked.Increment(ref fallbackCalls);
            await Task.Delay(50);
            return "Contentful Data";
        }

        Task<string>[] requests = Enumerable.Range(0, 10)
            .Select(_ => _cacheWrapper.GetFromCacheOrDirectlyWithLockingAsync("same-key", Fallback, 60))
            .ToArray();

        string[] results = await Task.WhenAll(requests);

        Assert.All(results, result => Assert.Equal("Contentful Data", result));
        Assert.Equal(1, fallbackCalls);
    }
}