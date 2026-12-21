using System.Diagnostics;

namespace Super.Launcher;

// Where the video is: the last known position and the moment it was known. LibVLC's event thread sets it and the UI thread
// reads it, so each half is read and written on its own with a barrier.
internal sealed class PlaybackClock
{
    private double _baseMilliseconds;
    private long _baseStamp;

    public void Set(double milliseconds)
    {
        Volatile.Write(ref _baseMilliseconds, milliseconds);
        Interlocked.Exchange(ref _baseStamp, Stopwatch.GetTimestamp());
    }

    // The known position, plus the time since it while the video runs.
    public double Milliseconds(bool running)
    {
        double milliseconds = Volatile.Read(ref _baseMilliseconds);
        if (running)
        {
            milliseconds += Stopwatch.GetElapsedTime(Interlocked.Read(ref _baseStamp)).TotalMilliseconds;
        }

        return milliseconds;
    }
}
