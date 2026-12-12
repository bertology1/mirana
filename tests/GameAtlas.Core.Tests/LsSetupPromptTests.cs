using GameAtlas.Core.FrameGen;

namespace GameAtlas.Core.Tests;

/// <summary>Game Atlas offers the Lossless Scaling setup on its own once, only if LS is installed and not set up (#189).</summary>
public class LsSetupPromptTests
{
    [Fact]
    public void Setup_is_offered_once_only_when_LS_is_installed_and_not_set_up()
    {
        var install = new LsInstall(@"C:\LS\LosslessScaling.exe", Version.Parse("3.2.2.0"), "1", @"C:\x\Settings.xml", true);
        var needed = LsStatus.Compute(install, null, 0, taskOk: false);
        Assert.True(LsSetupPrompt.ShouldShow(needed, shownBefore: false));
        Assert.False(LsSetupPrompt.ShouldShow(needed, shownBefore: true));
        Assert.False(LsSetupPrompt.ShouldShow(LsStatus.NotInstalled, shownBefore: false));
        var ready = LsStatus.Compute(install, null, LsTask.SetupVersion, taskOk: true, allowUntested: true);
        Assert.False(LsSetupPrompt.ShouldShow(ready, shownBefore: false));
    }
}
