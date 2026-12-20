using ClosedXML.Excel;
using System.Globalization;
using System.Text.RegularExpressions;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using Google.Apis.Sheets.v4;
using Google.Apis.Sheets.v4.Data;

namespace Semester.LinearSystems;

public static class Tables
{
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public static bool TryNumber(string? text,out double v)
    {
        v=0;
        if (text==null || text.Contains('\0') || !double.TryParse(text.Replace('−','-').Replace(',','.'),NumberStyles.Float,Inv,out v)
            || !double.IsFinite(v)) return false;
        if (v!=0) return true;

        // При потере порядка TryParse может вернуть ноль для ненулевого числа.
        foreach(char c in text)
        {
            if (c is 'e' or 'E') break;
            if (c is >= '1' and <= '9') return false;
        }
        return true;
    }

    public static double Number(string? text,int i,int j)
    {
        if (!TryNumber(text,out double v))
            throw new FormatException($"Строка {i+1}, столбец {j+1}. Введите конечное число.");
        return v;
    }

    public static double[,] Parse(string[][] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(r=>r==null)) throw new FormatException("В таблице есть пустая строка.");
        bool header=rows.Length>0 && rows[0].FirstOrDefault()?.Trim().ToUpperInvariant() is "A1" or "А1";
        int n=rows.Length-(header?1:0);
        if(n<2 || n>50) throw new FormatException("Нужно от 2 до 50 строк с числами.");
        bool hasX=false;
        if(header)
        {
            var labels=rows[0].Select(s=>(s??"").Trim().ToUpperInvariant()
                .Replace('А','A').Replace('В','B').Replace('Х','X')).ToArray();
            hasX=labels.Last()=="X";
            if(labels.Length!=n+(hasX?2:1) || labels[n]!="B" ||
               Enumerable.Range(0,n).Any(j=>labels[j]!="A"+(j+1)))
                throw new FormatException("Проверьте заголовок таблицы. Ожидаются A1, …, AN, B и необязательный X.");
        }
        var a=new double[n,n+1];
        for(int i=0;i<n;i++)
        {
            var row=rows[i+(header?1:0)];
            if(row.Length!=n+1 && !(hasX && row.Length==n+2))
                throw new FormatException($"В строке {i+1} ожидается {n+1} значений (A и B).");
            for(int j=0;j<=n;j++) a[i,j]=Number(row[j],i+(header?1:0),j);
        }
        return a;
    }

    public static object[][] Output(double[,] a,double[] x)
    {
        int n=x.Length;
        var rows=new object[n+1][];
        rows[0]=Enumerable.Range(1,n).Select(i=>"A"+i).Append("B").Append("X").Cast<object>().ToArray();
        for(int i=0;i<n;i++)
        {
            rows[i+1]=new object[n+2];
            for(int j=0;j<=n;j++) rows[i+1][j]=a[i,j];
            rows[i+1][n+1]=x[i];
        }
        return rows;
    }

    public static double[,] ReadExcel(string path)
    {
        using var source=File.OpenRead(path);
        using var book=new XLWorkbook(source);
        var sheet=book.Worksheets.Last();
        int h=sheet.LastRowUsed()?.RowNumber()??0, w=sheet.LastColumnUsed()?.ColumnNumber()??0;
        if(h>51 || w>52) throw new FormatException("На последнем листе слишком много данных.");
        return Parse(Enumerable.Range(1,h).Select(i=>Enumerable.Range(1,w).Select(j=>
            sheet.Cell(i,j).CachedValue.ToString(Inv)).ToArray()).ToArray());
    }

    public static string WriteExcel(string path,object[][] rows)
    {
        using var source=File.Exists(path)?new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete):null;
        using var book=source!=null?new XLWorkbook(source):new XLWorkbook();
        int index=1;
        while(book.Worksheets.Contains("СЛАУ "+index)) index++;
        var sheet=book.AddWorksheet("СЛАУ "+index);
        sheet.Cell(1,1).InsertData(rows);
        sheet.Row(1).Style.Font.Bold=true;
        sheet.Columns(1,rows[0].Length).Width=19;
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid()+".xlsx");
        try
        {
            book.SaveAs(temp);
            source?.Dispose();
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
        return sheet.Name;
    }

    public static string Id(string url)
    {
        var match=Regex.Match(url.Trim(),@"^https://docs\.google\.com/spreadsheets/d/([\w-]+)(?:/|$)");
        if(!match.Success) throw new FormatException("Укажите ссылку https://docs.google.com/spreadsheets/d/…");
        return match.Groups[1].Value;
    }

    public static async Task<SheetsService> Connect(string file,CancellationToken token)
    {
        using var stream=File.OpenRead(file);
        var secrets=GoogleClientSecrets.FromStream(stream).Secrets;
        var auth=await GoogleWebAuthorizationBroker.AuthorizeAsync(secrets,
            new[]{SheetsService.Scope.Spreadsheets},"user",token,new NullDataStore());
        return new SheetsService(new BaseClientService.Initializer
            { HttpClientInitializer=auth, ApplicationName="Lab6" });
    }

    public static async Task<double[,]> ReadGoogle(SheetsService service,string id,CancellationToken token)
    {
        var info=service.Spreadsheets.Get(id);
        info.Fields="sheets(properties(title))";
        var title=(await info.ExecuteAsync(token)).Sheets.Last().Properties.Title.Replace("'","''");
        var get=service.Spreadsheets.Values.Get(id,$"'{title}'!A1:BA52");
        get.ValueRenderOption=SpreadsheetsResource.ValuesResource.GetRequest.ValueRenderOptionEnum.UNFORMATTEDVALUE;
        var data=(await get.ExecuteAsync(token)).Values;
        if(data==null) throw new FormatException("Последний лист пуст.");
        return Parse(data.Select(row=>row.Select(v=>Convert.ToString(v,Inv)??"").ToArray()).ToArray());
    }

    public static BatchUpdateSpreadsheetRequest Batch(string title, object[][] rows)
    {
        int sheetId=Random.Shared.Next(1,int.MaxValue);
        var add=new AddSheetRequest { Properties=new SheetProperties { SheetId=sheetId,Title=title,
            GridProperties=new GridProperties { ColumnCount=rows[0].Length,RowCount=100,FrozenRowCount=1 } } };
        var write=new UpdateCellsRequest {
            Start=new GridCoordinate { SheetId=sheetId,RowIndex=0,ColumnIndex=0 },Fields="userEnteredValue",
            Rows=rows.Select(row=>new RowData { Values=row.Select(v=>new CellData {
                UserEnteredValue=v is double d?new ExtendedValue{NumberValue=d}:new ExtendedValue{StringValue=(string)v}
            }).ToList() }).ToList()
        };
        return new BatchUpdateSpreadsheetRequest { Requests=new[]{new Request{AddSheet=add},new Request{UpdateCells=write}} };
    }
}
