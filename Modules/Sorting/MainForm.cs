namespace Semester.Sorting;

public sealed partial class MainForm : Form
{
  private readonly DataGridView inputGrid = new();
  private readonly DataGridView resultsGrid = new();
  private readonly SortCanvas canvas = new();

  private readonly NumericUpDown countInput = new();
  private readonly NumericUpDown minInput = new();
  private readonly NumericUpDown maxInput = new();
  private readonly NumericUpDown delayInput = new();

  private readonly ComboBox directionInput = new();
  private readonly Label statusLabel = new();
  private readonly Button runButton = new();
  private readonly Button stopButton = new();

  private readonly Dictionary<string, CheckBox> algorithmChecks = new();
  private CancellationTokenSource? cancellation;
  public bool CanLeave => cancellation is null;
  private readonly ToolStripMenuItem dataMenu = new("Данные");
  private readonly ToolStripMenuItem runItem = new("Рассчитать");
  private readonly ToolStripMenuItem cancelItem = new("Остановить") { Enabled = false };
  private readonly Button generateButton = new();
  private readonly Button resultButton = new() { Enabled = false };

  public MainForm()
  {
    AutoScaleDimensions = new SizeF(7F, 15F);
    AutoScaleMode = AutoScaleMode.Font;

    Text = "Олимпиадные сортировки";
    StartPosition = FormStartPosition.CenterScreen;
    Font = new Font("Segoe UI", 9F);
    MinimumSize = new Size(800, 600);
    Size = new Size(1100, 760);

    MenuStrip menu = CreateMenu();
    CreateInterface(menu);
    directionInput.SelectedIndexChanged += (_, _) => ResetResults();
    foreach (var check in algorithmChecks.Values)
      check.CheckedChanged += (_, _) => ResetResults();
  }

  private MenuStrip CreateMenu()
  {
    var menu = new MenuStrip();

    var generateItem = new ToolStripMenuItem("Сгенерировать");
    var importExcelItem = new ToolStripMenuItem("Загрузить Excel, CSV или TXT");
    var importGoogleItem = new ToolStripMenuItem("Загрузить из Google Таблицы");
    var clearItem = new ToolStripMenuItem("Очистить");

    generateItem.Click += (_, _) => GenerateValues();
    importExcelItem.Click += async (_, _) => await ImportFileAsync();
    importGoogleItem.Click += async (_, _) => await ImportGoogleSheetAsync();
    clearItem.Click += (_, _) => ClearAll();

    dataMenu.DropDownItems.AddRange(
    [
        generateItem,
        importExcelItem,
        importGoogleItem,
        new ToolStripSeparator(),
        clearItem
    ]);

    var calculationsMenu = new ToolStripMenuItem("Вычисления");

    runItem.Click += async (_, _) => await RunSelectedAlgorithmsAsync();
    cancelItem.Click += (_, _) => cancellation?.Cancel();

    calculationsMenu.DropDownItems.AddRange([runItem, cancelItem]);

    var helpMenu = new ToolStripMenuItem("Справка");
    var algorithmsHelpItem = new ToolStripMenuItem(
        "Итерации и алгоритмы");
    algorithmsHelpItem.Click += (_, _) => ShowSortingHelp();
    helpMenu.DropDownItems.Add(algorithmsHelpItem);

    menu.Items.AddRange([dataMenu, calculationsMenu, helpMenu]);
    MainMenuStrip = menu;
    return menu;
  }

  private void CreateInterface(MenuStrip menu)
  {
    var root = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      Padding = new Padding(12, 0, 12, 12),
      ColumnCount = 1,
      RowCount = 5,
      BackColor = Color.FromArgb(248, 250, 252)
    };

