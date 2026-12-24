using FitVM;
using Xunit;

public class CheckInRulesTests
{
    static readonly DateTime Start = new(2026, 12, 1);
    static readonly DateTime End = new(2026, 12, 31);

    [Fact]
    public void FirstMinuteOfStartDayIsAllowed() =>
        Assert.Null(CheckIn.Refusal(new DateTime(2026, 12, 1, 0, 0, 0), Start, End, 1));

    [Fact]
    public void LastMinuteOfLastDayIsAllowed() =>
        Assert.Null(CheckIn.Refusal(new DateTime(2026, 12, 31, 23, 59, 0), Start, End, 1));

    [Fact]
    public void UnlimitedCardIsRefusedAfterItsEnd() =>
        Assert.Equal("Абонемент истёк", CheckIn.Refusal(new DateTime(2027, 1, 1), Start, End, null));

    [Fact]
    public void NegativeBalanceIsRefused() =>
        Assert.Equal("Визиты закончились", CheckIn.Refusal(new DateTime(2026, 12, 10), Start, End, -1));

    [Fact]
    public void DateIsCheckedBeforeBalance()
    {
        Assert.Equal("Срок ещё не начался", CheckIn.Refusal(new DateTime(2026, 11, 30), Start, End, 0));
        Assert.Equal("Абонемент истёк", CheckIn.Refusal(new DateTime(2027, 1, 1), Start, End, 0));
    }

    [Fact]
    public void DictionariesMatchValidationSheet()
    {
        Assert.Equal(new[] { "Разовый", "8 визитов", "Безлимит утро", "Безлимит полный" }, Club.Kinds);
        Assert.Equal(new[] { "Тренажёрный зал", "Бассейн", "Групповые", "Йога" }, Club.Zones);
    }
}
