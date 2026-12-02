namespace EpicFreeGamesBot.Domain.SeedWork;

/// <summary>Нарушение доменного правила (инварианта).</summary>
public sealed class DomainException(string message) : Exception(message);
