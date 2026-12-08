namespace StockportContentApi.Repositories;

public interface IEventRepository
{
    public Task<HttpResponse> GetEventHomepage(string tagId, int quantity = 3);
    public Task<ContentfulCollection<ContentfulEventCategory>> GetContentfulEventCategories(string tagId);
    public Task<HttpResponse> GetEvent(string slug, DateTime? date, string tagId);
    public Task<HttpResponse> Get(DateTime? dateFrom,
                                DateTime? dateTo,
                                string category,
                                int limit,
                                bool? displayFeatured,
                                string tag,
                                string price,
                                double latitude,
                                double longitude,
                                bool? free,
                                string tagId);
    public Task<List<Event>> GetEventsByCategory(string category, bool onlyNextOccurrence, string tagId);
    public Task<List<Event>> GetEventsByTag(string tag, bool onlyNextOccurrence, string tagId);
    public Task<List<Event>> GetLinkedEvents<T>(string slug, string tagId);
    public Task<ContentfulEvent> GetContentfulEvent(string slug, string tagId);
    public Task<HttpResponse> GetUpcomingEvents(string tagId, int quantity = 3);
    public Task RemoveContentfulEventCategoriesCache();
    public Task RemoveAllEventsCache();
    Task RemoveEventHomepageCache();
}

public class EventRepository : BaseRepository, IEventRepository
{
    private readonly ICache _cache;
    private readonly IContentfulClient _client;
    private readonly IContentfulFactory<ContentfulEventHomepage, EventHomepage> _contentfulEventHomepageFactory;
    private readonly IContentfulFactory<ContentfulEvent, Event> _contentfulFactory;
    private readonly DateComparer _dateComparer;
    private readonly int _eventsTimeout;
    private readonly IConfiguration _configuration;
    private readonly CacheKeyConfig _cacheKeyConfig;
    private readonly ITimeProvider _timeProvider;
    private readonly string _allEventsCacheKey;
    private readonly string _eventCategoriesCacheKey;
    private readonly string _eventHomepageCacheKey;
    

    public EventRepository(ContentfulConfig contentfulConfig,
                        CacheKeyConfig cacheKeyConfig,
                        IContentfulClientManager contentfulClientManager,
                        ITimeProvider timeProvider,
                        IContentfulFactory<ContentfulEvent, Event> contentfulFactory,
                        IContentfulFactory<ContentfulEventHomepage, EventHomepage> contentfulEventHomepageFactory,
                        ICache cache,
                        IConfiguration configuration)
    {
        _contentfulFactory = contentfulFactory;
        _contentfulEventHomepageFactory = contentfulEventHomepageFactory;
        _dateComparer = new(timeProvider);
        _client = contentfulClientManager.GetClient(contentfulConfig);
        _cacheKeyConfig = cacheKeyConfig;
        _cache = cache;
        _configuration = configuration;
        int.TryParse(_configuration["redisExpiryTimes:Events"], out _eventsTimeout);
        _timeProvider = timeProvider;
        _allEventsCacheKey = $"{_cacheKeyConfig.EventsCacheKey}-all-mapped-v1";
        _eventCategoriesCacheKey = $"{_cacheKeyConfig.EventsCacheKey}-categories";
        _eventHomepageCacheKey = $"{_cacheKeyConfig.EventsCacheKey}-homepage";
    }

    public async Task<HttpResponse> GetEventHomepage(string tagId, int quantity = 3)
    {
        ContentfulEventHomepage entry = await _cache.GetFromCacheOrDirectlyWithLockingAsync(
            $"{_eventHomepageCacheKey}",
            () => GetContentfulEventHomepageDirect(tagId),
            _eventsTimeout);

        return entry is null
            ? HttpResponse.Failure(HttpStatusCode.NotFound, "No event homepage found")
            : HttpResponse.Successful(await AddHomepageRowEvents(_contentfulEventHomepageFactory.ToModel(entry), tagId, quantity));
    }

    public Task RemoveEventHomepageCache() =>
        _cache.RemoveItemFromCache($"{_eventHomepageCacheKey}");

