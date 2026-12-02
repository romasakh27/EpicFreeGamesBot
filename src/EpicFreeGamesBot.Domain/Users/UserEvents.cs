using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Новая заявка (DESIGN.md §3.3): админам уходит уведомление с кнопками.</summary>
public sealed record UserRegistered(Guid UserId) : DomainEventBase;

/// <summary>Заявка одобрена: пользователю — приветствие и текущие раздачи.</summary>
public sealed record UserApproved(Guid UserId) : DomainEventBase;

/// <summary>Заявка отклонена: пользователю — уведомление.</summary>
public sealed record UserRejected(Guid UserId) : DomainEventBase;
