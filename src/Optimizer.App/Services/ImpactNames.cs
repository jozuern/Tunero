namespace Optimizer.App.Services;

/// <summary>
/// The impact scale in words, beside its five bars: a number alone said nothing to somebody who did not know that it goes up
/// to 5. The scale itself stays as it is (0 to 5).
/// </summary>
public static class ImpactNames
{
    public static string Of(int rating, bool disputed = false) => Loc.Instance[KeyOf(rating, disputed)];

    internal static string KeyOf(int rating, bool disputed = false) => rating switch
    {
        <= 0 => "Impact_None",
        _ when disputed => "Impact_Disputed",
        1 => "Impact_Small",
        2 => "Impact_Noticeable",
        _ => "Impact_Large",
    };
}
