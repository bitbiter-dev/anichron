using Anichron.Core.Domain;

namespace Anichron.Core.Data.Repository;

public static class LiveStorageConfigs
{
    extension(IQueryable<UserStorageConfig> configs)
    {
        /// <summary>The ids of the storage configs that still exist, disabled or not.</summary>
        public IQueryable<Guid?> LiveIds() => configs.Select(c => (Guid?)c.Id);

        /// <summary>The ids of the storage configs a proxy deletion can be scoped to: those that exist and are not disabled.</summary>
        public IQueryable<Guid?> ScopableIds() => configs.Where(c => !c.IsDisabled).Select(c => (Guid?)c.Id);
    }
}
