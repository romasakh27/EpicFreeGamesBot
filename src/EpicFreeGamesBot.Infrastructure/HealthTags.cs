namespace EpicFreeGamesBot.Infrastructure;

/// <summary>Теги проверок здоровья: <c>/health/ready</c> выполняет только проверки с тегом <see cref="Ready"/>.</summary>
public static class HealthTags
{
    public const string Ready = "ready";
}
