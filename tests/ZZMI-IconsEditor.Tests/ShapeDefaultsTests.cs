using Xunit;
using ZZMI.IconsEditor.Core;

namespace ZZMI.IconsEditor.Tests;

public sealed class ShapeDefaultsTests
{
    [Fact]
    public void The_embedded_roster_loads_well_formed_rows()
    {
        var rows = ShapeDefaults.Load();

        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.Equal(8, row.Hash.Length);
            Assert.True(row.Hash.All(Uri.IsHexDigit));
            Assert.Contains(row.Kind, new[] { IconKind.Circle, IconKind.Rectangle });
            Assert.True(row.Width > 0 && row.Height > 0);
        });

        // Real roster data: alice.default joins the reference's Circle_Alice2 entry.
        var alice = Assert.Single(rows, row => row.AgentId == "alice" && row.SkinId == "default" && row.Kind == IconKind.Circle);
        Assert.Equal("4C8624E0", alice.Hash);
        Assert.Equal((256, 256), (alice.Width, alice.Height));
    }

    [Fact]
    public void No_row_repeats_an_agent_skin_shape_pair()
    {
        var duplicates = ShapeDefaults.Load()
            .GroupBy(row => (row.AgentId, row.SkinId, row.Kind))
            .Where(group => group.Count() > 1);

        Assert.Empty(duplicates);
    }
}
