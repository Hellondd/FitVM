using ClosedXML.Excel;
using FitVM;
using Xunit;

public class ExcelTests
{
    static readonly string PathToBook = Path.Combine(AppContext.BaseDirectory, "Data", "fitness.xlsx");
    public static Batch Read(Action<XLWorkbook>? edit = null)
    {
        using var book = new XLWorkbook(PathToBook);
        edit?.Invoke(book);
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return ExcelReader.Read(stream, new DateTime(2026, 12, 22));
    }

    [Fact]
    public void OriginalWorkbookHasThreeErrors()
    {
        using var stream = File.OpenRead(PathToBook);
        var batch = ExcelReader.Read(stream, new DateTime(2026,12,22));
        Assert.Equal(["А-121", "А-122", "1060"], batch.Report.Errors.Select(e => e.Key));
        Assert.Equal(67, batch.Entries.Count);
    }

    [Theory]
    [InlineData("Клиенты", "C5", "", "У-101")]
    [InlineData("Абонементы", "G5", "", "А-101")]
    [InlineData("Абонементы", "G5", "2.5", "А-101")]
    [InlineData("Абонементы", "H5", "0", "А-101")]
    [InlineData("Абонементы", "D5", "Неверный тип", "А-101")]
    [InlineData("Посещения", "F5", "Склад", "1001")]
    [InlineData("Посещения", "C5", "А-121", "1001")]
    [InlineData("IP-доступ", "B5", "999.1.1.1", "999.1.1.1")]
    public void RejectsBadCell(string sheet, string cell, string value, string key)
    {
        var batch = Read(book => book.Worksheet(sheet).Cell(cell).Value = value);
        Assert.Contains(batch.Report.Errors, e => e.Sheet == sheet && e.Row == 5 && e.Key == key);
    }

    [Fact]
    public void DuplicateAddressIsReported()
    {
        var batch = Read(book => book.Worksheet("IP-доступ").Cell("B7").Value = "192.168.4.25");
        Assert.Single(batch.Report.Skipped);
        Assert.Equal(7, batch.Report.Skipped[0].Row);
    }
}
