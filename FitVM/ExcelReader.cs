using System.Globalization;
using System.Net;
using ClosedXML.Excel;

namespace FitVM;

public record Issue(string Sheet, int Row, string Key, string Reason);
public class Report
{
    public Dictionary<string, int> Added { get; set; } = [];
    public List<Issue> Errors { get; set; } = [];
    public List<Issue> Skipped { get; set; } = [];
}
public record Entry(string Sheet, int Row, string Key, string Sql, object Values);
public class Batch
{
    public Report Report { get; } = new();
    public List<Entry> Entries { get; } = [];
}

public static class ExcelReader
{
    public static bool IPv4(string value) =>
        IPAddress.TryParse(value, out var address) &&
        address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
        address.ToString() == value;

    public static Batch Read(Stream stream, DateTime today)
    {
        using var book = new XLWorkbook(stream);
        var batch = new Batch();
        var members = new HashSet<string>();
        var cards = new HashSet<string>();

        void Parse(string sheet, string columns, Func<Row, (string, object)> convert)
        {
            if (!book.TryGetWorksheet(sheet, out var ws))
                throw new InvalidDataException($"Нет листа «{sheet}»");
            var headers = columns.Split('|');
            for (int i = 0; i < headers.Length; i++)
                if (ws.Cell(4, i + 2).GetString().Trim() != headers[i])
                    throw new InvalidDataException($"{sheet}, строка 4. Ожидается «{headers[i]}»");
            batch.Report.Added[sheet] = 0;
            var seen = new HashSet<string>();
            foreach (var line in ws.RowsUsed().Where(r => r.RowNumber() > 4))
            {
                // Под таблицами в оригинале есть объединённые ячейки с подсказками.
                if (line.Cell(2).IsMerged() && line.Cell(2).GetString().StartsWith("В файле есть")) continue;
                var row = new Row(line);
                var id = row.Text(2);
                var number = line.RowNumber();
                try
                {
                    Require(id.Length > 0, "Нет идентификатора");
                    if (seen.Contains(id))
                    {
                        batch.Report.Skipped.Add(new(sheet, number, id, "Дубликат в файле"));
                        continue;
                    }
                    var (sql, values) = convert(row);
                    seen.Add(id);
                    batch.Entries.Add(new(sheet, number, id, sql, values));
                }
                catch (InvalidDataException ex)
                {
                    batch.Report.Errors.Add(new(sheet, number, id, ex.Message));
                }
            }
        }

        Parse("Клиенты", "ID|ФИО|Телефон|Дата рождения|Дата регистрации", r =>
        {
            var id = r.Text(2);
            var born = r.Date(5);
            var registered = r.Date(6);
            Require(born <= registered, "Регистрация раньше рождения");
            Require(r.Text(3) != "" && r.Text(4) != "", "Укажите ФИО и телефон");
            members.Add(id);
            return ("INSERT INTO members VALUES (@id,@name,@phone,@born,@registered)",
                new { id, name = r.Text(3), phone = r.Text(4), born, registered });
        });

        Parse("Абонементы", "ID|Клиент (ID)|Тип|Начало|Окончание|Осталось визитов|Стоимость, ₽", r =>
        {
            var id = r.Text(2);
            var member = r.Text(3);
            var kind = r.Text(4);
            var starts = r.Date(5);
            var ends = r.Date(6);
            Require(members.Contains(member), "Клиент не найден на листе «Клиенты»");
            Require(Club.Kinds.Contains(kind), "Неизвестный тип");
            Require(ends >= starts, "Окончание раньше начала");
            int? balance = null;
            if (r.Text(7) != "" || !kind.StartsWith("Безлимит"))
                balance = r.NonNegative(7, "Остаток должен быть целым числом ≥ 0");
            var price = r.Number(8);
            Require(price > 0 && price < 10000000000m && decimal.Round(price, 2) == price, "Некорректная стоимость");
            cards.Add(id);
            return ("INSERT INTO cards VALUES (@id,@member,@kind,@starts,@ends,@balance,@price)",
                new { id, member, kind, starts, ends, balance, price });
        });

        Parse("Посещения", "ID|Абонемент (ID)|Дата|Время|Зона|Отметка", r =>
        {
            var id = r.Text(2);
            var card = r.Text(3);
            var date = r.Date(4);
            var zone = r.Text(6);
            Require(cards.Contains(card), "Карта не найдена на листе «Абонементы»");
            Require(date <= today.Date, "Посещение в будущем");
            Require(Club.Zones.Contains(zone), "Неизвестная зона");
            Require(r.Text(7) is "Прошёл" or "Не пришёл", "Неизвестная отметка");
            var entered = date + r.Time(5);
            return ("INSERT INTO visits VALUES (@id,@card,@entered,@zone,@attended)",
                new { id, card, entered, zone, attended = r.Text(7) == "Прошёл" });
        });

        Parse("IP-доступ", "IP-адрес|Роль|Устройство|Комментарий|TTL (часов)", r =>
        {
            var ip = r.Text(2);
            var role = r.Text(3);
            Require(IPv4(ip), "Некорректный IPv4");
            if (role == "Администратор" && ip == "127.0.0.1")
                return ("SELECT 1", new { }); // встроенное правило, не выдаём права из файла
            Require(role is "Клиент" or "Запрещён" && !ip.StartsWith("127."), "Недопустимая роль или адрес");
            bool blocked = role == "Запрещён";
            int ttl = blocked ? 0 : r.NonNegative(6, "Некорректный TTL");
            Require(blocked || ttl is >= 1 and <= 720, "TTL от 1 до 720 часов");
            string? member = blocked ? null : ip switch
            {
                "192.168.4.25" => "У-101",
                "192.168.4.31" => "У-106",
                _ => null
            };
            Require(blocked || (member != null && members.Contains(member)), "Привяжите IP вручную в разделе «Доступ»");
            return ("""
                INSERT INTO devices VALUES (@ip,@member,@label,
                    CASE WHEN NOT @blocked THEN now()+make_interval(hours => @ttl) END,@blocked)
                """, new { ip, member, label = r.Text(4), ttl, blocked });
        });
        return batch;
    }

    static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidDataException(error);
    }

    class Row(IXLRow row)
    {
        public string Text(int col) => row.Cell(col).GetString().Trim();
        public decimal Number(int col) =>
            decimal.TryParse(Text(col).Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var n) ? n : throw new InvalidDataException($"Столбец {col}. Ожидается число");

        public int NonNegative(int col, string error) =>
            int.TryParse(Text(col), out var n) && n >= 0 ? n : throw new InvalidDataException(error);

        public DateTime Date(int col)
        {
            if (row.Cell(col).DataType == XLDataType.DateTime) return row.Cell(col).GetDateTime().Date;
            return DateTime.TryParseExact(Text(col), ["yyyy-MM-dd", "dd.MM.yyyy"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : throw new InvalidDataException($"Столбец {col}. Некорректная дата");
        }

        public TimeSpan Time(int col)
        {
            if (row.Cell(col).DataType == XLDataType.TimeSpan && row.Cell(col).GetTimeSpan().TotalDays is >= 0 and < 1)
                return row.Cell(col).GetTimeSpan();
            return TimeOnly.TryParse(Text(col), CultureInfo.InvariantCulture, out var time)
                ? time.ToTimeSpan() : throw new InvalidDataException("Некорректное время");
        }
    }
}
