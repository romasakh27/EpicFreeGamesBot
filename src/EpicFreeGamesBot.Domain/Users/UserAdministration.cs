namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Итог действия админа над пользователем (DESIGN.md §3.2, §6.2).</summary>
public enum UserChangeResult
{
    /// <summary>Изменено.</summary>
    Changed,

    /// <summary>Уже было так — повтор безопасен.</summary>
    Unchanged,

    /// <summary>У того, кто действует, нет права на это действие.</summary>
    Forbidden,

    /// <summary>Такой переход не предусмотрен (например, вернуть заявку в Pending).</summary>
    InvalidTransition,
}
