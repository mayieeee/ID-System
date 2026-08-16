namespace SchoolIdManagementSystem.Services;

public static class AdministrativeOperationGuard
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static int _protectedRestoreCommit;

    public static bool IsOperationActive => Gate.CurrentCount == 0;
    public static bool IsProtectedRestoreCommit => Volatile.Read(ref _protectedRestoreCommit) != 0;

    internal static bool TryEnter(out IDisposable? lease)
    {
        if (!Gate.Wait(0))
        {
            lease = null;
            return false;
        }

        lease = new OperationLease();
        return true;
    }

    internal static IDisposable EnterProtectedRestoreCommit()
    {
        Interlocked.Exchange(ref _protectedRestoreCommit, 1);
        return new ProtectedCommitLease();
    }

    public static bool CanCloseApplication(out string warning)
    {
        if (!IsProtectedRestoreCommit)
        {
            warning = string.Empty;
            return true;
        }

        warning = "Application data is being restored. Please wait until the protected restore finishes before closing the application.";
        return false;
    }

    private sealed class OperationLease : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Gate.Release();
            }
        }
    }

    private sealed class ProtectedCommitLease : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Interlocked.Exchange(ref _protectedRestoreCommit, 0);
            }
        }
    }
}
