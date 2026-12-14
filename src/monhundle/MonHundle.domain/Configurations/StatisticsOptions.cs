namespace MonHundle.domain.Configurations;

public class StatisticsOptions
{
    public const string SectionName = "Statistics";
    public int MinPlayersForComparison { get; init; } = 20;
}