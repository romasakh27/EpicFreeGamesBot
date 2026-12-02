using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace EpicFreeGamesBot.Application.Owner;

public enum ClaimResult
{
    /// <summary>Код не выдавался (Owner уже есть) — команда ведёт себя как неизвестная.</summary>
    NotActive,
    TooManyAttempts,
    InvalidCode,
    Success,
}

/// <summary>
/// Одноразовый код холодного старта (DESIGN.md §3.4). Живёт только в памяти процесса:
/// после перезапуска без Owner генерируется новый. После <see cref="MaxFailedAttempts"/> неверных
/// попыток аккаунт до перезапуска больше не может пробовать.
/// </summary>
public sealed class OwnerClaimCodeStore
{
    public const int MaxFailedAttempts = 5;
    public const int CodeLength = 8;

    // Без похожих символов (0/O, 1/I/L), чтобы код было удобно переписать из лога.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly Lock _sync = new();
    private readonly ConcurrentDictionary<long, int> _failedAttempts = new();
    private string? _code;

    public bool IsActive
    {
        get
        {
            lock (_sync)
            {
                return _code is not null;
            }
        }
    }

    public string Generate()
    {
        var code = RandomNumberGenerator.GetString(Alphabet, CodeLength);
        lock (_sync)
        {
            _code = code;
            _failedAttempts.Clear();
        }

        return code;
    }

    public void Invalidate()
    {
        lock (_sync)
        {
            _code = null;
        }
    }

    public ClaimResult TryConsume(long telegramId, string? candidate)
    {
        lock (_sync)
        {
            if (_code is null)
            {
                return ClaimResult.NotActive;
            }

            if (_failedAttempts.TryGetValue(telegramId, out var failed) && failed >= MaxFailedAttempts)
            {
                return ClaimResult.TooManyAttempts;
            }

            var normalized = (candidate ?? string.Empty).Trim().ToUpperInvariant();
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(normalized), Encoding.UTF8.GetBytes(_code)))
            {
                _failedAttempts.AddOrUpdate(telegramId, 1, (_, count) => count + 1);
                return ClaimResult.InvalidCode;
            }

            _code = null;
            _failedAttempts.Clear();
            return ClaimResult.Success;
        }
    }
}
