using System.Net;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.Application.Bot;

/// <summary>Все тексты бота в одном месте (интерфейс только на русском, DESIGN.md §1).</summary>
public static class BotTexts
{
    public const string FreeGamesButton = "🎮 Что сейчас бесплатно";

    /// <summary>Кнопка меню бота, открывающая Mini App.</summary>
    public const string MiniAppButton = "Коллекция";

    private const string MiniAppHint =
        "Коллекция, игнор и все прошлые раздачи — в приложении: кнопка «" + MiniAppButton + "» слева от поля ввода.";

    public const string PrivateBotPending =
        "Это частный бот. Ваша заявка на рассмотрении — до одобрения администратором пользоваться ботом нельзя.";

    public const string Rejected = "Ваша заявка отклонена.";

    public const string Blocked = "Доступ закрыт.";

    public const string RegistrationClosed = "Это частный бот. Приём заявок сейчас закрыт.";

    public const string Maintenance = "Бот временно недоступен. Попробуйте позже.";

    public const string Unknown = "Не понимаю. Список команд — /help";

    public const string NoGiveaways = "Сейчас бесплатных раздач нет. Я пришлю сообщение, как только они появятся.";

    public const string Approved =
        "🎉 Ваша заявка одобрена! Добро пожаловать в Epic Free Games Bot.\n\n" +
        "Я буду присылать новые бесплатные раздачи Epic Games Store. Под каждой — кнопки " +
        "«В коллекцию» и «Игнорировать»: о таких играх я больше не напомню.";

    public const string Welcome =
        "Привет! Я присылаю бесплатные раздачи Epic Games Store, как только они появляются.\n\n" +
        "Нажмите «" + FreeGamesButton + "», чтобы посмотреть текущие.\n" +
        MiniAppHint + "\n\nВсе команды — /help";

    public const string Help =
        "<b>Команды</b>\n" +
        "/free — что сейчас раздают бесплатно\n" +
        "/help — эта справка\n\n" +
        "Под уведомлением о раздаче есть кнопки «➕ В коллекцию» и «🚫 Игнорировать»: " +
        "о таких играх я больше не напоминаю.\n\n" +
        MiniAppHint;

    public const string OwnerClaimed =
        "👑 Готово: вы владелец бота. Новые заявки будут приходить вам сюда.";

    public const string ClaimInvalid = "Неверный код.";

    public const string NotEnoughRights = "Недостаточно прав.";

    public const string UserNotFound = "Пользователь не найден.";

    public const string GameNotFound = "Игра не найдена.";

    public const string AddedToCollection = "Добавлено в коллекцию";

    public const string IgnoredGame = "Игра будет игнорироваться";

    public const string StatusCleared = "Отменено";

    public const string InCollectionLabel = "✅ В коллекции";

    public const string IgnoredLabel = "🚫 Игнорируется";

    public const string EpicRecovered = "✅ Проверка Epic восстановлена.";

    public const string Unblocked = "🔓 Доступ к боту восстановлен.";

    public const string AdminGranted = "🛡 Вам выдана роль администратора. Админ-панель — во вкладке «Админка» в Mini App.";

    public const string AdminRevoked = "Роль администратора снята.";

    /// <summary>Подпись к шаблону Excel (HTML).</summary>
    public const string ExcelTemplateCaption =
        "📄 <b>Шаблон для импорта</b>\n" +
        "Одна игра — одна строка. «Название» обязательно, «Ссылка на Epic» — по желанию, " +
        "«Статус» — «Коллекция» (если пусто) или «Игнор».\n" +
        "Заполните и загрузите файл в Mini App: Профиль → Excel → «Загрузить файл».";

    /// <summary>Подпись к экспорту Excel (HTML).</summary>
    public static string ExcelExportCaption(int collection, int ignored) =>
        $"📤 <b>Экспорт</b>: в коллекции {collection}, в игноре {ignored}.";

    /// <summary>Ответ пользователю без доступа: по статусу заявки (DESIGN.md §3.2).</summary>
    public static string ForStatus(UserStatus status) =>
        status == UserStatus.Rejected ? Rejected
        : status == UserStatus.Blocked ? Blocked
        : PrivateBotPending;

    public static string StatusName(UserStatus status) =>
        status == UserStatus.Pending ? "на рассмотрении"
        : status == UserStatus.Approved ? "одобрена"
        : status == UserStatus.Rejected ? "отклонена"
        : "заблокирован";

    public static string AlreadyProcessed(UserStatus status) => $"Уже обработано (статус: {StatusName(status)}).";

    public static string NewRequest(User user, string createdAt) =>
        "🆕 <b>Новая заявка</b>\n" +
        $"{Html(user.Name)}{(user.Username is null ? string.Empty : $" (@{Html(user.Username)})")}\n" +
        $"Telegram id: <code>{user.TelegramId}</code>\n" +
        $"Дата: {createdAt}";

    public static string ModerationDone(bool approved, User admin) =>
        (approved ? "✅ Одобрил " : "❌ Отклонил ") + (admin.Username is null ? admin.Name : "@" + admin.Username);

    public static string EpicUnavailable(string since, string error) =>
        $"⚠️ Epic недоступен с {since}.\nПоследняя ошибка: {Html(error)}";

    public static string Html(string value) => WebUtility.HtmlEncode(value);
}
