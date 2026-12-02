using Testcontainers.PostgreSql;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>
/// Поднимает PostgreSQL в Docker (Testcontainers) один раз на тестовый класс.
/// Если Docker недоступен, фикстура не падает, а сообщает причину через <see cref="UnavailableReason"/>:
/// тест решает сам — пропуститься локально или упасть в CI (см. <see cref="RequireDocker"/>).
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>Та же мажорная версия, что в compose.yaml.</summary>
    public const string Image = "postgres:18-alpine";

    private PostgreSqlContainer? _container;

    public string? UnavailableReason { get; private set; }

    public string ConnectionString =>
        _container?.GetConnectionString()
        ?? throw new InvalidOperationException($"PostgreSQL is not running: {UnavailableReason}");

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(Image).Build();
            await _container.StartAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception ex)
        {
            UnavailableReason = $"{ex.GetType().Name}: {ex.Message}";
            if (_container is not null)
            {
                await _container.DisposeAsync();
                _container = null;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>
    /// Без Docker: в CI (переменная CI=true, её выставляет GitHub Actions) — падение,
    /// локально — пропуск теста с объяснением.
    /// </summary>
    public void RequireDocker()
    {
        if (UnavailableReason is null)
        {
            return;
        }

        var message = $"Docker is required for integration tests. {UnavailableReason}";
        if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
        {
            Assert.Fail(message);
        }

        Assert.Skip(message);
    }
}
