using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Super.Launcher;

// The frames of one video session: two buffers in pinned memory, LibVLC writes the back one and the UI reads the front one.
// They are dropped, never freed by hand, and only after the player has stopped.
internal sealed class FrameBuffers
{
    private readonly object _gate = new();

    private byte[]? _front;
    private byte[]? _back;
    private int _width;
    private int _height;
    private int _pitch;

    // Where LibVLC writes the next frame. Only the video thread reads it, and the swap is on that thread too, so it needs no lock.
    public IntPtr BackAddress { get; private set; }

    // Sizes both buffers for BGRA frames, and returns the bytes in a row.
    public int Format(int width, int height)
    {
        lock (_gate)
        {
            _width = width;
            _height = height;
            _pitch = width * 4;
            _front = GC.AllocateArray<byte>(_pitch * height, pinned: true);
            _back = GC.AllocateArray<byte>(_pitch * height, pinned: true);
            BackAddress = Marshal.UnsafeAddrOfPinnedArrayElement(_back, 0);
            return _pitch;
        }
    }

    // Makes the frame just written the one on show. False when the buffers are gone.
    public bool Swap()
    {
        lock (_gate)
        {
            if (_back is null || _front is null)
            {
                return false;
            }

            (_front, _back) = (_back, _front);
            BackAddress = Marshal.UnsafeAddrOfPinnedArrayElement(_back, 0);
            return true;
        }
    }

    public void Release()
    {
        lock (_gate)
        {
            _front = null;
            _back = null;
            BackAddress = IntPtr.Zero;
        }
    }

    // A cheap fingerprint of the frame on show. Zero without one.
    public long Hash()
    {
        lock (_gate)
        {
            if (_front is not { } front)
            {
                return 0;
            }

            long hash = 17;
            for (int y = 0; y < _height; y += 16)
            {
                for (int x = 0; x < _width; x += 16)
                {
                    hash = (hash * 31) + BitConverter.ToInt32(front, (y * _pitch) + (x * 4));
                }
            }

            return hash;
        }
    }

    // On the UI thread: copies the frame on show into the bitmap, making a new one when the size changed. Returns the bitmap
    // to use, or null when there is no frame.
    public WriteableBitmap? CopyTo(WriteableBitmap? bitmap)
    {
        lock (_gate)
        {
            if (_front is not { } front)
            {
                return null;
            }

            if (bitmap is null || bitmap.PixelSize.Width != _width || bitmap.PixelSize.Height != _height)
            {
                bitmap?.Dispose();
                bitmap = new WriteableBitmap(new PixelSize(_width, _height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            }

            using var buffer = bitmap.Lock();
            if (buffer.RowBytes == _pitch)
            {
                Marshal.Copy(front, 0, buffer.Address, _pitch * _height);
            }
            else
            {
                for (int y = 0; y < _height; y++)
                {
                    Marshal.Copy(front, y * _pitch, buffer.Address + (y * buffer.RowBytes), Math.Min(_pitch, buffer.RowBytes));
                }
            }

            return bitmap;
        }
    }
}
