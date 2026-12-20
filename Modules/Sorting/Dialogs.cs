namespace Semester.Sorting;

internal sealed class SortingHelpDialog : Form
{
  private readonly List<(System.Windows.Forms.Timer Timer, Button Button)>
      playback = new();

  public SortingHelpDialog()
  {
    Text = "Итерации и алгоритмы сортировки";
    StartPosition = FormStartPosition.CenterParent;
    MinimumSize = new Size(560, 400);
    ClientSize = new Size(690, 500);
    Font = new Font("Segoe UI", 10F);
    BackColor = Color.White;

    var layout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      ColumnCount = 1,
      RowCount = 3,
      Padding = new Padding(16)
    };
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
    layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

    var heading = new Label
    {
      Text = "Как работают сортировки и что считается итерацией",
      Dock = DockStyle.Fill,
      Font = new Font(Font, FontStyle.Bold),
      TextAlign = ContentAlignment.MiddleLeft
    };

    var explanation = new RichTextBox
    {
      Dock = DockStyle.Fill,
      ReadOnly = true,
      BorderStyle = BorderStyle.None,
      BackColor = Color.White,
      DetectUrls = false,
      TabStop = false,
      Text = "ЧТО ОЗНАЧАЕТ «ИТЕРАЦИЙ»\n" +
          "В пузырьковой, сортировке вставками, шейкерной и быстрой " +
          "сортировке считается каждое сравнение чисел. " +
          "Это не число перестановок и не число кадров анимации. " +
          "Даже если числа уже стоят по порядку, алгоритм должен " +
          "сравнить их, чтобы в этом убедиться.\n\n" +
          "ПУЗЫРЬКОВАЯ\n" +
          "Сравнивает соседние числа и меняет их местами, если нужно. " +
          "Проходит по массиву, пока проход не закончится без обменов. " +
          "Итерация — одно сравнение соседей.\n\n" +
          "СОРТИРОВКА ВСТАВКАМИ\n" +
          "Берёт очередное число и вставляет его на нужное место " +
          "среди уже просмотренных. Итерация — сравнение этого числа " +
          "с одним из предыдущих.\n\n" +
          "ШЕЙКЕРНАЯ\n" +
          "Похожа на пузырьковую, но проходит по числам в обе стороны. " +
          "Итерация — сравнение соседей в прямом или обратном проходе.\n\n" +
          "БЫСТРАЯ\n" +
          "Выбирает опорное число, распределяет остальные по сторонам " +
          "от него и повторяет это для частей массива. Итерация — " +
          "сравнение числа с опорным.\n\n" +
          "BOGO\n" +
          "Случайно перемешивает числа, пока они не окажутся по порядку. " +
          "Здесь итерация означает одно перемешивание. Если массив " +
          "уже отсортирован, будет 0. Для BOGO можно выбрать не более " +
          "11 чисел, лимит — 200 000 перемешиваний.\n\n" +
          "Время не включает анимацию. Для коротких замеров показана медиана пяти серий. На малых " +
          "наборах оно может немного меняться между запусками.\n\n" +
          "ВВОД И РЕЗУЛЬТАТЫ\n" +
          "Для дробей подходят точка и запятая. В CSV с десятичной " +
          "запятой разделяйте столбцы точкой с запятой или заключайте числа " +
          "в кавычки. В TXT используйте пробел или новую строку. " +
          "Из Excel берётся первый лист, из Google Таблиц — общедоступный лист по ссылке. " +
          "При импорте пропускаются заголовки и другие поля, которые нельзя прочитать как числа. " +
          "После загрузки проверьте число пропущенных полей. Допустимо до 500 000 чисел, " +
          "32 МБ для файла и каждого распакованного листа Excel.\n\n" +
          "Нулевая задержка сразу показывает результат. Для больших " +
          "наборов (более 200 чисел) показывается только итог, в длинных " +
          "анимациях часть кадров пропускается. Дважды щёлкните строку " +
          "результата, чтобы просмотреть и скопировать все числа."
    };

    var tabs = new TabControl { Dock = DockStyle.Fill };
    var overviewPage = new TabPage("Общее")
    {
      BackColor = Color.White,
      Padding = new Padding(10)
    };
    overviewPage.Controls.Add(explanation);
    tabs.TabPages.Add(overviewPage);

    tabs.TabPages.Add(CreateDemoTab("Пузырьковая", "Bubble",
        "Сравнивает соседние числа и меняет их местами, если они стоят " +
        "не по порядку. После прохода самое большое число оказывается " +
        "справа. Итерация — одно сравнение соседей."));
    tabs.TabPages.Add(CreateDemoTab("Вставками", "Insertion",
        "Берёт очередное число и сдвигает большие числа вправо, " +
        "пока не найдёт место для вставки. Итерация — сравнение " +
        "вставляемого числа с предыдущим."));
    tabs.TabPages.Add(CreateDemoTab("Шейкерная", "Shaker",
        "Сравнивает соседей сначала слева направо, затем справа налево. " +
        "Так крупные числа уходят вправо, а мелкие — влево. " +
        "Итерация — одно сравнение соседей."));
    tabs.TabPages.Add(CreateDemoTab("Быстрая", "Quick",
        "Выбирает опорное число, распределяет числа по сторонам от него " +
        "и повторяет действие для частей массива. Итерация — " +
        "сравнение числа с опорным."));
    tabs.TabPages.Add(CreateDemoTab("BOGO", "Bogo",
        "Случайно перемешивает числа и после каждого перемешивания " +
        "проверяет порядок. Итерация — одно перемешивание. " +
        "Демонстрация использует три числа, чтобы её можно было досмотреть."));

