using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Microsoft.Extensions.DependencyInjection;

namespace kDg.FileBaseContext.Serializers;

internal sealed record JsonTableChange<TKey>(
    JsonRowDataSerializer Serializer,
    Dictionary<TKey, object[]> Rows,
    Action<Dictionary<TKey, object[]>> ImportRows = null)
{
    public List<(object Key, JsonElement Row)> Snapshot { get; } = new(Rows.Count);
    public Dictionary<TKey, object[]> Imported { get; } = new(Rows.Comparer);
}

public class JsonRowDataSerializer : IRowDataSerializer
{
    private readonly IEntityType _entityType;
    private readonly object _keyValueFactory;
    private readonly int[] _keyColumns;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly JsonSerializerOptions _rootOptions;
    private readonly JsonSerializerOptions _tableOptions;
    private readonly IProperty _discriminator;
    private readonly Dictionary<object, IEntityType> _tableTypes;
    private List<(object Key, JsonElement Row)> _snapshot;

    internal List<object[]> UnmappedRows { get; }
    internal event Action<object[]> KeyRead;

    public JsonRowDataSerializer(IEntityType entityType, object keyValueFactory, IServiceProvider serviceProvider)
    {
        _entityType = entityType;
        _keyValueFactory = keyValueFactory;
        _keyColumns = CreateKeyColumnsLookup(entityType);
        JsonSerializerOptions options = serviceProvider.GetService<JsonSerializerOptions>();
        _jsonOptions = CreateJsonOptions(entityType, options);

        // A TPH hierarchy shares one file, but the store keeps one table per entity type.
        var root = entityType.GetRootType();
        if (entityType.FindDiscriminatorProperty() is { } discriminator
            && entityType.GetTableName() == root.GetTableName()
            && root.GetDerivedTypes().Any(t => t.GetTableName() == root.GetTableName()))
        {
            _discriminator = discriminator;
            _snapshot = [];
            UnmappedRows = [];
            _rootOptions = root == entityType ? _jsonOptions : CreateJsonOptions(root, options);

            // Apply user converters only to column values inside the intermediate rows.
            _tableOptions = new JsonSerializerOptions(_jsonOptions);
            _tableOptions.Converters.Clear();
            _tableTypes = root.GetConcreteDerivedTypesInclusive()
                .Where(t => t.GetTableName() == entityType.GetTableName())
                .ToDictionary(t => t.GetDiscriminatorValue(), discriminator.GetKeyValueComparer());
        }

        static int[] CreateKeyColumnsLookup(IEntityType entityType)
        {
            var columnNames = entityType.GetProperties()
                .Select(p => p.GetColumnName())
                .ToArray();

            return
            [
                .. entityType.FindPrimaryKey().Properties
                             .Select(p => Array.IndexOf(columnNames, p.GetColumnName()))
            ];
        }
    }

    public string FileExtension => ".json";

    public void Deserialize<TKey>(Stream stream, Dictionary<TKey, object[]> result)
    {
        Debug.Assert(stream.Position == 0);
        if (SharesTable)
        {
            ResetSnapshot();
            foreach (var (row, key, type, values) in ReadSharedRows<TKey>(stream))
            {
                if (type == _entityType)
                {
                    result.Add(key, row.Deserialize<JsonRowData>(_jsonOptions).ColumnValues);
                    _snapshot.Add((key, row));
                }
                else if (type == null && _entityType.BaseType == null)
                {
                    // Unmapped rows still occupy keys in an incomplete discriminator mapping.
                    UnmappedRows.Add(values);
                }
            }
            return;
        }

        if (stream.Length == 0)
            return;

        var rowsData = JsonSerializer.Deserialize<List<JsonRowData>>(stream, _jsonOptions);
        if (rowsData == null)
        {
            return;
        }

        var keyValueFactory = (IPrincipalKeyValueFactory<TKey>)_keyValueFactory;
        foreach (var rowData in rowsData)
        {
            var keyValues = new object[_keyColumns.Length];
            var columnValues = rowData.ColumnValues;

            for (int i = 0; i < keyValues.Length; i++)
                keyValues[i] = columnValues[_keyColumns[i]];

            var key = (TKey)keyValueFactory.CreateFromKeyValues(keyValues);
            result.Add(key, columnValues);
        }
    }

