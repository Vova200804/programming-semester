using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.VisualBasic.FileIO;

namespace Mnk;

internal static class PointInput
{
    internal const int MaximumCount = 100_000;

    public static double ReadNumber(string value, string where)
    {
        string text = value.Trim().Replace('−', '-').Replace(',', '.');
        if (text.Contains('\0') || !double.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out double result) || !double.IsFinite(result))
            throw new FormatException($"{where} должно быть конечным числом. Примеры: 1,25 и −3.5.");
        if (result == 0)
        {
            int exponent = text.AsSpan().IndexOfAny('e', 'E');
            var mantissa = exponent < 0 ? text.AsSpan() : text.AsSpan(0, exponent);
            if (mantissa.IndexOfAnyInRange('1', '9') >= 0)
                throw new FormatException($"{where} слишком мало по модулю для представления числом.");
        }
        return result;
    }

    public static bool TryReadInteger(string value, out int result) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result)
        && !value.Contains('\0');

    private static Sample[] ReadRows(IEnumerable<(int Row, string X, string Y)> rows)
    {
        List<Sample> result = [];
        bool first = true;
        foreach (var (row, x, y) in rows)
        {
            if (string.IsNullOrWhiteSpace(x) && string.IsNullOrWhiteSpace(y)) continue;
            bool header = first && x.Trim().ToUpperInvariant() is "X" or "Х"
                                && y.Trim().ToUpperInvariant() is "Y" or "У";
            first = false;
            if (header) continue;
            if (result.Count >= MaximumCount)
                throw new FormatException($"Слишком много строк. Допустимо до {MaximumCount} точек.");
            result.Add(new Sample(ReadNumber(x, $"Строка {row}. Значение X"),
                                  ReadNumber(y, $"Строка {row}. Значение Y")));
        }
        if (result.Count == 0) throw new FormatException("Не найдены точки. Нужны два столбца X и Y.");
        return result.ToArray();
    }

    public static Sample[] ReadText(string text)
    {
        text = text.TrimStart('\uFEFF');
        string first = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim(' ') ?? "";
        string delimiter = first.Contains('\t') ? "\t" : first.Contains(';') ? ";" :
            first.Contains('"') || Regex.IsMatch(first, @"^[^,\s]+\s*,\s*[^,\s]+$") ? "," : " ";
        IEnumerable<(int, string, string)> Rows()
        {
            using var parser = new TextFieldParser(new StringReader(text));
            parser.SetDelimiters(delimiter);
            parser.HasFieldsEnclosedInQuotes = true;
            while (!parser.EndOfData)
            {
                int row = (int)parser.LineNumber;
                string[]? fields;
                try { fields = parser.ReadFields(); }
                catch (MalformedLineException)
                {
                    throw new FormatException($"Строка {row}. Проверьте разделители и кавычки.");
                }
                if (fields == null) yield break;
                if (delimiter == " ") fields = fields.Where(f => f != "").ToArray();
                if (fields.Length != 2)
                    throw new FormatException($"Строка {row}. Ожидается два столбца X и Y.");
                yield return (row, fields[0], fields[1]);
            }
        }
        return ReadRows(Rows());
    }

    public static Sample[] ReadExcel(string path)
    {
        using var workbook = new XLWorkbook(path);
        var sheet = workbook.Worksheet(1);
        static string Text(IXLCell cell)
        {
            var value = cell.CachedValue;
            if (value.IsBlank && cell.HasFormula)
                throw new FormatException($"Ячейка {cell.Address}. Сохраните вычисленное значение формулы.");
            return value.IsNumber ? value.GetNumber().ToString("R", CultureInfo.InvariantCulture)
                : value.ToString(CultureInfo.InvariantCulture);
        }

        return ReadRows(sheet.RowsUsed(XLCellsUsedOptions.Contents)
            .Select(r => (r.RowNumber(), Text(r.Cell(1)), Text(r.Cell(2)))));
    }

    public static Uri GoogleCsvAddress(string address)
    {
        const string invalid = "Вставьте ссылку на таблицу с адресом https://docs.google.com/spreadsheets/…";
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || uri.Host != "docs.google.com" || !uri.IsDefaultPort)
            throw new FormatException(invalid);
        var path = Regex.Match(uri.AbsolutePath,
            @"^/spreadsheets/(?:u/\d+/)?d/(?<published>e/)?(?<id>[a-zA-Z0-9_-]+)(?:/|$)");
        if (!path.Success) throw new FormatException(invalid);
        string id = path.Groups["id"].Value;
        bool published = path.Groups["published"].Success;
        var gid = Regex.Match(uri.Fragment + uri.Query, @"[?#&]gid=(\d+)(?:[?#&]|$)");
        string tab = gid.Success ? "&gid=" + gid.Groups[1].Value : "";
        const string prefix = "https://docs.google.com/spreadsheets/d/";
        return new Uri(prefix + (published ? $"e/{id}/pub?output=csv" : $"{id}/export?format=csv") + tab);
    }

    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(25),
        MaxResponseContentBufferSize = 10 * 1024 * 1024
    };

    public static async Task<Sample[]> ReadGoogleAsync(string address, CancellationToken token)
    {
        using var response = await Client.GetAsync(GoogleCsvAddress(address), token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType == "text/html")
            throw new FormatException("Нет доступа к таблице. Проверьте ссылку и доступ на чтение без авторизации.");
        var data = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        return ReadText(Encoding.UTF8.GetString(data));
    }

    public static Sample[] Generate(int count, double minX, double maxX, double minY, double maxY)
    {
        if (count < 2 || count > MaximumCount)
            throw new FormatException($"Количество точек должно быть от 2 до {MaximumCount}.");
        if (!(maxX > minX && maxY >= minY) ||
            !new[] { minX, maxX, minY, maxY }.All(double.IsFinite))
            throw new FormatException("Задайте возрастающие границы X и проверьте границы Y.");
        static double Between(double min, double max)
        {
            double t = Random.Shared.NextDouble();
            if (min == max) return min;
            return double.IsFinite(max - min) ? min + (max - min) * t : (1 - t) * min + t * max;
        }
        var points = Enumerable.Range(0, count).Select(_ => new Sample(Between(minX, maxX), Between(minY, maxY)))
            .OrderBy(p => p.X).ToArray();
        // Если границы соседние в double, случайные числа могут округлиться в одну точку.
        if (points[0].X == points[^1].X)
        {
            points[0] = points[0] with { X = minX };
            points[^1] = points[^1] with { X = maxX };
        }
        return points;
    }
}
