using System.Data;

namespace Semester.Sorting;

public sealed partial class MainForm
{
  private readonly DataTable input = new();

  private void GenerateValues()
  {
    if (minInput.Value > maxInput.Value)
    {
      ShowError("Минимальное значение не может быть больше максимального.");
      return;
    }

    int minimum = (int)minInput.Value;
    int maximum = (int)maxInput.Value;
    var values = new double[(int)countInput.Value];

    for (int i = 0; i < values.Length; i++)
      values[i] = Random.Shared.Next(minimum, maximum + 1);

    SetInputValues(values);
    statusLabel.Text = $"Сгенерировано элементов: {values.Length}.";
  }

  private void SetInputValues(IEnumerable<double> values)
  {
    inputGrid.CancelEdit();
    inputGrid.DataSource = null;
    input.Clear();
    if (input.Columns.Count == 0)
      input.Columns.Add("Value", typeof(string));

    input.BeginLoadData();
    try
    {
      foreach (double value in values)
        input.Rows.Add(value.ToString());
    }
    finally
    {
      input.EndLoadData();
      inputGrid.DataSource = input;
    }

    ResetResults();
  }

  private double[] ReadInputValues()
  {
    inputGrid.EndEdit();
    inputGrid.BindingContext?[input].EndCurrentEdit();
    var values = new List<double>();
    foreach (DataRowView row in input.DefaultView)
    {
      string text = row["Value"].ToString()?.Trim() ?? "";
      if (text is "" or "." or ",")
        continue;
      if (!NumberReader.TryNumber(text, out double value))
        throw new FormatException($"Проверьте число в строке {input.Rows.IndexOf(row.Row) + 1}. Возможна потеря точности или выход за диапазон.");

      values.Add(value);
    }

    if (values.Count == 0)
      throw new InvalidOperationException("Введите хотя бы одно число.");

    return values.ToArray();
  }

  private void SetBusy(bool busy)
  {
    runButton.Enabled = runItem.Enabled = dataMenu.Enabled = !busy;
    generateButton.Enabled = inputGrid.Enabled = !busy;
    countInput.Enabled = minInput.Enabled = maxInput.Enabled = !busy;
    directionInput.Enabled = delayInput.Enabled = !busy;
    foreach (var check in algorithmChecks.Values)
      check.Enabled = !busy;
    stopButton.Enabled = cancelItem.Enabled = busy;
  }

  private async Task ExecuteAsync(Func<CancellationToken, Task> action)
  {
    if (cancellation is not null || IsDisposed)
      return;

    using var operation = new CancellationTokenSource();
    cancellation = operation;
    try
    {
      SetBusy(true);
      await action(operation.Token);
    }
    catch (OperationCanceledException) when (operation.IsCancellationRequested)
    {
      if (!IsDisposed && !Disposing)
      {
        ResetResults();
        statusLabel.Text = "Выполнение остановлено.";
      }
    }
    catch (Exception exception)
    {
      if (!IsDisposed && !Disposing)
      {
        statusLabel.Text = "Выполнение завершилось с ошибкой.";
        ShowError(exception.Message);
      }
    }
    finally
    {
      cancellation = null;
      if (!IsDisposed && !Disposing)
        SetBusy(false);
    }
  }

  protected override void OnFormClosing(FormClosingEventArgs e)
  {
    base.OnFormClosing(e);
    if (!e.Cancel)
      cancellation?.Cancel();
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
      cancellation?.Cancel();
    base.Dispose(disposing);
    if (disposing)
      input.Dispose();
  }

