using System;
using System.Collections.Generic;
using MacLike.Core.Application.Settings;
using MacLike.Core.Domain.Components;
using MacLike.Core.Domain.Snapshot;
using MacLike.Core.Domain.Theme;

namespace MacLike.Core.Application.Abstractions;

public interface IComponentCatalogProvider
{
    ComponentCatalog Load();
}

public interface IThemeStore
{
    string ThemeFilePath { get; }

    ThemeDocument Load();

    void Save(ThemeDocument theme);
}

public interface ISettingsStore
{
    string SettingsFilePath { get; }

    CoreSettings Load();

    void Save(CoreSettings settings);
}

public interface ISnapshotStore
{
    string Directory { get; }

    string Save(SnapshotDocument snapshot);

    IReadOnlyList<SnapshotDocument> List(int max = 20);

    SnapshotDocument? Load(string fileName);
}
