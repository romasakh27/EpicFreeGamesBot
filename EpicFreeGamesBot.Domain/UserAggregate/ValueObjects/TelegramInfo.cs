using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

public class TelegramInfo : ValueObject
{
    public TelegramInfo() { }
   
    private TelegramInfo(
        long chatId,
        string userName) 
    {
        ChatId = chatId;
        UserName = userName;
    }
   
    public long ChatId { get; } 
    public string? UserName { get; }
   
    public static TelegramInfo Create(
        long chatId, 
        string userName)
    {
        if (chatId <= 0)
            throw new ArgumentException("ChatId must be positive", nameof(chatId));
            
        return new TelegramInfo(
            chatId,
            userName ?? string.Empty);
    }
    
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return ChatId;
        yield return UserName ?? string.Empty;
    }
}