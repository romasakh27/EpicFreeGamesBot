using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.Users;

/// <summary>Новая заявка (DESIGN.md §3.3): админам уходит уведомление с кнопками.</summary>
public sealed record UserRegistered(Guid UserId) : DomainEventBase;

/// <summary>Заявка одобрена: пользователю — приветствие и текущие раздачи.</summary>
public sealed record UserApproved(Guid UserId) : DomainEventBase;

/// <summary>Заявка отклонена: пользователю — уведомление.</summary>
public sealed record UserRejected(Guid UserId) : DomainEventBase;

/// <summary>Админ снял блокировку: пользователю — сообщение, что доступ восстановлен.</summary>
public sealed record UserUnblocked(Guid UserId) : DomainEventBase;

/// <summary>Owner выдал или снял роль Admin: пользователю — сообщение о новой роли.</summary>
public sealed record UserRoleChanged(Guid UserId, UserRole Role) : DomainEventBase;
