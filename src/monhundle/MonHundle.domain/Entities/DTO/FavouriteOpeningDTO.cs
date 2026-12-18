using MonHundle.domain.Entities.DAL.Statistics;

namespace MonHundle.domain.Entities.DTO;

public record FavouriteOpeningDTO(
    string MonsterCode,
    int TimesUsed
)
{
    public static FavouriteOpeningDTO? ToDto(OpeningCountRow? openingCountRow)
    {
        if (openingCountRow == null) return null;
        
        return new FavouriteOpeningDTO(openingCountRow.MonsterCode, openingCountRow.OpeningCount);
    }
}