using System.IO;

namespace Super.Launcher;

// Small text files the launcher keeps for itself and the game.
public static class TextFile
{
    // Writes the file, making its folder first when it isn't there.
    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
