
using AssetHub.Application.Abstractions;

namespace AssetHub.Infrastructure.Services;

//The real clock. Tests substitute "IDateTimeProvider" with a fixed one.
internal sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
}
