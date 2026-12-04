namespace Super.Launcher.Tests;

public class BuildStampTests
{
    [Fact]
    public void Combine_Joins_Head_Status_And_Files()
    {
        string stamp = BuildStamp.Combine(
            "abc\r\n",
            " M src/A.cs\n?? tools/B.cs\n",
            [(@"C:\repo\Directory.Build.props", 10), (@"C:\repo\src\Trains.Super.csproj", 20)]);

        Assert.Equal(
            "abc\n M src/A.cs\n?? tools/B.cs\nC:\\repo\\Directory.Build.props 10\nC:\\repo\\src\\Trains.Super.csproj 20",
            stamp);
    }

    [Fact]
    public void Clean_Status_Adds_No_Lines()
    {
        Assert.Equal("abc\nf 1", BuildStamp.Combine("abc\n", "", [("f", 1)]));
    }

    [Fact]
    public void Missing_File_Reads_Empty()
    {
        Assert.Equal("", BuildStamp.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "none.stamp")));
    }

    [Fact]
    public void Write_Then_Read_Round_Trips()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "x.stamp");
        try
        {
            BuildStamp.Write(file, "a\nb");

            Assert.Equal("a\nb", BuildStamp.Read(file));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        }
    }

    [Fact]
    public void Sources_Change_On_Rename()
    {
        string root = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.cs"), "x");
            string before = BuildStamp.Sources(root, [root]);
            File.Move(Path.Combine(root, "a.cs"), Path.Combine(root, "b.cs"));

            Assert.NotEqual(before, BuildStamp.Sources(root, [root]));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Sources_Ignore_Bin_And_Obj()
    {
        string root = NewFolder();
        try
        {
            File.WriteAllText(Path.Combine(root, "a.cs"), "x");
            string before = BuildStamp.Sources(root, [root]);
            Directory.CreateDirectory(Path.Combine(root, "bin"));
            Directory.CreateDirectory(Path.Combine(root, "obj"));
            File.WriteAllText(Path.Combine(root, "bin", "a.dll"), "x");
            File.WriteAllText(Path.Combine(root, "obj", "a.json"), "x");

            Assert.Equal(before, BuildStamp.Sources(root, [root]));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Sources_Hash_Is_Sha256_Of_The_Lines()
    {
        string root = NewFolder();
        try
        {
            string file = Path.Combine(root, "a.cs");
            File.WriteAllText(file, "xyz");
            var info = new FileInfo(file);
            string text = $"library|e\na.cs|{info.LastWriteTimeUtc.Ticks}|3";
            string expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

            Assert.Equal(expected, BuildStamp.Sources(root, [root], "library|e"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string NewFolder()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(folder);
        return folder;
    }
}
