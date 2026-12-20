using System.Numerics;

namespace Semester.LinearSystems;

public enum SolutionKind { Unique, Infinite, Inconsistent, PrecisionLimit }
public record Solution(SolutionKind Kind, double[]? X = null, int FreeCount = 0);

public static class Solver
{
    const double Eps = 1e-12;
    static readonly Solution Precision = new(SolutionKind.PrecisionLimit);

    public static double[,] Generate(int n)
    {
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
        int n=input.GetLength(0);
        if (n<2 || n>50 || input.GetLength(1)!=n+1)
            throw new ArgumentException("Нужны N строк и N+1 столбцов, 2 ≤ N ≤ 50.");
        if (method is <0 or >2) throw new ArgumentException("Выберите метод.");
        foreach (double value in input)
            if (!double.IsFinite(value)) return Precision;

        // Округление может сделать ненулевым даже последний ведущий элемент
        // вырожденной системы. При строгом диагональном преобладании ранг
        // заведомо полный, в остальных случаях проверяем его до масштабирования.
        if (!Dominant(input) && CheckRank(input) is { } singular) return singular;

        var m=new double[n,n+1];
        for (int i=0; i<n; i++)
        {
            double scale=0;
            for (int j=0; j<n; j++) scale=Math.Max(scale,Math.Abs(input[i,j]));
            if (scale==0) scale=1;
            for (int j=0; j<=n; j++)
            {
                double v=input[i,j]/scale;
                if (!double.IsFinite(v) || (v==0 && input[i,j]!=0)) return Precision;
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
            if (!double.IsFinite(value) || (value==0 && x[j]!=0)) return Precision;
            x[j]=value;
        }
        return SmallResidual(input,x) ? answer : Precision;
    }

    static bool Dominant(double[,] a)
    {
        int n=a.GetLength(0);
        for (int i=0;i<n;i++)
        {
            double sum=0;
            for (int j=0;j<n;j++)
                if (i!=j) sum+=Math.Abs(a[i,j]);
            if (Math.Abs(a[i,i])<=sum*(1+Eps)) return false;
        }
        return true;
    }

    // Проверяем AX + B в исходных координатах. Общий двоичный сдвиг строки
    // позволяет сравнивать остаток и сумму модулей без переполнения.
    static bool SmallResidual(double[,] input,double[] x)
    {
        int n=x.Length;
        for (int i=0;i<n;i++)
        {
            int scale=Math.ILogB(Math.Abs(input[i,n]));
            for (int j=0;j<n;j++)
                if (input[i,j]!=0 && x[j]!=0)
                    scale=Math.Max(scale,Math.ILogB(Math.Abs(input[i,j]))+Math.ILogB(Math.Abs(x[j])));
            if (scale==int.MinValue) continue;
            double residual=Math.ScaleB(input[i,n],-scale), norm=Math.Abs(residual);
            for (int j=0;j<n;j++)
            {
                if (input[i,j]==0 || x[j]==0) continue;
                int power=Math.ILogB(Math.Abs(input[i,j]));
                double term=Math.ScaleB(input[i,j],-power)*Math.ScaleB(x[j],power-scale);
                residual+=term;
                norm+=Math.Abs(term);
            }
            if (Math.Abs(residual)>1e-9*norm) return false;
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

    // Проверяем совместность именно тех чисел, которые принял double.
    // Общий двоичный множитель строки не влияет на её ранг.
    static Solution? CheckRank(double[,] input)
    {
        int n=input.GetLength(0);
        var a=new BigInteger[n,n+1];
        for (int i=0;i<n;i++)
        {
            // Сокращаем общую степень двойки, включая нули в конце мантисс.
            int minPower=int.MaxValue;
            for (int j=0;j<=n;j++)
                if (input[i,j]!=0)
                {
                    int power=Math.ILogB(Math.Abs(input[i,j]));
                    long mantissa=(long)Math.ScaleB(input[i,j],52-power);
                    minPower=Math.Min(minPower,power+BitOperations.TrailingZeroCount((ulong)mantissa));
                }
            for (int j=0;j<=n;j++)
            {
                double value=input[i,j];
                if (value==0) continue;
                int power=Math.ILogB(Math.Abs(value));
                // Масштабируем до 53-битной целой мантиссы без округления.
                long mantissa=(long)Math.ScaleB(value,52-power);
                a[i,j]=new BigInteger(mantissa) << (power-minPower);
            }
        }

        // Исключение без дробей по схеме Барейса. Деление на предыдущий
        // ведущий элемент точное и ограничивает рост промежуточных чисел.
        int rank=0;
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
            for (int i=rank+1;i<n;i++)
            {
                for (int j=col+1;j<=n;j++)
                    a[i,j]=(leading*a[i,j]-a[i,col]*a[rank,j])/previous;
                a[i,col]=BigInteger.Zero;
            }
            previous=leading;
            rank++;
        }

        if (rank==n) return null;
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
