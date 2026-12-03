namespace ERP.SharedKernel.Modules;

public sealed record ModuleDescriptor(
    string Name,
    string Schema,
    string BasePath,
    string Icon,
    int Order,
    IReadOnlyList<ModuleNavItem> Navigation);

public sealed record ModuleNavItem(
    string Label,
    string Href,
    string RequiredPermission);
