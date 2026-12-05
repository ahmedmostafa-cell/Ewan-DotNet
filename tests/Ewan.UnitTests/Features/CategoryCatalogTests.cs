using Ewan.Application.Features.Categories;

namespace Ewan.UnitTests.Features;

/// <summary>S-022: Laravel's recursive category helpers (<c>root()</c>, <c>lastLevel()</c>) over a three-level tree.</summary>
[Trait("Category", "S022")]
public sealed class CategoryCatalogTests
{
    private static CategoryNode Node(long id, long? parent) =>
        new(id, parent, true, false, false, false, 0, null, DateTime.UnixEpoch, new Dictionary<string, CategoryText> { ["en"] = new($"c{id}", null, null, null) });

    // 1 ─ 2 ─ 3 (leaf), 2 ─ 4 (leaf), 1 ─ 5 (leaf); 6 alone
    private static readonly CategoryCatalog Catalog = new(
        [Node(1, null), Node(2, 1), Node(3, 2), Node(4, 2), Node(5, 1), Node(6, null), Node(7, 99)],
        [(3, 10), (4, 11), (4, 10), (6, 12)]);

    [Fact]
    public void Root_is_the_child_of_the_top_level_ancestor()
    {
        Catalog.Root(Catalog.Find(3)!).Id.Should().Be(1, "3 → 2 → 1: the ancestor whose parent has no parent");
        Catalog.Root(Catalog.Find(2)!).Id.Should().Be(1);
        Catalog.Root(Catalog.Find(1)!).Id.Should().Be(1);
        Catalog.IsRoot(Catalog.Find(7)!).Should().BeTrue("its parent is gone");
    }

    [Fact]
    public void Leaf_product_counts_walk_every_level()
    {
        Catalog.CountOfLeafProducts(Catalog.Find(1)!).Should().Be(2, "leaves 3, 4, 5 hold products 10 and 11");
        Catalog.CountOfLeafProducts(Catalog.Find(6)!).Should().Be(1, "no children: its own products");
        Catalog.CountOfProducts(Catalog.Find(4)!).Should().Be(2);
        Catalog.CountOfChildren(Catalog.Find(1)!).Should().Be(2);
    }

    [Fact]
    public void A_missing_translation_is_all_null() =>
        Catalog.Find(1)!.Text("ar").Should().Be(new CategoryText(null, null, null, null));
}