    private async Task<ContentfulEventHomepage> GetContentfulEventHomepageDirect(string tagId)
    {
        QueryBuilder<ContentfulEventHomepage> builder = new QueryBuilder<ContentfulEventHomepage>()
            .ContentTypeIs("eventHomepage")
            .FieldExists("metadata.tags")
            .FieldEquals("metadata.tags.sys.id[in]", tagId)
            .Include(1);

        ContentfulCollection<ContentfulEventHomepage> entries = await _client.GetEntries(builder);
        return entries.ToList().First();
    }

    private async Task<EventHomepage> AddHomepageRowEvents(EventHomepage homepage, string tagId, int quantity = 3)
    {
        IList<Event> events = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        List<Event> liveEvents = GetAllEventsAndTheirRecurrences(events)
                                    .Where(singleEvent => _dateComparer.EventIsInTheFuture(singleEvent.EventDate, singleEvent.StartTime, singleEvent.EndTime))
                                    .OrderBy(singleEvent => singleEvent.EventDate)
                                    .ThenBy(singleEvent => TimeSpan.Parse(singleEvent.StartTime))
                                    .ThenBy(singleEvent => singleEvent.Title)
                                    .ToList();

        liveEvents = GetNextOccurenceOfEvents(liveEvents);

        foreach (EventHomepageRow row in homepage.Rows)
        {
            row.Events = row.IsLatest
                ? liveEvents.Take(quantity)
                : liveEvents.Where(singleEvent => singleEvent.EventCategories?.Any(category => (bool)(category?.Slug?.ToLower().Equals(row.Tag?.ToLower()))) is true ||
                    singleEvent.Tags?.Any(tag => tag?.ToLower() == row.Tag?.ToLower()) is true).Take(quantity);

            row.MatchedByTag = row.Events.Any(matchingEvent =>
                    matchingEvent.Tags?.Any(tag => tag?.ToLower() == row.Tag.ToLower()) is true &&
                    matchingEvent.EventCategories?.Any(category => category?.Slug?.ToLower() == row.Tag?.ToLower()) is not true);
        }

        return homepage;
    }

    public Task RemoveAllEventsCache() =>
        _cache.RemoveItemFromCache(_allEventsCacheKey);


    public async Task<ContentfulCollection<ContentfulEventCategory>> GetContentfulEventCategories(string tagId) =>
        await _cache.GetFromCacheOrDirectlyWithLockingAsync(_eventCategoriesCacheKey, () => GetContentfulEventCategoriesDirect(tagId), _eventsTimeout);


    public Task RemoveContentfulEventCategoriesCache() =>
        _cache.RemoveItemFromCache(_eventCategoriesCacheKey);

    /// <summary>
    /// Get event categories from contentful event categories type
    /// </summary>
    /// <returns></returns>
    private async Task<ContentfulCollection<ContentfulEventCategory>> GetContentfulEventCategoriesDirect(string tagId)
    {
        QueryBuilder<ContentfulEventCategory> eventCategoryBuilder = new QueryBuilder<ContentfulEventCategory>()
            .ContentTypeIs("eventCategory")
            .FieldExists("metadata.tags")
            .FieldEquals("metadata.tags.sys.id[in]", tagId)
            .Include(1);
        
        ContentfulCollection<ContentfulEventCategory> result = await _client.GetEntries(eventCategoryBuilder);

        return !result.Any()
            ? null
            : result;
    }

    public async Task<HttpResponse> GetEvent(string slug, DateTime? date, string tagId)
    {
        // does this need to retrieve all events and their occurrences??
        IList<Event> cachedEntries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);
        IEnumerable<Event> allEvents = GetAllEventsAndTheirRecurrences(cachedEntries);
        Event selectedEvent = allEvents.FirstOrDefault(singleEvent => singleEvent.Slug.Equals(slug));

        selectedEvent = GetEventFromItsOccurrences(date, selectedEvent);

        if (selectedEvent is null)
            return HttpResponse.Failure(HttpStatusCode.NotFound, $"No event found for '{slug}'");

