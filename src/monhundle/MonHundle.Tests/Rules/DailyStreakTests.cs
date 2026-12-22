using MonHundle.domain.Rules;

namespace MonHundle.Tests.Rules;

public class DailyStreakTests
{
    // fixed reference date: keeps the tests deterministic
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    // days a player may miss without losing the streak: the tests below hold whatever its value
    private const int Grace = DailyStreak.DailyStreakGracePeriod;

    // offset of the oldest win that still keeps the streak alive today (0 missed day: yesterday)
    private const int LastAliveOffset = -(Grace + 1);

    // days relative to Today: 0 = today, -1 = yesterday...
    private static DateOnly[] Days(params int[] offsets) => offsets.Select(o => Today.AddDays(o)).ToArray();

    [Fact]
    public void Compute_returns_zero_streaks_without_any_won_day()
    {
        Assert.Equal(new StreakResult(0, 0), DailyStreak.Compute([], Now));
    }

    [Fact]
    public void Compute_counts_a_single_win_today()
    {
        Assert.Equal(new StreakResult(1, 1), DailyStreak.Compute(Days(0), Now));
    }

    // ---------- current streak: how long it stays alive after the last win ----------

    [Fact]
    public void Compute_keeps_the_streak_alive_when_the_last_win_is_yesterday()
    {
        Assert.Equal(new StreakResult(1, 1), DailyStreak.Compute(Days(-1), Now));
    }

    [Fact]
    public void Compute_keeps_the_streak_alive_up_to_the_end_of_the_grace_period()
    {
        Assert.Equal(new StreakResult(1, 1), DailyStreak.Compute(Days(LastAliveOffset), Now));
    }

    [Theory]
    [InlineData(LastAliveOffset - 1)]
    [InlineData(LastAliveOffset - 10)]
    public void Compute_breaks_the_current_streak_once_the_grace_period_is_over(int lastWinOffset)
    {
        Assert.Equal(new StreakResult(0, 1), DailyStreak.Compute(Days(lastWinOffset), Now));
    }

    // ---------- runs: which wins belong to the same streak ----------

    [Fact]
    public void Compute_returns_the_same_current_and_best_streak_for_a_run_of_consecutive_days()
    {
        Assert.Equal(new StreakResult(4, 4), DailyStreak.Compute(Days(-3, -2, -1, 0), Now));
    }

    [Fact]
    public void Compute_continues_the_streak_when_the_missed_days_stay_within_the_grace_period()
    {
        // two wins with exactly Grace missed days between them
        Assert.Equal(new StreakResult(2, 2), DailyStreak.Compute(Days(-(Grace + 1), 0), Now));
    }

    [Fact]
    public void Compute_splits_the_streak_when_one_more_day_than_the_grace_period_is_missed()
    {
        // Grace + 1 missed days between the two older wins and the two recent ones
        int gap = Grace + 2;
        Assert.Equal(new StreakResult(2, 2), DailyStreak.Compute(Days(-gap - 2, -gap - 1, -1, 0), Now));
    }

    [Fact]
    public void Compute_keeps_an_older_longer_run_as_best_streak()
    {
        // run of 3 long ago, then a run of 2 ending yesterday
        int start = -(Grace + 20);
        Assert.Equal(new StreakResult(2, 3), DailyStreak.Compute(Days(start, start + 1, start + 2, -2, -1), Now));
    }

    [Fact]
    public void Compute_uses_the_last_run_as_best_streak_when_it_is_the_longest()
    {
        Assert.Equal(new StreakResult(3, 3), DailyStreak.Compute(Days(-(Grace + 20), -2, -1, 0), Now));
    }

    [Fact]
    public void Compute_continues_a_streak_across_month_and_year_boundaries()
    {
        DateTime now = new(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        DateOnly[] wonDays = [new(2026, 12, 30), new(2026, 12, 31), new(2027, 1, 1)];

        Assert.Equal(new StreakResult(3, 3), DailyStreak.Compute(wonDays, now));
    }

    [Fact]
    public void Compute_ignores_input_order_and_duplicates()
    {
        Assert.Equal(new StreakResult(3, 3), DailyStreak.Compute(Days(0, -2, -1, 0, -2), Now));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(23, 59, 59)]
    public void Compute_uses_the_utc_date_of_now_whatever_the_time_of_day(int hour, int minute, int second)
    {
        DateTime now = new(2026, 12, 10, hour, minute, second, DateTimeKind.Utc);
        DateOnly[] wonDays = [new(2026, 12, 8), new(2026, 12, 9)];

        // 9 Dec is "yesterday" at any time of 10 Dec: the streak is still alive
        Assert.Equal(new StreakResult(2, 2), DailyStreak.Compute(wonDays, now));
    }
}
