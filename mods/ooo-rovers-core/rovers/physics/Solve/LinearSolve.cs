namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Dense Cholesky for the solver's small symmetric positive definite systems, in place, in double.</summary>
internal static class LinearSolve
{
    /// <summary>
    /// Factors the n x n row-major matrix in place (A = L L^T). Only the lower triangle is supplied and read.
    /// Returns false when a pivot is nonpositive, leaving the matrix partly overwritten.
    /// </summary>
    public static bool Factor(Span<double> a, int n)
    {
        for (int j = 0; j < n; j++)
        {
            int rowJ = j * n;
            double d = a[rowJ + j];
            for (int k = 0; k < j; k++) d -= a[rowJ + k] * a[rowJ + k];
            if (!(d > 0)) return false;
            double pivot = Math.Sqrt(d);
            a[rowJ + j] = pivot;
            double inv = 1 / pivot;
            for (int i = j + 1; i < n; i++)
            {
                int rowI = i * n;
                double s = a[rowI + j];
                for (int k = 0; k < j; k++) s -= a[rowI + k] * a[rowJ + k];
                a[rowI + j] = s * inv;
            }
        }
        return true;
    }

    /// <summary>Solves L L^T x = b with the factor from <see cref="Factor"/>; b is replaced by x.</summary>
    public static void Solve(ReadOnlySpan<double> l, int n, Span<double> b)
    {
        for (int i = 0; i < n; i++)
        {
            double s = b[i];
            int row = i * n;
            for (int k = 0; k < i; k++) s -= l[row + k] * b[k];
            b[i] = s / l[row + i];
        }
        for (int i = n - 1; i >= 0; i--)
        {
            double s = b[i];
            for (int k = i + 1; k < n; k++) s -= l[k * n + i] * b[k];
            b[i] = s / l[i * n + i];
        }
    }
}
