using EpicFreeGamesBot.Domain.SeedWork;

namespace EpicFreeGamesBot.Domain.UserAggregate.ValueObjects;

public class DialogState : ValueObject
{
    public DialogState() { }

    private DialogState(
        string? command, 
        int? step, 
        string? tempData)
    {
        CurrentCommand = command;
        CurrentStep = step;
        TempData = tempData;
    }

    public string? CurrentCommand { get; }
    public int? CurrentStep { get; }
    public string? TempData { get; }
    public bool IsInDialog => !string.IsNullOrEmpty(CurrentCommand);

    public static DialogState Create(
        string? command,
        int? step,
        string? tempData)
    {
        return new DialogState(command, step, tempData);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return CurrentCommand ?? string.Empty;
        yield return CurrentStep ?? -1;
        yield return TempData ?? string.Empty;
    }
}