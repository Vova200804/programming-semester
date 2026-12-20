using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Curves;

public partial class Workspace : Window
{
    private CancellationTokenSource? active;
    private bool ready;
    private Goal Mode => (Goal)Target.SelectedIndex;

    private readonly Method method;

    public Workspace(Method method)
    {
        InitializeComponent();
        this.method = method;
        if (method == Method.Bisection)
        {
            Title = "Метод дихотомии";
            NumberLabel.Text = "03";
            TargetCaption.Visibility = Target.Visibility = Visibility.Collapsed;
            Hint.Visibility = Visibility.Visible;
            FirstColumn.Header = "c = (a+b)/2";
            SecondColumn.Header = "f(c)";
        }
        ready = true;
        Figure.Readout += text => Coordinates.Text = text;
        Loaded += (_,_) => Run(false);
        Closed += (_,_) => active?.Cancel();
        PreviewKeyDown += (_,args) => { if (args.Key==Key.Escape) active?.Cancel(); };
        Details.Collapsed += (_,_) => Steps.SelectedItem=null;
    }

    private void Display(string text, bool invalid = false, bool answer = false)
    {
        Feedback.Background = invalid ? new SolidColorBrush(Color.FromRgb(255,239,231))
                                      : new SolidColorBrush(Color.FromRgb(226,244,240));
        FeedbackTitle.Text = invalid ? "Проверьте данные" : answer ? "Ответ" : "Состояние";
        Reply.Foreground = invalid ? Brushes.Maroon : new SolidColorBrush(Color.FromRgb(7,102,94));
        Reply.FontSize = answer ? 18 : 14;
        Reply.FontWeight = answer ? FontWeights.SemiBold : FontWeights.Normal;
        Reply.Text = text;
    }

    private void ResetView()
    {
        StepPane.Visibility = MarkerKey.Visibility = Visibility.Collapsed;
        Steps.ItemsSource = null;
        Figure.Reset();
        Solve.Content = Mode switch
        {
            Goal.Maximum => "Найти максимум",
            Goal.Minimum => "Найти минимум",
            _ => "Найти корень"
        };
    }

    private void Edited(object sender, RoutedEventArgs args)
    {
        if (!ready) return;
        ResetView();
        Display("Данные изменены. Повторите расчёт.");
    }

    private void Compute(object sender, RoutedEventArgs args) => Run(sender==Draw);
    private void Cancel(object sender, RoutedEventArgs args) => active?.Cancel();

    private async void Run(bool plotOnly)
    {
        if (active!=null) return;
        using var request = new CancellationTokenSource();
        active=request;
        try
        {
            ResetView();
            var job = Experiment.FromFields(Fx.Text,A.Text,B.Text,K.Text,Mode,method,plotOnly);
            Fields.IsEnabled=false;
            Stop.Visibility=Visibility.Visible;
            Display("Вычисление…");
            var values=await Task.Run(()=>job.Sample(request.Token),request.Token);
            request.Token.ThrowIfCancellationRequested();
            Figure.Plot(job,values);
            if (plotOnly)
            {
                Display("График построен. Наведите указатель на кривую, чтобы увидеть координаты.");
                return;
            }
            var result=await Task.Run(()=>job.Solve(request.Token),request.Token);
            request.Token.ThrowIfCancellationRequested();
            Display(job.Answer(result.X),answer:true);
            Figure.Mark(result.X,result.Y);
            Legend.Text=Mode switch { Goal.Minimum=>"Минимум", Goal.Maximum=>"Максимум", _=>"Корень" };
            MarkerKey.Visibility=Visibility.Visible;
            if (result.Log.Count>0)
            {
                StepsCaption.Text=$"Ход вычислений  ·  {result.Log.Count}";
                Steps.ItemsSource=result.Log;
                StepPane.Visibility=Visibility.Visible;
            }
        }
        catch (OperationCanceledException) { Display("Расчёт отменён."); }
        catch (Problem e) { Display(e.Message,invalid:true); }
        catch (ArithmeticException) { Display("Уменьшите диапазон чисел или число знаков.",invalid:true); }
        finally
        {
            active=null;
            Fields.IsEnabled=true;
            Stop.Visibility=Visibility.Collapsed;
        }
    }

    private void PickStep(object sender, SelectionChangedEventArgs args)
    {
        if (ready) Figure.Select(Steps.SelectedItem as Pass?);
    }

    private void Erase(object sender, RoutedEventArgs args)
    {
        ready=false;
        Fx.Clear(); A.Clear(); B.Clear(); K.Clear();
        ready=true;
        ResetView();
        Display("Поля очищены.");
        Fx.Focus();
    }

    private void Preset(object sender, RoutedEventArgs args)
    {
        ready=false;
        (Fx.Text,A.Text,B.Text)= Mode switch
        {
            Goal.Minimum=>("(x-1.25)^2+3","-2","4"),
            Goal.Maximum=>("-(x-1.25)^2-3","-2","4"),
            _=>("x^2+2*x-6","0","2")
        };
        K.Text="3";
        ready=true;
        Run(false);
    }
}
