using Apparatus.Core.Install;

namespace Apparatus.Core.Tests;

public sealed class DesktopShortcutTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("apparatus-shortcut-").FullName;
    private readonly string _menu;
    private readonly string _desktop;

    public DesktopShortcutTests()
    {
        _menu = Directory.CreateDirectory(Path.Combine(_dir, "menu")).FullName;
        _desktop = Directory.CreateDirectory(Path.Combine(_dir, "desktop")).FullName;
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void CreatesACopyOfTheStartMenuShortcutAndRemovesIt()
    {
        File.WriteAllText(Path.Combine(_menu, "Apparatus.lnk"), "link");
        var shortcut = new DesktopShortcut(_menu, _desktop);
        Assert.False(shortcut.Exists);

        Assert.True(shortcut.TryCreate());
        Assert.True(shortcut.TryCreate());   // already there
        Assert.Equal("link", File.ReadAllText(Path.Combine(_desktop, "Apparatus.lnk")));

        Assert.True(shortcut.TryRemove());
        Assert.False(shortcut.Exists);
        Assert.True(File.Exists(Path.Combine(_menu, "Apparatus.lnk")));
    }

    [Fact]
    public void CannotCreateWithoutTheStartMenuShortcut()
    {
        var shortcut = new DesktopShortcut(_menu, _desktop);
        Assert.False(shortcut.TryCreate());
        Assert.False(shortcut.Exists);
        Assert.True(shortcut.TryRemove());
    }
}