  private Task RunSelectedAlgorithmsAsync() => ExecuteAsync(async token =>
  {
    double[] source = ReadInputValues();
    string[] selected = algorithmChecks.Where(item => item.Value.Checked)
        .Select(item => item.Key).ToArray();
    if (selected.Length == 0)
      throw new InvalidOperationException("Выберите хотя бы один алгоритм сортировки.");

    bool ascending = directionInput.SelectedIndex == 0;
    int delay = (int)delayInput.Value;
    bool animate = delay > 0 && source.Length <= Algorithms.AnimationSizeLimit;
    ResetResults();

    var statistics = new List<SortStat>();
    foreach (string name in selected)
    {
      if (name == "Bogo" && source.Length > Algorithms.BogoSizeLimit)
      {
        resultsGrid.Rows.Add(AlgorithmTitle(name), "—", "—",
            $"Пропущено: максимум {Algorithms.BogoSizeLimit} чисел");
        continue;
      }

      statusLabel.Text = $"Измерение времени — {AlgorithmTitle(name)}…";
      var stat = await Task.Run(() => Algorithms.Benchmark(name, source, ascending, token), token);
      token.ThrowIfCancellationRequested();
      statistics.Add(stat);
      int index = resultsGrid.Rows.Add(AlgorithmTitle(name),
          $"{stat.ElapsedMilliseconds:F6} мс", stat.Iterations.ToString("N0"),
          stat.Success ? "Отсортировано" : $"Лимит {Algorithms.BogoAttemptLimit:N0} попыток");
      resultsGrid.Rows[index].Tag = stat;
      resultButton.Enabled = true;
    }

    var ranked = statistics.Where(stat => stat.Success)
        .OrderBy(stat => stat.ElapsedMilliseconds).ToArray();
    string comparison = ranked.Length switch
    {
      0 => "Ни один алгоритм не завершил сортировку.",
      1 => "Сортировка завершена. Для сравнения нужны два завершившихся алгоритма.",
      _ => $"Самый быстрый в этом замере: {AlgorithmTitle(ranked[0].Algorithm)}." +
           (source.Length < 50 ? " На малом наборе лидер может меняться." : "")
    };
    if (ranked.Length > 1)
    {
      foreach (DataGridViewRow row in resultsGrid.Rows)
        if (ReferenceEquals(row.Tag, ranked[0]))
          row.Cells["Result"].Value = "Отсортировано — лучший результат по времени";
    }

    if (animate && statistics.Count > 0)
    {
      statusLabel.Text = "Выполняется визуализация…";
      var frames = await Task.Run(() => statistics.ToDictionary(stat => stat.Algorithm,
          stat => Algorithms.Frames(stat.Algorithm, source, ascending, token)), token);
      token.ThrowIfCancellationRequested();

      int count = frames.Values.Max(list => list.Count);
      for (int frame = 0; frame < count; frame++)
      {
        foreach (var (name, steps) in frames)
          if (frame < steps.Count)
            canvas.SetState(name, AlgorithmTitle(name), steps[frame].Values, steps[frame].Message);
        await Task.Delay(delay, token);
        token.ThrowIfCancellationRequested();
      }
    }

    foreach (var stat in statistics)
      canvas.SetState(stat.Algorithm, AlgorithmTitle(stat.Algorithm), stat.Values,
          stat.Success ? "Сортировка завершена" : "Достигнут лимит попыток");
    statusLabel.Text = comparison;
  });

  private async Task ImportFileAsync()
  {
    using var dialog = new OpenFileDialog
    {
      Title = "Загрузка данных",
      Filter = "Excel, CSV или TXT (*.xlsx;*.csv;*.txt)|*.xlsx;*.csv;*.txt|" +
          "Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|Текст (*.txt)|*.txt"
    };
    if (dialog.ShowDialog(this) != DialogResult.OK)
      return;

    string path = dialog.FileName;
    await ExecuteAsync(async token =>
    {
      statusLabel.Text = "Загрузка файла…";
      var values = await Task.Run(() => NumberReader.ReadFile(path, token), token);
      token.ThrowIfCancellationRequested();
      ApplyImport(values);
    });
  }

  private async Task ImportGoogleSheetAsync()
  {
    string? link = PromptDialog.Show(this, "Google Таблица",
        "Введите общедоступную ссылку на Google Таблицу:");
    if (string.IsNullOrWhiteSpace(link))
      return;

    await ExecuteAsync(async token =>
    {
      statusLabel.Text = "Загрузка Google Таблицы…";
      var values = await NumberReader.ReadGoogleAsync(link, token);
      token.ThrowIfCancellationRequested();
      ApplyImport(values);
    });
  }

  private void ApplyImport(ImportedValues values)
  {
    if (values.Count == 0)
      throw new InvalidDataException("В таблице не найдены числа.");

    SetInputValues(values);
    statusLabel.Text = $"Загружено элементов: {values.Count}." +
        (values.Skipped > 0 ? $" Пропущено непустых полей: {values.Skipped}. Проверьте числа и разделители." : "");
  }

  private void ClearAll()
  {
    SetInputValues([]);
    statusLabel.Text = "Данные очищены.";
  }

  private void ResetResults()
  {
    if (resultsGrid.Rows.Count > 0)
    {
      resultsGrid.Rows.Clear();
      resultButton.Enabled = false;
      statusLabel.Text = "Исходные данные изменены. Повторите расчёт.";
    }
    canvas.Clear();
  }

  private void ShowResult()
  {
    if (resultsGrid.CurrentRow?.Tag is not SortStat stat)
      return;

    using var dialog = new Form
    {
      Text = $"{AlgorithmTitle(stat.Algorithm)} — " +
             (stat.Success ? "результат" : "лимит попыток, последнее состояние"),
      StartPosition = FormStartPosition.CenterParent,
      ClientSize = new Size(480, 450),
      MinimizeBox = false
    };
    var text = new TextBox
    {
      Dock = DockStyle.Fill,
      Multiline = true,
      WordWrap = false,
      ReadOnly = true,
      ScrollBars = ScrollBars.Both,
      Text = string.Join(Environment.NewLine, stat.Values)
    };
    dialog.Controls.Add(text);
    dialog.ShowDialog(this);
  }
}
