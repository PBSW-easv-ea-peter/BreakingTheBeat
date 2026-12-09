using System.Net.Http.Json;
using System.Text.Json;
using OutboxWorker.Entities;
using OutboxWorker.Entities.Dtos;
using OutboxWorker.Infrastructure.Interfaces;

namespace OutboxWorker.Domain;

public class MusicCatalogOutboxProcessor
{
    private readonly IOutboxRepository _outboxRepository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<MusicCatalogOutboxProcessor> _logger;

    public MusicCatalogOutboxProcessor(IOutboxRepository outboxRepository, IHttpClientFactory httpClientFactory, ILogger<MusicCatalogOutboxProcessor> logger)
    {
        _outboxRepository = outboxRepository;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<OutboxMessage> messages = await _outboxRepository.GetPendingAsync(20, cancellationToken);

        if (messages.Count == 0)
            return;

        var client = _httpClientFactory.CreateClient("QcApi");
        JsonSerializerOptions jsonSerializerOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        const string submittedRelease = "ReleaseSubmittedToQc";
        foreach (OutboxMessage message in messages)
        {
            try
            {
                if (message.Type == submittedRelease)
                {
                    ReleaseSubmittedToQcDto dto = 
                        JsonSerializer.Deserialize<ReleaseSubmittedToQcDto>(
                            message.Payload,
                            jsonSerializerOptions)
                        ?? throw new InvalidOperationException("Outbox payload could not be deserialized.");

                    var response = await client.PostAsJsonAsync(
                        "api/qc/releases",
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