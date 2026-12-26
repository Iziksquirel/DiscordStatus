namespace DiscordStatus;

/// <summary>Where the place line is shown.</summary>
public enum Share { Everywhere, OnlyAreas, OnlyRootTowns }

/// <summary>What the player shares.</summary>
public readonly record struct Options(Share Share, bool ShowArea, bool ShowCharacter)
{
    /// <summary>The place line, or "" when the player doesn't share the kind of place they are in.</summary>
    public string Where(Place place) => Share switch
    {
        Share.OnlyAreas when place.Kind == PlaceKind.Town => "",
        Share.OnlyRootTowns when place.Kind != PlaceKind.Town => "",
        _ => place.Where(ShowArea),
    };
}
