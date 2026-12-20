using System.Numerics;
using System.Globalization;

namespace Semester.LinearSystems;

public enum SolutionKind { Unique, Infinite, Inconsistent, PrecisionLimit }
public record Solution(SolutionKind Kind, double[]? X = null, int FreeCount = 0)
{
    public bool Refined { get; init; }
}

public static class Solver
{
    const double Eps = 1e-12;
    static readonly Solution Precision = new(SolutionKind.PrecisionLimit);

    public static double[,] Generate(int n)
    {
        if (n is < 2 or > 50) throw new ArgumentOutOfRangeException(nameof(n),"Размер N от 2 до 50.");
        var a = new double[n, n+1];
        for (int i=0; i<n; i++)
        {
            double sum=0;
            for (int j=0; j<n; j++)
                if (i!=j) sum += Math.Abs(a[i,j]=Random.Shared.Next(-5,6));
            // Строгое диагональное преобладание гарантирует единственность решения.
            a[i,i]=sum+Random.Shared.Next(1,6);
            a[i,n]=Random.Shared.Next(-20,21);
        }
        return a;
    }

    public static Solution Solve(double[,] input, int method)
    {
        ArgumentNullException.ThrowIfNull(input);
        int n=input.GetLength(0);
        if (n<2 || n>50 || input.GetLength(1)!=n+1)
            throw new ArgumentException("Нужны N строк и N+1 столбцов, 2 ≤ N ≤ 50.");
        if (method is <0 or >2) throw new ArgumentException("Выберите метод.");
        foreach (double value in input)
            if (!double.IsFinite(value)) return Precision;

        // Малая невязка ещё не гарантирует точности X у почти зависимых строк.
        // При проверке ранга сохраняем также результат точной обратной подстановки.
        var check = Dominant(input) ? null : ExactCheck(input);
        if (check is { Kind: not SolutionKind.Unique }) return check;
        Solution Refine() => check ?? ExactCheck(input);

        var m=new double[n,n+1];
        for (int i=0; i<n; i++)
        {
            double scale=0;
            for (int j=0; j<n; j++) scale=Math.Max(scale,Math.Abs(input[i,j]));
            if (scale==0) scale=1;
            for (int j=0; j<=n; j++)
            {
                double v=input[i,j]/scale;
                if (!double.IsFinite(v) || (v==0 && input[i,j]!=0)) return Refine();
                m[i,j]=j==n ? -v : v;
            }
        }
        // Выравниваем масштаб столбцов, решая систему для y[j] = scale[j] * x[j].
        var scales=new double[n];
        for (int j=0;j<n;j++)
        {
            double largest=0;
            for (int i=0;i<n;i++) largest=Math.Max(largest,Math.Abs(m[i,j]));
            scales[j]=largest==0 ? 1 : largest;
            for (int i=0;i<n;i++) m[i,j]/=scales[j];
        }
        var answer=method switch
        {
            0 => Eliminate((double[,])m.Clone(),false),
            1 => Eliminate((double[,])m.Clone(),true),
            _ => Cramer(m)
        };
        if (answer.X is not { } x) return Precision;
        for (int j=0;j<n;j++)
        {
            double value=x[j]/scales[j];
            if (!double.IsFinite(value) || (value==0 && x[j]!=0)) return Refine();
            if (check?.X is { } reference &&
                Math.Abs(value-reference[j]) > Eps*Math.Abs(reference[j])) return check;
            x[j]=value;
        }
        return SmallResidual(input,x,check==null) ? answer : Refine();
    }

    static bool Dominant(double[,] a)
    {
        int n=a.GetLength(0);
        for (int i=0;i<n;i++)
        {
            double sum=0;
            for (int j=0;j<n;j++)
                if (i!=j) sum+=Math.Abs(a[i,j]);
            if (Math.Abs(a[i,i])<=sum*1.01) return false;
        }
        return true;
    }

