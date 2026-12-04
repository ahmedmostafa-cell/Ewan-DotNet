namespace Ewan.IntegrationTests.Spike;

/// <summary>Test-only entity (data-model.md); its table exists only inside the disposable container.</summary>
public sealed class SpikeProbe
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public DateTime? CreatedAt { get; set; }
}
