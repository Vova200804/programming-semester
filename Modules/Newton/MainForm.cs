using System.Globalization;

namespace Semester.Newton;

public sealed class MainForm : Form
{
    private readonly TextBox formulaBox = Input("(x - 2)^2 + 1", "Формула функции");
    private readonly TextBox leftBox = Input("-5", "Левая граница a");
    private readonly TextBox rightBox = Input("5", "Правая граница b");
    private readonly TextBox accuracyBox = Input("0,0001", "Точность");
    private readonly ComboBox modeBox = Choices("Режим поиска", "Минимум", "Максимум", "Корень");
    private readonly ComboBox unitsBox = Choices("Вид точности", "Точность ε", "Знаков после запятой");
    private readonly Label resultLabel = Caption("");
    private readonly Label stepLabel = Caption("");
    private readonly FunctionChart chart = new();
    private readonly ListBox steps = new() {
        Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = "История приближений"
    };
    private readonly ToolStripMenuItem calculate = new("Рассчитать") { ShortcutKeys = Keys.F5 };
    private readonly ToolStripMenuItem first = new("К началу");
    private readonly ToolStripMenuItem previous = new("Предыдущий шаг") { ShortcutKeys = Keys.Control | Keys.Left };
    private readonly ToolStripMenuItem next = new("Следующий шаг") { ShortcutKeys = Keys.Control | Keys.Right };
    private readonly ToolStripMenuItem last = new("К результату");
    private readonly ToolStripMenuItem zoom = new("Приблизить шаг") { CheckOnClick = true };
    private Result? result;
    private CancellationTokenSource? pending;

    public MainForm()
    {
        Text = "Метод Ньютона";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 720);
        MinimumSize = new Size(890, 610);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.White;
        SuspendLayout();

        var menu = new MenuStrip { Dock = DockStyle.Top };
        var clear = new ToolStripMenuItem("Очистить");
        var help = new ToolStripMenuItem("Справка");
        menu.Items.AddRange(new ToolStripItem[] { calculate, clear, first, previous, next, last, zoom, help });
        MainMenuStrip = menu;