    internal bool SharesTable => _discriminator != null;

    internal void ResetSnapshot()
    {
        _snapshot.Clear();
        UnmappedRows.Clear();
    }

    private IEnumerable<(JsonElement Row, TKey Key, IEntityType Type, object[] Values)> ReadSharedRows<TKey>(Stream stream)
    {
        if (stream.Length == 0)
            yield break;

        // Read common columns first. Other types can have different fields and converters.
        var root = _entityType.GetRootType();
        var keyProperties = root.FindPrimaryKey().Properties;
        var keyFactory = (IPrincipalKeyValueFactory<TKey>)_keyValueFactory;
        var keys = new HashSet<TKey>(keyFactory.EqualityComparer);
        foreach (var row in JsonSerializer.Deserialize<List<JsonElement>>(stream, _tableOptions) ?? [])
        {
            var values = row.Deserialize<JsonRowData>(_rootOptions).ColumnValues;
            var discriminator = ReadValue(_discriminator);
            if (!_tableTypes.TryGetValue(discriminator, out var type) && root.GetIsDiscriminatorMappingComplete())
                throw new JsonException($"Unknown discriminator '{discriminator}' in a shared table.");

            var key = (TKey)keyFactory.CreateFromKeyValues(keyProperties.Select(ReadValue).ToArray());
            if (!keys.Add(key))
                throw new JsonException("Duplicate primary key in a shared table.");

            KeyRead?.Invoke(values);
            yield return (row, key, type, values);

            object ReadValue(IProperty property)
            {
                var index = property.GetIndex();
                var value = values[index];
                if (value == null || !row.TryGetProperty(property.GetColumnName(), out _))
                    throw new JsonException($"Missing '{property.GetColumnName()}' in a shared table.");

                if (property.GetValueConverter() is { } converter)
                    values[index] = converter.ConvertFromProvider(value);

                return values[index];
            }
        }
    }

    internal byte[] Merge<TKey>(Stream stream, IReadOnlyList<JsonTableChange<TKey>> changes)
    {
        var comparer = ((IPrincipalKeyValueFactory<TKey>)_keyValueFactory).EqualityComparer;
        var original = new Dictionary<TKey, JsonElement>(comparer);
        var pending = new Dictionary<TKey, (IEntityType Type, JsonElement Row)>(comparer);
        var writers = changes.ToDictionary(c => c.Serializer._entityType);
        foreach (var change in changes)
        {
            var serializer = change.Serializer;
            foreach (var (key, row) in serializer._snapshot)
                original.Add((TKey)key, row);

            foreach (var (key, values) in change.Rows)
            {
                var row = JsonSerializer.SerializeToElement(new JsonRowData(values), serializer._jsonOptions);
                pending.Add(key, (serializer._entityType, row));
                change.Snapshot.Add((key, row));
            }
        }

        // Only rows we loaded can have been deleted. A different context may have
        // appended others, even of the same type, since the table was cached.
        var rows = new List<JsonElement>();
        foreach (var (row, key, type, _) in ReadSharedRows<TKey>(stream))
        {
            if (!original.Remove(key, out var loaded))
            {
                if (pending.ContainsKey(key))
                    throw new ArgumentException("The shared table already contains this primary key.", nameof(changes));

                // Import just the new row. Reloading a whole hierarchy discards
                // the original values used to detect conflicts in other tables.
                if (type != null && writers.TryGetValue(type, out var writer) && writer.ImportRows != null)
                {
                    writer.Imported.Add(key, row.Deserialize<JsonRowData>(writer.Serializer._jsonOptions).ColumnValues);
                    writer.Snapshot.Add((key, row));
                }
                rows.Add(row);
                continue;
            }

            if (!JsonElement.DeepEquals(row, loaded))
                throw new DbUpdateConcurrencyException("A shared JSON row has changed since it was loaded.");

            if (pending.Remove(key, out var updated))
            {
                if (updated.Type != type)
                    throw new ArgumentException("Another entity type already uses this primary key.", nameof(changes));
                rows.Add(updated.Row);
            }
        }

        if (original.Count != 0)
            throw new DbUpdateConcurrencyException("A shared JSON row has been deleted since it was loaded.");

        rows.AddRange(pending.Values.Select(item => item.Row));
        var bytes = JsonSerializer.SerializeToUtf8Bytes(rows, _tableOptions);
        foreach (var change in changes)
        {
            if (change.Imported.Count != 0)
                change.ImportRows(change.Imported);
            change.Serializer._snapshot = change.Snapshot;
        }

        return bytes;
    }

