namespace EpicFreeGamesBot.Application.Bot;

/// <summary>Действие кнопки (DESIGN.md §4.2).</summary>
public enum ButtonAction
{
    /// <summary>Кнопка-подпись без действия.</summary>
    Noop,
    AddToCollection,
    Ignore,
    ClearStatus,
    Approve,
    Reject,
}

/// <summary>
/// Формат <c>callback_data</c>: <c>префикс:guid</c>, укладывается в 64 байта.
/// c — в коллекцию, i — игнорировать, u — отменить (gameId); ap / rj — одобрить / отклонить (userId); x — без действия.
/// </summary>
public static class CallbackData
{
    public const string Noop = "x";

    private static readonly Dictionary<ButtonAction, string> Prefixes = new()
    {
        [ButtonAction.AddToCollection] = "c",
        [ButtonAction.Ignore] = "i",
        [ButtonAction.ClearStatus] = "u",
        [ButtonAction.Approve] = "ap",
        [ButtonAction.Reject] = "rj",
    };

    private static readonly Dictionary<string, ButtonAction> Actions =
        Prefixes.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static string Build(ButtonAction action, Guid id)
    {
        if (action == ButtonAction.Noop)
        {
            return Noop;
        }

        return $"{Prefixes[action]}:{id:N}";
    }

    public static bool TryParse(string? data, out ButtonAction action, out Guid id)
    {
        action = ButtonAction.Noop;
        id = Guid.Empty;

        if (string.IsNullOrEmpty(data))
        {
            return false;
        }

        if (data == Noop)
        {
            return true;
        }

        var separator = data.IndexOf(':');
        if (separator <= 0
            || !Actions.TryGetValue(data[..separator], out var parsedAction)
            || !Guid.TryParse(data[(separator + 1)..], out var parsedId))
        {
            return false;
        }

        action = parsedAction;
        id = parsedId;
        return true;
    }

    public static bool IsGameAction(ButtonAction action) =>
        action is ButtonAction.AddToCollection or ButtonAction.Ignore or ButtonAction.ClearStatus;

    public static bool IsModerationAction(ButtonAction action) =>
        action is ButtonAction.Approve or ButtonAction.Reject;
}
