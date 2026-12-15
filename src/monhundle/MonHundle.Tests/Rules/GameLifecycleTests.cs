using MonHundle.domain.Entities;
using MonHundle.domain.Entities.Criterias;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Enums;
using MonHundle.domain.Rules;

namespace MonHundle.Tests.Rules;

public class GameLifecycleTests
{
    // fixed reference date: keeps the tests deterministic
    private static readonly DateTime Day = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

    private static GameSession Session(GameModes mode, GameStates state, DateTime startTime, DateTime? lastUpdate = null) =>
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
    public void IsExpired_is_false_for_an_ongoing_unlimited_exactly_7_days_old()
    {
        // expires strictly after its lifetime: same boundary as the SQL statistics (start_time < cutoff)
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);

        Assert.False(GameLifecycle.IsExpired(game, Day.AddDays(7)));
    }

    [Fact]
    public void IsExpired_is_true_for_an_ongoing_unlimited_just_over_7_days_old()
    {
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);

        Assert.True(GameLifecycle.IsExpired(game, Day.AddDays(7).AddTicks(1)));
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

    [Fact]
    public void IsExpired_throws_for_an_unhandled_game_mode()
    {
        GameSession game = Session((GameModes)99, GameStates.Ongoing, Day);

        Assert.Throws<ArgumentOutOfRangeException>(() => GameLifecycle.IsExpired(game, Day));
    }

    // ---------- expiration cutoff (shared with the SQL statistics) ----------

    [Theory]
    [InlineData(0, 0)]
    [InlineData(13, 37)]
    [InlineData(23, 59)]
    public void GetExpirationCutoffDate_is_the_current_UTC_midnight_for_a_daily(int hour, int minute)
    {
        DateTime now = Day.AddHours(hour).AddMinutes(minute);

        Assert.Equal(Day, GameLifecycle.GetExpirationCutoffDate(GameModes.Daily, now));
    }

    [Fact]
    public void GetExpirationCutoffDate_is_7_days_before_now_for_an_unlimited()
    {
        DateTime now = Day.AddHours(13).AddMinutes(37);

        Assert.Equal(now.AddDays(-7), GameLifecycle.GetExpirationCutoffDate(GameModes.Unlimited, now));
    }

    [Fact]
    public void GetExpirationCutoffDate_throws_for_an_unhandled_game_mode()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GameLifecycle.GetExpirationCutoffDate((GameModes)99, Day));
    }

    // ---------- state after a guess ----------

    [Fact]
    public void GetGameStateAfterGuess_is_Win_when_the_guess_is_the_answer()
    {
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day);
        game.AnswerMonsterId = 42;

        Assert.Equal(GameStates.Win, GameLifecycle.GetGameStateAfterGuess(game, Monster(42)));
    }

    [Fact]
    public void GetGameStateAfterGuess_stays_Ongoing_when_the_guess_is_wrong()
    {
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day);
        game.AnswerMonsterId = 42;

        Assert.Equal(GameStates.Ongoing, GameLifecycle.GetGameStateAfterGuess(game, Monster(7)));
    }

    // ---------- guess acceptance ----------

    [Theory]
    [InlineData(GameModes.Daily)]
    [InlineData(GameModes.Unlimited)]
    public void CanAcceptGuess_is_true_for_an_ongoing_game_within_its_lifetime(GameModes mode)
    {
        GameSession game = Session(mode, GameStates.Ongoing, Day);

        Assert.True(GameLifecycle.CanAcceptGuess(game, Day.AddHours(1)));
    }

    [Theory]
    [InlineData(GameStates.Win)]
    [InlineData(GameStates.Expired)]
    public void CanAcceptGuess_is_false_for_a_closed_game(GameStates state)
    {
        GameSession game = Session(GameModes.Unlimited, state, Day);

        Assert.False(GameLifecycle.CanAcceptGuess(game, Day.AddHours(1)));
    }

    [Fact]
    public void CanAcceptGuess_is_false_for_an_ongoing_game_past_its_lifetime()
    {
        // still Ongoing in database, but the rule says expired
        GameSession game = Session(GameModes.Daily, GameStates.Ongoing, Day);

        Assert.False(GameLifecycle.CanAcceptGuess(game, Day.AddDays(1)));
    }

    // ---------- expiration application ----------

    [Fact]
    public void ApplyExpiration_marks_an_ongoing_game_past_its_lifetime_as_expired()
    {
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);
        DateTime lastUpdate = game.LastUpdate;

        Assert.True(GameLifecycle.ApplyExpiration(game, Day.AddDays(8)));
        Assert.Equal(GameStates.Expired, game.State);
        // the last player activity and the end time are left untouched
        Assert.Equal(lastUpdate, game.LastUpdate);
        Assert.Null(game.EndTime);
    }

    [Fact]
    public void ApplyExpiration_leaves_an_ongoing_game_within_its_lifetime_unchanged()
    {
        GameSession game = Session(GameModes.Unlimited, GameStates.Ongoing, Day);

        Assert.False(GameLifecycle.ApplyExpiration(game, Day.AddDays(6)));
        Assert.Equal(GameStates.Ongoing, game.State);
    }

    [Theory]
    [InlineData(GameStates.Win)]
    [InlineData(GameStates.Expired)] // already expired: no change to report, nothing to save again
    public void ApplyExpiration_reports_no_change_for_a_closed_game(GameStates state)
    {
        GameSession game = Session(GameModes.Daily, state, Day.AddDays(-30));

        Assert.False(GameLifecycle.ApplyExpiration(game, Day));
        Assert.Equal(state, game.State);
    }

    private static GuessableMonster Monster(int id) => new(
        id,
        $"monster_{id}",
        new MonsterCriteria(
            new CriteriaNumber(1),
            new CriteriaNumber(1),
            new CriteriaObject<Classifications>(Classifications.FlyingWyvern),
            new CriteriaSet<Weaknesses>([]),
            new CriteriaSet<Diets>([]),
            new CriteriaSet<Afflictions>([]),
            new CriteriaSet<Habitats>([])
        ));
}
