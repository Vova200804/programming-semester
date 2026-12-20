namespace Curves;

internal static class GoldenSection
{
    // Коэффициент отсечения меньшей части интервала, 1 / φ².
    private static readonly double Cut = 2/(3+Math.Sqrt(5));

    internal static string Format(double value, int digits)
    {
        double rounded = Math.Round(value,digits,MidpointRounding.AwayFromZero);
        if (rounded==0) return "0";
        int places = double.IsInteger(value) ? 0 : digits;
        return rounded.ToString($"F{places}",Experiment.Russian);
    }

    public static Outcome Search(Experiment job, double[] grid, CancellationToken token)
    {
        var journal = new List<Pass>();
        double Cost(double y) => job.Goal switch
        {
            Goal.Root => Math.Abs(y),
            Goal.Maximum => -y,
            _ => y
        };
        bool root = job.Goal==Goal.Root;
        int sign = Math.Sign(grid[0]);
        bool sameSign = root && sign!=0 && sign==Math.Sign(grid[^1]);
        (double Value, double Error) At(double x)
        {
            var (y,error)=job.Formula.WithRemainder(x);
            if (sameSign && y!=0 && Math.Sign(y)!=sign)
                throw new Problem("Обнаружены две смены знака. Сузьте интервал.");
            return (Cost(y),root ? 0 : Cost(error));
        }

        // Убывание после участка роста нарушает предположение об одной впадине.
        // Равные соседние значения сами по себе не задают направление.
        bool up=false;
        int closest=0, exact=0;
        for (int k=0;k<grid.Length;k++)
        {
            double current=Cost(grid[k]);
            if (sameSign && grid[k]!=0 && Math.Sign(grid[k])!=sign)
                throw new Problem("Обнаружены две смены знака. Сузьте интервал.");
            if (current<Cost(grid[closest])) closest=k;
            if (grid[k]==0) exact++;
            if (k==0) continue;
            double previous=Cost(grid[k-1]);
            if (current>previous) up=true;
            if (up && current<previous)
                throw new Problem("На отрезке несколько кандидатов. Сузьте интервал.");
        }
        if (job.Goal==Goal.Root && exact>1)
            throw new Problem("Нулей больше одного. Сузьте интервал.");

        double a=job.Start,b=job.End;
        double u=a+Cut*(b-a),v=b-Cut*(b-a);
        var fu=At(u);
        var fv=At(v);
        double best = job.PointAt(closest);
        var bestCost = At(best);
        void Offer(double x)
        {
            var score=At(x);
            if (score.CompareTo(bestCost)<0) { best=x; bestCost=score; }
        }
        if (a<0 && b>0) Offer(0);

        // Для поиска нуля одной малой ширины мало. Продолжаем сжатие,
        // пока не увидим ноль или не достигнем предела представления чисел.
        for (int k=1;k<=2048;k++)
        {
            token.ThrowIfCancellationRequested();
            bool within = b-a<=job.Tolerance;
            bool stable = Math.Round(a,job.Places,MidpointRounding.AwayFromZero)
                       == Math.Round(b,job.Places,MidpointRounding.AwayFromZero);
            if (within && (root ? bestCost.Value==0 : stable)) break;
            if (!(a<u && u<v && v<b)) break;
            if (!within) journal.Add(new Pass(k,a,b,u,v));
            if (fu.CompareTo(fv)<0)
            {
                b=v;
                v=u; fv=fu;
                u=a+Cut*(b-a);
                fu=At(u);
            }
            else if (fu.CompareTo(fv)>0)
            {
                a=u;
                u=v; fu=fv;
                v=b-Cut*(b-a);
                fv=At(v);
            }
            else
            {
                double m=a+(b-a)*0.5;
                var fm=At(m);
                if (fm.CompareTo(fu)>0) throw new Problem("Целевая функция не унимодальна. Сузьте интервал.");
                if (fm==fu && !within && !(root && bestCost.Value==0))
                    throw new Problem("Значения неразличимы. Возможен участок постоянства или недостаток точности.");
                if (fm.CompareTo(bestCost)<0) { best=m; bestCost=fm; }
                a=u; b=v;
                u=a+Cut*(b-a); v=b-Cut*(b-a);
                fu=At(u); fv=At(v);
            }
            if (fu.CompareTo(bestCost)<0) {best=u; bestCost=fu;}
            if (fv.CompareTo(bestCost)<0) {best=v; bestCost=fv;}
        }
        if (b-a>job.Tolerance && !(root && bestCost.Value==0))
            throw new Problem("Недостаточно точности для заданного числа знаков.");

        Offer(a); Offer(b); Offer(a+(b-a)/2);
        // Обязательно сравниваем с концами замкнутого отрезка.
        Offer(job.Start); Offer(job.End);
        if (root && bestCost.Value>0)
        {
            double yl=job.Value(a),yr=job.Value(b);
            bool signChange = Math.Sign(yl)!=Math.Sign(yr);
            // Касание без смены знака может лежать между соседними double.
            // Проверяем спад невязки на масштабе нескольких машинных шагов.
            double unit = Math.Max(Math.Abs(Math.BitIncrement(best)-best),Math.Abs(best-Math.BitDecrement(best)));
            double nearLeft = Math.Max(job.Start,best-64*unit);
            double nearRight = Math.Min(job.End,best+64*unit);
            bool touching = nearLeft<best && best<nearRight
                && job.Formula.CanContainZero(nearLeft,nearRight)
                && bestCost.Value < 0.1 * Math.Min(At(nearLeft).Value,At(nearRight).Value);
            if (!(signChange || touching))
                throw new Problem("Корень не найден. Минимальное значение |f(x)| больше нуля.");
        }
        return new Outcome(best,job.Value(best),journal);
    }
}
