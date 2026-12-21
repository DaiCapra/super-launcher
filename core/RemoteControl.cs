using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;

namespace Super.Launcher;

// Commands for a launcher that is already open, from another process: Super.Launcher --send play. The open launcher
// listens on a named pipe, named from the game's repo. A sender writes one line, the command, and reads lines back:
// "log:<text>" for each line the command logs, then "exit:<code>".
public static class RemoteControl
{
    public const int Worked = 0;
    public const int Failed = 1;
    public const int NoLauncher = 2;

    private const string LogPrefix = "log:";
    private const string ExitPrefix = "exit:";

    // Runs a command. Each line it logs goes to write. The result is the sender's exit code.
    public delegate Task<int> Handler(string command, Action<string> write);

    public static string PipeName(string root)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Platform.PathComparison == StringComparison.OrdinalIgnoreCase)
        {
            path = path.ToUpperInvariant();
        }

        return "Super.Launcher." + BuildStamp.Hash(path)[..16];
    }

    // Listens until stop is canceled. Null when another launcher already listens for this repo: it keeps the commands.
    public static Task? Listen(string pipeName, Handler handler, CancellationToken stop)
    {
        NamedPipeServerStream first;
        try
        {
            first = Open(pipeName, PipeOptions.FirstPipeInstance);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return Task.Run(() => AcceptAsync(pipeName, first, handler, stop));
    }

    // Sends a command to the launcher of a repo and writes what it logs to output. NoLauncher when none answers.
    public static int Send(string pipeName, string command, TextWriter output, TimeSpan? connectLimit = null)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        try
        {
            // A launcher that is open answers at once. Without one, Connect waits the whole time.
            pipe.Connect(connectLimit ?? TimeSpan.FromMilliseconds(500));
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return NoLauncher;
        }

        try
        {
            var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(command);
            var reader = new StreamReader(pipe, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                if (line.StartsWith(ExitPrefix, StringComparison.Ordinal))
                {
                    return int.TryParse(line[ExitPrefix.Length..], out int code) ? code : Failed;
                }

                if (line.StartsWith(LogPrefix, StringComparison.Ordinal))
                {
                    output.WriteLine(line[LogPrefix.Length..]);
                    output.Flush();
                }
            }
        }
        catch (IOException)
        {
        }

        // The launcher closed before the command finished.
        return Failed;
    }

    private static NamedPipeServerStream Open(string pipeName, PipeOptions options = PipeOptions.None) =>
        new(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | options);

    private static async Task AcceptAsync(string pipeName, NamedPipeServerStream pipe, Handler handler, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await pipe.WaitForConnectionAsync(stop);
                var connected = pipe;
                // The next pipe opens before this one is served, so a second sender doesn't wait for the first one's command.
                pipe = Open(pipeName);
                _ = ServeAsync(connected, handler);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            pipe.Dispose();
        }
    }

    private static async Task ServeAsync(NamedPipeServerStream pipe, Handler handler)
    {
        using var owned = pipe;
        // Lines come from the window's thread and from the threads that read a build's output. None of them waits for
        // the sender to read: they leave the line here, and one loop writes them to the pipe.
        var lines = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        var sent = SendAsync(pipe, lines.Reader);
        try
        {
            var reader = new StreamReader(pipe, Encoding.UTF8);
            string? command = await reader.ReadLineAsync();
            if (command is not null)
            {
                int code = await handler(command.Trim(), line => lines.Writer.TryWrite(LogPrefix + line.ReplaceLineEndings(" ")));
                lines.Writer.TryWrite(ExitPrefix + code);
            }
        }
        catch (IOException)
        {
        }
        finally
        {
            lines.Writer.TryComplete();
            await sent;
        }
    }

    private static async Task SendAsync(Stream pipe, ChannelReader<string> lines)
    {
        var writer = new StreamWriter(pipe, new UTF8Encoding(false));
        bool open = true;
        while (await lines.WaitToReadAsync())
        {
            while (lines.TryRead(out string? line))
            {
                if (!open)
                {
                    continue;
                }

                try
                {
                    await writer.WriteLineAsync(line);
                    if (!lines.TryPeek(out _))
                    {
                        await writer.FlushAsync();
                    }
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    // The sender has gone. The command carries on, and its lines are dropped.
                    open = false;
                }
            }
        }
    }
}
