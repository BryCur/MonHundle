using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Enums;
using MonHundle.domain.Rules;

namespace MonHundle.Tests.Rules;

public class GameLifecycleTests
{
    // fixed reference date: keeps the tests deterministic
    private static readonly DateTime Day = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

    private static GameSession Session(GameModes mode, GameStates state, DateTime startTime, DateTime? lastUpdate = null) =>
        Session(mode, state.ToString(), startTime, lastUpdate);

    private static GameSession Session(GameModes mode, string state, DateTime startTime, DateTime? lastUpdate = null) =>
        new()
        {
            GameUid = Guid.NewGuid(),
            PlayerId = 1,
            AnswerMonsterId = 1,
            GameMode = mode,
            State = state,
            StartTime = startTime,
            LastUpdate = lastUpdate ?? startTime,
        };

    // ---------- states overriding the mode rules ----------

    [Theory]
    [InlineData(GameModes.Daily)]
    [InlineData(GameModes.Unlimited)]
    public void IsExpired_is_false_for_a_won_game_however_old(GameModes mode)
    {
        GameSession game = Session(mode, GameStates.Win, Day.AddDays(-30));

        Assert.False(GameLifecycle.IsExpired(game, Day));
    }

    [Theory]
    [InlineData(GameModes.Daily)]
    [InlineData(GameModes.Unlimited)]
    public void IsExpired_is_true_for_a_game_already_marked_expired(GameModes mode)
    {
        // started just now: the persisted state wins over the mode rule
        GameSession game = Session(mode, GameStates.Expired, Day);

        Assert.True(GameLifecycle.IsExpired(game, Day));
    }

    // ---------- daily: expires at the next UTC midnight ----------

    [Theory]
    [InlineData(0, 0, 0)]    // start of the same day
    [InlineData(23, 59, 59)] // last second of the same day
    public void IsExpired_is_false_for_an_ongoing_daily_checked_the_same_UTC_day(int hours, int minutes, int seconds)
    {
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day);
        DateTime now = Day.Add(new TimeSpan(hours, minutes, seconds));

        Assert.False(GameLifecycle.IsExpired(game, now));
    }

    [Fact]
    public void IsExpired_is_true_for_an_ongoing_daily_at_the_next_UTC_midnight()
    {
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day);

        Assert.True(GameLifecycle.IsExpired(game, Day.AddDays(1)));
    }

    [Fact]
    public void IsExpired_is_true_for_a_daily_started_just_before_midnight_and_checked_just_after()
    {
        // only two minutes of play, but the daily belongs to the previous day
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day.AddMinutes(-1));

        Assert.True(GameLifecycle.IsExpired(game, Day.AddMinutes(1)));
    }

    // ---------- unlimited: expires 7 days after its start ----------

    [Fact]
    public void IsExpired_is_false_for_an_ongoing_unlimited_just_under_7_days_old()
    {
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);
        DateTime now = Day.AddDays(7).AddMinutes(-1);

        Assert.False(GameLifecycle.IsExpired(game, now));
    }

    [Fact]
    public void IsExpired_is_true_for_an_ongoing_unlimited_exactly_7_days_old()
    {
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);

        Assert.True(GameLifecycle.IsExpired(game, Day.AddDays(7)));
    }

    [Fact]
    public void IsExpired_ignores_recent_activity_on_an_unlimited_started_more_than_7_days_ago()
    {
        // the lifetime counts from the start, not from the last guess
        DateTime now = Day;
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, now.AddDays(-8), lastUpdate: now.AddDays(-1));

        Assert.True(GameLifecycle.IsExpired(game, now));
    }

    // ---------- invalid data ----------

    [Theory]
    [InlineData("ONGOING")] // former SQL default, wrong case
    [InlineData("Lose")]    // removed state
    [InlineData("")]
    public void IsExpired_throws_for_an_unknown_state(string state)
    {
        GameSession game = Session(GameModes.Daily, state, Day);

        Assert.Throws<ArgumentException>(() => GameLifecycle.IsExpired(game, Day));
    }

    [Fact]
    public void IsExpired_throws_for_an_unhandled_game_mode()
    {
        GameSession game = Session((GameModes)99, GameStates.Ongoing, Day);

        Assert.Throws<ArgumentOutOfRangeException>(() => GameLifecycle.IsExpired(game, Day));
    }
}