    tabs.SelectedIndexChanged += (_, _) =>
    {
      foreach (var item in playback)
      {
        item.Timer.Stop();
        item.Button.Text = "Воспроизвести";
      }
    };

    var closeButton = new Button
    {
      Text = "Закрыть",
      Dock = DockStyle.Right,
      Width = 110,
      Height = 32,
      DialogResult = DialogResult.OK
    };
    AcceptButton = closeButton;
    CancelButton = closeButton;

    layout.Controls.Add(heading, 0, 0);
    layout.Controls.Add(tabs, 0, 1);
    layout.Controls.Add(closeButton, 0, 2);
    Controls.Add(layout);
  }

  private TabPage CreateDemoTab(
      string caption, string algorithm, string description)
  {
    var steps = Algorithms.Demo(algorithm);
    int position = 0;
    var page = new TabPage(caption)
    {
      BackColor = Color.White,
      Padding = new Padding(10)
    };
    var pageLayout = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      ColumnCount = 1,
      RowCount = 3
    };
    pageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
    pageLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
    pageLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

    var descriptionLabel = new Label
    {
      Text = description,
      Dock = DockStyle.Fill,
      TextAlign = ContentAlignment.MiddleLeft
    };
    var chartHost = new Panel
    {
      Dock = DockStyle.Fill,
      BackColor = Color.White
    };
    var chart = new SortCanvas();
    chartHost.Controls.Add(chart);
    chartHost.Resize += (_, _) => chart.ResizeForViewport();

    var controls = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      WrapContents = false,
      AutoScroll = true
    };
    var resetButton = new Button { Text = "Сначала", Width = 85 };
    var nextButton = new Button { Text = "Следующий шаг", Width = 125 };
    var playButton = new Button { Text = "Воспроизвести", Width = 135 };
    var stepLabel = new Label
    {
      AutoSize = true,
      Padding = new Padding(12, 6, 0, 0)
    };
    controls.Controls.AddRange(
        [resetButton, nextButton, playButton, stepLabel]);

    var timer = new System.Windows.Forms.Timer { Interval = 650 };
    playback.Add((timer, playButton));
    page.Disposed += (_, _) => timer.Dispose();

    void ShowCurrentStep()
    {
      var step = steps[position];
      chart.SetState("demo", caption, step.Values, step.Message);
      stepLabel.Text = $"Шаг {position + 1} из {steps.Count}";
      nextButton.Enabled = position < steps.Count - 1;
    }

    void Advance()
    {
      if (position < steps.Count - 1)
      {
        position++;
        ShowCurrentStep();
      }
      else
      {
        timer.Stop();
        playButton.Text = "Воспроизвести";
      }
    }

    timer.Tick += (_, _) => Advance();
    resetButton.Click += (_, _) =>
    {
      timer.Stop();
      playButton.Text = "Воспроизвести";
      position = 0;
      ShowCurrentStep();
    };
    nextButton.Click += (_, _) =>
    {
      timer.Stop();
      playButton.Text = "Воспроизвести";
      Advance();
    };
    playButton.Click += (_, _) =>
    {
      if (timer.Enabled)
      {
        timer.Stop();
        playButton.Text = "Воспроизвести";
      }
      else
      {
        if (position == steps.Count - 1)
          position = 0;
        ShowCurrentStep();
        timer.Start();
        playButton.Text = "Пауза";
      }
    };

    pageLayout.Controls.Add(descriptionLabel, 0, 0);
    pageLayout.Controls.Add(chartHost, 0, 1);
    pageLayout.Controls.Add(controls, 0, 2);
    page.Controls.Add(pageLayout);
    ShowCurrentStep();
    return page;
  }

}

internal sealed class PromptDialog : Form
{
  private readonly TextBox input = new();

  private PromptDialog(string title, string message)
  {
    Text = title;
    StartPosition = FormStartPosition.CenterParent;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    MinimizeBox = false;
    MaximizeBox = false;
    ClientSize = new Size(580, 145);

    var label = new Label
    {
      Text = message,
      AutoSize = true,
      Location = new Point(12, 15)
    };

    input.Location = new Point(12, 45);
    input.Width = 550;

    var okButton = new Button
    {
      Text = "OK",
      DialogResult = DialogResult.OK,
      Location = new Point(390, 95),
      Width = 80
    };

    var cancelButton = new Button
    {
      Text = "Отмена",
      DialogResult = DialogResult.Cancel,
      Location = new Point(482, 95),
      Width = 80
    };

    AcceptButton = okButton;
    CancelButton = cancelButton;

    Controls.AddRange([label, input, okButton, cancelButton]);
  }

  public static string? Show(
      IWin32Window owner,
      string title,
      string message)
  {
    using var dialog = new PromptDialog(title, message);

    return dialog.ShowDialog(owner) == DialogResult.OK
        ? dialog.input.Text.Trim()
        : null;
  }
}
