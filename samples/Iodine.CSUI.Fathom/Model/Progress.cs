namespace Iodine.CSUI.Fathom;

/// <summary>
/// Tells the UI thread how far a background thread has read. Only the newest number is told, and one message is under way
/// at a time, so reading fast doesn't fill the UI thread's queue.
/// </summary>
sealed class Progress(Dispatcher dispatcher, Action<int> told)
{
    int _read;
    int _underWay;

    public void Report(int read)
    {
        if (read == Volatile.Read(ref _read))
        {
            return;
        }

        Volatile.Write(ref _read, read);
        if (Interlocked.Exchange(ref _underWay, 1) == 0)
        {
            dispatcher.Post(Tell);
        }
    }

    void Tell()
    {
        Volatile.Write(ref _underWay, 0);
        told(Volatile.Read(ref _read));
    }
}
