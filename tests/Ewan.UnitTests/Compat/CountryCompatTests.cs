using System.Collections;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.Application.Storage;

namespace Ewan.UnitTests.Compat;

/// <summary>S-016: the validator's view of <c>$request-&gt;all()</c> and <c>Paginator::resolveCurrentPage()</c>.</summary>
[Trait("Category", "S016")]
public sealed class CountryCompatTests
{
    [Fact]
    public void Wildcard_tails_are_filled_only_under_arrays()
    {
        var data = new LaravelValidationData(new LaravelInput(PhpFormParser.Parse(
            [new("values[0][ar][value]", "1"), new("values[1][en]", "x"), new("values[2]", "y"), new("values[3][en][value]", "z")])));

        data.Expand("values.*.en.value").Should().Equal("values.0.en.value", "values.3.en.value");
        data.Expand("values.*.ar.value").Should().Equal("values.0.ar.value", "values.1.ar.value", "values.3.ar.value");
    }

    [Fact]
    public void Validation_data_reads_scalars_files_and_arrays_and_expands_wildcards()
    {
        var file = new UploadedFileContent("a.png", "image/png", [1]);
        var input = new LaravelInput(
            PhpFormParser.Parse([new("name", "x"), new("area[0][lat]", "1"), new("area[0][lng]", "2"), new("area[1][lat]", "3"), new("tags[]", "a")]),
            files: Php.Obj(("image", file)));
        var data = new LaravelValidationData(input);

        data.Has("name").Should().BeTrue();
        data.Has("missing").Should().BeFalse();
        data.Value("image").Should().BeSameAs(file);
        data.Value("missing").Should().BeNull();
        var area = data.Value("area").Should().BeAssignableTo<IDictionary>().Subject;
        ((IDictionary)area["0"]!)["lat"].Should().Be("1");
        data.Expand("area.*.lat").Should().Equal("area.0.lat", "area.1.lat");
        data.Expand("area.*.lng").Should().Equal(["area.0.lng", "area.1.lng"], "Laravel fills the missing tail of a wildcard with null");
        data.Expand("tags.*.x").Should().BeEmpty("a scalar element is not filled");
        data.Expand("area.*").Should().Equal("area.0", "area.1");
        data.Expand("*").Should().Equal("name", "area", "tags", "image");
        data.Expand("name.*").Should().BeEmpty("a scalar has no elements");
        FluentActions.Invoking(() => data.Expand(null!)).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("2", 2)]
    [InlineData(" 3 ", 3)]
    [InlineData("+4", 4)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("02", 1)]
    [InlineData("2.0", 1)]
    [InlineData("abc", 1)]
    [InlineData("99999999999", 1)]
    public void Current_page_follows_filter_validate_int(string page, int expected) =>
        LaravelPaginator.CurrentPage(page).Should().Be(expected);

    [Fact]
    public void Current_page_accepts_numbers_and_true()
    {
        LaravelPaginator.CurrentPage(5L).Should().Be(5);
        LaravelPaginator.CurrentPage(6.0).Should().Be(6);
        LaravelPaginator.CurrentPage(6.5).Should().Be(1);
        LaravelPaginator.CurrentPage(true).Should().Be(1);
        LaravelPaginator.CurrentPage(false).Should().Be(1);
        LaravelPaginator.CurrentPage(null).Should().Be(1);
    }
}
