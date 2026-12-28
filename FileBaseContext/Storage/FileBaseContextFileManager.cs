using kDg.FileBaseContext.Serializers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.IO.Abstractions;
using System.Text;

namespace kDg.FileBaseContext.Storage;

public class FileBaseContextFileManager : IFileBaseContextFileManager
{
    private readonly IFileSystem _fileSystem;
    private string _databasename = "";
    private string _location;

    public FileBaseContextFileManager(IFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    private string GetFileName(IEntityType entityType, IRowDataSerializer serializer)
    {
        string name = entityType.GetTableName().GetValidFileName();

        string path = string.IsNullOrEmpty(_location)
            ? _fileSystem.Path.Combine(AppContext.BaseDirectory, _databasename)
            : _location;

        _fileSystem.Directory.CreateDirectory(path);

        return _fileSystem.Path.Combine(path, name + serializer.FileExtension);
    }

    public void Init(IFileBaseContextScopedOptions options)
    {
        _databasename = options.DatabaseName;
        _location = options.Location;
    }

    public Dictionary<TKey, object[]> Load<TKey>(IEntityType entityType, IRowDataSerializer serializer)
    {
        var rows = new Dictionary<TKey, object[]>();
        try
        {
            string path = GetFileName(entityType, serializer);
            using var stream = _fileSystem.File.OpenRead(path);
            serializer.Deserialize(stream, rows);
        }
        catch (Exception ex)
        when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            if (serializer is JsonRowDataSerializer { SharesTable: true } json)
                json.ResetSnapshot();
        }

        return rows;
    }

    public void Save<TKey>(IEntityType entityType, Dictionary<TKey, object[]> objectsMap, IRowDataSerializer serializer)
    {
        if (serializer is JsonRowDataSerializer { SharesTable: true } json)
        {
            SaveShared<TKey>(entityType, [new(json, objectsMap)]);
            return;
        }

        string path = GetFileName(entityType, serializer);
        using var stream = _fileSystem.File.Create(path);
        serializer.Serialize(stream, objectsMap);
    }

    internal void SaveShared<TKey>(IEntityType entityType,
        IReadOnlyList<JsonTableChange<TKey>> changes)
    {
        var json = changes[0].Serializer;
        string path = GetFileName(entityType, json);
        if (!_fileSystem.File.Exists(path))
        {
            var contents = json.Merge(Stream.Null, changes);
            using var created = _fileSystem.File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created.Write(contents);
            return;
        }

        using var stream = _fileSystem.File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var bytes = json.Merge(stream, changes);
        stream.Position = 0;
        stream.Write(bytes);
        stream.SetLength(bytes.Length);
    }
}