using System.IO.Compression;
using System.Xml.Linq;

namespace Semester.Sorting;

internal static class XlsxReader
{
  private static readonly XNamespace Spreadsheet =
      "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

  private static readonly XNamespace OfficeRelationships =
      "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

  private static readonly XNamespace PackageRelationships =
      "http://schemas.openxmlformats.org/package/2006/relationships";

  public static List<double> ReadNumbers(string fileName, CancellationToken token)
  {
    token.ThrowIfCancellationRequested();
    using ZipArchive archive = ZipFile.OpenRead(fileName);

    List<string> sharedStrings = ReadSharedStrings(archive);
    string sheetPath = FindFirstSheetPath(archive);

    ZipArchiveEntry sheetEntry =
        archive.GetEntry(sheetPath) ??
        throw new InvalidDataException(
            "Не найден первый лист Excel.");

    using Stream sheetStream = sheetEntry.Open();
    XDocument sheet = XDocument.Load(sheetStream);

    var result = new List<double>();

    foreach (XElement cell in sheet.Descendants(Spreadsheet + "c"))
    {
      token.ThrowIfCancellationRequested();
      string type = (string?)cell.Attribute("t") ?? "";
      if (type is "b" or "e" or "d")
        continue;
      string? text;

      if (type == "inlineStr")
      {
        text = string.Concat(
            cell.Descendants(Spreadsheet + "t")
                .Select(node => node.Value));
      }
      else
      {
        text = cell.Element(Spreadsheet + "v")?.Value;
      }

      if (text is null)
        continue;

      if (type == "s")
      {
        if (!int.TryParse(text, out int index) || index < 0 || index >= sharedStrings.Count)
          continue;
        text = sharedStrings[index];
      }

      if (NumberReader.TryNumber(text, out double value))
        result.Add(value);
    }

    return result;
  }

  private static List<string> ReadSharedStrings(ZipArchive archive)
  {
    ZipArchiveEntry? entry =
        archive.GetEntry("xl/sharedStrings.xml");

    if (entry is null)
      return [];

    using Stream stream = entry.Open();
    XDocument document = XDocument.Load(stream);

    return document
        .Descendants(Spreadsheet + "si")
        .Select(item => string.Concat(
            item.Descendants(Spreadsheet + "t")
                .Select(text => text.Value)))
        .ToList();
  }

  private static string FindFirstSheetPath(ZipArchive archive)
  {
    ZipArchiveEntry workbookEntry =
        archive.GetEntry("xl/workbook.xml") ??
        throw new InvalidDataException(
            "Файл не содержит книгу Excel.");

    ZipArchiveEntry relationsEntry =
        archive.GetEntry("xl/_rels/workbook.xml.rels") ??
        throw new InvalidDataException(
            "Не найдены связи книги Excel.");

    XDocument workbook;
    XDocument relations;

    using (Stream stream = workbookEntry.Open())
      workbook = XDocument.Load(stream);

    using (Stream stream = relationsEntry.Open())
      relations = XDocument.Load(stream);

    XElement firstSheet =
        workbook.Descendants(Spreadsheet + "sheet").FirstOrDefault() ??
        throw new InvalidDataException("Книга Excel не содержит листов.");

    string relationId =
        (string?)firstSheet.Attribute(
            OfficeRelationships + "id") ??
        throw new InvalidDataException(
            "Не найдена связь с первым листом.");

    XElement relation =
        relations.Descendants(PackageRelationships + "Relationship")
            .FirstOrDefault(item =>
                (string?)item.Attribute("Id") == relationId) ??
        throw new InvalidDataException(
            "Не найден файл первого листа.");

    string target =
        (string?)relation.Attribute("Target") ??
        throw new InvalidDataException(
            "Не задан путь к первому листу.");

    target = target.Replace('\\', '/');

    if (target.StartsWith('/'))
      return target.TrimStart('/');

    while (target.StartsWith("../"))
      target = target[3..];

    return target.StartsWith("xl/")
        ? target
        : "xl/" + target;
  }
}
