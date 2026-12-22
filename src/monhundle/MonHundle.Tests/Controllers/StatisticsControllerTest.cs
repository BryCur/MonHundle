using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Interfaces.Services;
using MonHundle.Tests.Utils;
using Moq;

namespace MonHundle.Tests.Controllers;

public class StatisticsControllerTest : IClassFixture<WebApplicationWithMockFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _client;
    private readonly Mock<IStatisticsService> _statServiceMock;
    private readonly Mock<IPlayerDataAccess> _playerDataAccess;

    private readonly Player _currentPlayer = new()
    {
        Id = 1,
        PlayerUid = Guid.NewGuid()
    };

    public StatisticsControllerTest(WebApplicationWithMockFactory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        _playerDataAccess = factory.PlayerAccessMock;
        _statServiceMock = factory.StatisticsServiceMock;

        // the fixture (and its mocks) is shared by every test of the class: start each test from a clean mock
        _statServiceMock.Reset();

        _playerDataAccess.Setup(mock => mock.GetPlayer(It.IsAny<Guid>()))
            .ReturnsAsync(_currentPlayer);
    }

    private HttpRequestMessage GetRequestWithAuthHeader(string uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Add("Authorization", $"Bearer {_currentPlayer.PlayerUid}");
        return request;
    }

    #region GET /stats/me

    [Fact]
    public async Task GetPersonalStatistics_returns_the_daily_stats_of_the_player()
    {
        var expected = new PlayerStatResponse(
            GameModes.Daily, 4, 3, 0.75, 2, 5,
            [new TriesCountDTO(2, 1), new TriesCountDTO(4, 2)],
            new FavouriteOpeningDTO("arkveld", 3));
        _statServiceMock
            .Setup(s => s.GetPlayerStats(
                It.Is<Player>(p => p.Id == _currentPlayer.Id), GameModes.Daily, It.IsAny<DateTime>()))
            .ReturnsAsync(expected);

        var response = await _client.SendAsync(GetRequestWithAuthHeader("/stats/me?mode=Daily"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<PlayerStatResponse>(await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(body);
        Assert.Equal(expected with { WinsByTry = body.WinsByTry }, body);
        Assert.Equal(expected.WinsByTry, body.WinsByTry);
    }

    [Fact]
    public async Task GetPersonalStatistics_accepts_the_numeric_value_of_the_mode()
    {
        _statServiceMock
            .Setup(s => s.GetPlayerStats(It.IsAny<Player>(), GameModes.Daily, It.IsAny<DateTime>()))
            .ReturnsAsync(new PlayerStatResponse(GameModes.Daily, 0, 0, null, 0, 0, [], null));

        var response = await _client.SendAsync(GetRequestWithAuthHeader($"/stats/me?mode={(int)GameModes.Daily}"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetPersonalStatistics_passes_the_current_utc_time_to_the_service()
    {
        DateTime? receivedNow = null;
        _statServiceMock
            .Setup(s => s.GetPlayerStats(It.IsAny<Player>(), GameModes.Daily, It.IsAny<DateTime>()))
            .Callback<Player, GameModes, DateTime>((_, _, now) => receivedNow = now)
            .ReturnsAsync(new PlayerStatResponse(GameModes.Daily, 0, 0, null, 0, 0, [], null));
        DateTime before = DateTime.UtcNow;

        await _client.SendAsync(GetRequestWithAuthHeader("/stats/me?mode=Daily"));

        Assert.NotNull(receivedNow);
        Assert.Equal(DateTimeKind.Utc, receivedNow.Value.Kind);
        Assert.InRange(receivedNow.Value, before, DateTime.UtcNow);
    }

    [Theory]
    [InlineData("/stats/me?mode=Unlimited")]
    [InlineData("/stats/me?mode=0")]
    [InlineData("/stats/me?mode=5")]      // binds to an undefined enum value
    [InlineData("/stats/me?mode=foo")]    // binding error
    [InlineData("/stats/me")]             // mode is required
    public async Task GetPersonalStatistics_rejects_unsupported_or_missing_mode(string uri)
    {
        var response = await _client.SendAsync(GetRequestWithAuthHeader(uri));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _statServiceMock.Verify(
            s => s.GetPlayerStats(It.IsAny<Player>(), It.IsAny<GameModes>(), It.IsAny<DateTime>()), Times.Never);
    }

    [Fact]
    public async Task GetPersonalStatistics_requires_an_authenticated_player()
    {
        var response = await _client.GetAsync("/stats/me?mode=Daily");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        _statServiceMock.Verify(
            s => s.GetPlayerStats(It.IsAny<Player>(), It.IsAny<GameModes>(), It.IsAny<DateTime>()), Times.Never);
    }

    #endregion

    #region GET /stats/daily/today

    [Fact]
    public async Task GetDailyStatistics_returns_the_stats_of_the_day()
    {
        var expected = new DailyStatResponse(
            new DateOnly(2026, 12, 10), 3,
            new DailyCommunityStatsDTO(20, [new TriesCountDTO(3, 20)], 0.0));
        _statServiceMock
            .Setup(s => s.GetDailyStats(It.Is<Player>(p => p.Id == _currentPlayer.Id), It.IsAny<DateTime>()))
            .ReturnsAsync(expected);

        var response = await _client.SendAsync(GetRequestWithAuthHeader("/stats/daily/today"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<DailyStatResponse>(await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(body?.Community);
        Assert.Equal(expected.Day, body.Day);
        Assert.Equal(expected.PlayerTries, body.PlayerTries);
        Assert.Equal(20, body.Community.PlayerCount);
        Assert.Equal(0.0, body.Community.Percentile);
        Assert.Equal(expected.Community!.TriesDistribution, body.Community.TriesDistribution);
    }

    [Fact]
    public async Task GetDailyStatistics_returns_the_stats_without_community_under_the_threshold()
    {
        _statServiceMock
            .Setup(s => s.GetDailyStats(It.IsAny<Player>(), It.IsAny<DateTime>()))
            .ReturnsAsync(new DailyStatResponse(new DateOnly(2026, 12, 10), 3, null));

        var response = await _client.SendAsync(GetRequestWithAuthHeader("/stats/daily/today"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<DailyStatResponse>(await response.Content.ReadAsStringAsync(), JsonOptions);
        Assert.NotNull(body);
        Assert.Null(body.Community);
    }

    [Fact]
    public async Task GetDailyStatistics_is_forbidden_while_the_daily_is_not_won()
    {
        _statServiceMock
            .Setup(s => s.GetDailyStats(It.IsAny<Player>(), It.IsAny<DateTime>()))
            .ReturnsAsync((DailyStatResponse?)null);

        var response = await _client.SendAsync(GetRequestWithAuthHeader("/stats/daily/today"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Daily not finished yet.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetDailyStatistics_requires_an_authenticated_player()
    {
        var response = await _client.GetAsync("/stats/daily/today");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        _statServiceMock.Verify(s => s.GetDailyStats(It.IsAny<Player>(), It.IsAny<DateTime>()), Times.Never);
    }

    #endregion
}
