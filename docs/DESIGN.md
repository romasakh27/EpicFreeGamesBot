# Дизайн-документ: Epic Free Games Bot

## 1 Обзор проекта

### 1.1 Цель
Telegram-бот для ежедневного уведомления пользователей о бесплатных играх в Epic Games Store.

### 1.2 Ключевые возможности
- Автоматическая проверка раздач Epic Games
- Персональные коллекции игр пользователей
- Система модерации (одобрение новых пользователей)
- Импорт/экспорт игр через Excel

### 1.3 Технологический стек
- .NET 9
- Telegram.Bot
- Webhook
- LongPolling
- Entity Framework Core + Dapper + PostgreSQL
- Quartz.NET (для фоновых задач)
- ClosedXML (работа с Excel)
- HttpClient (парсинг Epic Games API/сайта)

---

## 2 Архитектура

### 2.1 Структура проекта
```
EpicGamesBot/
|--EpicGamesBot.API/
|  |--Controllers/
|  |--Extentions/
|  |--Program.cs
|
|--EpicGamesBot.Application/
|  |--Commands/
|  |--Common/
|     |--Persistence/
|        |--IAppDbContext.cs
|        |--IUnitOfWork.cs
|     |--Services/
|  |--Events/
|  |--Models/
|
|--EpicGamesBot.Domain/
|  |--SeedWork
|     |--DomainEventBase.cs
|     |--Entity.cs
|     |--Enumeration.cs
|     |--IDomainEvent.cs
|     |--ValueObject.cs
|  |--UserAggregate/
|     |--Events/
|     |--Interfaces/
|        |--IGameRepository.cs
|        |--IUserRepository.cs
|        |--IUserGameRepository.cs
|     |--ValueObjects/
|        |--UserRole.cs
|        |--UserStatus.cs
|     |--Game.cs
|     |--UserGame.cs
|     |--User.cs
|
|--EpicGamesBot.Infrastructure/
|  |--Jobs/
|  |--Persistence/
|     |--Configurations/
|        |--GameConfiguration.cs
|        |--UserConfiguration.cs
|        |--UserGameConfiguration.cs
|     |--Migrations/
|     |--Repositories/
|        |--GameRepository.cs
|        |--UserGameRepository.cs
|        |--UserRepository.cs
|     |--AppDbContext.cs
|     |--UnitOfWork.cs
|  |--Jobs/
|  |--Services/
```

### 2.2 Паттерны
- **DDD**
- **State Machine**
- **Command**
- **Mediatr**

---

## 3 Доменная модель

### 3.1 Entities

#### User
```
private readonly List<UserGame> _userGames = [];

public Guid Id { get; private set; }
public string Name { get; private set; }

public TelegramInfo Telegram { get; private set; }

public UserRole Role { get; private set; }
public UserStatus Status { get; private set; }

public string? CurrentCommand { get; private set; }
public int? CurrentStep { get; private set; }
public string? TempData { get; private set; }

public DateTime CreatedAt { get; private set; }
public DateTime? ApprovedAt { get; private set; }
public DateTime? DeletedAt { get; private set; }

public IReadOnlyCollection<UserGame> UserGame => _userGames.AsReadOnly();
```

#### Game
```
public Guid Id { get; private set; }
public string Title { get; private set; }
public string? ImageUrl { get; private set; }
public string? PageSlug { get; private set; }
public DateTime CreatedAt { get; private set; }
```

#### UserGame
```
public Guid UserId { get; private set; }
public User User { get; private set; }

public Guid GameId { get; private set; }
public Game Game { get; private set; }

public int OrderNumber { get; private set; }
public DateTime CreatedAt { get; private set; }
```

### 3.2 Value Objects

#### UserRole
```
public class UserRole : Enumeration
{
    public static readonly UserRole Admin = new UserRole(1, nameof(Admin));
    public static readonly UserRole User = new UserRole(2, nameof(User));
    
    public UserRole(int id, string name)
        : base(id, name)
    { }
}
```

#### UserStatus
```
public class UserStatus : Enumeration
{
    public static readonly UserStatus Pending = new UserStatus(1, nameof(Pending));
    public static readonly UserStatus Approved = new UserStatus(2, nameof(Approved));
    public static readonly UserStatus Rejected = new UserStatus(3, nameof(Rejected));
    public static readonly UserStatus Deleted = new UserStatus(4, nameof(Deleted));
    
    public UserStatus(int id, string name)
        : base(id, name)
    { }
}
```

