using System;
using System.Windows.Media;

namespace Semester;

internal sealed record Assignment(int Number, string Title, string Description, string Keywords,
                                  string Color, Func<object> Create)
{
    public string Label => Number == 0 ? "Контрольная" : $"ЛР {Number:00}";
    public Brush Accent { get; } = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Color));

    public static readonly Assignment[] All =
    [
        new(2, "Олимпиадные сортировки", "Сравнение пяти алгоритмов",
            "пузырьковая вставками шейкерная быстрая bogo бого массив время",
            "#166BA7", () => new Sorting.MainForm()),
        new(3, "Метод дихотомии", "Поиск корня делением отрезка пополам",
            "корень уравнения бисекция половинное деление",
            "#08786D", () => new Curves.Workspace(Curves.Method.Bisection)),
        new(4, "Золотое сечение", "Корень, минимум или максимум",
            "метод золотого сечения экстремум оптимизация",
            "#AD650E", () => new Curves.Workspace(Curves.Method.GoldenSection)),
        new(5, "Метод Ньютона", "Поиск корня и экстремумов",
            "касательная производная минимум максимум корень уравнения",
            "#7056B3", () => new Newton.MainForm()),
        new(6, "Определённый интеграл", "Прямоугольники, трапеции и Симпсон",
            "вычисление определенного интеграла интегрирование площадь квадратуры симпсона",
            "#166BA7", () => new IntegralLab.MainWindow()),
        new(7, "Наименьшие квадраты", "Подбор кривой по точкам",
            "мнк метод наименьших квадратов аппроксимация полином экспонента регрессия",
            "#08786D", () => new Mnk.MainWindow()),
        new(8, "Решение СЛАУ", "Гаусс, Жордан–Гаусс и Крамер",
            "методы решения слау систем линейных алгебраических уравнений матрица крамера гаусса жордана",
            "#08786D", () => new LinearSystems.MainForm()),
        new(9, "Покоординатный спуск", "Минимум функции двух переменных",
            "метод покоординатного спуска оптимизация линии уровня",
            "#7056B3", () => new CoordinateDescent.MainWindow()),
        new(0, "Квадратные уравнения", "Дискриминант и теорема Виета",
            "кр корни проверка квадратного уравнения виет",
            "#AD650E", () => new Quadratics.MainWindow())
    ];

    public bool Matches(string query)
    {
        string entry = $"{Label} {Title} {Description} {Keywords}".Replace('ё','е');
        foreach (var word in query.Replace('ё','е').Replace('Ё','Е').Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (!entry.Contains(word, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }
}
