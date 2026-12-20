using System.IO.Compression;
using System.Xml;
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

  private static XDocument Load(ZipArchiveEntry entry)
  {
    if (entry.Length > NumberReader.MaxBytes)
      throw new InvalidDataException("Содержимое листа Excel превышает 32 МБ. Разделите таблицу на части.");
    using var stream = entry.Open();
    using var reader = XmlReader.Create(stream, new XmlReaderSettings
    {
      DtdProcessing = DtdProcessing.Prohibit,
      MaxCharactersInDocument = NumberReader.MaxBytes
    });
    return XDocument.Load(reader);
  }

  public static ImportedValues ReadNumbers(string fileName, CancellationToken token)
  {
    token.ThrowIfCancellationRequested();
    using ZipArchive archive = ZipFile.OpenRead(fileName);

    List<string> sharedStrings = ReadSharedStrings(archive);
    string sheetPath = FindFirstSheetPath(archive);

    ZipArchiveEntry sheetEntry =
        archive.GetEntry(sheetPath) ??
        throw new InvalidDataException(
            "Не найден первый лист Excel.");

    token.ThrowIfCancellationRequested();
    XDocument sheet = Load(sheetEntry);

    var result = new ImportedValues();

    foreach (XElement cell in sheet.Descendants(Spreadsheet + "c"))
    {
      token.ThrowIfCancellationRequested();
      string type = (string?)cell.Attribute("t") ?? "";
      if (type is "b" or "e" or "d")
      {
        result.SkipField();
        continue;
      }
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
      {
        if (cell.Element(Spreadsheet + "f") != null) result.SkipField();
        continue;
      }

      if (type == "s")
      {
        if (!int.TryParse(text, out int index) || index < 0 || index >= sharedStrings.Count)
        {
          result.SkipField();
          continue;
        }
        text = sharedStrings[index];
      }

      result.ReadField(text);
    }

    return result;
  }

  private static List<string> ReadSharedStrings(ZipArchive archive)
  {
    ZipArchiveEntry? entry =
        archive.GetEntry("xl/sharedStrings.xml");

    if (entry is null)
      return [];

    XDocument document = Load(entry);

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

    XDocument workbook = Load(workbookEntry);
    XDocument relations = Load(relationsEntry);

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
