namespace Semester.Sorting;

internal sealed class SortCanvas : Control
{
  private readonly Dictionary<string, VisualState> states = new();
  private int minWidth;
  private int SectionHeight => Math.Max(135, Font.Height * 8);

  public SortCanvas()
  {
    Location = Point.Empty;
    Margin = Padding.Empty;
    DoubleBuffered = true;
    BackColor = Color.White;
    ResizeRedraw = true;
  }

  public void SetState(string key, string title, double[] values, string status)
  {
    // Кадры неизменяемые. Во всех перестановках набор подписей один и тот же.
    if (!states.ContainsKey(key) && values.Length is > 0 and <= Algorithms.AnimationSizeLimit)
    {
      int slot = values.Max(v => TextRenderer.MeasureText(v.ToString(), Font).Width + 3);
      minWidth = Math.Max(minWidth, Math.Min(30_000, slot * values.Length + 32));
    }

    states[key] = new VisualState(title, values, status);
    ResizeForViewport();
    Invalidate();
  }

  public void Clear()
  {
    states.Clear();
    minWidth = 0;
    ResizeForViewport();
    Invalidate();
  }

  public void ResizeForViewport()
  {
    if (Parent is not Panel host)
      return;

    int height = states.Count * SectionHeight;
    int width = host.Width - (height > host.Height ? SystemInformation.VerticalScrollBarWidth : 0);
    int available = host.Height - (minWidth > width ? SystemInformation.HorizontalScrollBarHeight : 0);
    if (height > available)
      width = host.Width - SystemInformation.VerticalScrollBarWidth;

    Size = new Size(Math.Max(minWidth, Math.Max(1, width)), Math.Max(height, available));
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    base.OnPaint(e);
    e.Graphics.Clear(BackColor);
    if (states.Count == 0)
    {
      TextRenderer.DrawText(e.Graphics, "Здесь будет отображаться процесс сортировки.",
          Font, new Point(15, 15), Color.DimGray);
      return;
    }

    int sectionHeight = Math.Max(SectionHeight, ClientSize.Height / states.Count);
    int index = 0;
    foreach (VisualState state in states.Values)
    {
      Rectangle area = new(8, index * sectionHeight + 5,
          Math.Max(10, ClientSize.Width - 16), sectionHeight - 10);
      if (area.IntersectsWith(e.ClipRectangle))
        DrawState(e.Graphics, area, state);
      index++;
    }
  }

  private void DrawState(Graphics graphics, Rectangle area, VisualState state)
  {
    using var barBrush = new SolidBrush(Color.FromArgb(45, 125, 210));
    using var negativeBrush = new SolidBrush(Color.FromArgb(217, 119, 6));
    using var titleFont = new Font(Font, FontStyle.Bold);
    graphics.DrawRectangle(Pens.LightGray, area);

    int headingLeft = area.Left + 8 - Left;
    int headingWidth = Math.Max(1, (Parent?.ClientSize.Width ?? area.Width) - 32);
    var line = new Rectangle(headingLeft, area.Top + 4, headingWidth, Font.Height + 4);
    TextRenderer.DrawText(graphics, state.Title, titleFont, line, Color.FromArgb(35, 35, 35),
        TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    line.Y += line.Height;
    TextRenderer.DrawText(graphics, state.Status, Font, line, Color.DimGray,
        TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

    var values = state.Values;
    if (values.Length == 0)
      return;

    int chartTop = line.Bottom + 3;
    int bottom = area.Bottom - Font.Height - 8;
    int chartHeight = Math.Max(1, bottom - chartTop);
    double min = values.Min();
    double max = values.Max();
    double scale = Math.Max(Math.Abs(min), Math.Abs(max));
    if (scale == 0)
      scale = 1;

    // Сначала масштабируем, чтобы max - min не переполнилось на больших числах.
    double upper = Math.Max(0, max / scale);
    double lower = Math.Min(0, min / scale);
    double range = upper == lower ? 1 : upper - lower;
    float Y(double value) => (float)(chartTop + (upper - value / scale) / range * chartHeight);
    float zero = Y(0);
    bool showNumbers = values.Length <= Algorithms.AnimationSizeLimit;
    int bars = Math.Min(values.Length, Math.Max(1, area.Width - 16));
    float spacing = Math.Max(1, (area.Width - 16f) / bars);

    for (int i = 0; i < bars; i++)
    {
      int index = bars == 1 ? 0 : (int)((long)i * (values.Length - 1) / (bars - 1));
      double value = values[index];
      float x = area.Left + 8 + spacing * i;
      float y = Y(value);
      graphics.FillRectangle(value < 0 ? negativeBrush : barBrush, x, Math.Min(zero, y),
          Math.Max(1, spacing - 2), Math.Max(1, Math.Abs(zero - y)));

      if (showNumbers)
        TextRenderer.DrawText(graphics, value.ToString(), Font,
            new Rectangle((int)x, bottom + 3, (int)spacing, Font.Height + 2), Color.DimGray,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }
    graphics.DrawLine(Pens.Gray, area.Left + 8, zero, area.Right - 8, zero);

    if (!showNumbers)
      TextRenderer.DrawText(graphics, $"n = {values.Length}    min = {min}    max = {max}",
          Font, new Point(area.Left + 8, bottom + 3), Color.DimGray);
  }

  private sealed record VisualState(string Title, double[] Values, string Status);
}
