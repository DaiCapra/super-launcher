namespace Super.Launcher.Tests;

public class KeyMenuBlockTests
{
    private const int WmSysCommand = 0x0112;

    [Fact]
    public void BlocksTheKeyMenuCommandWithoutAKey()
    {
        Assert.True(KeyMenuBlock.Blocks(WmSysCommand, 0xF100, 0));
    }

    [Fact]
    public void LetsAltWithAKeyThrough()
    {
        Assert.False(KeyMenuBlock.Blocks(WmSysCommand, 0xF100, ' '));
    }

    [Fact]
    public void LetsOtherSystemCommandsThrough()
    {
        Assert.False(KeyMenuBlock.Blocks(WmSysCommand, 0xF060, 0));
        Assert.False(KeyMenuBlock.Blocks(0x0100, 0xF100, 0));
    }
}
