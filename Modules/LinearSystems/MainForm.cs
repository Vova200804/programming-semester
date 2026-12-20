using System.Diagnostics;
using Google.Apis.Sheets.v4;
using Microsoft.VisualBasic;

namespace Semester.LinearSystems;

public class MainForm : Form
{
    readonly MenuStrip menu=new();
    readonly ComboBox size=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=60};
    readonly ComboBox method=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=40,Padding=new Padding(10),AutoEllipsis=true};
    readonly DataGridView grid=new(){
        Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
        AllowUserToResizeRows=false,RowHeadersVisible=false,BackgroundColor=Color.White,
        BorderStyle=BorderStyle.None,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeight=32,RowTemplate={Height=28},ClipboardCopyMode=DataGridViewClipboardCopyMode.EnableWithoutHeaderText
    };
    readonly ToolStripMenuItem[] exportItems;
    Solution? result;
    double[,]? solvedInput;
    DataGridViewCell? invalidCell;
    SheetsService? google;
    string url="";
    bool busy;

    public MainForm()
    {
        Text="Методы решения СЛАУ";
        ClientSize=new Size(810,452);
        MinimumSize=new Size(665,350);
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10);
        var bar=new FlowLayoutPanel { Dock=DockStyle.Top,Height=54,Padding=new Padding(8,9,0,0) };
        Label Caption(string text)=>new(){Text=text,AutoSize=true,Margin=new Padding(8,6,6,0)};
        bar.Controls.AddRange([Caption("Размер N"),size,Caption("Метод"),method,Caption("A · X + B = 0")]);
        Controls.AddRange([grid,status,bar,menu]);
        MainMenuStrip=menu;
        method.Items.AddRange(["Гаусс","Жордан–Гаусс","Крамер"]);
        method.SelectedIndex=0;
        for(int i=2;i<=50;i++) size.Items.Add(i);
        size.SelectedIndex=1;
        size.SelectedIndexChanged+=(_,_)=>ResetGrid();
        method.SelectedIndexChanged+=(_,_)=>InvalidateAnswer();
        grid.CellValueChanged+=(_,e)=>{if(e.ColumnIndex>=0 && e.ColumnIndex<=N) InvalidateAnswer();};
        grid.CellBeginEdit+=(_,_)=>InvalidateAnswer();
        grid.DataError+=(_,e)=>{e.ThrowException=false;status.Text="Не удалось ввести значение.";};
        ToolStripMenuItem Item(string title,Func<Task> action,Keys key=Keys.None)
        {
            var item=new ToolStripMenuItem(title){ShortcutKeys=key};
            item.Click+=async (_,_)=>await Run(action);
            return item;
        }
        var file=new ToolStripMenuItem("Данные");
        var saveExcel=Item("Добавить лист в Excel…",()=>Excel(true),Keys.Control|Keys.S);
        var saveGoogle=Item("Добавить лист в Google Таблицу…",()=>Google(true));
        var copy=Item("Копировать A, B и X",CopyTable,Keys.Control|Keys.Shift|Keys.C);
        exportItems=[saveExcel,saveGoogle,copy];
        file.DropDownItems.AddRange(new ToolStripItem[]{
            Item("Открыть Excel…",()=>Excel(false),Keys.Control|Keys.O),
            saveExcel,
            new ToolStripSeparator(),
            Item("Открыть Google Таблицу…",()=>Google(false)),
            saveGoogle,
            new ToolStripSeparator(),
            Item("Вставить таблицу A и B",PasteTable,Keys.Control|Keys.Shift|Keys.V),
            copy
        });
        menu.Items.AddRange(new ToolStripItem[]{file,
            Item("Сгенерировать",()=>{ResetGrid(Solver.Generate(N));return Task.CompletedTask;},Keys.F4),
            Item("Рассчитать",Calculate,Keys.F5),
            Item("Очистить",()=>{ResetGrid();return Task.CompletedTask;})});
        FormClosing+=(_,e)=>{if(busy){e.Cancel=true;status.Text="Дождитесь окончания операции."; }};
        FormClosed+=(_,_)=>google?.Dispose();
        ResetGrid();
    }

    int N=>size.SelectedIndex+2;

    void EnableExport(bool enabled)
    {
        foreach(var item in exportItems) item.Enabled=enabled;
    }

    void InvalidateAnswer()
    {
        if(invalidCell!=null)
        {
            invalidCell.Style= null;
            invalidCell=null;
            status.Text="После исправления нажмите F5.";
        }
        if(result==null) return;
        solvedInput=null;
        EnableExport(false);
        result=null;
        foreach(DataGridViewRow row in grid.Rows)
        {
            row.Cells["X"].Value=null;
            row.Cells["X"].ToolTipText="";
        }
        status.Text="Данные изменились. Выполните расчёт ещё раз.";
    }

    void ResetGrid(double[,]? a=null)
    {
        EnableExport(false);
        result=null;
        solvedInput=null;
        invalidCell=null;
        if(a!=null && N!=a.GetLength(0)) size.SelectedIndex=a.GetLength(0)-2;
        grid.Columns.Clear();
        for(int j=0;j<N+2;j++)
        {
            string name=j<N?"A"+(j+1):j==N?"B":"X";
            var c=new DataGridViewTextBoxColumn { Name=name,HeaderText=name,MinimumWidth=j>N?146:74,
                ReadOnly=j>N,SortMode=DataGridViewColumnSortMode.NotSortable,MaxInputLength=80 };
            if(j>=N) c.DefaultCellStyle.BackColor=j==N?Color.AliceBlue:Color.Honeydew;
            grid.Columns.Add(c);
        }
        grid.Rows.Add(N);
        if(a!=null)
            for(int i=0;i<N;i++)
                for(int j=0;j<=N;j++) grid[j,i].Value=a[i,j];
        status.Text=a==null?"Введите A и B или нажмите «Сгенерировать».":"Данные готовы. Нажмите «Рассчитать» (F5).";
    }

    double[,]? Input()
    {
        var a=new double[N,N+1];
        for(int i=0;i<N;i++)
            for(int j=0;j<=N;j++)
                if(!Tables.TryNumber(grid[j,i].Value?.ToString(),out a[i,j]))
                {
                    invalidCell=grid[j,i];
                    grid.CurrentCell=invalidCell;
                    invalidCell.Style.SelectionBackColor=Color.MistyRose;
                    invalidCell.Style.SelectionForeColor=Color.DarkRed;
                    invalidCell.Style.BackColor=Color.MistyRose;
                    status.Text=$"Строка {i+1}, столбец {grid.Columns[j].Name}. Введите число, например 2,5.";
                    grid.Focus();
                    return null;
                }
        return a;
    }

    async Task Run(Func<Task> action)
    {
        if(busy) return;
        busy=true;
        try
        {
            if(!grid.EndEdit()) throw new FormatException("Завершите ввод в ячейке.");
            menu.Enabled=size.Enabled=method.Enabled=false;
            grid.ReadOnly=true;
            await action();
        }
        catch(Exception ex)
        {
            status.Text=ex switch {
                OperationCanceledException=>"Операция отменена или истекло время ожидания.",
                Google.GoogleApiException g=>$"Google Таблицы ({(int)g.HttpStatusCode}). Проверьте ссылку и права доступа.",
                HttpRequestException=>"Нет соединения с Google. Проверьте подключение.",
                UnauthorizedAccessException=>"Нет доступа к файлу.",
                IOException=>"Не удалось прочитать или записать файл. Проверьте путь и закройте книгу в Excel.",
                _=>ex.Message
            };
            MessageBox.Show(this,status.Text,"Не удалось выполнить операцию",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            grid.ReadOnly=false;
            grid.Columns["X"]!.ReadOnly=true;
            menu.Enabled=size.Enabled=method.Enabled=true;
            busy=false;
        }
    }

    async Task Calculate()
    {
        InvalidateAnswer();
        var a=Input();
        if(a==null) return;
        int index=method.SelectedIndex;
        status.Text="Выполняется расчёт…";
        var timer=new Stopwatch();
        result=await Task.Run(()=>{
            timer.Start();
            var x=Solver.Solve(a,index);
            timer.Stop();
            return x;
        });
        string timing=$"{method.Text}  •  {timer.Elapsed.TotalMilliseconds:F4} мс";
        if(result.X is not { } values)
        {
            string message=result.Kind switch
            {
                SolutionKind.Infinite=>$"Бесконечно много решений. Свободных переменных — {result.FreeCount}.",
                SolutionKind.Inconsistent=>"Решений нет. Уравнения противоречат друг другу.",
                _=>"Недостаточно точности. Проверьте масштаб чисел."
            };
            status.Text=$"{message}  •  {timing}";
            return;
        }
        solvedInput=a;
        EnableExport(true);
        for(int i=0;i<N;i++)
        {
            grid[N+1,i].Value=values[i]==0?"0":values[i].ToString("G12");
            grid[N+1,i].ToolTipText=values[i].ToString("R");
        }
        grid.FirstDisplayedScrollingColumnIndex=N+1;
        status.Text=$"{timing}    •    Решение в столбце X" +
            (result.Refined ? " (уточнено методом Барейса)" : "");
    }

    object[][]? Export()
    {
        if(result?.X is { } x && solvedInput!=null) return Tables.Output(solvedInput,x);
        status.Text="Для экспорта нужно единственное решение. Выполните расчёт (F5).";
        return null;
    }

    Task PasteTable()
    {
        var rows=Clipboard.GetText().TrimEnd('\r','\n').Replace("\r","").Split('\n').Select(r=>r.Split('\t')).ToArray();
        ResetGrid(Tables.Parse(rows));
        return Task.CompletedTask;
    }

    Task CopyTable()
    {
        var rows=Export();
        if(rows==null) return Task.CompletedTask;
        Clipboard.SetText(string.Join(Environment.NewLine,rows.Select(row=>string.Join("\t",row))));
        status.Text="Скопировано. Вставьте в A1 нового листа.";
        return Task.CompletedTask;
    }

    async Task Excel(bool save)
    {
        var rows=save?Export():null;
        if(save && rows==null) return;
        using FileDialog dialog=save?new SaveFileDialog {OverwritePrompt=false,Title="Добавить новый лист в книгу"}:new OpenFileDialog();
        dialog.Filter="Книга Excel (*.xlsx)|*.xlsx";
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        string path=dialog.FileName;
        if(!path.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)) throw new FormatException("Выберите файл .xlsx.");
        status.Text="Работа с Excel…";
        if(rows==null) ResetGrid(await Task.Run(()=>Tables.ReadExcel(path)));
        else status.Text="Добавлен лист "+await Task.Run(()=>Tables.WriteExcel(path,rows));
    }

    async Task Google(bool save)
    {
        var rows=save?Export():null;
        if(save && rows==null) return;
        var link=Interaction.InputBox("Ссылка на Google Таблицу. Чтение с последнего листа, запись на новый.",
            save?"Добавить лист":"Открыть таблицу",url);
        if(link=="") return;
        string id=Tables.Id(link);
        url=link;
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        if(google==null)
        {
            using var file=new OpenFileDialog {Title="Выберите JSON OAuth для настольного приложения Google",Filter="OAuth (*.json)|*.json"};
            if(file.ShowDialog(this)!=DialogResult.OK) return;
            google=await Tables.Connect(file.FileName,timeout.Token);
        }
        status.Text="Работа с Google Таблицами…";
        if(rows==null) ResetGrid(await Tables.ReadGoogle(google,id,timeout.Token));
        else
        {
            string name="СЛАУ "+DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff");
            await google.Spreadsheets.BatchUpdate(Tables.Batch(name,rows),id).ExecuteAsync(timeout.Token);
            status.Text="Добавлен лист "+name;
        }
    }
}
