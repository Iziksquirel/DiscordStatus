namespace DiscordStatus;

/// <summary>Where the place line is shown.</summary>
public enum Share { Everywhere, OnlyAreas, OnlyRootTowns }

/// <summary>What the player shares.</summary>
public readonly record struct Options(Share Share, bool ShowArea, bool ShowCharacter)
{
    /// <summary>The place line. A kind of place that the player doesn't share reads "Δ: Area Hidden".</summary>
    public string Where(Place place) => Share switch
    {
        Share.OnlyAreas when place.Kind == PlaceKind.Town => place.Hidden(),
        Share.OnlyRootTowns when place.Kind is PlaceKind.Area or PlaceKind.Dungeon => place.Hidden(),
        _ => place.Where(ShowArea),
    };
}
