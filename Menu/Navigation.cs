using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Semester;

internal static class Navigation
{
    private const string Caption = "←  Все работы";
    private const int BarHeight = 40;

    public static void Attach(Window window, Assignment lab, Action back)
    {
        var area = SystemParameters.WorkArea;
        double scale = Math.Min(1, Math.Min(area.Width / window.MinWidth, (area.Height - BarHeight) / window.MinHeight));
        var page = (FrameworkElement)window.Content;
        if (scale < 1) page.LayoutTransform = new ScaleTransform(scale, scale);
        var button = new Button
        {
            Content = Caption, Name = "BackToMenu", Cursor = Cursors.Hand, Style = null,
            Background = Brushes.White, Foreground = lab.Accent, BorderThickness = new Thickness(0),
            FontFamily = new FontFamily("Segoe UI"), FontSize = 14, FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Вернуться к выбору метода и сохранить введённые данные до выхода"
        };
        button.Click += (_, _) => { window.Hide(); back(); };
        var bar = new Grid { Background = Brushes.White, Height = BarHeight };
        bar.Children.Add(button);
        bar.Children.Add(new TextBlock
        {
            Text = lab.Number == 0 ? lab.Label : "Семестровая работа", FontSize = 13, Foreground = Brushes.SlateGray,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0,0,20,0)
        });
        DockPanel.SetDock(bar, Dock.Top);
        window.Content = null;
        window.Content = new DockPanel { Children = { bar, page } };
        window.MinHeight = Math.Min(area.Height, window.MinHeight + BarHeight);
        window.MinWidth = Math.Min(area.Width, window.MinWidth);
        window.Height = Math.Min(window.Height + BarHeight, area.Height);
        window.Width = Math.Min(window.Width, area.Width);
    }

    public static void Attach(Forms.Form form, Assignment lab, Action back)
    {
        form.SuspendLayout();
        if (form.StartPosition == Forms.FormStartPosition.CenterParent)
            form.StartPosition = Forms.FormStartPosition.CenterScreen;
        int dpi = form.DeviceDpi;
        int Pixels(int value) => (int)Math.Round(value * dpi / 96.0);
        var bar = new Forms.Panel { Dock = Forms.DockStyle.Top, Height = Pixels(BarHeight), BackColor = Drawing.Color.White };
        var button = new Forms.Button
        {
            Name = "BackToMenu", Text = Caption, Dock = Forms.DockStyle.Left,
            Width = Pixels(139), Font = new Drawing.Font("Segoe UI", 10, Drawing.FontStyle.Bold),
            ForeColor = Drawing.ColorTranslator.FromHtml(lab.Color), Cursor = Forms.Cursors.Hand,
            FlatStyle = Forms.FlatStyle.Flat, FlatAppearance = { BorderSize = 0 }
        };
        button.Click += (_, _) =>
        {
            if (form is Sorting.MainForm { CanLeave: false } || form is LinearSystems.MainForm { MainMenuStrip.Enabled: false })
            {
                Forms.MessageBox.Show(form, "Дождитесь окончания операции или отмените её.", "Операция выполняется");
                return;
            }
            form.Hide();
            back();
        };
        bar.Controls.Add(button);
        bar.Controls.Add(new Forms.Label
        {
            Text = lab.Label, ForeColor = Drawing.Color.SlateGray, Dock = Forms.DockStyle.Right,
            TextAlign = Drawing.ContentAlignment.MiddleRight, Padding = new Forms.Padding(0,0,Pixels(20),0),
            Width = Pixels(156), Font = new Drawing.Font("Segoe UI", 10)
        });
        form.Controls.Add(bar);
        bar.SendToBack();
        var area = Forms.Screen.FromControl(form).WorkingArea;
        form.MinimumSize = new Drawing.Size(Math.Min(area.Width,form.MinimumSize.Width),
                                            Math.Min(area.Height,form.MinimumSize.Height + bar.Height));
        form.Size = new Drawing.Size(Math.Min(area.Width,form.Width), Math.Min(area.Height,form.Height + bar.Height));
        form.ResumeLayout(true);
    }
}
