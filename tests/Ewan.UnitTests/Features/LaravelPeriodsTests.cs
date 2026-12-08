using Ewan.Application.Features.Home;

namespace Ewan.UnitTests.Features;

/// <summary>S-053: Carbon's previous week and month, in Riyadh time, as UTC bounds.</summary>
[Trait("Category", "S053")]
public sealed class LaravelPeriodsTests
{
    private static DateTime Utc(int y, int m, int d, int h) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(9)] // Wednesday
    [InlineData(13)] // Sunday: Carbon's week still starts on the Monday before
    public void The_previous_week_runs_monday_to_sunday(int day)
    {
        var (from, to) = LaravelPeriods.PreviousWeek(new DateTime(2026, 12, day, 10, 0, 0, DateTimeKind.Unspecified));
        from.Should().Be(Utc(2026, 11, 29, 21));
        to.Should().Be(Utc(2026, 12, 6, 21));
    }

    [Fact]
    public void The_previous_month_overflows_like_carbon_sub_month()
    {
        LaravelPeriods.PreviousMonth(new DateTime(2026, 12, 8, 1, 0, 0, DateTimeKind.Unspecified)).Should().Be((Utc(2026, 10, 31, 21), Utc(2026, 11, 30, 21)));

        // 31 March less a month is "31 February" = 3 March: the current month.
        LaravelPeriods.PreviousMonth(new DateTime(2026, 3, 31, 1, 0, 0, DateTimeKind.Unspecified)).Should().Be((Utc(2026, 2, 28, 21), Utc(2026, 3, 31, 21)));
    }

    [Fact]
    public void Riyadh_time_is_three_hours_ahead_of_utc() =>
        LaravelPeriods.Riyadh(Utc(2026, 1, 1, 21)).Should().Be(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Unspecified));
}
