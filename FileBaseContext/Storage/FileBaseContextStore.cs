using kDg.FileBaseContext.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Update;

namespace kDg.FileBaseContext.Storage;

internal class FileBaseContextStore : IFileBaseContextStore
{
    private readonly IFileBaseContextTableFactory _tableFactory;
    private readonly bool _useNameMatching;
    private readonly Lock _lock = new();
    private Dictionary<object, IFileBaseContextTable> _tables;

    public FileBaseContextStore(IFileBaseContextTableFactory fileBaseContextTableFactory, bool useNameMatching)
    {
        _tableFactory = fileBaseContextTableFactory;
        _useNameMatching = useNameMatching;
    }

    public bool Clear()
    {
        lock (_lock)
        {
            if (_tables == null)
            {
                return false;
            }

            _tables = null;

            return true;
        }
    }

    public bool EnsureCreated(IUpdateAdapterFactory updateAdapterFactory, IModel designModel)
    {
        lock (_lock)
        {
            var valuesSeeded = _tables == null;
            if (valuesSeeded)
            {
                _tables = CreateTables();

                var updateAdapter = updateAdapterFactory.CreateStandalone();
                var entries = new List<IUpdateEntry>();
                foreach (var entityType in designModel.GetEntityTypes())
                {
                    IEntityType targetEntityType = null;
                    foreach (var targetSeed in entityType.GetSeedData())
                    {
                        targetEntityType ??= updateAdapter.Model.FindEntityType(entityType.Name)
                            ?? throw new InvalidOperationException(
                                $"Entity type '{entityType.Name}' was not found in the model used for seeding.");
                        var entry = updateAdapter.CreateEntry(GetValues(targetSeed, targetEntityType), targetEntityType);
                        entry.EntityState = EntityState.Added;
                        entries.Add(entry);
                    }
                }

                ExecuteTransaction(entries);
            }

            return valuesSeeded;
        }
    }

    private static Dictionary<IProperty, object> GetValues(IDictionary<string, object> seed, IEntityType entityType)
    {
        var values = new Dictionary<IProperty, object>();
        foreach (var (name, value) in seed)
        {
            if (entityType.FindProperty(name) is { } property)
            {
                values[property] = value;
            }
        }

        return values;
    }

    public int ExecuteTransaction(IList<IUpdateEntry> entries)
    {
        var rowsAffected = 0;
        var otherTables = new HashSet<IFileBaseContextTable>();
        lock (_lock)
        {
            var sharedTables = new HashSet<ISharedTable>();
            try
            {
                foreach (IUpdateEntry entry in entries)
                {
                    var table = EnsureTable(entry.EntityType);
                    if (table is ISharedTable { SharedRoot: not null } shared)
                        sharedTables.Add(shared);
                    else
                        otherTables.Add(table);

                    if (entry.SharedIdentityEntry != null)
                    {
                        if (entry.EntityState == EntityState.Deleted)
                        {
                            continue;
                        }

                        table.Delete(entry.SharedIdentityEntry);
                    }

                    switch (entry.EntityState)
                    {
                        case EntityState.Added:
                            table.Create(entry);
                            break;

                        case EntityState.Deleted:
                            table.Delete(entry);
                            break;

                        case EntityState.Modified:
                            table.Update(entry);
                            break;
                    }

                    rowsAffected++;
                }

                // Merge once per shared JSON file, after converting all affected types.
                foreach (var group in sharedTables.GroupBy(t => t.SharedRoot))
                    group.First().SaveShared(group);
            }
            catch
            {
                // A failed save must not leave uncommitted rows visible on the next query.
                foreach (var table in sharedTables)
                    table.NeedsReload = true;
                throw;
            }
        }

        foreach (var table in otherTables)
            table.Save();

        return rowsAffected;
    }

    public FileBaseContextIntegerValueGenerator<TProperty> GetIntegerValueGenerator<TProperty>(IProperty property)
    {
        lock (_lock)
        {
            var entityType = property.DeclaringType.ContainingEntityType;

            return EnsureTable(entityType).GetIntegerValueGenerator<TProperty>(
                property,
                [.. entityType.GetDerivedTypesInclusive().Select(EnsureTable)]);
        }
    }

    public IReadOnlyList<FileBaseContextTableSnapshot> GetTables(IEntityType entityType)
    {
        var data = new List<FileBaseContextTableSnapshot>();
        lock (_lock)
        {
            foreach (var et in entityType.GetDerivedTypesInclusive().Where(et => !et.IsAbstract()))
            {
                var table = EnsureTable(et);
                data.Add(new FileBaseContextTableSnapshot(et, table.SnapshotRows()));
            }
        }

        return data;
    }

    private static Dictionary<object, IFileBaseContextTable> CreateTables()
    {
        return new Dictionary<object, IFileBaseContextTable>();
    }

    private IFileBaseContextTable EnsureTable(IEntityType entityType)
    {
        _tables ??= CreateTables();

        IFileBaseContextTable baseTable = null;

        var entityTypes = entityType.GetAllBaseTypesInclusive();
        foreach (var currentEntityType in entityTypes)
        {
            var key = _useNameMatching ? (object)currentEntityType.Name : currentEntityType;
            if (!_tables.TryGetValue(key, out var table))
            {
                _tables.Add(key, table = _tableFactory.Create(currentEntityType, baseTable));
            }
            else if (table is ISharedTable { NeedsReload: true } stale)
            {
                stale.Load();
                stale.NeedsReload = false;
            }

            baseTable = table;
        }

        return _tables[_useNameMatching ? entityType.Name : entityType];
    }
}