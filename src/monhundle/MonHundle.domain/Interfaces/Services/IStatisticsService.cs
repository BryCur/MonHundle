using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;

namespace MonHundle.domain.Interfaces.Services;

public interface IStatisticsService
{
    Task<PlayerStatResponse> GetPlayerStats(Player player, GameModes mode, DateTime nowUtc);
    Task<DailyStatResponse?> GetDailyStats(Player player, DateTime nowUtc);
}