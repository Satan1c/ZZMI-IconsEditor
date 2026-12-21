using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class CropClipboardTests
{
    private static readonly CropSettings Copied = new(100, 50, new Framing(2, 0.25, 0.75), AllowPartial: true);

    [Fact]
    public void A_fresh_clipboard_is_empty_and_pastes_nothing()
    {
        var clipboard = new CropClipboard();

        Assert.True(clipboard.IsEmpty);
        Assert.False(clipboard.TryPaste(100, 50, out _));
    }

    [Fact]
    public void Copied_framing_pastes_into_a_source_of_the_same_size_from_any_session()
    {
        var clipboard = new CropClipboard();
        clipboard.Copy(Copied);

        Assert.True(clipboard.TryPaste(100, 50, out var pasted));

        Assert.Equal(Copied, pasted);
        Assert.False(clipboard.IsEmpty);
    }

    [Fact]
    public void A_source_of_another_size_refuses_the_paste_but_keeps_the_copy()
    {
        var clipboard = new CropClipboard();
        clipboard.Copy(Copied);

        Assert.False(clipboard.TryPaste(100, 51, out _));
        Assert.False(clipboard.IsEmpty);
    }

    [Fact]
    public void Clipboards_do_not_share_state()
    {
        var first = new CropClipboard();
        first.Copy(Copied);

        Assert.True(new CropClipboard().IsEmpty);
    }
}
