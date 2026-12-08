using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;
using MonHundle.domain.Interfaces.DataAccess;
using MonHundle.IntegrationTests.Fixtures;

namespace MonHundle.IntegrationTests.DataAccessers;

[Collection(DatabaseCollection.Name)]
public class PlayerDataAccessTests(PostgresDatabaseFixture fixture) : DataAccessTestBase(fixture)
{
    [Fact]
    public async Task InsertPlayer_then_GetPlayer_returns_the_inserted_player()
    {
        using IServiceScope scope = Fixture.CreateScope();
        IPlayerDataAccess dataAccess = scope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
        Guid playerUid = Guid.NewGuid();

        await dataAccess.InsertPlayer(new Player
        {
            PlayerUid = playerUid,
            JsonPreferences = new PlayerPreferencesStruct
            {
                tableVisualAid = true,
                gameList = ["MHWilds"]
            }
        });

        Player? stored = await dataAccess.GetPlayer(playerUid);

        stored.Should().NotBeNull();
        stored!.PlayerUid.Should().Be(playerUid);
        stored.JsonPreferences.Should().NotBeNull();
        stored.JsonPreferences!.Value.tableVisualAid.Should().BeTrue();
        stored.JsonPreferences.Value.gameList.Should().BeEquivalentTo(["MHWilds"]);
    }

    [Fact]
    public async Task GetPlayer_returns_null_when_the_player_does_not_exist()
    {
        using IServiceScope scope = Fixture.CreateScope();
        IPlayerDataAccess dataAccess = scope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();

        Player? result = await dataAccess.GetPlayer(Guid.NewGuid());

        result.Should().BeNull();
    }

    [Fact]
    public async Task UpdatePlayer_is_immediately_reflected_by_a_fresh_GetPlayer_read()
    {
        Guid playerUid = Guid.NewGuid();
        int playerId;

        using (IServiceScope insertScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = insertScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            Player player = new()
            {
                PlayerUid = playerUid,
                JsonPreferences = new PlayerPreferencesStruct { tableVisualAid = false, gameList = [] }
            };
            await dataAccess.InsertPlayer(player);
            playerId = player.Id!.Value;

            await dataAccess.GetPlayer(playerUid); // primes the second-level cache entry for this guid
        }

        using (IServiceScope updateScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = updateScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            await dataAccess.UpdatePlayer(new Player
            {
                Id = playerId,
                PlayerUid = playerUid,
                JsonPreferences = new PlayerPreferencesStruct { tableVisualAid = true, gameList = ["MHRS"] }
            });
        }

        using (IServiceScope readScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = readScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            Player afterUpdate = (await dataAccess.GetPlayer(playerUid))!;

            afterUpdate.JsonPreferences!.Value.tableVisualAid.Should()
                .BeTrue("the second-level cache is auto-invalidated by SaveChanges, so this should reflect the update");
        }
    }

    [Fact]
    public async Task CreatedAt_is_persisted_and_kept_when_a_loaded_player_is_updated()
    {
        Guid playerUid = Guid.NewGuid();
        DateTime createdAt = new DateTime(2026, 11, 1, 8, 30, 0, DateTimeKind.Utc);

        using (IServiceScope insertScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = insertScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            await dataAccess.InsertPlayer(new Player { PlayerUid = playerUid, LastConnection = createdAt, CreatedAt = createdAt });
        }

        using (IServiceScope updateScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = updateScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            Player loaded = (await dataAccess.GetPlayer(playerUid))!;
            loaded.CreatedAt.Should().BeCloseTo(createdAt, TimeSpan.FromMilliseconds(1));

            loaded.LastConnection = createdAt.AddDays(3); // same flow as AuthPlayer for a returning player
            await dataAccess.UpdatePlayer(loaded);
        }

        using (IServiceScope readScope = Fixture.CreateScope())
        {
            IPlayerDataAccess dataAccess = readScope.ServiceProvider.GetRequiredService<IPlayerDataAccess>();
            Player afterUpdate = (await dataAccess.GetPlayer(playerUid))!;

            afterUpdate.CreatedAt.Should().BeCloseTo(createdAt, TimeSpan.FromMilliseconds(1));
            afterUpdate.LastConnection.Should().BeCloseTo(createdAt.AddDays(3), TimeSpan.FromMilliseconds(1));
        }
    }
}
