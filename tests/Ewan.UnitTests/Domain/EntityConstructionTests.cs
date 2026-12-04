namespace Ewan.UnitTests.Domain;

/// <summary>S-002: every mapped entity constructs with non-null, empty collection navigations.</summary>
[Trait("Category", "S002")]
public sealed class EntityConstructionTests
{
    private static readonly Type[] EntityTypes = typeof(Ewan.Domain.Entities.User).Assembly.GetTypes()
        .Where(t => t.Namespace == "Ewan.Domain.Entities" && t.IsClass && !t.IsAbstract)
        .ToArray();

    [Fact]
    public void There_are_79_entities() => EntityTypes.Should().HaveCount(79);

    [Fact]
    public void Every_entity_constructs_with_empty_collection_navigations()
    {
        foreach (var type in EntityTypes)
        {
            var entity = Activator.CreateInstance(type)!;
            foreach (var property in type.GetProperties().Where(p => p.PropertyType.IsGenericType
                         && p.PropertyType.GetGenericTypeDefinition() == typeof(ICollection<>)))
            {
                var value = property.GetValue(entity) as System.Collections.ICollection;
                value.Should().NotBeNull($"{type.Name}.{property.Name} must be initialised");
                value!.Count.Should().Be(0, $"{type.Name}.{property.Name} starts empty");
            }
        }
    }
}
