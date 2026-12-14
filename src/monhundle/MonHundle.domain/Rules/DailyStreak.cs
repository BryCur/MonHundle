namespace MonHundle.domain.Rules;

public static class DailyStreak
{
    public const int DailyStreakGracePeriod = 0;
    private const int MaxDaysBetweenWins = DailyStreakGracePeriod + 1;
    public static StreakResult Compute(IEnumerable<DateOnly> wonDays, DateTime nowUtc)
    {
        int bestStreak = 0;
        int currentCounter = 0;
        DateOnly? previousDay = null;
        foreach (var wonDay in wonDays.Distinct().Order())
        {
            if (previousDay.HasValue && (wonDay.DayNumber - previousDay.Value.DayNumber) > MaxDaysBetweenWins)
            { // end of streak
                currentCounter = 1;
            } else
            { // start of the loop, or continuous streak
                currentCounter++;
            }
            
            bestStreak = Math.Max(bestStreak, currentCounter);
            previousDay = wonDay;
        }
        
        int currentStreak = 0;
        if (previousDay.HasValue && DateOnly.FromDateTime(nowUtc).DayNumber -  previousDay.Value.DayNumber <= MaxDaysBetweenWins)
        {
            currentStreak = currentCounter;
        }
        
        return new StreakResult(currentStreak, bestStreak);
    }
}

public record StreakResult(int Current, int Best);