        var inputs = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, RowCount = 2, ColumnCount = 6 };
        inputs.ColumnStyles.Add(new(SizeType.AutoSize));
        inputs.ColumnStyles.Add(new(SizeType.Percent, 33));
        inputs.ColumnStyles.Add(new(SizeType.AutoSize));
        inputs.ColumnStyles.Add(new(SizeType.Percent, 33));
        inputs.ColumnStyles.Add(new(SizeType.AutoSize));
        inputs.ColumnStyles.Add(new(SizeType.Percent, 34));
        inputs.Controls.Add(Caption("f(x) ="), 0, 0);
        inputs.Controls.Add(formulaBox, 1, 0);
        inputs.SetColumnSpan(formulaBox, 4);
        inputs.Controls.Add(modeBox, 5, 0);
        inputs.Controls.Add(Caption("a ="), 0, 1);
        inputs.Controls.Add(leftBox, 1, 1);
        inputs.Controls.Add(Caption("b ="), 2, 1);
        inputs.Controls.Add(rightBox, 3, 1);
        inputs.Controls.Add(unitsBox, 4, 1);
        inputs.Controls.Add(accuracyBox, 5, 1);

        var plot = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        plot.ColumnStyles.Add(new(SizeType.Percent, 73));
        plot.ColumnStyles.Add(new(SizeType.Percent, 27));
        plot.RowStyles.Add(new(SizeType.Percent, 100));
        plot.Controls.Add(chart, 0, 0);
        plot.Controls.Add(steps, 1, 0);

        resultLabel.MinimumSize = stepLabel.MinimumSize = new Size(0, Font.Height * 2);
        resultLabel.Font = new Font(Font, FontStyle.Bold);
        var hint = Caption("Формула   +   −   *   /   ^   ( )   sin   cos   tan   exp   ln   log   sqrt   abs   pi   e.   Углы в радианах.\n" +
            "F5 — рассчитать. Для просмотра шагов выберите строку справа или нажмите Ctrl + ← / →.");
        hint.ForeColor = Color.DimGray;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12, 6, 12, 10)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(inputs, 0, 0);
        layout.Controls.Add(resultLabel, 0, 1);
        layout.Controls.Add(plot, 0, 2);
        layout.Controls.Add(stepLabel, 0, 3);
        layout.Controls.Add(hint, 0, 4);
        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(layout);
        body.Controls.Add(menu);
        Controls.Add(body);

        calculate.Click += async (_, _) => await CalculateAsync();
        clear.Click += (_, _) =>
        {
            foreach (var box in new[] { formulaBox, leftBox, rightBox, accuracyBox }) box.Clear();
            ResetResult();
            formulaBox.Focus();
        };
        help.Click += (_, _) => ShowHelp();
        first.Click += (_, _) => SelectStep(0);
        previous.Click += (_, _) => SelectStep(steps.SelectedIndex - 1);
        next.Click += (_, _) => SelectStep(steps.SelectedIndex + 1);
        last.Click += (_, _) => SelectStep(steps.Items.Count - 1);
        steps.SelectedIndexChanged += (_, _) => ShowStep();
        zoom.Click += (_, _) => ShowStep();
        foreach (var box in new[] { formulaBox, leftBox, rightBox, accuracyBox })
            box.TextChanged += (_, _) => ResetResult();
        modeBox.SelectedIndexChanged += (_, _) => ResetResult();
        unitsBox.SelectedIndexChanged += (_, _) =>
        {
            accuracyBox.Text = unitsBox.SelectedIndex == 0 ? "0,0001" : "4";
            ResetResult();
        };
        ResetResult();
        ResumeLayout(true);
    }

    private static Label Caption(string text) => new()
    {
        Text = text, AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(3, 4, 3, 4), UseMnemonic = false
    };

    private static TextBox Input(string text, string name) => new()
    {
        Text = text, AccessibleName = name, Dock = DockStyle.Fill, Margin = new Padding(4, 6, 6, 6)
    };

    private static ComboBox Choices(string name, params string[] choices)
    {
        var box = new ComboBox
        {
            AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill, Margin = new Padding(4, 6, 6, 6), Width = 196
        };
        box.Items.AddRange(choices);
        box.SelectedIndex = 0;
        return box;
    }

    private static double Number(TextBox input, string name)
    {
        if (double.TryParse(input.Text.Replace(',', '.').Replace('−', '-'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)) return value;
        input.Focus();
        throw new ArgumentException($"Введите конечное число в поле «{name}».");
    }

    private void ResetResult()
    {
        pending?.Cancel();
        pending = null;
        calculate.Enabled = true;
        result = null;
        steps.Items.Clear();
        chart.UpdatePlot([]);
        zoom.Checked = false;
        first.Enabled = previous.Enabled = next.Enabled = last.Enabled = zoom.Enabled = false;
        resultLabel.ForeColor = Color.FromArgb(25, 80, 135);
        resultLabel.Text = "Результат появится после расчёта.";
        stepLabel.Text = "Шаги ещё не рассчитаны.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) pending?.Cancel();
        base.Dispose(disposing);
    }

    private async Task CalculateAsync()
    {
        ResetResult();
        using var request = new CancellationTokenSource();
        pending = request;
        try
        {
            double a = Number(leftBox, "a"), b = Number(rightBox, "b");
            double accuracy = Number(accuracyBox, "Точность");
            string format = "R";
            if (unitsBox.SelectedIndex == 1)
            {
                if (accuracy < 0 || accuracy > 15 || accuracy != Math.Truncate(accuracy))
                    throw new ArgumentException("Введите целое число знаков после запятой от 0 до 15.");
                format = $"F{(int)accuracy}";
                accuracy = 0.5 * Math.Pow(10, -accuracy);
            }
            var solver = new NewtonMethod(new Formula(formulaBox.Text));
            var mode = (Mode)modeBox.SelectedIndex;
            calculate.Enabled = false;
            resultLabel.Text = "Идёт расчёт…";
            var answer = await Task.Run(() => solver.Calculate(a, b, accuracy, mode, request.Token), request.Token);
            if (request.IsCancellationRequested || IsDisposed) return;
            result = answer;
            string name = mode switch
            {
                Mode.Root => "Корень",
                Mode.Minimum => answer.Boundary ? "Минимум на границе" : "Локальный минимум",
                _ => answer.Boundary ? "Максимум на границе" : "Локальный максимум"
            };
            var p = answer.Answer;
            resultLabel.Text = $"{name}   x = {p.X.ToString(format)}     f(x) = {p.F.value:R}     Итераций {answer.Steps.Count - 1}\n" +
                $"Оценка по отрезку   R = {answer.Steps[^1].Radius:G6} ≤ ε = {accuracy:G6}";
            steps.Items.AddRange(answer.Steps.Select((s, i) => $"{i}   x = {s.Point.X:R}").ToArray());
            zoom.Enabled = true;
            SelectStep(steps.Items.Count - 1);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is ArithmeticException or ArgumentException)
        {
            if (request.IsCancellationRequested || IsDisposed) return;
            resultLabel.ForeColor = Color.Firebrick;
            resultLabel.Text = ex.Message;
        }
        finally
        {
            if (pending == request)
            {
                pending = null;
                if (!IsDisposed) calculate.Enabled = true;
            }
        }
    }

    private void SelectStep(int index)
    {
        if (index >= 0 && index < steps.Items.Count) steps.SelectedIndex = index;
    }

    private void ShowStep()
    {
        int i = steps.SelectedIndex;
        if (result == null || i < 0) return;
        var step = result.Steps[i];
        var p = step.Point;
        first.Enabled = previous.Enabled = i > 0;
        next.Enabled = last.Enabled = i < result.Steps.Count - 1;
        stepLabel.Text = $"Шаг {i} из {result.Steps.Count - 1}   {step.Kind}     x = {p.X:R}     f(x) = {p.F.value:R}\n" +
            $"Оценка по отрезку   R = {step.Radius:G6}     ε = {result.Accuracy:G6}";
        var graph = result.Graph;
        if (zoom.Checked)
        {
            double a = graph[0].X, b = graph[^1].X;
            double radius = Math.Max((b - a) / 200, Math.Abs(p.X) * 1e-13);
            double left = Math.Max(a, p.X - radius), right = Math.Min(b, p.X + radius);
            if (left >= right) zoom.Checked = false;
            else
            {
                try { graph = new Formula(formulaBox.Text).SampleInterval(left, right, 500, default); }
                catch (ArgumentException ex)
                {
                    zoom.Checked = false;
                    stepLabel.Text += $"\nНе удалось приблизить шаг. {ex.Message}";
                }
            }
        }
        chart.UpdatePlot(graph, result, i);
    }

    private void ShowHelp() => MessageBox.Show(this,
        "Для корня шаг Ньютона равен x − f(x)/f′(x). Для минимума и максимума он равен x − f′(x)/f″(x). " +
        "Производные вычисляются по правилам дифференцирования. Если шаг выходит за отрезок, используется деление пополам.\n\n" +
        "Функция должна быть определена на отрезке и гладкой внутри него. Поиск по сетке может пропустить узкие особенности или разрывы. " +
        "Среди найденных экстремумов и границ выбирается лучшее значение. Глобальность не гарантируется. Для корня выводится одна точка.\n\n" +
        "R — максимальное расстояние от x до границ уточнённого отрезка. Точность ε относится к x. " +
        "При выборе n знаков после запятой используется ε = 0,5 · 10⁻ⁿ, в истории показаны неокруглённые числа.\n\n" +
        "Пример для минимума   (x − 2)^2 + 1 на [−5, 5], ε = 0,0001. Для корня попробуйте x^2 − 2 на [0, 2]. " +
        "Умножение записывается явно, например 2*x. ln — натуральный логарифм, log — десятичный. Разрешены запятая и точка.\n\n" +
        "Выберите шаг в истории справа. «Приблизить шаг» показывает его окрестность. Повторное нажатие возвращает весь отрезок.",
        "Метод Ньютона", MessageBoxButtons.OK, MessageBoxIcon.Information);
}
