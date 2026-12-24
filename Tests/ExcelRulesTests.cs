using ClosedXML.Excel;
using FitVM;
using Xunit;

public class ExcelRulesTests
{
    [Theory]
    [InlineData("192.168.4.25", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("999.1.1.1", false)]
    [InlineData("1.2.3", false)]
    [InlineData("::1", false)]
    [InlineData("01.2.3.4", false)]
    [InlineData(" 1.2.3.4", false)]
    [InlineData("", false)]
    public void IPv4FormatIsStrict(string ip, bool expected) =>
        Assert.Equal(expected, ExcelReader.IPv4(ip));

    [Theory]
    [InlineData("Абонементы", "G5", "-3", "А-101")]
    [InlineData("Абонементы", "G6", "-1", "А-102")]
    [InlineData("Абонементы", "G5", "abc", "А-101")]
    [InlineData("Абонементы", "H5", "-5", "А-101")]
    [InlineData("Абонементы", "H5", "abc", "А-101")]
    [InlineData("Посещения", "D5", "31.31.2026", "1001")]
    [InlineData("Посещения", "E5", "abc", "1001")]
    [InlineData("Посещения", "F5", "", "1001")]
    [InlineData("Посещения", "G5", "Возможно", "1001")]
    [InlineData("Клиенты", "D5", "", "У-101")]
    [InlineData("Клиенты", "E5", "не дата", "У-101")]
    [InlineData("Клиенты", "F5", "2026-13-45", "У-101")]
    [InlineData("Клиенты", "F5", "1990-01-01", "У-101")]
    public void RejectsMoreBadCells(string sheet, string cell, string value, string key)
    {
        var row = int.Parse(cell[1..]);
        var batch = ExcelTests.Read(book => book.Worksheet(sheet).Cell(cell).Value = value);
        Assert.Contains(batch.Report.Errors, e => e.Sheet == sheet && e.Row == row && e.Key == key);
    }

    [Fact]
    public void VisitTodayIsAcceptedAndTomorrowIsNot()
    {
        var today = ExcelTests.Read(book => book.Worksheet("Посещения").Cell("D5").Value = "2026-12-22");
        Assert.DoesNotContain(today.Report.Errors, e => e.Sheet == "Посещения" && e.Key == "1001");
        var tomorrow = ExcelTests.Read(book => book.Worksheet("Посещения").Cell("D5").Value = "2026-12-23");
        Assert.Contains(tomorrow.Report.Errors,
            e => e.Sheet == "Посещения" && e.Key == "1001" && e.Reason == "Посещение в будущем");
    }

    [Fact]
    public void DottedDateFormatIsAccepted()
    {
        var batch = ExcelTests.Read(book => book.Worksheet("Посещения").Cell("D5").Value = "22.12.2026");
        Assert.DoesNotContain(batch.Report.Errors, e => e.Sheet == "Посещения" && e.Key == "1001");
    }

    [Fact]
    public void CardEndingOnItsStartDayIsAcceptedButNotEarlier()
    {
        var same = ExcelTests.Read(book => book.Worksheet("Абонементы").Cell("F5").Value = "2026-11-01");
        Assert.DoesNotContain(same.Report.Errors, e => e.Sheet == "Абонементы" && e.Key == "А-101");
        var earlier = ExcelTests.Read(book => book.Worksheet("Абонементы").Cell("F5").Value = "2026-10-31");
        Assert.Contains(earlier.Report.Errors,
            e => e.Sheet == "Абонементы" && e.Key == "А-101" && e.Reason == "Окончание раньше начала");
    }

    [Fact]
    public void RejectedCardAlsoRejectsItsVisits()
    {
        var batch = ExcelTests.Read(book => book.Worksheet("Абонементы").Cell("F5").Value = "2026-10-31");
        var visits = batch.Report.Errors.Where(e => e.Sheet == "Посещения").Select(e => e.Key).ToList();
        Assert.Contains("1001", visits);
        Assert.Contains("1016", visits);
    }

    [Fact]
    public void DuplicateClientIdIsSkippedWithRow()
    {
        var batch = ExcelTests.Read(book => book.Worksheet("Клиенты").Cell("B6").Value = "У-101");
        Assert.Contains(batch.Report.Skipped,
            s => s.Sheet == "Клиенты" && s.Row == 6 && s.Key == "У-101" && s.Reason == "Дубликат в файле");
    }

    [Fact]
    public void WrongHeaderStopsImport()
    {
        var ex = Assert.Throws<InvalidDataException>(
            () => ExcelTests.Read(book => book.Worksheet("Клиенты").Cell("C4").Value = "Имя"));
        Assert.Contains("Клиенты", ex.Message);
    }

    [Fact]
    public void MissingSheetStopsImport()
    {
        var ex = Assert.Throws<InvalidDataException>(
            () => ExcelTests.Read(book => book.Worksheet("Посещения").Delete()));
        Assert.Contains("Посещения", ex.Message);
    }

    [Theory]
    [InlineData("F6", "0")]
    [InlineData("F6", "721")]
    [InlineData("F6", "abc")]
    public void BadTtlIsRejected(string cell, string value)
    {
        var batch = ExcelTests.Read(book => book.Worksheet("IP-доступ").Cell(cell).Value = value);
        Assert.Contains(batch.Report.Errors, e => e.Sheet == "IP-доступ" && e.Key == "192.168.4.25");
    }

    [Theory]
    [InlineData("B6", "127.0.0.2")]
    [InlineData("B6", "192.168.4.99")]
    [InlineData("C6", "Гость")]
    public void UnsafeAccessRowsAreRejected(string cell, string value)
    {
        var batch = ExcelTests.Read(book => book.Worksheet("IP-доступ").Cell(cell).Value = value);
        Assert.Contains(batch.Report.Errors, e => e.Sheet == "IP-доступ" && e.Row == 6);
    }
}
