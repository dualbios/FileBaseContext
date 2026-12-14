using kDg.FileBaseContext.Serializers;
using Microsoft.EntityFrameworkCore.Metadata;

namespace kDg.FileBaseContext.Storage;

public interface IFileBaseContextFileManager
{
    void Init(IFileBaseContextScopedOptions options);

    Dictionary<TKey, object[]> Load<TKey>(IEntityType entityType, IRowDataSerializer serializer);

    void Save<TKey>(IEntityType entityType, Dictionary<TKey, object[]> objectsMap, IRowDataSerializer serializer);
}