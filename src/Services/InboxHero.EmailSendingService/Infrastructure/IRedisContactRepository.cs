namespace InboxHero.EmailSendingService.Infrastructure;

public interface IRedisContactRepository
{
    /// <summary>
    /// Atomically claims up to <paramref name="batchSize"/> contacts from the pending Set
    /// and adds them to the in-flight Set via an atomic Lua script (<c>SPOP</c> + <c>SADD</c>),
    /// then fetches each <see cref="ContactSearchDocument"/> from the contacts Hash.
    /// Returns an empty list when all contacts have been dispatched.
    /// </summary>
    Task<IReadOnlyList<ContactSearchDocument>> ClaimNextBatchAsync(
        string contactsKey, string pendingKey, int batchSize, CancellationToken ct = default);

    /// <summary>
    /// Removes processed contact IDs from the in-flight Set after their send attempt completes.
    /// </summary>
    Task AcknowledgeContactsAsync(
        string pendingKey, IReadOnlyCollection<Guid> contactIds, CancellationToken ct = default);

    /// <summary>
    /// Atomically moves any orphaned contact IDs from the in-flight Set back into
    /// <paramref name="pendingKey"/> (used on coordinator start or batch recovery).
    /// </summary>
    Task<long> RequeueInFlightContactsAsync(
        string pendingKey, CancellationToken ct = default);

    /// <summary>
    /// Returns the link-rewritten HTML from the cached <see cref="CachedCampaignTemplate"/>,
    /// or <c>null</c> if the key does not exist.
    /// </summary>
    Task<string?> GetHtmlTemplateAsync(string htmlTemplateKey, CancellationToken ct = default);

    Task<CachedCampaignMetadata?> GetCampaignMetadataAsync(
        string metadataKey, CancellationToken ct = default);

    Task<IReadOnlyList<ExtractedLink>?> GetExtractedLinksAsync(
        string linksKey, CancellationToken ct = default);

    /// <summary>
    /// Deletes the pending and in-flight Sets immediately and sets a 1-hour expiration TTL
    /// on the remaining campaign cache keys (contacts Hash, template, links, metadata, and
    /// optional segment snapshot).
    /// Called by <c>CampaignCoordinatorActor</c> after publishing
    /// <see cref="CampaignEmailsCompletedEvent"/> or on terminal failure stop paths.
    /// </summary>
    Task DeleteCampaignCacheAsync(
        string contactsKey, string pendingKey, string htmlTemplateKey,
        string metadataKey, string linksKey, string? segmentedKey = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<JourneyBatchContactItem>> ClaimNextJourneyBatchAsync(
        string contactsKey, string pendingKey, int batchSize, CancellationToken ct = default);

    Task DeleteJourneyBatchCacheAsync(
        string contactsKey, string pendingKey, CancellationToken ct = default);
}
