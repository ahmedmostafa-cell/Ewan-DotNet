using Ewan.Application.Features.Products;

namespace Ewan.UnitTests.Features;

/// <summary>S-035: a revision's original without the request locale's translation prints null name and desc.</summary>
[Trait("Category", "S035")]
public sealed class ParentProductViewTests
{
    [Fact]
    public void A_missing_translation_is_all_null()
    {
        var parent = new ParentProductView(1, "P-1", "verified", new Dictionary<string, ProductText> { ["en"] = new("Lamp", "desc") });

        parent.Text("ar").Should().Be(new ProductText(null, null));
        parent.Text("en").Name.Should().Be("Lamp");
    }
}
