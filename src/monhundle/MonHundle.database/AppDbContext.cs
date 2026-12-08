using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MonHundle.database.Converters;
using MonHundle.domain.Entities.DAL;
using MonHundle.domain.Entities.DAL.JsonStructs;

namespace MonHundle.database;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<GameTitle> Games { get; init; }
    public DbSet<GuessableMonsterData> GuessableMonsters { get; init; }
    public DbSet<GameSession> GameSessions { get; init; }
    public DbSet<Player> Players { get; init; }
    public DbSet<DailyMonsterData> DailyMonsters { get; init; }
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<GuessableMonsterData>()
            .HasKey(m => m.MonsterId);
        
        modelBuilder
            .Entity<GameTitle>()
            .HasKey(gt => gt.Id);

        modelBuilder
            .Entity<GameSession>()
            .HasKey(gs => gs.Id);
        modelBuilder
            .Entity<GameSession>()
            .Property(gs => gs.State).HasConversion<string>();

        modelBuilder
            .Entity<Player>()
            .HasKey(p => p.Id);
        
        modelBuilder.Entity<Player>()
            .Property(p => p.JsonPreferences)
            .HasColumnType("json")
            .HasColumnName("preferences")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonSerializerOptions.Default),
                v => JsonSerializer.Deserialize<PlayerPreferencesStruct>(v, JsonSerializerOptions.Default)
            );
            

        modelBuilder
            .Entity<DailyMonsterData>()
            .HasOne<GuessableMonsterData>(dm => dm.monsterData)
            .WithMany()
            .HasForeignKey(dm => dm.MonsterId);
    }
    
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTime>()
            .HaveConversion<DateTimeUtcKindConverter>();
    }
}