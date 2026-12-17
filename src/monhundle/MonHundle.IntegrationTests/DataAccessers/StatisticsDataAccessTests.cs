using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MonHundle.database;
using MonHundle.domain.Entities;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Entities.DAL.Statistics;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.IntegrationTests.Fixtures;

namespace MonHundle.IntegrationTests.DataAccessers;

[Collection(DatabaseCollection.Name)]
public class StatisticsDataAccessTests(PostgresDatabaseFixture fixture) : DataAccessTestBase(fixture)
{
    // fixed reference date: keeps the effective-expiration cases deterministic
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Today = Now.Date;

    // ---------- arrange helpers ----------

    private static async Task<int> CreatePlayer(IServiceProvider services)
    {
        Player player = new() { PlayerUid = Guid.NewGuid() };
        await services.GetRequiredService<IPlayerDataAccess>().InsertPlayer(player);
        return player.Id!.Value;
    }

    private static async Task<int> GetAnswerMonsterId(IServiceProvider services) =>
        (await services.GetRequiredService<IMonsterDataAccess>().GetGuessableMonsterFromCode("arkveld")).GetId();

    // inserts the sessions as stored rows, bypassing the game rules: lets each test set any state, date and guesses
    private static async Task InsertSessions(IServiceProvider services, params GameSession[] sessions)
    {
        AppDbContext dbContext = services.GetRequiredService<AppDbContext>();
        dbContext.GameSessions.AddRange(sessions);
        await dbContext.SaveChangesAsync();
    }

    private sealed record Arranged(IStatisticsDataAccess DataAccess, int PlayerId, int OtherPlayerId, Func<int, GameModes, GameStates, DateTime, string[], GameSession> Session);

    private static async Task<Arranged> Arrange(IServiceProvider services)
    {
        int playerId = await CreatePlayer(services);
        int otherPlayerId = await CreatePlayer(services);
        int answerId = await GetAnswerMonsterId(services);

        GameSession Session(int player, GameModes mode, GameStates state, DateTime start, string[] guesses) => new()
        {
            GameUid = Guid.NewGuid(),
            PlayerId = player,
            AnswerMonsterId = answerId,
            GameMode = mode,
            State = state,
            StartTime = start,
            LastUpdate = start,
            EndTime = state == GameStates.Win ? start : null,
            GameGuesses = guesses.Select(code => new GameGuessStruct { MonsterCode = code }).ToList(),
        };

        return new Arranged(services.GetRequiredService<IStatisticsDataAccess>(), playerId, otherPlayerId, Session);
    }

    private static string[] Guesses(params string[] codes) => codes;
    private static string[] NoGuess => [];

    // ---------- GetFinishedGameCounts ----------

