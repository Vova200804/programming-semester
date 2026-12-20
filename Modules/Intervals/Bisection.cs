namespace Curves;

internal static class Bisection
{
    internal static string Format(double value, int digits)
    {
        string text=value.ToString($"F{digits}",Experiment.Russian);
        return text.Any(c=>c is >= '1' and <= '9') ? text : text.TrimStart('-');
    }

    public static Outcome Search(Experiment job, double[] grid, CancellationToken token)
    {
        if (job.Goal!=Goal.Root) throw new Problem("Дихотомия в этой работе ищет корень.");
        var journal = new List<Pass>();
        int zeros = 0, index = -1;
        // Точный ноль в общем узле двух отрезков учитываем один раз.
        for (int i=0;i<grid.Length;i++)
        {
            if (grid[i]==0 || (i>0 && grid[i-1]!=0 && Math.Sign(grid[i])!=Math.Sign(grid[i-1])))
            {
                zeros++;
                index = i;
            }
        }
        if (zeros == 0) throw new Problem("Нет смены знака или точного нуля. Проверьте функцию и границы.");
        if (zeros > 1) throw new Problem($"Найдено несколько возможных корней ({zeros}). Сузьте отрезок.");
        if (grid[index]==0) return new Outcome(job.PointAt(index),0,journal);

        // На всём отрезке обнаружен один переход через ноль.
        double l=job.Start, r=job.End, fl=grid[0], fr=grid[^1];
        double original = Math.Max(Math.Abs(grid[index-1]),Math.Abs(grid[index]));
        for (int k=1; k<=2048; k++)
        {
            token.ThrowIfCancellationRequested();
            double c=l+(r-l)/2;
            if (c==l || c==r) break;
            double fc=job.Value(c);
            journal.Add(new Pass(k,l,r,c,fc));
            if (fc==0) return new Outcome(c,0,journal);

            // Оставляем половину, на концах которой знаки различаются.
            if (Math.Sign(fc)==Math.Sign(fl)) { l=c; fl=fc; }
            else { r=c; fr=fc; }

            if (r-l <= job.Tolerance)
            {
                // Уточняем ответ, если концы ещё округляются по-разному
                // или невязка пока не уменьшилась относительно начальной сетки.
                bool stable = Math.Round(l,job.Places)==Math.Round(r,job.Places);
                if (stable && Math.Min(Math.Abs(fl),Math.Abs(fr)) <= original*1e-8) break;
            }
        }
        if (r-l > job.Tolerance) throw new Problem("Недостаточно разрядов для заданной точности по x.");
        // Потеря младших разрядов может превратить плавное изменение
        // в скачок между двумя постоянными ненулевыми значениями.
        double radius = Math.Max(job.Tolerance,64*(r-l));
        double before = Math.Max(job.Start,l-radius), after = Math.Min(job.End,r+radius);
        if (before<l && after>r && job.Value(before)==fl && job.Value(after)==fr)
            throw new Problem("Смена знака ненадёжна из-за потери точности при вычислении функции.");
        bool chooseLeft = Math.Abs(fl) <= Math.Abs(fr);
        double x = l+(r-l)*0.5;
        if (x==l || x==r) x = chooseLeft ? l : r;
        return new Outcome(x,job.Value(x),journal);
    }
}
