using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace Semester.Sorting;

internal static class NumberReader
{
  private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

  public static bool TryNumber(string text, out double value)
  {
    return double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float,
        CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
  }

  public static List<double> ReadFile(string path, CancellationToken token)
  {
    if (string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
      return XlsxReader.ReadNumbers(path, token);

    token.ThrowIfCancellationRequested();
    string content = File.ReadAllText(path);
    bool plainText = string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase);
    return ReadNumbers(content, token, plainText);
  }

  public static List<double> ReadNumbers(string content, CancellationToken token,
      bool plainText = false, bool google = false)
  {
    token.ThrowIfCancellationRequested();
    var numbers = new List<double>();
    var field = new StringBuilder();
    bool quoted = false;
    bool useComma = google || (!plainText && !HasOtherSeparator(content));

    void AddField()
    {
      if (TryNumber(field.ToString(), out double number))
        numbers.Add(number);
      field.Clear();
    }

    for (int i = 0; i < content.Length; i++)
    {
      if ((i & 4095) == 0)
        token.ThrowIfCancellationRequested();

      char current = content[i];
      if (current == '"')
      {
        if (quoted && i + 1 < content.Length && content[i + 1] == '"')
        {
          field.Append('"');
          i++;
        }
        else
          quoted = !quoted;
      }
      else if (!quoted && (current is '\n' or '\r' ||
               useComma && current == ',' ||
               !useComma && current is ';' or '\t' ||
               plainText && char.IsWhiteSpace(current)))
        AddField();
      else
        field.Append(current);
    }

    if (quoted)
      throw new FormatException("В файле найдена незакрытая кавычка.");
    AddField();
    return numbers;
  }

  private static bool HasOtherSeparator(string text)
  {
    bool quoted = false;
    foreach (char c in text)
    {
      if (c == '"')
        quoted = !quoted;
      else if (!quoted && c is ';' or '\t')
        return true;
    }
    return false;
  }

  public static string ConvertGoogleLink(string link)
  {
    const string error = "Введите ссылку вида https://docs.google.com/spreadsheets/d/…";
    if (!Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) ||
        uri.Scheme != Uri.UriSchemeHttps || uri.Host != "docs.google.com")
      throw new FormatException(error);

    var match = Regex.Match(uri.AbsolutePath,
        @"^/spreadsheets/(?:u/\d+/)?d/(?<published>e/)?(?<id>[A-Za-z0-9_-]+)(?:/|$)");
    if (!match.Success)
      throw new FormatException(error);

    var gid = Regex.Match(uri.Query + uri.Fragment, @"[?&#]gid=(\d+)(?:[&#]|$)");
    string suffix = gid.Success ? "&gid=" + gid.Groups[1].Value : "";
    string id = match.Groups["id"].Value;
    const string prefix = "https://docs.google.com/spreadsheets/d/";
    return match.Groups["published"].Success
        ? $"{prefix}e/{id}/pub?output=csv{suffix}"
        : $"{prefix}{id}/export?format=csv{suffix}";
  }

  public static async Task<List<double>> ReadGoogleAsync(string link, CancellationToken token)
  {
    string url = ConvertGoogleLink(link);
    try
    {
      using var response = await Http.GetAsync(url, token).ConfigureAwait(false);
      response.EnsureSuccessStatusCode();
      if (response.Content.Headers.ContentType?.MediaType == "text/html")
        throw new InvalidDataException("Проверьте, открыт ли доступ к Google Таблице по ссылке.");

      string csv = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
      return ReadNumbers(csv, token, google: true);
    }
    catch (HttpRequestException ex)
    {
      throw new InvalidDataException(
          "Не удалось загрузить Google Таблицу. Проверьте подключение, ссылку и права доступа.", ex);
    }
    catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
    {
      throw new TimeoutException("Превышено время ожидания ответа Google Таблиц.", ex);
    }
  }
}
