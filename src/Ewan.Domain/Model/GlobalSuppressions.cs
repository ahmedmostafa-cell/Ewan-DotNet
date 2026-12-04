using System.Diagnostics.CodeAnalysis;

// The names below are the approved R-01 table/entity names (docs/design/R-01-schema-design.md); they are domain terms,
// not collection or permission-attribute types.
[assembly: SuppressMessage("Naming", "CA1711", Justification = "R-01 domain name.", Scope = "type", Target = "~T:Ewan.Domain.Model.Permission")]
[assembly: SuppressMessage("Naming", "CA1711", Justification = "R-01 domain name.", Scope = "type", Target = "~T:Ewan.Domain.Model.RolePermission")]
[assembly: SuppressMessage("Naming", "CA1711", Justification = "R-01 domain name.", Scope = "type", Target = "~T:Ewan.Domain.Model.CashCollection")]
