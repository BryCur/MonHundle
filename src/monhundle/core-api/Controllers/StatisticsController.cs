using System.ComponentModel.DataAnnotations;
using System.Security.Authentication;
using core_api.Filters;
using Microsoft.AspNetCore.Mvc;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Interfaces.Services;

namespace core_api.Controllers;

[ApiController]
[Route("stats")]
[ServiceFilter(typeof(ValidateUserFilter))]
public class StatisticsController(
    ILogger<StatisticsController> logger,
    IStatisticsService statService
): ControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType(typeof(PlayerStatResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PlayerStatResponse>> GetPersonalStatistics([FromQuery, Required] GameModes? mode)
    {
        if (mode is not GameModes.Daily)
        {
            return BadRequest("Only the daily mode is supported for now.");
        }
        
        Player player = HttpContext.Items["PlayerData"] as Player ?? throw new AuthenticationException();

        logger.LogInformation("player {playerId} request personal statistics for {mode} mode", player.Id, mode);
        var personalStats = await statService.GetPlayerStats(player, mode.Value, DateTime.UtcNow);
        return Ok(personalStats);
    }
    
    
    [HttpGet("daily/today")]
    [ProducesResponseType(typeof(DailyStatResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(string), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(string), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<DailyStatResponse>> GetDailyStatistics()
    {
        Player player = HttpContext.Items["PlayerData"] as Player ?? throw new AuthenticationException();

        logger.LogInformation("player {playerID} request daily statistics", player.PlayerUid);
        var dailyStats = await statService.GetDailyStats(player, DateTime.UtcNow);
        if (dailyStats == null)
        {
            logger.LogInformation("player {playerId} could not get daily statistics because they did not finish the game of the day", player.Id);
            return StatusCode(StatusCodes.Status403Forbidden, "Daily not finished yet.");
        }        
        
        return Ok(dailyStats);
    }
}