using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Games;

/// <summary>
/// Игра в общем справочнике (корень агрегата, DESIGN.md §6.1). Одна запись на игру для всех пользователей.
/// Игра из Epic опознаётся по паре (EpicNamespace, EpicId); без неё — по <see cref="NormalizedTitle"/>.
/// </summary>
public sealed class Game : Entity, IAggregateRoot
{
    public const int MaxTitleLength = 512;

    private Game() { }

    public string Title { get; private set; } = null!;

    public string NormalizedTitle { get; private set; } = null!;

    public string? EpicNamespace { get; private set; }

    public string? EpicId { get; private set; }

    public string? PageSlug { get; private set; }

    public string? ImageUrl { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public bool HasEpicId => EpicNamespace is not null && EpicId is not null;

    public static Game FromEpic(EpicGameData data, DateTime now)
    {
        var game = new Game { CreatedAt = now };
        game.ApplyEpicData(data);
        return game;
    }

    /// <summary>
    /// Игра из импорта Excel (DESIGN.md §4.5): только название и, если была ссылка, slug страницы в магазине.
    /// Epic-id допишет первая раздача этой игры (сопоставление по названию, §5.2).
    /// </summary>
    public static Game FromImport(string title, string? pageSlug, DateTime now)
    {
        var game = new Game { CreatedAt = now, PageSlug = NormalizeSlug(pageSlug) };
        game.SetTitle(title);
        if (game.NormalizedTitle.Length == 0)
        {
            throw new DomainException("Game title must contain letters or digits.");
        }

        return game;
    }

    /// <summary>Запомнить slug из ссылки импорта, если своего ещё нет (данные Epic не перезаписываются).</summary>
    public void AttachSlug(string pageSlug) => PageSlug ??= NormalizeSlug(pageSlug);

    /// <summary>
    /// Обновить данные из Epic: название, slug и постер могут меняться; у игры, найденной по названию
    /// (например, после импорта), дописывается Epic-id — так связываются импорт и раздачи (DESIGN.md §5.2).
    /// </summary>
    public void ApplyEpicData(EpicGameData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        SetTitle(data.Title);
        EpicNamespace = data.Namespace;
        EpicId = data.Id;
        PageSlug = data.PageSlug ?? PageSlug;
        ImageUrl = data.ImageUrl ?? ImageUrl;
    }

    private void SetTitle(string title)
    {
        var trimmed = title.Trim();
        if (trimmed.Length == 0)
        {
            throw new DomainException("Game title is required.");
        }

        Title = trimmed.Length <= MaxTitleLength ? trimmed : trimmed[..MaxTitleLength];
        NormalizedTitle = TitleNormalizer.Normalize(Title);
    }

    private static string? NormalizeSlug(string? slug) =>
        string.IsNullOrWhiteSpace(slug) ? null : slug.Trim().ToLowerInvariant();
}

/// <summary>Данные игры, полученные из Epic.</summary>
public sealed record EpicGameData(string Title, string Namespace, string Id, string? PageSlug, string? ImageUrl);