    [Fact]
    public async Task GetFinishedGameCounts_returns_zeros_for_a_player_without_games()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);

        GameCountsRow counts = await a.DataAccess.GetFinishedGameCounts(a.PlayerId, GameModes.Daily, Now);

        counts.Should().Be(new GameCountsRow(0, 0));
    }

    [Fact]
    public async Task GetFinishedGameCounts_counts_daily_wins_and_expired_games_including_the_effectively_expired_ones()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-3), Guesses("rathalos", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Expired, Today.AddDays(-5), Guesses("rathalos")),
            // still 'Ongoing' in db, but started before today: expired in fact
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today.AddMinutes(-1), Guesses("rathalos")),
            // today's daily, still playable: not finished
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today.AddMinutes(1), Guesses("rathalos")),
            // other mode and other player: must not leak into the counts
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")));

        GameCountsRow counts = await a.DataAccess.GetFinishedGameCounts(a.PlayerId, GameModes.Daily, Now);

        counts.Should().Be(new GameCountsRow(Finished: 3, Wins: 1));
    }

    [Fact]
    public async Task GetFinishedGameCounts_counts_an_ongoing_unlimited_as_finished_only_strictly_after_its_7_days()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Now.AddDays(-10), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Expired, Now.AddDays(-20), Guesses("rathalos")),
            // expired in fact: one second past its lifetime
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Ongoing, Now.AddDays(-7).AddSeconds(-1), Guesses("rathalos")),
            // exactly 7 days old: same boundary as GameLifecycle.IsExpired, still playable
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Ongoing, Now.AddDays(-7), Guesses("rathalos")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Ongoing, Now.AddDays(-1), Guesses("rathalos")));

        GameCountsRow counts = await a.DataAccess.GetFinishedGameCounts(a.PlayerId, GameModes.Unlimited, Now);

        counts.Should().Be(new GameCountsRow(Finished: 3, Wins: 1));
    }

    // ---------- GetWinsByTriesForPlayer ----------

    [Fact]
    public async Task GetWinsByTriesForPlayer_returns_an_empty_list_for_a_player_without_wins()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Expired, Today.AddDays(-1), Guesses("rathalos")));

        List<TriesCountRow> rows = await a.DataAccess.GetWinsByTriesForPlayer(a.PlayerId, GameModes.Daily);

        rows.Should().BeEmpty();
    }

    [Fact]
    public async Task GetWinsByTriesForPlayer_counts_the_won_games_of_the_mode_by_number_of_guesses()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-2), Guesses("rathalos", "arkveld", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-3), Guesses("rathalos", "rathian", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-4), Enumerable.Repeat("rathalos", 8).ToArray()),
            // not won, other mode, other player: ignored
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Expired, Today.AddDays(-5), Guesses("rathalos", "rathian", "arkveld")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-1), Guesses("rathalos", "arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("rathalos", "arkveld")));

        List<TriesCountRow> rows = await a.DataAccess.GetWinsByTriesForPlayer(a.PlayerId, GameModes.Daily);

        // raw counts, no bucketing and no row for an empty count
        rows.Should().BeEquivalentTo([
            new TriesCountRow(1, 1),
            new TriesCountRow(3, 2),
            new TriesCountRow(8, 1),
        ]);
    }

    // ---------- GetDailyWinsByTriesGlobal ----------

    [Fact]
    public async Task GetDailyWinsByTriesGlobal_counts_the_won_dailies_of_all_players_within_the_utc_day()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        int thirdPlayerId = await CreatePlayer(scope.ServiceProvider);
        int fourthPlayerId = await CreatePlayer(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            // the day's bounds are included: from 00:00:00 to 23:59:59 UTC
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today, Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddHours(12), Guesses("rathalos", "rathian", "arkveld")),
            a.Session(thirdPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(1).AddSeconds(-1), Guesses("rathalos", "rathian", "arkveld")),
            // previous and next days, right at the bounds: excluded
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddSeconds(-1), Guesses("rathalos", "arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(1), Guesses("rathalos", "arkveld")),
            // not won, or not a daily: excluded
            a.Session(fourthPlayerId, GameModes.Daily, GameStates.Ongoing, Today.AddHours(1), Guesses("rathalos", "arkveld")),
            a.Session(fourthPlayerId, GameModes.Unlimited, GameStates.Win, Today.AddHours(2), Guesses("rathalos", "arkveld")));

        List<TriesCountRow> rows = await a.DataAccess.GetDailyWinsByTriesGlobal(DateOnly.FromDateTime(Today));

        rows.Should().BeEquivalentTo([
            new TriesCountRow(1, 1),
            new TriesCountRow(3, 2),
        ]);
    }

    [Fact]
    public async Task GetDailyWinsByTriesGlobal_returns_an_empty_list_when_nobody_won_that_day()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today, Guesses("rathalos")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")));

        List<TriesCountRow> rows = await a.DataAccess.GetDailyWinsByTriesGlobal(DateOnly.FromDateTime(Today));

        rows.Should().BeEmpty();
    }

    // ---------- GetWonDailyDays ----------

    [Fact]
    public async Task GetWonDailyDays_returns_the_utc_days_of_the_won_dailies_only()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-3).AddHours(8), Guesses("arkveld")),
            // started just before UTC midnight: still belongs to that day
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddMinutes(-1), Guesses("arkveld")),
            // not won, other mode, other player: ignored
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Expired, Today.AddDays(-2), Guesses("rathalos")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today, Guesses("rathalos")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-4), Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-5), Guesses("arkveld")));

        List<DateOnly> days = await a.DataAccess.GetWonDailyDays(a.PlayerId);

        DateOnly today = DateOnly.FromDateTime(Today);
        days.Should().BeEquivalentTo([today.AddDays(-3), today.AddDays(-1)]);
    }

    [Fact]
    public async Task GetWonDailyDays_returns_an_empty_list_for_a_player_without_won_daily()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);

        List<DateOnly> days = await a.DataAccess.GetWonDailyDays(a.PlayerId);

        days.Should().BeEmpty();
    }

    // ---------- GetFavouriteDailyOpening ----------

    [Fact]
    public async Task GetFavouriteDailyOpening_returns_null_without_any_daily_guess()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today, NoGuess),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today, Guesses("arkveld")));

        OpeningCountRow? opening = await a.DataAccess.GetFavouriteDailyOpening(a.PlayerId);

        opening.Should().BeNull();
    }

    [Fact]
    public async Task GetFavouriteDailyOpening_counts_the_first_guess_of_every_daily_whatever_its_state()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-6), Guesses("rathalos", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Expired, Today.AddDays(-5), Guesses("rathalos")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Ongoing, Today, Guesses("rathalos", "rathian")),
            // later guesses do not count as an opening
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("rathian", "arkveld", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-2), Guesses("rathian", "arkveld")),
            // unlimited games and other players: ignored, even if they would change the winner
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-2), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Unlimited, GameStates.Win, Today.AddDays(-3), Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-1), Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-2), Guesses("arkveld")),
            a.Session(a.OtherPlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-3), Guesses("arkveld")));

        OpeningCountRow? opening = await a.DataAccess.GetFavouriteDailyOpening(a.PlayerId);

        opening.Should().Be(new OpeningCountRow("rathalos", 3));
    }

    [Fact]
    public async Task GetFavouriteDailyOpening_breaks_a_tie_with_the_most_recently_used_opening()
    {
        using IServiceScope scope = Fixture.CreateScope();
        Arranged a = await Arrange(scope.ServiceProvider);
        await InsertSessions(scope.ServiceProvider,
            // "arkveld" sorts first alphabetically, but "rathalos" was used more recently
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-10), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-9), Guesses("arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-3), Guesses("rathalos", "arkveld")),
            a.Session(a.PlayerId, GameModes.Daily, GameStates.Win, Today.AddDays(-8), Guesses("rathalos", "arkveld")));

        OpeningCountRow? opening = await a.DataAccess.GetFavouriteDailyOpening(a.PlayerId);

        opening.Should().Be(new OpeningCountRow("rathalos", 2));
    }
}
