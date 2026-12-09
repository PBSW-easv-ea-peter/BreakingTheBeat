using System.Net.Http.Json;
using System.Text.Json;
using OutboxWorker.Entities.Dtos;
using OutboxWorker.Infrastructure.Interfaces;

namespace OutboxWorker.Domain;

public class MusicQcOutboxProcessor
{
    private readonly IOutboxRepository _outboxRepository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<MusicCatalogOutboxProcessor> _logger;

    public MusicQcOutboxProcessor(IOutboxRepository outboxRepository, IHttpClientFactory httpClientFactory, ILogger<MusicCatalogOutboxProcessor> logger)
    {
        _outboxRepository = outboxRepository;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        var messages = await _outboxRepository.GetPendingAsync(20, cancellationToken);

        if (messages.Count == 0)
            return;

        var client = _httpClientFactory.CreateClient("CatalogApi");

        foreach (var message in messages)
        {
            try
            {
                if (message.Type == "ReviewStarted")
                {
                    var dto = JsonSerializer.Deserialize<ReviewStartedDto>(
                        message.Payload,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (dto is null)
                        throw new InvalidOperationException("Outbox payload could not be deserialized.");

                    var response = await client.PostAsJsonAsync(
                        "api/catalog/releases/review-started",
                        dto,
                        cancellationToken);

                    response.EnsureSuccessStatusCode();
                }
                else if (message.Type == "ReleaseApproved")
                {
                    var dto = JsonSerializer.Deserialize<ReleaseApprovedDto>(
                        message.Payload,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (dto is null)
                        throw new InvalidOperationException("Outbox payload could not be deserialized.");

                    var response = await client.PostAsJsonAsync(
                        "api/catalog/releases/approved",
                        dto,
                        cancellationToken);

                    response.EnsureSuccessStatusCode();
                }
                else if (message.Type == "ReleaseRejected")
                {
                    var dto = JsonSerializer.Deserialize<ReleaseRejectedDto>(
                        message.Payload,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (dto is null)
                        throw new InvalidOperationException("Outbox payload could not be deserialized.");

                    var response = await client.PostAsJsonAsync(
                        "api/catalog/releases/rejected",
                        dto,
                        cancellationToken);

                    response.EnsureSuccessStatusCode();
                }

                message.MarkAsProcessed();
            }
            catch (Exception ex)
            {
                message.MarkAsFailed(ex.Message);
                _logger.LogError(ex, "Failed to process outbox message {MessageId}", message.Id);
            }
        }

        await _outboxRepository.SaveChangesAsync(cancellationToken);
    }
}