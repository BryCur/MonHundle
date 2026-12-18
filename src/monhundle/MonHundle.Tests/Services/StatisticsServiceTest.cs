using System.Security.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MonHundle.domain.Configurations;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Entities.DAL.Statistics;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Services;
using Moq;

namespace MonHundle.Tests.Services;

public class StatisticsServiceTest
{
    private const int PlayerId = 1;
    private const int DefaultThreshold = 20;
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private readonly Mock<IStatisticsDataAccess> _statDataAccessMock = new();
    private readonly Mock<IGameDataAccess> _gameDataAccessMock = new();

    private readonly Player _currentPlayer = new()
    {
        Id = PlayerId,
        PlayerUid = Guid.NewGuid()
    };

    private StatisticsService CreateService(int threshold = DefaultThreshold) => new(
        NullLogger<StatisticsService>.Instance,
        _statDataAccessMock.Object,
        _gameDataAccessMock.Object,
        Options.Create(new StatisticsOptions { MinPlayersForComparison = threshold })
    );

    #region GetPlayerStats

    [Fact]
    public async Task GetPlayerStats_daily_maps_every_field()
    {
        _statDataAccessMock.Setup(d => d.GetFinishedGameCounts(PlayerId, GameModes.Daily, Now))
            .ReturnsAsync(new GameCountsRow(4, 3));
        _statDataAccessMock.Setup(d => d.GetWonDailyDays(PlayerId))
            .ReturnsAsync([Today.AddDays(-5), Today.AddDays(-1), Today]);
        _statDataAccessMock.Setup(d => d.GetWinsByTriesForPlayer(PlayerId, GameModes.Daily))
            .ReturnsAsync([new TriesCountRow(2, 1), new TriesCountRow(5, 2)]);
        _statDataAccessMock.Setup(d => d.GetFavouriteDailyOpening(PlayerId))
            .ReturnsAsync(new OpeningCountRow("arkveld", 3));

        PlayerStatResponse stats = await CreateService().GetPlayerStats(_currentPlayer, GameModes.Daily, Now);

        Assert.Equal(GameModes.Daily, stats.GameMode);
        Assert.Equal(4, stats.FinishedGamesCount);
        Assert.Equal(3, stats.WinsCount);
        Assert.Equal(0.75, stats.WinRate);
        Assert.Equal(2, stats.CurrentStreak);
        Assert.Equal(2, stats.BestStreak);
        Assert.Equal([new TriesCountDTO(2, 1), new TriesCountDTO(5, 2)], stats.WinsByTry);
        Assert.Equal(new FavouriteOpeningDTO("arkveld", 3), stats.FavouriteOpening);
    }

