using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Removes entities from a context with what deleting them reaches, detached ones included.
/// </summary>
internal static class EntityRemoval
{
    /// <summary>
    /// Marks the entities deleted. The detached ones are all tracked before any is deleted.
    /// </summary>
    internal static void Remove<T>(DbContext context, IEnumerable<T> entities)
        where T : class
    {
        List<T> range = [.. entities];
        Attach(context, range);

        context.ChangeTracker.StateChanged -= Unlist;
        context.ChangeTracker.StateChanged += Unlist;
        foreach (T entity in range)
            context.Set<T>().Remove(entity);
    }

    // Tracks the entity with what deleting it reaches: its owned entities, the dependents it lists that still point to
    // it (with theirs), and the other side of its many-to-many navigations, so that the context deletes them or sets
    // their foreign keys to null as it does for a tracked graph. Its principals are not attached, so a principal that
    // still lists another entity cannot move that entity back onto it. Attaching fixes up the foreign keys of tracked
    // entities that an attached one lists, or whose navigation points to one, so those keys are put back afterwards;
    // so are those of an attached entity that another attached one lists. The change tracker is read once for a range,
    // and its keys put back once: nothing is deleted until the whole range is attached, and a key put back is fixed up
    // as the next attach would have fixed it.
    private static void Attach<T>(DbContext context, List<T> entities)
        where T : class
    {
        List<(PropertyEntry Property, object? Current, object? Original, bool Modified)> keys = [];
        bool scanned = false;

        try
        {
            foreach (T entity in entities.Where(e => context.Entry(e).State == EntityState.Detached))
            {
                if (!scanned)
                {
                    foreach (EntityEntry entry in context.ChangeTracker.Entries())
                        Keep(entry, entry.State == EntityState.Deleted);
                    scanned = true;
                }

                context.ChangeTracker.TrackGraph(entity, keys, node =>
                {
                    if (node.SourceEntry is not null && (node.Entry.State != EntityState.Detached || !node.Entry.IsKeySet
                        || node.InboundNavigation is INavigation navigation && (navigation.IsOnDependent || MovedOff(navigation.ForeignKey, node.SourceEntry, node.Entry))))
                        return false;

                    Keep(node.Entry, true);
                    node.Entry.State = node.Entry.IsKeySet ? EntityState.Unchanged : EntityState.Added;
                    return node.Entry.IsKeySet && node.InboundNavigation is not ISkipNavigation;
                });
            }
        }
        finally
        {
            foreach ((PropertyEntry property, object? current, object? original, bool modified) in keys)
            {
                if (Equals(property.CurrentValue, current))
                    continue;

                property.CurrentValue = current;
                if (property.EntityEntry.State is EntityState.Unchanged or EntityState.Modified)
                {
                    property.OriginalValue = original;
                    property.IsModified = modified;
                }
            }
        }

        // The foreign key of an entity being attached is known only where it is a CLR property, and only when it was set.
        void Keep(EntityEntry entry, bool attached)
        {
            foreach (IForeignKey foreignKey in entry.Metadata.GetForeignKeys().Where(f => !f.IsOwnership))
            {
                List<IProperty> properties = [.. foreignKey.Properties.Where(p => !attached || !p.IsShadowProperty())];
                if (attached && properties.All(p => Equals(entry.Property(p.Name).CurrentValue, p.Sentinel)))
                    continue;

                foreach (PropertyEntry property in properties.Select(p => entry.Property(p.Name)))
                    keys.Add((property, property.CurrentValue, property.OriginalValue, property.IsModified));
            }
        }

        // A listed dependent whose foreign key names another row was moved off the principal; one whose key was never
        // set belongs to it, except a null key on an optional relationship that deletes its dependents, which the
        // caller may have cleared.
        static bool MovedOff(IForeignKey foreignKey, EntityEntry principal, EntityEntry dependent)
        {
            List<int> known = [.. Enumerable.Range(0, foreignKey.Properties.Count).Where(i => !foreignKey.Properties[i].IsShadowProperty())];
            object?[] key = [.. known.Select(i => dependent.Property(foreignKey.Properties[i].Name).CurrentValue)];
            if (known.Select((index, i) => Equals(key[i], foreignKey.Properties[index].Sentinel)).All(unset => unset))
                return key.Contains(null) && !foreignKey.IsRequired && foreignKey.DeleteBehavior is DeleteBehavior.Cascade or DeleteBehavior.ClientCascade;

            return known.Select((index, i) => !foreignKey.Properties[index].GetKeyValueComparer()
                .Equals(key[i], principal.Property(foreignKey.PrincipalKey.Properties[index].Name).CurrentValue)).Any(moved => moved);
        }
    }

    // A deleted entity is taken out of the navigations of the principals it points to that the context does not track,
    // as the context does for those it tracks, so that deleting such a principal later does not attach it again.
    private static void Unlist(object? sender, EntityStateChangedEventArgs e)
    {
        if (e.OldState != EntityState.Deleted || e.NewState != EntityState.Detached)
            return;

        foreach (ReferenceEntry reference in e.Entry.References)
        {
            if (reference.Metadata is not INavigation { IsOnDependent: true, Inverse: { } inverse } || reference.CurrentValue is not { } principal
                || e.Entry.Context.Entry(principal) is not { State: EntityState.Detached } entry)
                continue;

            if (inverse.IsCollection)
                inverse.GetCollectionAccessor()!.Remove(principal, e.Entry.Entity);
            else if (ReferenceEquals(entry.Reference(inverse.Name).CurrentValue, e.Entry.Entity))
                entry.Reference(inverse.Name).CurrentValue = null;
        }
    }
}
