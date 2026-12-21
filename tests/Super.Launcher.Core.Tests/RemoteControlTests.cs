using static Super.Launcher.Tests.TestPaths;

namespace Super.Launcher.Tests;

public class RemoteControlTests
{
    [Fact]
    public void Send_Prints_What_The_Command_Logs_And_Returns_Its_Code()
    {
        string pipe = NewPipe();
        using var stop = new CancellationTokenSource();
        Assert.NotNull(RemoteControl.Listen(pipe, (command, write) =>
        {
            write($"ran {command}");
            write("two\nlines");
            return Task.FromResult(RemoteControl.Failed);
        }, stop.Token));
        var output = new StringWriter();

        int code = RemoteControl.Send(pipe, "play", output);

        Assert.Equal(RemoteControl.Failed, code);
        Assert.Equal(["ran play", "two lines"], output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Send_Says_When_No_Launcher_Listens()
    {
        Assert.Equal(RemoteControl.NoLauncher, RemoteControl.Send(NewPipe(), "play", new StringWriter(), TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task A_Second_Sender_Is_Served_While_The_First_Command_Runs()
    {
        string pipe = NewPipe();
        using var stop = new CancellationTokenSource();
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = RemoteControl.Listen(pipe, (command, _) => command == "play" ? release.Task : Task.FromResult(RemoteControl.Worked), stop.Token);

        var first = Task.Run(() => RemoteControl.Send(pipe, "play", new StringWriter()));
        int second = await Task.Run(() => RemoteControl.Send(pipe, "status", new StringWriter()));

        Assert.Equal(RemoteControl.Worked, second);
        Assert.False(first.IsCompleted);
        release.SetResult(RemoteControl.Worked);
        Assert.Equal(RemoteControl.Worked, await first);
    }

    [Fact]
    public void Only_The_First_Launcher_Of_A_Repo_Listens()
    {
        string pipe = NewPipe();
        using var stop = new CancellationTokenSource();
        Assert.NotNull(RemoteControl.Listen(pipe, (_, _) => Task.FromResult(RemoteControl.Worked), stop.Token));

        Assert.Null(RemoteControl.Listen(pipe, (_, _) => Task.FromResult(RemoteControl.Worked), stop.Token));
    }

    [Fact]
    public void Pipe_Name_Is_The_Same_For_One_Folder_Written_Two_Ways()
    {
        Assert.Equal(RemoteControl.PipeName(P(@"C:\Games\Trains")), RemoteControl.PipeName(P(@"C:\Games\Trains\")));
        Assert.NotEqual(RemoteControl.PipeName(P(@"C:\Games\Trains")), RemoteControl.PipeName(P(@"C:\Games\Other")));
    }

    [Fact]
    public void Pipe_Name_Follows_The_Case_Rule_Of_Paths()
    {
        bool same = RemoteControl.PipeName(P(@"C:\Games\Trains")) == RemoteControl.PipeName(P(@"c:\games\trains"));

        Assert.Equal(Platform.PathComparison == StringComparison.OrdinalIgnoreCase, same);
    }

    [Fact]
    public void Pipe_Name_Is_Short_Enough_For_A_Unix_Socket_Path()
    {
        // .NET puts a pipe at /tmp/CoreFxPipe_<name> on Unix, and a socket path holds about 104 characters.
        Assert.True(RemoteControl.PipeName(P(@"C:\Games\Trains")).Length < 60);
    }

    private static string NewPipe() => "Super.Launcher.Tests." + Guid.NewGuid().ToString("N");
}
