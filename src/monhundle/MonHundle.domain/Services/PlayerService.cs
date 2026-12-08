using Microsoft.Extensions.Logging;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Entities.DTO;
using MonHundle.domain.Enums;
using MonHundle.domain.Exceptions.DAL;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.domain.Interfaces.Services;
using MonHundle.domain.Rules;

namespace MonHundle.domain.Services;

public class PlayerService(
    ILogger<PlayerService> logger, 
    IPlayerDataAccess playerDataAccess,
    IGameDataAccess gameDataAccess
): IPlayerService {
    public async Task<Guid> AuthPlayer(string? playerUid)
    {
        if (!Guid.TryParse(playerUid, out Guid pUid))
        {
            return await CreateNewPlayer();
        }

        Player? player = await playerDataAccess.GetPlayer(pUid);

        if (player is null)
        {
            logger.LogInformation("Player {playerId} not recognised, issuing a fresh identity", playerUid);
            return await CreateNewPlayer();
        }

        logger.LogInformation("Player {playerId} returning, refreshing last connection", playerUid);
        player.LastConnection = DateTime.UtcNow;
        await playerDataAccess.UpdatePlayer(player);

        return player.PlayerUid;
    }

    private async Task<Guid> CreateNewPlayer()
    {
        logger.LogInformation("Creating a new player identity");
        DateTime now = DateTime.UtcNow;
        Player player = new Player
        {
            PlayerUid = Guid.NewGuid(), 
            LastConnection = now, 
            CreatedAt = now
        };
        await playerDataAccess.InsertPlayer(player);

        return player.PlayerUid;
    }

    public async Task<bool> CheckPlayerExists(Guid playerUid)
    {
        return await playerDataAccess.GetPlayer(playerUid) != null;
    }

    public async Task<PlayerProfileResponse> GetPlayerProfile(Guid playerUid)
    {
        Player? player = await playerDataAccess.GetPlayer(playerUid);
        if (player is null || player.Id is null)
        {
            throw new DataNotFoundException($"Player {playerUid} not found");
        }
        
        List<GameSession> ongoingUnlimitedGames = await gameDataAccess.GetOngoingUnlimitedGamesForPlayer(player.Id.Value);
        GameSession? latestUnlimited = await EnsureGameIsPlayable(ongoingUnlimitedGames.MaxBy(gs => gs.StartTime));
        GameSession? ongoingDaily = await EnsureGameIsPlayable(
            await gameDataAccess.GetDailyGameForPlayerAtDate(DateTime.UtcNow, player.Id!.Value)
        );

        return new PlayerProfileResponse(
            PlayerPreferencesDTO.FromStruct(player.JsonPreferences),
            ongoingDaily?.GameUid.ToString() ?? null,
            latestUnlimited?.GameUid.ToString() ?? null
        );
    }

    public async Task UpdateUserPreferences(Guid playerUid, UpdatePreferencesBody updatedPreferences)
    {
        Player? player = await playerDataAccess.GetPlayer(playerUid);
        if (player is null)
        {
            throw new DataNotFoundException($"Player {playerUid} not found");
        }

        PlayerPreferencesStruct reference;
        if (player.JsonPreferences is null)
        {
            reference = new PlayerPreferencesStruct() { gameList = [] };
        }
        else
        {
            reference = player.JsonPreferences.Value;
        }

        reference.version = PlayerPreferencesStruct.CurrentVersion;
        reference.tableVisualAid = updatedPreferences.tableVisualAid ?? reference.tableVisualAid;
        reference.gameList = updatedPreferences.gameList ?? reference.gameList ?? [];
        reference.theme = updatedPreferences.theme ?? reference.theme;
        reference.preferredLanguage = updatedPreferences.preferredLanguage ?? reference.preferredLanguage;

        player.JsonPreferences = reference;
        await playerDataAccess.UpdatePlayer(player);
    }
    
    private async Task<GameSession?> EnsureGameIsPlayable(GameSession? gameSession)
    {
        if (gameSession is null)
        {
            return null;
        }
        
        if (GameLifecycle.ApplyExpiration(gameSession, DateTime.UtcNow))
        {
            await gameDataAccess.SaveGame(gameSession);
        }

        return gameSession.State == GameStates.Expired ? null : gameSession;
    }
}