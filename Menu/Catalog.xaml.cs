using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace Semester;

public partial class Catalog : Window
{
    // Окна создаются при первом выборе. При возврате введённые данные остаются в памяти.
    private readonly Dictionary<Assignment, Window> windows = [];
    private readonly Dictionary<Assignment, Forms.Form> forms = [];
    private bool exiting;

    public Catalog()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        foreach (var lab in Assignment.All)
        {
            var tile = new Button { DataContext = lab, Style = (Style)FindResource("Tile") };
            tile.Click += (_, _) => Open(lab);
            Cards.Children.Add(tile);
        }
    }

    private void Resize(object sender, SizeChangedEventArgs e)
    {
        Cards.Columns = e.NewSize.Width >= 874 ? 3 : 2;
    }

    private void Search(object sender, TextChangedEventArgs e)
    {
        var query = Query.Text.Trim();
        Clear.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        int count = 0;
        foreach (Button button in Cards.Children)
        {
            var match = ((Assignment)button.DataContext).Matches(query);
            button.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) count++;
        }
        NoMatches.Visibility = count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Scroll.ScrollToTop();
    }

    private void ClearSearch(object sender, RoutedEventArgs e)
    {
        Query.Clear();
        Query.Focus();
    }

    private void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Query.Focus();
            Query.SelectAll();
        }
        else if (e.Key == Key.Escape && Query.Text.Length > 0) ClearSearch(sender, e);
        else if (e.Key == Key.Enter && Query.IsKeyboardFocused)
        {
            var choice = Cards.Children.OfType<Button>().FirstOrDefault(b => b.IsVisible);
            if (choice != null) Open((Assignment)choice.DataContext);
        }
        else return;
        e.Handled = true;
    }

    private void Back()
    {
        if (exiting) return;
        Query.Clear();
        Show();
        Activate();
    }

    private void Open(Assignment lab)
    {
        try
        {
            if (!windows.ContainsKey(lab) && !forms.ContainsKey(lab))
            {
                switch (lab.Create())
                {
                    case Window window:
                        Navigation.Attach(window, lab, Back);
                        window.Closed += (_, _) => { windows.Remove(lab); Back(); };
                        windows.Add(lab, window);
                        break;
                    case Forms.Form form:
                        Navigation.Attach(form, lab, Back);
                        form.FormClosed += (_, _) => { forms.Remove(lab); Back(); };
                        forms.Add(lab, form);
                        break;
                    default: throw new InvalidOperationException("Неизвестный тип окна.");
                }
            }

            if (windows.TryGetValue(lab, out var view))
            {
                view.Show();
                view.Activate();
            }
            else
            {
                forms[lab].Show();
                forms[lab].Activate();
            }
            Hide();
        }
        catch (Exception ex)
        {
            Back();
            MessageBox.Show(this, ex.GetBaseException().Message, "Ошибка открытия работы",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnExit(object? sender, CancelEventArgs e)
    {
        exiting = true;
        foreach (var form in forms.Values.ToArray()) form.Close();
        foreach (var window in windows.Values.ToArray()) window.Close();
    }
}