        if (selectedEvent is not null)
            selectedEvent.RelatedEvents = GetRelatedEvents(cachedEntries,
                                                selectedEvent.Slug,
                                                selectedEvent.EventCategories.Select(cat => cat.Name).ToList(),
                                                selectedEvent.EventCategories.Select(cat => cat.Slug).ToList(),
                                                selectedEvent.Tags);

        return selectedEvent is null
            ? HttpResponse.Failure(HttpStatusCode.NotFound, $"No event found for '{slug}'")
            : HttpResponse.Successful(selectedEvent);
    }

    private static Event GetEventFromItsOccurrences(DateTime? date, Event eventItem)
    {
        if (eventItem is null || !date.HasValue || eventItem.EventDate.Equals(date))
            return eventItem;

        return new EventRecurrenceFactory()
                    .GetRecurringEventsOfEvent(eventItem)
                    .SingleOrDefault(evnt => evnt.EventDate.Equals(date));
    }

    public async Task<HttpResponse> Get(DateTime? dateFrom, DateTime? dateTo, string category, int limit,
        bool? displayFeatured, string tag, string price, double latitude, double longitude, bool? free, string tagId)
    {
        IList<Event> entries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        if (entries is null || !entries.Any())
            return HttpResponse.Failure(HttpStatusCode.NotFound, "No events found");

        DateTime? searchdateFrom = dateFrom;
        DateTime? searchdateTo = dateTo;
        DateTime now = _timeProvider.Now().Date;

        if (!dateFrom.HasValue && !dateTo.HasValue)
        {
            searchdateFrom = now;
            searchdateTo = DateTime.MaxValue;
        }
        else if (dateFrom.HasValue && !dateTo.HasValue)
            searchdateTo = DateTime.MaxValue;
        else if (!dateFrom.HasValue && dateTo.HasValue && dateTo.Value.Date < now)
            searchdateFrom = DateTime.MinValue;
        else if (!dateFrom.HasValue && dateTo.HasValue && dateTo.Value.Date >= now)
            searchdateFrom = now;

        GeoCoordinate searchCoord = new(latitude, longitude);

        List<Event> events = GetAllEventsAndTheirRecurrences(entries)
                                .Where(singleEvent => _dateComparer.EventIsInTheFuture(singleEvent.EventDate, singleEvent.StartTime, singleEvent.EndTime))
                                .Where(evnt => CheckDates(searchdateFrom, searchdateTo, evnt))
                                .Where(evnt => string.IsNullOrWhiteSpace(category)
                                    || evnt.EventCategories.Any(cat => cat.Slug.ToLower().Equals(category.ToLower()))
                                    || evnt.EventCategories.Any(cat => cat.Name.ToLower().Equals(category.ToLower())))
                                .Where(evnt => string.IsNullOrWhiteSpace(tag) || evnt.Tags.Contains(tag.ToLower()))
                                .Where(evnt => string.IsNullOrWhiteSpace(price) || price.ToLower().Equals("paid,free")
                                    || price.ToLower().Equals("free,paid")
                                    || price.ToLower().Equals("free") && (evnt.Free ?? false)
                                    || price.ToLower().Equals("paid") && (evnt.Paid ?? false))
                                .Where(evnt => latitude.Equals(0) && longitude.Equals(0) || searchCoord.GetDistanceTo(evnt.Coord) < 3200)
                                .OrderBy(evnt => evnt.EventDate)
                                .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
                                .ThenBy(evnt => evnt.Title)
                                .ToList();

        List<Event> featuredEvents = events
            .Where(evnt => evnt.Featured)
            .GroupBy(evnt => evnt.Slug)
            .Select(evnt => evnt.First())
            .OrderBy(evnt => evnt.EventDate)
            .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
            .ThenBy(evnt => evnt.Title)
            .ToList();

        if (free is true)
        {
            List<Event> eventsToRemove = events.Where(entry => entry.Free is false).ToList();
            foreach (Event entry in eventsToRemove)
            {
                events.Remove(entry);
            }
        }

        if (displayFeatured is not null && displayFeatured is true)
            events = events.OrderBy(e => e.Featured ? 0 : 1).ToList();

        if (limit > 0)
        {
            events = events.Take(limit).ToList();
            featuredEvents = featuredEvents.Take(limit).ToList();
        }

        var eventCategoriesCollection = await GetContentfulEventCategories(tagId);
        IEnumerable<string> eventCategories = Enumerable.Empty<string>();

        if (eventCategoriesCollection is not null)
            eventCategories = eventCategoriesCollection.Select(eventCategory => eventCategory.Name);

        EventCalender eventCalender = new();

        eventCalender.SetEvents(events, eventCategories.ToList(), featuredEvents);

        return HttpResponse.Successful(eventCalender);
    }

    public virtual async Task<List<Event>> GetEventsByCategory(string category, bool onlyNextOccurrence, string tagId)
    {
        IList<Event> entries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        List<Event> events = GetAllEventsAndTheirRecurrences(entries)
                                .Where(evnt => string.IsNullOrWhiteSpace(category)
                                    || evnt.EventCategories.Select(cat => cat.Slug.ToLower()).Contains(category.ToLower())
                                    || evnt.EventCategories.Select(cat => cat.Name.ToLower()).Contains(category.ToLower()))
                                .Where(singleEvent => _dateComparer.EventIsInTheFuture(singleEvent.EventDate, singleEvent.StartTime, singleEvent.EndTime))
                                .Where(evnt => _dateComparer.EventDateIsBetweenTodayAndLater(evnt.EventDate))
                                .OrderBy(evnt => evnt.EventDate)
                                .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
                                .ThenBy(evnt => evnt.Title)
                                .ToList();

        return onlyNextOccurrence
            ? GetNextOccurenceOfEvents(events)
            : events;
    }

    public virtual async Task<List<Event>> GetEventsByTag(string tag, bool onlyNextOccurrence, string tagId)
    {
        IList<Event> entries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        List<Event> events = GetAllEventsAndTheirRecurrences(entries)
                                .Where(evnt => string.IsNullOrWhiteSpace(tag)
                                    || evnt.Tags.Contains(tag.ToLower()))
                                .Where(evnt => _dateComparer.EventDateIsBetweenTodayAndLater(evnt.EventDate))
                                .Where(singleEvent => _dateComparer.EventIsInTheFuture(singleEvent.EventDate, singleEvent.StartTime, singleEvent.EndTime))
                                .OrderBy(evnt => evnt.EventDate)
                                .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
                                .ThenBy(evnt => evnt.Title)
                                .ToList();

        return onlyNextOccurrence
            ? GetNextOccurenceOfEvents(events)
            : events;
    }

    private static List<Event> GetNextOccurenceOfEvents(List<Event> events)
    {
        List<Event> result = new();

        foreach (Event item in events)
        {
            if (!result.Any(i => i.Slug.Equals(item.Slug)))
                result.Add(item);
        }

        return result;
    }

    public async Task<IList<ContentfulEvent>> GetAllEvents(string tagId)
    {
        QueryBuilder<ContentfulEvent> builder = new QueryBuilder<ContentfulEvent>()
            .ContentTypeIs("events")
            .FieldExists("metadata.tags")
            .FieldEquals("metadata.tags.sys.id[in]", tagId)
            .Include(2);
        
        ContentfulCollection<ContentfulEvent> entries = await GetAllEntriesAsync(_client, builder);

        return entries.Any() ? entries.ToList() : null;
    }

    private async Task<IList<Event>> GetAllMappedEvents(string tagId)
    {
        IList<ContentfulEvent> entries = await GetAllEvents(tagId);

        return entries?.Select(_contentfulFactory.ToModel).ToList();
    }

    public IEnumerable<Event> GetAllEventsAndTheirRecurrences(IEnumerable<Event> entries)
    {
        List<Event> entriesList = new();

        foreach (Event entry in entries)
        {
            Event eventItem = entry.WithAlerts(entry.Alerts
                .Where(alert => _dateComparer.DateNowIsWithinSunriseAndSunsetDates(alert.SunriseDate, alert.SunsetDate))
                .ToList());
            entriesList.Add(eventItem);
            entriesList.AddRange(new EventRecurrenceFactory().GetRecurringEventsOfEvent(eventItem));
        }

        return entriesList;
    }

    public IEnumerable<Event> GetAllEventsAndTheirRecurrences(IEnumerable<ContentfulEvent> entries) =>
        GetAllEventsAndTheirRecurrences(entries.Select(_contentfulFactory.ToModel));

    private bool CheckDates(DateTime? startDate, DateTime? endDate, Event events) =>
        startDate.HasValue && endDate.HasValue
            ? _dateComparer.EventDateIsBetweenStartAndEndDates(events.EventDate, startDate.Value, endDate.Value)
            : _dateComparer.EventDateIsBetweenTodayAndLater(events.EventDate);

    public async Task<List<Event>> GetLinkedEvents<T>(string slug, string tagId)
    {
        IList<Event> entries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        List<Event> events = GetAllEventsAndTheirRecurrences(entries)
                                .Where(evnt => _dateComparer.EventDateIsBetweenTodayAndLater(evnt.EventDate))
                                .OrderBy(evnt => evnt.EventDate)
                                .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
                                .ThenBy(evnt => evnt.Title)
                                .ToList();

        return GetNextOccurenceOfEvents(events);
    }

    public List<Event> GetRelatedEvents(IList<Event> entries, string slug, List<string> categoryNames, List<string> categorySlugs, List<string> tags)
    {
        List<Event> events = GetAllEventsAndTheirRecurrences(entries)
            .Where(evnt => !evnt.Slug.Equals(slug))
            .Where(evnt =>
                evnt.EventCategories.Any(cat => categorySlugs.Contains(cat.Slug, StringComparer.OrdinalIgnoreCase) ||
                                                categoryNames.Contains(cat.Name, StringComparer.OrdinalIgnoreCase)) ||
                evnt.Tags.Any(tag => tags.Contains(tag, StringComparer.OrdinalIgnoreCase)))
            .Where(evnt => _dateComparer.EventDateIsBetweenTodayAndLater(evnt.EventDate))
            .OrderBy(evnt => evnt.EventDate)
            .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
            .ToList();

        return GetNextOccurenceOfEvents(events);
    }

    public List<Event> GetRelatedEvents(IList<ContentfulEvent> entries, string slug, List<string> categoryNames, List<string> categorySlugs, List<string> tags) =>
        GetRelatedEvents(entries.Select(_contentfulFactory.ToModel).ToList(), slug, categoryNames, categorySlugs, tags);

    public async Task<ContentfulEvent> GetContentfulEvent(string slug, string tagId)
    {
        QueryBuilder<ContentfulEvent> builder = new QueryBuilder<ContentfulEvent>()
            .ContentTypeIs("events")
            .FieldEquals("fields.slug", slug)
            .FieldExists("metadata.tags")
            .FieldEquals("metadata.tags.sys.id[in]", tagId)
            .Include(1);
        
        ContentfulCollection<ContentfulEvent> entries = await _client.GetEntries(builder);
        ContentfulEvent entry = entries.FirstOrDefault();

        return entry;
    }

    public async Task<HttpResponse> GetUpcomingEvents(string tagId, int quantity = 3)
    {
        IList<Event> entries = await _cache.GetFromCacheOrDirectlyWithLockingAsync(_allEventsCacheKey, () => GetAllMappedEvents(tagId), _eventsTimeout);

        if (entries is null || !entries.Any())
            return HttpResponse.Failure(HttpStatusCode.NotFound, "No events found.");

        List<Event> allEvents = GetAllEventsAndTheirRecurrences(entries).ToList();

        List<Event> futureEvents = allEvents
            .Where(evnt => _dateComparer.EventIsInTheFuture(evnt.EventDate, evnt.StartTime, evnt.EndTime))
            .Where(evnt => _dateComparer.EventDateIsBetweenTodayAndLater(evnt.EventDate))
            .OrderBy(evnt => evnt.EventDate)
            .ThenBy(evnt => TimeSpan.Parse(evnt.StartTime))
            .ThenBy(evnt => evnt.Title)
            .Take(quantity)
            .ToList();

        return futureEvents is null || !futureEvents.Any()
            ? HttpResponse.Failure(HttpStatusCode.NotFound, $"No events found")
            : HttpResponse.Successful(futureEvents);
    }
}