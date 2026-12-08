namespace StockportContentApiTests.Unit.Controllers;

public class CacheControllerTests
{
    [Fact]
    public async Task ClearCache_WaitsForCacheRemoval()
    {
        Mock<ICache> cache = new();
        TaskCompletionSource removal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        cache
            .Setup(wrapper => wrapper.RemoveItemFromCache("test-key"))
            .Returns(removal.Task);

        CacheController controller = CreateController(cache.Object);

        Task<IActionResult> clearTask = controller.ClearCache("test-key");

        Assert.False(clearTask.IsCompleted);
        removal.SetResult();

        Assert.IsType<OkResult>(await clearTask);
        cache.Verify(wrapper => wrapper.RemoveItemFromCache("test-key"), Times.Once);
    }

    [Fact]
    public async Task ClearEventsCache_RemovesEventAndCategoryCaches()
    {
        Mock<IEventRepository> eventRepository = new();
        Mock<IEventCategoryRepository> categoryRepository = new();
        Mock<Func<string, string, IEventRepository>> eventRepositoryFactory = new();
        Mock<Func<string, string, IEventCategoryRepository>> categoryRepositoryFactory = new();

        eventRepositoryFactory
            .Setup(factory => factory("business", "business"))
            .Returns(eventRepository.Object);
        categoryRepositoryFactory
            .Setup(factory => factory("business", "business"))
            .Returns(categoryRepository.Object);
        eventRepository.Setup(repository => repository.RemoveEventHomepageCache()).Returns(Task.CompletedTask);
        eventRepository.Setup(repository => repository.RemoveAllEventsCache()).Returns(Task.CompletedTask);
        eventRepository.Setup(repository => repository.RemoveContentfulEventCategoriesCache()).Returns(Task.CompletedTask);
        categoryRepository.Setup(repository => repository.RemoveCache()).Returns(Task.CompletedTask);

        CacheController controller = CreateController(
            eventRepository: eventRepositoryFactory.Object,
            eventCategoryRepository: categoryRepositoryFactory.Object);

        IActionResult result = await controller.ClearEventsCache("business");

        Assert.IsType<NoContentResult>(result);
        eventRepository.Verify(repository => repository.RemoveEventHomepageCache(), Times.Once);
        eventRepository.Verify(repository => repository.RemoveAllEventsCache(), Times.Once);
        eventRepository.Verify(repository => repository.RemoveContentfulEventCategoriesCache(), Times.Once);
        categoryRepository.Verify(repository => repository.RemoveCache(), Times.Once);
    }

    private static CacheController CreateController(
        ICache cache = null,
        Func<string, string, IEventRepository> eventRepository = null,
        Func<string, string, IEventCategoryRepository> eventCategoryRepository = null) =>
        new(cache ?? Mock.Of<ICache>(),
            Mock.Of<ILogger<CacheController>>(),
            null,
            null,
            null,
            null,
            null,
            eventRepository,
            eventCategoryRepository,
            null,
            null);
}
