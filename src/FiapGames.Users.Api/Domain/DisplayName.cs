namespace FiapGames.Users.Api.Domain;

/// <summary>Turns a registered name into what other users get to see: the first name and the initial of the last one.</summary>
public static class DisplayName
{
    public const string Fallback = "Jogador";

    /// <example>"Ana Maria Souza" becomes "Ana S."; "Ana" stays "Ana"; blank becomes "Jogador".</example>
    public static string Mask(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return Fallback;
        if (parts.Length == 1)
            return parts[0];

        var initial = parts[^1][0];
        return char.IsLetter(initial) ? $"{parts[0]} {char.ToUpperInvariant(initial)}." : parts[0];
    }
}
