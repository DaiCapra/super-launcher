namespace Super.Launcher.Tests;

public class SettingsPagesTests
{
    [Fact]
    public void Every_Settings_Kind_Has_A_Page()
    {
        Assert.Contains(SettingsKind.File, SettingsPages.Kinds.Keys);
        Assert.Contains(SettingsKind.Overrides, SettingsPages.Kinds.Keys);
        Assert.Contains(SettingsKind.Curves, SettingsPages.Kinds.Keys);
    }
}