    [Fact]
    public async Task GetPlayerStats_unlimited_has_no_streak_nor_opening_and_does_not_query_them()
    {
        _statDataAccessMock.Setup(d => d.GetFinishedGameCounts(PlayerId, GameModes.Unlimited, Now))
            .ReturnsAsync(new GameCountsRow(2, 1));
        _statDataAccessMock.Setup(d => d.GetWinsByTriesForPlayer(PlayerId, GameModes.Unlimited))
            .ReturnsAsync([new TriesCountRow(7, 1)]);

        PlayerStatResponse stats = await CreateService().GetPlayerStats(_currentPlayer, GameModes.Unlimited, Now);

        Assert.Equal(GameModes.Unlimited, stats.GameMode);
        Assert.Equal(0.5, stats.WinRate);
        Assert.Null(stats.CurrentStreak);
        Assert.Null(stats.BestStreak);
        Assert.Null(stats.FavouriteOpening);
        Assert.Equal([new TriesCountDTO(7, 1)], stats.WinsByTry);
        _statDataAccessMock.Verify(d => d.GetWonDailyDays(It.IsAny<int>()), Times.Never);
        _statDataAccessMock.Verify(d => d.GetFavouriteDailyOpening(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetPlayerStats_win_rate_is_null_without_finished_game()
    {
        _statDataAccessMock.Setup(d => d.GetFinishedGameCounts(PlayerId, GameModes.Daily, Now))
            .ReturnsAsync(new GameCountsRow(0, 0));
        _statDataAccessMock.Setup(d => d.GetWonDailyDays(PlayerId)).ReturnsAsync([]);
        _statDataAccessMock.Setup(d => d.GetWinsByTriesForPlayer(PlayerId, GameModes.Daily)).ReturnsAsync([]);

        PlayerStatResponse stats = await CreateService().GetPlayerStats(_currentPlayer, GameModes.Daily, Now);

        Assert.Equal(0, stats.FinishedGamesCount);
        Assert.Null(stats.WinRate);
        Assert.Equal(0, stats.CurrentStreak);
        Assert.Equal(0, stats.BestStreak);
        Assert.Empty(stats.WinsByTry);
        Assert.Null(stats.FavouriteOpening);
    }

    [Fact]
    public async Task GetPlayerStats_win_rate_is_zero_when_no_finished_game_was_won()
    {
        _statDataAccessMock.Setup(d => d.GetFinishedGameCounts(PlayerId, GameModes.Unlimited, Now))
            .ReturnsAsync(new GameCountsRow(3, 0));
        _statDataAccessMock.Setup(d => d.GetWinsByTriesForPlayer(PlayerId, GameModes.Unlimited)).ReturnsAsync([]);

        PlayerStatResponse stats = await CreateService().GetPlayerStats(_currentPlayer, GameModes.Unlimited, Now);

        Assert.Equal(0.0, stats.WinRate);
    }

    [Fact]
    public async Task GetPlayerStats_throws_when_player_has_no_id()
    {
        Player anonymous = new() { Id = null, PlayerUid = Guid.NewGuid() };

        await Assert.ThrowsAsync<AuthenticationException>(
            () => CreateService().GetPlayerStats(anonymous, GameModes.Daily, Now));
    }

    #endregion

    #region GetDailyStats

    [Fact]
    public async Task GetDailyStats_returns_null_when_the_player_has_no_daily_today()
    {
        _gameDataAccessMock.Setup(d => d.GetDailyGameForPlayerAtDate(Now, PlayerId))
            .ReturnsAsync((GameSession?)null);

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Null(stats);
        _statDataAccessMock.Verify(d => d.GetDailyWinsByTriesGlobal(It.IsAny<DateOnly>()), Times.Never);
    }

    [Theory]
    [InlineData(GameStates.Ongoing)]
    [InlineData(GameStates.Expired)]
    public async Task GetDailyStats_returns_null_when_the_daily_is_not_won(GameStates state)
    {
        SetupTodaysGame(tries: 3, state);

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Null(stats);
        _statDataAccessMock.Verify(d => d.GetDailyWinsByTriesGlobal(It.IsAny<DateOnly>()), Times.Never);
    }

    [Fact]
    public async Task GetDailyStats_hides_community_below_the_threshold()
    {
        SetupTodaysGame(tries: 3);
        SetupDistribution((2, 4), (3, 10), (4, 5)); // 19 players

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.NotNull(stats);
        Assert.Equal(Today, stats.Day);
        Assert.Equal(3, stats.PlayerTries);
        Assert.Null(stats.Community);
    }

    [Fact]
    public async Task GetDailyStats_shows_community_at_the_exact_threshold()
    {
        SetupTodaysGame(tries: 3);
        SetupDistribution((2, 3), (3, 5), (4, 8), (5, 4)); // 20 players

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.NotNull(stats?.Community);
        Assert.Equal(20, stats.Community.PlayerCount);
        Assert.Equal(
            [new TriesCountDTO(2, 3), new TriesCountDTO(3, 5), new TriesCountDTO(4, 8), new TriesCountDTO(5, 4)],
            stats.Community.TriesDistribution);
        _statDataAccessMock.Verify(d => d.GetDailyWinsByTriesGlobal(Today), Times.Once);
    }

    [Fact]
    public async Task GetDailyStats_percentile_counts_others_with_strictly_more_tries()
    {
        SetupTodaysGame(tries: 3);
        SetupDistribution((2, 3), (3, 5), (4, 8), (5, 4)); // 19 others, 12 with more tries

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Equal(12.0 / 19, stats!.Community!.Percentile, precision: 10);
    }

    [Fact]
    public async Task GetDailyStats_percentile_is_one_for_the_sole_best_player()
    {
        SetupTodaysGame(tries: 1);
        SetupDistribution((1, 1), (3, 19));

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Equal(1.0, stats!.Community!.Percentile);
    }

    [Fact]
    public async Task GetDailyStats_percentile_does_not_count_ties_as_beaten()
    {
        SetupTodaysGame(tries: 2);
        SetupDistribution((2, 3), (4, 17)); // 2 others tied, 17 beaten

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Equal(17.0 / 19, stats!.Community!.Percentile, precision: 10);
    }

    [Fact]
    public async Task GetDailyStats_percentile_is_zero_for_the_last_player()
    {
        SetupTodaysGame(tries: 5);
        SetupDistribution((2, 3), (3, 5), (4, 8), (5, 4));

        DailyStatResponse? stats = await CreateService().GetDailyStats(_currentPlayer, Now);

        Assert.Equal(0.0, stats!.Community!.Percentile);
    }

    [Fact]
    public async Task GetDailyStats_percentile_is_zero_when_the_player_is_alone()
    {
        SetupTodaysGame(tries: 4);
        SetupDistribution((4, 1));

        DailyStatResponse? stats = await CreateService(threshold: 1).GetDailyStats(_currentPlayer, Now);

        Assert.NotNull(stats?.Community);
        Assert.Equal(1, stats.Community.PlayerCount);
        Assert.Equal(0.0, stats.Community.Percentile);
    }

    [Fact]
    public async Task GetDailyStats_throws_when_player_has_no_id()
    {
        Player anonymous = new() { Id = null, PlayerUid = Guid.NewGuid() };

        await Assert.ThrowsAsync<AuthenticationException>(
            () => CreateService().GetDailyStats(anonymous, Now));
    }

    #endregion

    private void SetupTodaysGame(int tries, GameStates state = GameStates.Win)
    {
        GameSession session = new()
        {
            PlayerId = PlayerId,
            GameMode = GameModes.Daily,
            State = state,
            StartTime = Now.Date.AddHours(8),
            GameGuesses = Enumerable.Range(0, tries)
                .Select(i => new GameGuessStruct { MonsterCode = $"monster-{i}" })
                .ToList()
        };
        _gameDataAccessMock.Setup(d => d.GetDailyGameForPlayerAtDate(Now, PlayerId)).ReturnsAsync(session);
    }

    private void SetupDistribution(params (int Tries, int Count)[] rows)
    {
        _statDataAccessMock.Setup(d => d.GetDailyWinsByTriesGlobal(Today))
            .ReturnsAsync(rows.Select(r => new TriesCountRow(r.Tries, r.Count)).ToList());
    }
}
