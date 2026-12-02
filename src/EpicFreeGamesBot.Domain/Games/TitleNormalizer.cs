using System.Text;

namespace EpicFreeGamesBot.Domain.Games;

/// <summary>
/// Нормализация названия для сопоставления игр без Epic-id (DESIGN.md §5.2):
/// нижний регистр, без ™ ® ©, пунктуация → пробел, повторные пробелы схлопнуты, края обрезаны.
/// </summary>
public static class TitleNormalizer
{
    public static string Normalize(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        var builder = new StringBuilder(title.Length);
        var pendingSpace = false;

        foreach (var symbol in title.ToLowerInvariant())
        {
            if (symbol is '™' or '®' or '©')
            {
                continue;
            }

            if (char.IsLetterOrDigit(symbol))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(symbol);
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }
}
