using System.Runtime.ExceptionServices;

namespace Anichron.Worker.Tests.Unit.Ingestion;

internal static class ThrownExceptions
{
    /// <summary>How many exceptions of a type an action throws on its thread, those it catches included.</summary>
    /// <typeparam name="T">The type.</typeparam>
    /// <param name="action">The action, which stays on its thread.</param>
    public static int CountIn<T>(Action action) where T : Exception
    {
        var count = 0;
        var thread = Environment.CurrentManagedThreadId;
        AppDomain.CurrentDomain.FirstChanceException += Count;
        try
        {
            action();
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Count;
        }

        return count;

        void Count(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (e.Exception is T && Environment.CurrentManagedThreadId == thread)
                count++;
        }
    }
}
