using Microsoft.EntityFrameworkCore;
using MonHundle.domain.Entities.DAL.Statistics;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Rules;

namespace MonHundle.database.DataAccessers;

public class StatisticsDataAccess(AppDbContext dbContext): IStatisticsDataAccess
{
    public Task<GameCountsRow> GetFinishedGameCounts(int playerId, GameModes mode, DateTime nowUtc)
    {
        DateTime expirationCutOff = GameLifecycle.GetExpirationCutoffDate(mode, nowUtc);
        
        return dbContext.Database.SqlQuery<GameCountsRow>($"""
            select 
                count(*) filter (where state in ('Win', 'Expired') or (start_time < {expirationCutOff}))::int as "Finished", 
                count(*) filter (where state = 'Win')::int as "Wins" 
            from game_sessions 
            where player_id = {playerId}
                and game_mode = {(int)mode}
        """).SingleAsync();
    }

    public Task<List<TriesCountRow>> GetWinsByTriesForPlayer(int playerId, GameModes mode)
    {
        return dbContext.Database.SqlQuery<TriesCountRow>($"""
            with victories_by_tries as (
                select
                    id,
                    json_array_length(game_data) as attemptCount
                from game_sessions
                where state = 'Win'
                and player_id = {playerId} and game_mode = {(int)mode}
            )
            select attemptCount as "TryLabel", count(*)::int as "Count"
            from victories_by_tries
            group by attemptCount
        """).ToListAsync();
    }

    public Task<List<TriesCountRow>> GetDailyWinsByTriesGlobal(DateOnly date)
    {
        return dbContext.Database.SqlQuery<TriesCountRow>($"""
            with victories_by_tries as (
                select
                    id,
                    json_array_length(game_data) as attemptCount
                from game_sessions
                where state = 'Win'
                and game_mode = 1 -- GameModes.Daily
                and start_time >= {date}::date and start_time < {date.AddDays(1)}::date
            )
            select attemptCount as "TryLabel", count(*)::int as "Count"
            from victories_by_tries
            group by attemptCount
        """).ToListAsync();
    }

    public Task<List<DateOnly>> GetWonDailyDays(int playerId) {
        return dbContext.Database.SqlQuery<DateOnly>($"""
            select distinct date(start_time) as "Value" from game_sessions
            where player_id = {playerId} 
              and game_mode = {(int)GameModes.Daily}
              and state = 'Win' 
        """).ToListAsync();
    }

    public Task<OpeningCountRow?> GetFavouriteDailyOpening(int playerId)
    {
        return dbContext.Database.SqlQuery<OpeningCountRow?>($"""
            with game_by_opening as (
                select 
                    id,
                    (game_data->0->>'MonsterCode') as opening,
                    start_time
                from game_sessions
                where json_array_length(game_data) > 0
                    and player_id = {playerId}
                    and game_mode = {(int)GameModes.Daily}
            ) 
            select opening as "MonsterCode", count(id)::int as "OpeningCount"
            from game_by_opening
            group by opening
            order by count(id) desc, max(start_time) desc, opening 
            limit 1
        """).FirstOrDefaultAsync();
    }
}