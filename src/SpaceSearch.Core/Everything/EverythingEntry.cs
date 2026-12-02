namespace SpaceSearch.Core.Everything;

/// <summary>A single file or folder returned by Everything.</summary>
public sealed record EverythingEntry(string FullPath, string Name, bool IsFolder);
