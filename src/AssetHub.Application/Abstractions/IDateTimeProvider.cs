namespace AssetHub.Application.Abstractions;

/*
 * The block, injected so date-sensitive rules (overdue assignemnts, warranty windows,
 * disposal dates) can be tested without waiting for real time to pass.
 */
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateOnly Today { get; }
}