    // Проверяем AX + B в исходных координатах. Общий двоичный сдвиг строки
    // позволяет сравнивать остаток и сумму модулей без переполнения.
    static bool SmallResidual(double[,] input,double[] x,bool checkCancellation=false)
    {
        int n=x.Length;
        for (int i=0;i<n;i++)
        {
            int scale=Math.ILogB(Math.Abs(input[i,n]));
            for (int j=0;j<n;j++)
                if (input[i,j]!=0 && x[j]!=0)
                    scale=Math.Max(scale,Math.ILogB(Math.Abs(input[i,j]))+Math.ILogB(Math.Abs(x[j])));
            if (scale==int.MinValue) continue;
            double residual=Math.ScaleB(input[i,n],-scale), norm=Math.Abs(residual), diagonal=0;
            for (int j=0;j<n;j++)
            {
                if (input[i,j]==0 || x[j]==0) continue;
                int power=Math.ILogB(Math.Abs(input[i,j]));
                double term=Math.ScaleB(input[i,j],-power)*Math.ScaleB(x[j],power-scale);
                if (i==j) diagonal=Math.Abs(term);
                residual+=term;
                norm+=Math.Abs(term);
            }
            if (Math.Abs(residual)>1e-9*norm) return false;
            if (checkCancellation && diagonal < 1e-6*norm) return false;
        }
        return true;
    }

    static int Pivot(double[,] a, int row, int col)
    {
        int p=row;
        for (int i=row+1; i<a.GetLength(0); i++)
            if (Math.Abs(a[i,col])>Math.Abs(a[p,col])) p=i;
        return p;
    }

    static void Swap(double[,] a,int i,int k)
    {
        for (int j=0; j<a.GetLength(1); j++)
            (a[i,j],a[k,j])=(a[k,j],a[i,j]);
    }

    static Solution Eliminate(double[,] a,bool jordan)
    {
        int n=a.GetLength(0);
        for (int col=0; col<n; col++)
        {
            int p=Pivot(a,col,col);
            if (Math.Abs(a[p,col])<=Eps) return Precision;
            Swap(a,col,p);
            double d=a[col,col];
            for (int j=col;j<=n;j++) a[col,j]/=d;
            // Жордан–Гаусс обнуляет элементы и выше, и ниже ведущего.
            for (int i=jordan?0:col+1;i<n;i++)
            {
                if (i==col) continue;
                double f=a[i,col];
                for (int j=col;j<=n;j++) a[i,j]-=f*a[col,j];
            }
        }
        var x=new double[n];
        for (int i=n-1;i>=0;i--)
        {
            x[i]=a[i,n];
            if (!jordan)
                for (int j=i+1;j<n;j++) x[i]-=a[i,j]*x[j];
        }
        return new(SolutionKind.Unique,x);
    }

    // Используем ту же десятичную запись, что в таблице: например, 0,3 и 0,1
    // должны отличаться ровно в три раза. Формат R сохраняет все цифры ввода,
    // различимые после преобразования в double.
    static (long Digits, int Power) DecimalParts(double value)
    {
        if (Math.Abs(value) < 1e16 && value == Math.Truncate(value)) return ((long)value, 0);
        var culture=CultureInfo.InvariantCulture;
        string text=value.ToString("R",culture);
        int e=text.IndexOf('E');
        int power=e<0 ? 0 : int.Parse(text.AsSpan(e+1),culture);
        if (e>=0) text=text[..e];
        int dot=text.IndexOf('.');
        if (dot>=0)
        {
            power-=text.Length-dot-1;
            text=text.Remove(dot,1);
        }
        return (long.Parse(text,culture),power);
    }

