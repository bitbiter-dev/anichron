using Anichron.Core.Domain;

namespace Anichron.Core.Data.Repository;

public static class StorageConfigIds
{
    extension(IQueryable<UserStorageConfig> configs)
    {
        /// <summary>The ids of the storage configs that still exist, disabled or not.</summary>
        public IQueryable<Guid?> ExistingIds() => configs.Select(c => (Guid?)c.Id);

        /// <summary>
        /// The ids of the storage configs that exist and are not disabled: those <see cref="Work.IWorkQueue"/> accepts work for.
        /// </summary>
        public IQueryable<Guid?> EnabledIds() => configs.Where(c => !c.IsDisabled).Select(c => (Guid?)c.Id);
    }
}
