namespace Super.Launcher.Tests;

public class KeyMenuBlockTests
{
    private const int WmSysCommand = 0x0112;

    [Fact]
    public void Blocks_The_Key_Menu_Command_Without_A_Key()
    {
        Assert.True(KeyMenuBlock.Blocks(WmSysCommand, 0xF100, 0));
    }

    [Fact]
    public void Lets_Alt_With_A_Key_Through()
    {
        Assert.False(KeyMenuBlock.Blocks(WmSysCommand, 0xF100, ' '));
    }

    [Fact]
    public void Lets_Other_System_Commands_Through()
    {
        Assert.False(KeyMenuBlock.Blocks(WmSysCommand, 0xF060, 0));
        Assert.False(KeyMenuBlock.Blocks(0x0100, 0xF100, 0));
    }
}