    root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
    root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute, 161));
    root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

    var settings = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      ColumnCount = 1,
      RowCount = 3,
      Padding = new Padding(10, 7, 10, 7),
      BackColor = Color.White,
      Margin = new Padding(0, 0, 0, 10)
    };
    settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
    settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 63));
    settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

    var algorithms = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      WrapContents = true,
      AutoScroll = true,
      Margin = Padding.Empty
    };

    AddLabel(algorithms, "Алгоритмы");

    AddAlgorithmCheckBox(algorithms, "Пузырьковая", "Bubble", true);
    AddAlgorithmCheckBox(algorithms, "Вставками", "Insertion", true);
    AddAlgorithmCheckBox(algorithms, "Шейкерная", "Shaker", false);
    AddAlgorithmCheckBox(algorithms, "Быстрая", "Quick", true);
    AddAlgorithmCheckBox(algorithms, "BOGO", "Bogo", false);

    var options = new TableLayoutPanel
    {
      Dock = DockStyle.Fill,
      ColumnCount = 5,
      RowCount = 2,
      Margin = Padding.Empty
    };
    options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
    for (int i = 1; i < 5; i++)
      options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18));
    options.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    options.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

    directionInput.DropDownStyle = ComboBoxStyle.DropDownList;
    directionInput.Items.AddRange(["По возрастанию", "По убыванию"]);
    directionInput.SelectedIndex = 0;

    AddOption(options, "Порядок", directionInput);

    ConfigureNumber(countInput, 1, 50_000, 20);
    ConfigureNumber(minInput, -10000, 10000, 0);
    ConfigureNumber(maxInput, -10000, 10000, 100);
    ConfigureNumber(delayInput, 0, 1000, 15);

    AddOption(options, "Количество", countInput);
    AddOption(options, "Минимум", minInput);
    AddOption(options, "Максимум", maxInput);
    AddOption(options, "Задержка, мс", delayInput);

    var actions = new FlowLayoutPanel
    {
      Dock = DockStyle.Fill,
      WrapContents = false,
      AutoScroll = true,
      Margin = Padding.Empty
    };

    generateButton.Text = "Сгенерировать";
    generateButton.Size = new Size(140, 30);
    generateButton.BackColor = Color.FromArgb(226, 232, 240);
    generateButton.FlatStyle = FlatStyle.Flat;
    generateButton.Click += (_, _) => GenerateValues();

    runButton.Text = "Рассчитать";
    runButton.Width = 120;
    runButton.Height = 30;
    runButton.BackColor = Color.FromArgb(37, 99, 235);
    runButton.ForeColor = Color.White;
    runButton.FlatStyle = FlatStyle.Flat;
    runButton.Click += async (_, _) => await RunSelectedAlgorithmsAsync();

    stopButton.Text = "Остановить";
    stopButton.Width = 110;
    stopButton.Height = 30;
    stopButton.Enabled = false;
    stopButton.Click += (_, _) => cancellation?.Cancel();

    var helpButton = new Button
    {
      Text = "Об алгоритмах и итерациях",
      Width = 205,
      Height = 30,
      Margin = new Padding(12, 3, 3, 3)
    };
    helpButton.Click += (_, _) => ShowSortingHelp();

    resultButton.Text = "Результат…";
    resultButton.Size = new Size(105, 30);
    resultButton.Click += (_, _) => ShowResult();
    actions.Controls.AddRange(
        [generateButton, runButton, stopButton, resultButton, helpButton]);

    settings.Controls.Add(algorithms, 0, 0);
    settings.Controls.Add(options, 0, 1);
    settings.Controls.Add(actions, 0, 2);

    statusLabel.Dock = DockStyle.Fill;
    statusLabel.AutoEllipsis = true;
    statusLabel.TextAlign = ContentAlignment.MiddleLeft;
    statusLabel.Padding = new Padding(6, 0, 0, 0);
    statusLabel.Text = "Введите данные или выполните генерацию.";

    ConfigureInputGrid();
    ConfigureResultsGrid();

    var split = new SplitContainer
    {
      Dock = DockStyle.Fill,
      Orientation = Orientation.Vertical,
      SplitterWidth = 6,
      Margin = new Padding(0, 0, 0, 10)
    };

    split.Panel1.Controls.Add(inputGrid);
    var canvasHost = new Panel
    {
      Dock = DockStyle.Fill,
      AutoScroll = true,
      BackColor = Color.White
    };
    canvasHost.Controls.Add(canvas);
    split.Panel2.Controls.Add(canvasHost);
    canvasHost.Resize += (_, _) =>
    {
      canvas.ResizeForViewport();
      canvasHost.PerformLayout();
    };

    menu.Dock = DockStyle.Fill;
    root.Controls.Add(menu, 0, 0);
    root.Controls.Add(settings, 0, 1);
    root.Controls.Add(split, 0, 2);
    root.Controls.Add(resultsGrid, 0, 3);
    root.Controls.Add(statusLabel, 0, 4);

    Controls.Add(root);

    Shown += (_, _) =>
    {
      if (split.ClientSize.Width < 440)
        return;

      split.Panel1MinSize = 180;
      split.Panel2MinSize = 250;
      int maximumDistance =
          split.ClientSize.Width - split.SplitterWidth - split.Panel2MinSize;

      if (maximumDistance >= split.Panel1MinSize)
      {
        split.SplitterDistance = Math.Clamp(
            (int)(split.ClientSize.Width * 0.32),
            split.Panel1MinSize,
            maximumDistance);
      }
    };
  }

  private static void AddLabel(Control parent, string text)
  {
    parent.Controls.Add(new Label
    {
      Text = text,
      AutoSize = true,
      Padding = new Padding(8, 7, 2, 0)
    });
  }

  private static void AddOption(TableLayoutPanel parent, string caption, Control input)
  {
    int index = parent.Controls.Count / 2;
    parent.Controls.Add(new Label { Text = caption, AutoSize = true }, index, 0);
    input.Dock = DockStyle.Top;
    input.Margin = new Padding(3, 5, 10, 3);
    parent.Controls.Add(input, index, 1);
  }

  private void AddAlgorithmCheckBox(
      Control parent,
      string caption,
      string algorithm,
      bool isChecked)
  {
    var checkBox = new CheckBox
    {
      Text = caption,
      Tag = algorithm,
      Checked = isChecked,
      AutoSize = true,
      Padding = new Padding(2, 5, 2, 0)
    };

    algorithmChecks.Add(algorithm, checkBox);
    parent.Controls.Add(checkBox);
  }

  private static void ConfigureNumber(
      NumericUpDown control,
      decimal minimum,
      decimal maximum,
      decimal value)
  {
    control.Minimum = minimum;
    control.Maximum = maximum;
    control.Value = value;
  }

  private void ConfigureInputGrid()
  {
    inputGrid.Dock = DockStyle.Fill;
    inputGrid.AllowUserToAddRows = true;
    inputGrid.AllowUserToDeleteRows = true;
    inputGrid.RowHeadersWidth = 55;
    inputGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
    inputGrid.AutoGenerateColumns = false;
    inputGrid.Columns.Add(new DataGridViewTextBoxColumn
    {
      Name = "Value",
      HeaderText = "Число",
      DataPropertyName = "Value",
      SortMode = DataGridViewColumnSortMode.NotSortable
    });
    inputGrid.CellValueChanged += (_, _) => ResetResults();
    inputGrid.UserDeletedRow += (_, _) => ResetResults();
    SetInputValues([]);
  }

  private void ConfigureResultsGrid()
  {
    resultsGrid.Dock = DockStyle.Fill;
    resultsGrid.ReadOnly = true;
    resultsGrid.AllowUserToAddRows = false;
    resultsGrid.AllowUserToDeleteRows = false;
    resultsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
    resultsGrid.RowHeadersVisible = false;
    resultsGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
    resultsGrid.MultiSelect = false;
    resultsGrid.SelectionChanged += (_, _) =>
        resultButton.Enabled = resultsGrid.CurrentRow?.Tag is SortStat;
    resultsGrid.CellDoubleClick += (_, e) =>
    {
      if (e.RowIndex >= 0)
        ShowResult();
    };

    resultsGrid.Columns.Add("Algorithm", "Алгоритм");
    resultsGrid.Columns.Add("Time", "Время");
    resultsGrid.Columns.Add("Iterations", "Итераций");
    resultsGrid.Columns.Add("Result", "Результат");
    // Время и счётчики представлены строками с единицами измерения.
    // При алфавитной сортировке «10 мс» оказалось бы раньше «2 мс».
    foreach (DataGridViewColumn column in resultsGrid.Columns)
      column.SortMode = DataGridViewColumnSortMode.NotSortable;
    resultsGrid.Columns["Algorithm"]!.FillWeight = 28;
    resultsGrid.Columns["Time"]!.FillWeight = 18;
    resultsGrid.Columns["Iterations"]!.FillWeight = 16;
    resultsGrid.Columns["Result"]!.FillWeight = 38;
    resultsGrid.Columns["Iterations"]!.ToolTipText =
        "Количество сравнений элементов; для BOGO — перемешиваний.";
    resultsGrid.Columns["Time"]!.ToolTipText =
        "Короткие замеры — медиана пяти серий. Для BOGO и долгих расчётов — один запуск.";
  }

  private void ShowError(string message)
  {
    MessageBox.Show(
        this,
        message,
        "Ошибка",
        MessageBoxButtons.OK,
        MessageBoxIcon.Error);
  }

  private void ShowSortingHelp()
  {
    using var dialog = new SortingHelpDialog();
    dialog.ShowDialog(this);
  }

  private static string AlgorithmTitle(string name)
  {
    return name switch
    {
      "Bubble" => "Пузырьковая сортировка",
      "Insertion" => "Сортировка вставками",
      "Shaker" => "Шейкерная сортировка",
      "Quick" => "Быстрая сортировка",
      "Bogo" => "BOGO-сортировка",
      _ => name
    };
  }
}
