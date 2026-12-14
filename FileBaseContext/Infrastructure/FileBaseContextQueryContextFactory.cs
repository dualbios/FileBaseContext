using kDg.FileBaseContext.Extensions;
using kDg.FileBaseContext.Storage;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;

namespace kDg.FileBaseContext.Infrastructure;

public class FileBaseContextQueryContextFactory : IQueryContextFactory
{
    private readonly QueryContextDependencies _dependencies;
    private readonly IFileBaseContextStore _store;

    public FileBaseContextQueryContextFactory(
        QueryContextDependencies dependencies,
        IFileBaseContextStoreCache fileBaseContextStoreCache,
        IDbContextOptions contextOptions)
    {
        //_store = storeCache.GetStore(contextOptions);
        _dependencies = dependencies;
        _store = fileBaseContextStoreCache.GetStore(contextOptions);
    }

    public virtual QueryContext Create()
    {
        return new FileBaseContextQueryContext(_dependencies, _store);
    }
}