namespace MyMetronom.Services;

public interface IRunStatsService
{
    Task InitializeAsync();
    Task<TimeSpan> GetTotalForDateAsync(DateOnly date);
    Task AddAsync(DateTimeOffset startUtc, DateTimeOffset endUtc);
    Task<IReadOnlyDictionary<DateOnly, TimeSpan>> GetTotalsForRangeAsync(DateOnly start, DateOnly end);
    Task<IReadOnlyList<RunSession>> GetSessionsForDateAsync(DateOnly date);
}

public sealed class RunSession
{
    public DateTimeOffset StartUtc { get; init; }
    public DateTimeOffset EndUtc { get; init; }
    public TimeSpan Duration => EndUtc - StartUtc;
}
