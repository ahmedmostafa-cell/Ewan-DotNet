namespace Ewan.Golden.Comparison;

/// <summary>
/// A sanctioned difference from Laravel (design D16, §4): at <see cref="Path"/> of step <see cref="Step"/> the golden
/// holds <see cref="Laravel"/> and .NET is allowed to produce <see cref="DotNet"/> instead. <see cref="DesignRef"/>
/// must cite the §4 item (class-1 fix or approved addition).
/// </summary>
public sealed record Delta(string Story, string Scenario, int Step, string Path, string Laravel, string DotNet, string Reason, string DesignRef);
