using System.Text.Json;
using AssetHub.Application.Abstractions;
using AssetHub.Domain.Entities;
using AssetHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace AssetHub.Infrastructure.Services;

/*
 * Writes audit rows through the repository, filling in who and when from the existing request.
 * Callers pass an anonymous object for "changes"; serialization lives here rather than in every service.
 */
internal sealed class AuditWriter : IAuditWriter
{
    /*
     * Longer than any realistic diff. An excessively large payload is truncated rather than 
     * failing the write that it was meant to describe.
     */
    private const int MaxChangesLength = 8000;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IAuditRepository _repository;
    private readonly ICurrentUser _currentUser;
    private IDateTimeProvider _clock;
    private readonly ILogger<AuditWriter> _logger;

    public AuditWriter(IAuditRepository repository, ICurrentUser currentUser, IDateTimeProvider clock, ILogger<AuditWriter> logger)
    {
        _repository = repository;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    public async Task WriteAsync(
        string entityType,
        string entityId,
        AuditAction action,
        string summary,
        object? changes = null,
        CancellationToken cancellationToken = default)
    {
        var entry = new AuditLogEntry
        {
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Summary = summary,
            Changes = Serialize(changes),
            PerformedByUserId = _currentUser.UserId,
            PerformedByUserName = _currentUser.UserName,
            CorrelationId = _currentUser.CorrelationId,
            OccurredUtc = _clock.UtcNow
        };

        await _repository.InsertAsync(entry, cancellationToken);
    }

    private string? Serialize(object? changes)
    {
        if (changes is null)
        {
            return null;
        }

        try
        {
            var json = JsonSerializer.Serialize(changes, SerializerOptions);
            return json.Length <= MaxChangesLength ? json : json[..MaxChangesLength];
        }
        catch (NotSupportedException ex)
        {
            /*
             * A change payload that will not serialize must not take the business operation
             * down with it - the summary still records what happened.
             */
            _logger.LogWarning(ex, "Could not serialize the audit change payload; storing the summary only");
            return null;
        }
    }
}
