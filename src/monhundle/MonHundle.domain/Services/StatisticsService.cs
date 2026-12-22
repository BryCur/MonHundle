using System.Security.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MonHundle.domain.Configurations;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.Statistics;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Interfaces.Services;
using MonHundle.domain.Rules;

namespace MonHundle.domain.Services;

public class StatisticsService(
    ILogger<StatisticsService> logger, 
    IStatisticsDataAccess statDataAccess, 
    IGameDataAccess gameDataAccess, 
    IOptions<StatisticsOptions> options
) : IStatisticsService
{
    public async Task<PlayerStatResponse> GetPlayerStats(Player player, GameModes mode, DateTime nowUtc)
    {
        if (player.Id is null)
        {
            throw new AuthenticationException("Player Id is null");
        }
        
        GameCountsRow finishedGamesCount = await statDataAccess.GetFinishedGameCounts(player.Id.Value, mode, nowUtc);
        StreakResult? playerStreak = mode == GameModes.Daily ? DailyStreak.Compute(await statDataAccess.GetWonDailyDays(player.Id.Value), nowUtc) : null;
        List<TriesCountRow> winsByTry = await statDataAccess.GetWinsByTriesForPlayer(player.Id.Value, mode);
        OpeningCountRow? opening = mode == GameModes.Daily ? await statDataAccess.GetFavouriteDailyOpening(player.Id.Value) : null;
        
        return new PlayerStatResponse(
            mode,
            finishedGamesCount.Finished,
            finishedGamesCount.Wins,
            finishedGamesCount.Finished == 0 ? null : (double)finishedGamesCount.Wins / (double)finishedGamesCount.Finished,
            playerStreak?.Current,
            playerStreak?.Best,
            winsByTry.Select(tcr => new TriesCountDTO(tcr.TryLabel, tcr.Count)).ToList(),
            FavouriteOpeningDTO.ToDto(opening)
        );
    }

    public async Task<DailyStatResponse?> GetDailyStats(Player player, DateTime nowUtc)
    {
        if (player.Id is null) { throw new AuthenticationException("Player Id is null"); }
        
        DateOnly today = DateOnly.FromDateTime(nowUtc);
        
        var todaysGame = await gameDataAccess.GetDailyGameForPlayerAtDate(nowUtc, player.Id.Value);
        if (todaysGame is null || todaysGame.State != GameStates.Win)
        {
            return null;
        }

        var dailyStats = await statDataAccess.GetDailyWinsByTriesGlobal(today);
        int playerCount = dailyStats.Sum(row => row.Count);

        DailyCommunityStatsDTO? communityStats = null;
        if (playerCount >= options.Value.MinPlayersForComparison)
        {
            var triesDistrib = dailyStats.Select(tcr => new TriesCountDTO(tcr.TryLabel, tcr.Count)).ToList();
            double percentile = (double)triesDistrib.Where(row => row.TryLabel > todaysGame.GameGuesses.Count).Sum(row => row.Count) / Math.Max(1.0, playerCount - 1);
            communityStats = new DailyCommunityStatsDTO(playerCount, triesDistrib, percentile);
        }
        
        return new DailyStatResponse(
            today, 
            todaysGame.GameGuesses.Count, 
            communityStats    
            );
    }
}