    public void Serialize<TKey>(Stream stream, IReadOnlyDictionary<TKey, object[]> source)
    {
        var rowsData = new List<JsonRowData>(source.Count);
        foreach (var columnValues in source.Values)
            rowsData.Add(new(columnValues));

        Debug.Assert(stream.Length == 0);
        JsonSerializer.Serialize(stream, rowsData, _jsonOptions);
    }

    internal static JsonSerializerOptions CreateJsonOptions(IEntityType entityType, JsonSerializerOptions jsonOptions) 
    {
        JsonSerializerOptions serializerOptions = CreateJsonOptions(JsonColumnInfo.FromEntityType(entityType));
        if(jsonOptions == null) {
            return serializerOptions;
        }
        
        // Merge the provided JsonSerializerOptions with the default options
        IList<JsonConverter> converters = [.. serializerOptions.Converters];
        serializerOptions.Converters.Clear();

        foreach (JsonConverter converter in converters.Concat(jsonOptions.Converters).Distinct()) {
            serializerOptions.Converters.Add(converter);
        }

        serializerOptions.AllowTrailingCommas = jsonOptions.AllowTrailingCommas;
        serializerOptions.DefaultBufferSize = jsonOptions.DefaultBufferSize;
        serializerOptions.DefaultIgnoreCondition = jsonOptions.DefaultIgnoreCondition;
        serializerOptions.DictionaryKeyPolicy = jsonOptions.DictionaryKeyPolicy;
        serializerOptions.Encoder = jsonOptions.Encoder;
        serializerOptions.IgnoreReadOnlyFields = jsonOptions.IgnoreReadOnlyFields;
        serializerOptions.IgnoreReadOnlyProperties = jsonOptions.IgnoreReadOnlyProperties;
        serializerOptions.IncludeFields = jsonOptions.IncludeFields;
        serializerOptions.MaxDepth = jsonOptions.MaxDepth;
        serializerOptions.NumberHandling = jsonOptions.NumberHandling;
        serializerOptions.PropertyNameCaseInsensitive = jsonOptions.PropertyNameCaseInsensitive;
        serializerOptions.PropertyNamingPolicy = jsonOptions.PropertyNamingPolicy;
        serializerOptions.ReadCommentHandling = jsonOptions.ReadCommentHandling;
        serializerOptions.ReferenceHandler = jsonOptions.ReferenceHandler;
        serializerOptions.TypeInfoResolver = jsonOptions.TypeInfoResolver;
        serializerOptions.UnknownTypeHandling = jsonOptions.UnknownTypeHandling;
        serializerOptions.WriteIndented = jsonOptions.WriteIndented;

        return serializerOptions;
    }

    internal static JsonSerializerOptions CreateJsonOptions(IEnumerable<JsonColumnInfo> columns)
    {
        return new JsonSerializerOptions()
        {
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            WriteIndented = true,
            Converters =
            {
                new JsonRowDataConverter(columns),
            },
        };
    }
}