    static Solution ExactCheck(double[,] input)
    {
        int n=input.GetLength(0);
        var a=new BigInteger[n,n+1];
        var parts=new (long Digits,int Power)[n,n+1];
        var column=Enumerable.Repeat(int.MaxValue,n+1).ToArray();
        for (int i=0;i<n;i++)
        {
            // Умножаем каждую строку на степень 10 до получения целых чисел.
            int minPower=int.MaxValue;
            for (int j=0;j<=n;j++)
            {
                parts[i,j]=DecimalParts(input[i,j]);
                if (parts[i,j].Digits!=0) minPower=Math.Min(minPower,parts[i,j].Power);
            }
            for (int j=0;j<=n;j++)
                if (parts[i,j].Digits!=0)
                {
                    parts[i,j].Power-=minPower;
                    column[j]=Math.Min(column[j],parts[i,j].Power);
                }
        }
        // Сокращаем также общие степени десяти в каждом столбце.
        for (int j=0;j<=n;j++)
        {
            if (column[j]==int.MaxValue) column[j]=0;
            for (int i=0;i<n;i++)
                if (parts[i,j].Digits!=0)
                    a[i,j]=parts[i,j].Digits*BigInteger.Pow(10,parts[i,j].Power-column[j]);
        }

        // Исключение без дробей по схеме Барейса. Деление на предыдущий
        // ведущий элемент точное и ограничивает рост промежуточных чисел.
        int rank=0;
        long work=0;
        BigInteger previous=BigInteger.One;
        for (int col=0;col<n;col++)
        {
            int pivot=rank;
            while (pivot<n && a[pivot,col].IsZero) pivot++;
            if (pivot==n) continue;
            if (pivot!=rank)
                for (int j=col;j<=n;j++)
                    (a[pivot,j],a[rank,j])=(a[rank,j],a[pivot,j]);
            BigInteger leading=a[rank,col];
            // Оценка числа операций с 32-битными частями больших чисел.
            // Для плотных матриц с сотнями порядков разброса рост квадратичен
            // по длине числа. Не блокируем окно на несколько минут.
            long words=leading.GetBitLength()/32+1;
            work+=words*words*(n-col)*(n-rank-1);
            if (work>250_000_000) return Precision;
            for (int i=rank+1;i<n;i++)
            {
                for (int j=col+1;j<=n;j++)
                    a[i,j]=(leading*a[i,j]-a[i,col]*a[rank,j])/previous;
                a[i,col]=BigInteger.Zero;
            }
            previous=leading;
            rank++;
        }

        if (rank==n)
        {
            // У всех x общий знаменатель — последний ведущий элемент.
            // Вычисляем числители до деления, чтобы избежать потери значащих цифр.
            var numerators=new BigInteger[n];
            var x=new double[n];
            for (int i=n-1;i>=0;i--)
            {
                var b=-a[i,n]*previous;
                for (int j=i+1;j<n;j++) b-=a[i,j]*numerators[j];
                var num=numerators[i]=b/a[i,i];
                if (num.IsZero) continue;
                int power=column[n]-column[i];
                num*=BigInteger.Pow(10,Math.Max(0,power));
                var den=previous*BigInteger.Pow(10,Math.Max(0,-power));
                int shift=(int)(den.GetBitLength()-num.GetBitLength())+64;
                var quotient=(num << Math.Max(shift,0))/(den << Math.Max(-shift,0));
                x[i]=Math.ScaleB((double)quotient,-shift);
                if (!double.IsFinite(x[i]) || x[i]==0) return Precision;
            }
            return SmallResidual(input,x) ? new Solution(SolutionKind.Unique,x){Refined=true} : Precision;
        }
        for (int i=rank;i<n;i++)
            if (!a[i,n].IsZero) return new(SolutionKind.Inconsistent);
        return new(SolutionKind.Infinite,FreeCount:n-rank);
    }

    // Храним мантиссу и степень двойки отдельно, чтобы произведение не переполнялось.
    static (double value,int exp) Det(double[,] m,int replace)
    {
        int n=m.GetLength(0), exp=0;
        var a=new double[n,n];
        for(int i=0;i<n;i++)
            for(int j=0;j<n;j++) a[i,j]=m[i,j==replace?n:j];
        double value=1;
        for(int k=0;k<n;k++)
        {
            int p=Pivot(a,k,k);
            if (a[p,k]==0 || (replace<0 && Math.Abs(a[p,k])<=Eps)) return (0,0);
            if (p!=k) { Swap(a,k,p); value=-value; }
            double d=a[k,k];
            int e=Math.ILogB(Math.Abs(d));
            exp+=e;
            value*=Math.ScaleB(d,-e);
            for (int i=k+1;i<n;i++)
            {
                double f=a[i,k]/d;
                for(int j=k+1;j<n;j++) a[i,j]-=f*a[k,j];
            }
        }
        return (value,exp);
    }

    static Solution Cramer(double[,] m)
    {
        var d=Det(m,-1);
        if (d.value==0) return Precision;
        var x=new double[m.GetLength(0)];
        for(int i=0;i<x.Length;i++)
        {
            var di=Det(m,i);
            x[i]=Math.ScaleB(di.value/d.value,di.exp-d.exp);
        }
        return new(SolutionKind.Unique,x);
    }
}