#### TelegramInfo
```
public class TelegramInfo : ValueObject
{
   public TelegramInfo() { }
   
   private TelegramInfo(long chatId, string userName) 
   {
       ChatId = chatId;
       UserName = userName;
   }
   
   public long ChatId { get; private set; } 
   public string UserName { get; private set; }
   
   public static TelegramInfo Create(long chatId, string userName)
   {
      if (chatId <= 0)
            throw new ArgumentException("ChatId must be positive", nameof(chatId));
            
      return new TelegramInfo(chatId, username ?? string.Empty);
   }
   
   protected override IEnumerable<object?> GetEqualityComponents()
   {
      yield return ChatId;
      yield return UserName;
   }
}
```

### 3.3 Domain Events
- UserRegistered
- UserApproved
- UserRejected
- GameAddedToLibrary
- GameDeletedFromLibrary

### 3.4 Jobs
- CheckCurrentGames
- OutboxPullMessage

---

## 4 Команды

### 4.1 Польвательские

#### 4.1.1 /start
**Тип:** Message

**Описание:** Регистрация/Приветствие пользователя

**Флоу:**
1. Получить ChatId и Username из Telegram
2. Проверить существование пользователя в БД
3. Если пользователь новый:
   - Создать User (Status = Pending, Role = User)
   - Уведомить админов о новой заявке
   - Ответить: "Ваша заявка на рассмотрении. Ожидайте одобрения."
4. Если пользователь существует:
   - Pending: "Ваша заявка в обработке."
   - Approved: Показать главное меню
   - Rejected: "Ваша заявка отклонена."
   - Deleted: "Ваш аккаунт удалён."

#### 4.1.2 /help
**Тип:** Message

**Описание:** Список доступных команд

**Ответ:**
```
Доступные команды:
/start - Начать работу
/help - Список доступных команд
Моя коллекция - Показать коллекцию игр
```

#### 4.1.3 Моя коллекция
**Тип:** Message

**Описание:** Показать коллекцию игр пользователя

**Параметры:**
- Пагинация (по 3 игры)
- Inline кнопки: "Пред. страница" "След. страница", "Удалить игру"
 
#### 4.1.4 delete_game
**Тип:** CallbackQuery

**Описание:** Multi-step команда удаления игр по номеру

**Шаги:**
1. "Введите номера игр из списка через запятую (если игра одна просто отправте ее номер)"
2. "Вы точно хотите удалить эти/у игры/у?" Inline кнопки: "Да", "Нет"
3. Если "Да": 
   - Удалить игры/у 
   - Вызвать джобу для перенумерации списка игр
   - Ответить: "Выбранные/ая вами игры/а были/а удалены/а"
4. Если "Нет":
   - Прекратить работу команды

#### 4.1.5 add_game
**Тип:** CallbackQuery

**Описание:** добавоения игры

**Флоу:**
1. Отработает джоба с уведомлением о раздаче игр
2. Inline кнопка (под каждой игрой): "Добавить в коллекцию"
3. Отправить: "Игра {название} была успешно добавлена"


### 4.2 Административные

#### 4.2.1 Заявки на одобрение
**Тип:** Message

**Описание:** Получить список пользователей со статусом Pending

**Интерфейс:**
```
ID: 12345
Name, @UserName
Дата регистрации: 01.01.2025
[✅Одобрить][❌Отклонить]
```

#### 4.2.2 approve
**Тип:** CallbackQuery

**Описание:** Одобрить пользователя

**Флоу:**
1. Администратор нажимает кнопку ✅ Одобрить у заявки
2. Проверить:
   - Пользователь существует
   - Статус = Pending
3. Обновить Пользователя:
   - Status = Approved
   - ApprovedAt = DateTime.UtcNow
4. Сохранить изменения
5. Опубликовать Domain Event UserApproved
6. Ответы:
   - Администратору:
     ```
     Пользователь @UserName успешно одобрен
     ```
   - Пользователю:
     ```
     🎉 Ваша заявка одобрена!
     Добро пожаловать в Epic Free Games Bot
     ```












































































   
#### 4.1.5 Импорт
**Тип:** Message

**Описание:** Загрузка игр в "Мою коллекцию" из Excel

**Флоу:**
1. Отправить шаблон Excel файла с кнопкой "Скачать шаблон"
2. Ожидать файл от пользователя
3. Валидация файла
4. Импорт игр в БД
5. Отчёт: "Добавлено: 25, Ошибок: 2"

#### 4.1.6 Экспорт
**Тип:** Message

**Описание:** Экспорт "Моей коллекции" в Excel

**Результат:** Отправить .xlsx файл