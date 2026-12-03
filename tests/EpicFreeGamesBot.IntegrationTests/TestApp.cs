using EpicFreeGamesBot.Application.Abstractions;
using EpicFreeGamesBot.Domain.Games;
using EpicFreeGamesBot.Infrastructure;
using EpicFreeGamesBot.Infrastructure.Persistence;
using EpicFreeGamesBot.Infrastructure.Telegram;
using Mediator;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace EpicFreeGamesBot.IntegrationTests;

/// <summary>
/// Хост приложения для тестов: окружение Testing, без Quartz и без токена бота.
/// Telegram и Epic подменяются фейками, всё остальное (Mediator, EF, миграции, PostgreSQL) — настоящее.
/// </summary>
internal sealed class TestApp : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    private TestApp(WebApplicationFactory<Program> factory) => _factory = factory;

    public RecordingMessenger Messenger { get; } = new();

    public FakeEpicClient Epic { get; } = new();

    public RecordingEpicCheckScheduler Scheduler { get; } = new();

    public IServiceProvider Services => _factory.Services;

    /// <summary>Фейковый токен: им тесты подписывают initData Mini App. В Telegram с ним не ходим.</summary>
    public const string BotToken = "123456:integration-tests-fake-token";

    /// <summary>Адрес фронта Mini App для CORS.</summary>
    public const string MiniAppUrl = "https://miniapp.example/EpicFreeGamesBot/";

    public const string MiniAppOrigin = "https://miniapp.example";

    public static WebApplicationFactory<Program> CreateFactory(
        string connectionString,
        Action<IServiceCollection>? configureServices = null,
        string? botToken = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting($"ConnectionStrings:{DependencyInjection.PostgresConnectionStringName}", connectionString);
            builder.UseSetting(DependencyInjection.SchedulerEnabledKey, "false");
            builder.UseSetting($"{MiniAppOptions.SectionName}:Url", MiniAppUrl);
            if (botToken is not null)
            {
                builder.UseSetting($"{TelegramOptions.SectionName}:BotToken", botToken);
            }

            if (configureServices is not null)
            {
                builder.ConfigureTestServices(configureServices);
            }
        });

    /// <summary>Отдельная база в общем контейнере: EF создаст её при применении миграций.</summary>
    public static async Task<TestApp> StartAsync(PostgresFixture postgres)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"test_{Guid.NewGuid():N}",
        }.ConnectionString;

        TestApp? app = null;
        var factory = CreateFactory(connectionString, services =>
        {
            services.RemoveAll<IBotMessenger>();
            services.AddSingleton<IBotMessenger>(_ => app!.Messenger);
            services.RemoveAll<IEpicGamesClient>();
            services.AddSingleton<IEpicGamesClient>(_ => app!.Epic);
            services.RemoveAll<IEpicCheckScheduler>();
            services.AddSingleton<IEpicCheckScheduler>(_ => app!.Scheduler);

            // С токеном поднялся бы настоящий long polling — в тестах он не нужен.
            var polling = services.Single(service => service.ImplementationType == typeof(TelegramPollingService));
            services.Remove(polling);
        }, BotToken);
        app = new TestApp(factory);

        await app.Services.GetRequiredService<DatabaseReadiness>()
            .WaitAsync(TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        return app;
    }

    public HttpClient CreateClient() => _factory.CreateClient();

    public async Task SendAsync(ICommand command)
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, TestContext.Current.CancellationToken);
    }

    public async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public ValueTask DisposeAsync() => _factory.DisposeAsync();
}

/// <summary>Запоминает всё, что бот «отправил» в Telegram.</summary>
internal sealed class RecordingMessenger : IBotMessenger
{
    private readonly Lock _sync = new();
    private readonly List<SentMessage> _sent = [];
    private readonly List<(long ChatId, int MessageId, IReadOnlyList<IReadOnlyList<InlineButton>>? Buttons)> _edits = [];
    private readonly List<(string CallbackQueryId, string? Text)> _answers = [];
    private readonly List<(long ChatId, BotDocument Document)> _documents = [];
    private int _nextId = 1;

    public IReadOnlyList<(long ChatId, BotDocument Document)> Documents
    {
        get
        {
            lock (_sync)
            {
                return [.. _documents];
            }
        }
    }

    public Task SendDocumentAsync(long chatId, BotDocument document, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _documents.Add((chatId, document));
        }

        return Task.CompletedTask;
    }

    public IReadOnlyList<SentMessage> Sent
    {
        get
        {
            lock (_sync)
            {
                return [.. _sent];
            }
        }
    }

    public IReadOnlyList<(long ChatId, int MessageId, IReadOnlyList<IReadOnlyList<InlineButton>>? Buttons)> Edits
    {
        get
        {
            lock (_sync)
            {
                return [.. _edits];
            }
        }
    }

    public IReadOnlyList<(string CallbackQueryId, string? Text)> Answers
    {
        get
        {
            lock (_sync)
            {
                return [.. _answers];
            }
        }
    }

    public IReadOnlyList<SentMessage> To(long chatId) => Sent.Where(message => message.ChatId == chatId).ToList();

    public Task<int> SendAsync(long chatId, BotMessage message, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            var id = _nextId++;
            _sent.Add(new SentMessage(chatId, id, message));
            return Task.FromResult(id);
        }
    }

    public Task EditButtonsAsync(
        long chatId,
        int messageId,
        IReadOnlyList<IReadOnlyList<InlineButton>>? buttons,
        CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _edits.Add((chatId, messageId, buttons));
        }

        return Task.CompletedTask;
    }

    public Task AnswerButtonAsync(string callbackQueryId, string? text, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _answers.Add((callbackQueryId, text));
        }

        return Task.CompletedTask;
    }
}

internal sealed record SentMessage(long ChatId, int MessageId, BotMessage Message);

/// <summary>Управляемый источник раздач: тест задаёт текущие предложения или ошибку.</summary>
internal sealed class FakeEpicClient : IEpicGamesClient
{
    public IReadOnlyList<EpicGiveawayOffer> Offers { get; set; } = [];

    public bool Fail { get; set; }

    public Task<IReadOnlyList<EpicGiveawayOffer>> GetCurrentGiveawaysAsync(
        string country,
        string locale,
        CancellationToken cancellationToken) =>
        Fail
            ? throw new HttpRequestException("Epic is down (test)")
            : Task.FromResult(Offers);

    public static EpicGiveawayOffer Offer(string title, DateTime startsAt, TimeSpan duration) =>
        new(new EpicGameData(title, "ns-" + title, "id-" + title, title.ToLowerInvariant(), $"https://img/{title}.jpg"),
            startsAt,
            startsAt + duration);
}

/// <summary>Планировщик проверок Epic без Quartz: запоминает перепланировки и ручные запуски.</summary>
internal sealed class RecordingEpicCheckScheduler : IEpicCheckScheduler
{
    private readonly Lock _sync = new();
    private readonly List<TimeSpan> _reschedules = [];

    public int Triggered { get; private set; }

    public DateTime? NextCheck { get; set; }

    public IReadOnlyList<TimeSpan> Reschedules
    {
        get
        {
            lock (_sync)
            {
                return [.. _reschedules];
            }
        }
    }

    public bool IsEnabled => true;

    public Task<DateTime?> GetNextCheckAsync(CancellationToken cancellationToken) => Task.FromResult(NextCheck);

    public Task<bool> IsCheckRunningAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> TriggerNowAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            Triggered++;
        }

        return Task.FromResult(true);
    }

    public Task RescheduleAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _reschedules.Add(interval);
        }

        return Task.CompletedTask;
    }
}
