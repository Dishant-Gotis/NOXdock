using NOXdock.Platform.Windows.Input;
using Xunit;

namespace NOXdock.Platform.Windows.Tests;

public sealed class GlobalHotkeyParserTests
{
    [Fact]
    public void TryParseShortcut_ParsesModifiersAndVirtualKeys()
    {
        Assert.True(WindowsGlobalHotkeyService.TryParseShortcut("Ctrl + Alt + T", out uint mod1, out uint vk1));
        Assert.Equal(0x0003u, mod1);
        Assert.Equal('T', vk1);

        Assert.True(WindowsGlobalHotkeyService.TryParseShortcut("Ctrl + Shift + F12", out uint mod2, out uint vk2));
        Assert.Equal(0x0006u, mod2);
        Assert.Equal(0x7Bu, vk2);

        Assert.False(WindowsGlobalHotkeyService.TryParseShortcut("Ctrl + Alt", out _, out _));
    }
}
