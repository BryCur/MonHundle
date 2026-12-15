using MonHundle.domain.Entities.DAL.Statistics;
using MonHundle.domain.Enums;

namespace MonHundle.domain.Interfaces.DataAccess;

public interface IStatisticsDataAccess
{
    Task<GameCountsRow> GetFinishedGameCounts(int playerId, GameModes mode, DateTime nowUtc);

    Task<List<TriesCountRow>> GetWinsByTries(int playerId, GameModes mode);

    Task<List<DateOnly>> GetWonDailyDays(int playerId);

    Task<OpeningCountRow?> GetFavouriteDailyOpening(int playerId);
}