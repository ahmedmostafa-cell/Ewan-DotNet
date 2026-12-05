using Ewan.Application.Features.Content;

namespace Ewan.UnitTests.Content;

/// <summary>S-019: a block without the request locale's translation reads as all-null (no fallback locale).</summary>
[Trait("Category", "S019")]
public sealed class ContentViewTests
{
    [Fact]
    public void A_missing_translation_is_all_null()
    {
        var view = new ContentView(1, 0, DateTime.UnixEpoch, new Dictionary<string, ContentText> { ["ar"] = new("ع", null, null, null) });

        view.Text("en").Should().Be(new ContentText(null, null, null, null));
        view.Text("ar").Title.Should().Be("ع");
    }
}
