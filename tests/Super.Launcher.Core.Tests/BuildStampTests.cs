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
    public void Status_Changes_When_A_Modified_File_Is_Edited_Again()
    {
        using var temp = new TempFolder();
        string file = temp.Write("src/A.cs", "x");
        string before = BuildStamp.WithFileTimes(temp.Root, " M src/A.cs\0");
        File.WriteAllText(file, "xy");

        Assert.NotEqual(before, BuildStamp.WithFileTimes(temp.Root, " M src/A.cs\0"));
    }

    [Fact]
    public void Status_Skips_The_Old_Name_Of_A_Rename()
    {
        using var temp = new TempFolder();
        temp.Write("new.cs", "x");
        temp.Write("old.cs", "xyz");
        temp.Write("a b.cs", "xy");

        string[] lines = BuildStamp.WithFileTimes(temp.Root, "R  new.cs\0old.cs\0?? a b.cs\0 D gone.cs\0").Split('\n');

        Assert.Equal(3, lines.Length);
        Assert.StartsWith("R  new.cs|", lines[0]);
        Assert.EndsWith("|1", lines[0]);
        Assert.EndsWith("|2", lines[1]);
        Assert.Equal(" D gone.cs", lines[2]);
    }

    [Fact]
    public void Committed_Inputs_Change_Only_With_What_A_Build_Reads()
    {
        using var temp = new TempFolder();
        BuildStamp.Git(temp.Root, "init", "-q");
        string first = Commit("src/A.cs", "x");
        string docs = Commit("docs/a.md", "x");
        string source = Commit("src/A.cs", "xy");
        string props = Commit("Directory.Build.props", "<Project />");

        Assert.NotEqual("", first);
        Assert.Equal(first, docs);
        Assert.NotEqual(docs, source);
        Assert.NotEqual(source, props);

        string Commit(string file, string text)
        {
            temp.Write(file, text);
            BuildStamp.Git(temp.Root, "add", ".");
            BuildStamp.Git(temp.Root, "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false",
                "commit", "-q", "-m", file);
            return BuildStamp.CommittedInputs(temp.Root);
        }
    }

    [Fact]
    public void Missing_File_Reads_Empty()
    {
        Assert.Equal("", BuildStamp.Read(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "none.stamp")));
    }

    [Fact]
    public void Write_Then_Read_Round_Trips()
    {
        using var temp = new TempFolder();
        // In a folder that doesn't exist yet: Write makes it.
        string file = temp.PathTo("obj/x.stamp");

        BuildStamp.Write(file, "a\nb");

        Assert.Equal("a\nb", BuildStamp.Read(file));
    }

    [Fact]
    public void Sources_Change_On_Rename()
    {
        using var temp = new TempFolder();
        string file = temp.Write("a.cs", "x");
        string before = BuildStamp.Sources(temp.Root, [temp.Root]);
        File.Move(file, temp.PathTo("b.cs"));

        Assert.NotEqual(before, BuildStamp.Sources(temp.Root, [temp.Root]));
    }

    [Fact]
    public void Sources_Ignore_Bin_And_Obj()
    {
        using var temp = new TempFolder();
        temp.Write("a.cs", "x");
        string before = BuildStamp.Sources(temp.Root, [temp.Root]);
        temp.Write("bin/a.dll", "x");
        temp.Write("obj/a.json", "x");

        Assert.Equal(before, BuildStamp.Sources(temp.Root, [temp.Root]));
    }

    [Fact]
    public void Sources_Ignore_Excluded_Folders()
    {
        using var temp = new TempFolder();
        temp.Write("assets/a.png", "x");
        string[] excluded = [temp.PathTo("assets/downloads") + Path.DirectorySeparatorChar];
        string before = BuildStamp.Sources(temp.Root, [temp.Root], excluded, []);
        temp.Write("assets/downloads/pack/b.png", "x");

        Assert.Equal(before, BuildStamp.Sources(temp.Root, [temp.Root], excluded, []));
        Assert.NotEqual(before, BuildStamp.Sources(temp.Root, [temp.Root]));
    }

    [Fact]
    public void Sources_With_Nothing_Excluded_Are_The_Same()
    {
        using var temp = new TempFolder();
        temp.Write("a.cs", "x");

        Assert.Equal(BuildStamp.Sources(temp.Root, [temp.Root], "e"), BuildStamp.Sources(temp.Root, [temp.Root], [], ["e"]));
    }

    [Fact]
    public void Sources_Hash_Is_Sha256_Of_The_Lines()
    {
        using var temp = new TempFolder();
        var info = new FileInfo(temp.Write("a.cs", "xyz"));
        string text = $"library|e\na.cs|{info.LastWriteTimeUtc.Ticks}|3";
        string expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

        Assert.Equal(expected, BuildStamp.Sources(temp.Root, [temp.Root], "library|e"));
    }
}
