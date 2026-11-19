namespace URGuru.BuildingBlocks.Core;

/// <summary>Metadata only: indicates that a module was registered with DI.</summary>
public sealed record ModuleInfo(string Name, string Release, string DatabaseSchema);
