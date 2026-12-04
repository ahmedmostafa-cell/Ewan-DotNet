namespace Ewan.API;

/// <summary>
/// Public type used by tests to host the API (WebApplicationFactory needs a type from the entry assembly;
/// both hosts get a generated public <c>Program</c> in .NET 10, so tests never name it).
/// </summary>
public sealed class ApiAssemblyMarker;
