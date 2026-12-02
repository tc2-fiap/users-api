namespace FiapGames.Shared.Infrastructure;

/// <summary>
/// Makes text typed by a user safe to embed in a SQL LIKE / ILIKE pattern. Without it, a search for "%" or "_" is a
/// wildcard and matches everything (a LIKE-wildcard injection, notes.md 110). Pair it with the escape character "\\":
/// <c>EF.Functions.ILike(column, $"%{LikePattern.Escape(text)}%", LikePattern.EscapeCharacter)</c>.
/// Duplicated per service on purpose, like the rest of the shared kernel (notes.md 21).
/// </summary>
public static class LikePattern
{
    public const string EscapeCharacter = "\\";

    public static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
