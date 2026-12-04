namespace Ewan.Golden.Normalisation;

/// <summary>A volatile value failed its rule's validation — a contract difference, not noise.</summary>
public sealed class NormalisationException(string message) : Exception(message);
