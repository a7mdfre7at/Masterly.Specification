using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Marks one entity modified with the owned entities stored with it, or leaves the context as it was when that fails.
/// </summary>
/// <remarks>
/// Owned entities are compared with the database, so only the ones that changed are written. The key of a principal
/// the entity points to is copied into the foreign key unless the caller changed the foreign key itself; the principal
/// itself is not attached, so it is neither saved nor in conflict with an instance the context already tracks.
/// </remarks>
internal sealed class EntityUpdate<T>
    where T : class
{
    // The principal each foreign key of an entity was kept over by an earlier update, while its navigation still pointed to
    // it. The navigation decides again once it points to another instance. Keyed by the navigation's name, because another
    // context may have a model of its own, with other foreign key objects.
    private static readonly ConditionalWeakTable<object, Dictionary<string, object>> Kept = new();

    private static readonly MethodInfo StoredJoinKeyMethod =
        typeof(EntityUpdate<T>).GetMethod(nameof(StoredJoinKeyAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly DbContext _context;
    private readonly T _entity;
    private readonly EntityState _previous;

    // Attaching the entity fixes up keys to principals and dependents the context already tracks, so the
    // caller's foreign keys, and those of tracked dependents the entity lists, are read before it is attached.
    private readonly PropertyValues _callerValues;
    private readonly List<(EntityEntry Dependent, IForeignKey ForeignKey, object?[] Key)> _tracked = [];

    // The same holds for an owned entity, whose values are read just before it is attached.
    private readonly Dictionary<object, PropertyValues> _ownedValues = new(ReferenceEqualityComparer.Instance);

    // A tracked principal that still lists the entity points its navigation back at itself on attach, so the
    // caller's principals are read first too.
    private readonly Dictionary<string, object> _principals;

    private readonly List<EntityEntry> _owned = [];
    private readonly List<(EntityEntry Dependent, IForeignKey ForeignKey, object?[] PrincipalKey, object Principal)> _references = [];
    private readonly List<EntityEntry> _joins = [];
    private readonly List<EntityEntry> _cleared = [];

    /// <summary>
    /// Reads the entity as the caller left it. Nothing is attached yet.
    /// </summary>
    internal EntityUpdate(DbContext context, T entity)
    {
        _context = context;
        _entity = entity;
        _previous = context.Entry(entity).State;
        _callerValues = context.Entry(entity).CurrentValues.Clone();
        _principals = context.Entry(entity).References
            .Where(r => r.Metadata is INavigation { IsOnDependent: true } && r.CurrentValue is not null)
            .ToDictionary(r => r.Metadata.Name, r => r.CurrentValue!);
        foreach (NavigationEntry navigation in _context.Entry(_entity).Navigations.Where(n =>
            n.Metadata is INavigation { IsOnDependent: false, ForeignKey.IsOwnership: false }))
        {
            IForeignKey foreignKey = ((INavigation)navigation.Metadata).ForeignKey;
            IEnumerable<object> targets = navigation is CollectionEntry collection
                ? collection.CurrentValue?.Cast<object>() ?? []
                : navigation.CurrentValue is { } target ? [target] : [];
            foreach (EntityEntry dependent in targets.Select(_context.Entry).Where(e => e.State != EntityState.Detached))
                _tracked.Add((dependent, foreignKey, [.. foreignKey.Properties.Select(p => dependent.Property(p.Name).CurrentValue)]));
        }
        _tracked.AddRange(Referrers(_entity));
    }

    /// <summary>
    /// Attaches the entity, so that saving the context writes it.
    /// </summary>
    internal async Task ApplyAsync(CancellationToken cancellationToken)
    {
        try
        {
            AttachEntity();
            await KeepStoredJoinsAsync(cancellationToken).ConfigureAwait(false);
            AttachOwned();

            // Writing a foreign key below marks an entry modified, so the entries to compare are remembered first.
            List<EntityEntry> attached = [.. _owned.Where(e => e.State == EntityState.Unchanged)];

            RestoreTrackedKeys();
            await ResolveReferencesAsync(cancellationToken).ConfigureAwait(false);
            await CompareOwnedAsync(attached, cancellationToken).ConfigureAwait(false);
            await RemoveClearedOwnedAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            RollBack();
            throw;
        }
    }

    // Attaching the entity adds a join entry for each tracked entity a skip navigation lists, as if the link were new.
    private void AttachEntity()
    {
        EventHandler<EntityTrackedEventArgs> joined = (_, e) =>
        {
            if (e.Entry.State == EntityState.Added)
                _joins.Add(e.Entry);
        };
        _context.ChangeTracker.Tracked += joined;
        try
        {
            _context.Entry(_entity).State = EntityState.Modified;
        }
        finally
        {
            _context.ChangeTracker.Tracked -= joined;
        }
    }

    // A link already stored is tracked as stored, so it is not inserted again. It is looked up by its foreign keys: a
    // join entity with a key of its own has no stored key yet.
    private async Task KeepStoredJoinsAsync(CancellationToken cancellationToken)
    {
        foreach (EntityEntry join in _joins)
        {
            object?[]? key = await ((Task<object?[]?>)StoredJoinKeyMethod.MakeGenericMethod(join.Metadata.ClrType)
                .Invoke(this, [join, cancellationToken])!).ConfigureAwait(false);
            if (key is null)
                continue;

            IReadOnlyList<IProperty> keyProperties = join.Metadata.FindPrimaryKey()!.Properties;
            for (int i = 0; i < keyProperties.Count; i++)
                join.Property(keyProperties[i].Name).CurrentValue = key[i];
            join.State = EntityState.Unchanged;
        }
    }

    // Attaches the owned entities, and collects the references whose foreign keys are still to be decided.
    private void AttachOwned()
    {
        _context.ChangeTracker.TrackGraph(_entity, _owned, node =>
        {
            if (node.SourceEntry is null)
            {
                Release(node.Entry);
                return true;
            }

            if (node.InboundNavigation is INavigation { IsOnDependent: true } navigation)
            {
                // A navigation the caller left empty, or left on the principal an earlier update kept the foreign key
                // over, does not decide: a set foreign key is put back where attaching has changed it.
                IForeignKey foreignKey = navigation.ForeignKey;
                bool root = ReferenceEquals(node.SourceEntry.Entity, _entity);
                object? target = root ? _principals.GetValueOrDefault(navigation.Name) : node.Entry.Entity;
                PropertyValues values = root ? _callerValues : _ownedValues[node.SourceEntry.Entity];
                object?[] key = [.. foreignKey.Properties.Select(p => values[p])];
                bool kept = target is not null && Kept.TryGetValue(node.SourceEntry.Entity, out Dictionary<string, object>? keptOver)
                    && ReferenceEquals(keptOver.GetValueOrDefault(navigation.Name), target);

                if ((target is null || kept)
                    && !foreignKey.Properties.Any(p => p.IsShadowProperty())
                    && !foreignKey.Properties.Select((p, i) => Equals(key[i], p.Sentinel)).All(unset => unset))
                {
                    _tracked.Add((node.SourceEntry, foreignKey, key));
                    return false;
                }

                EntityEntry principal = target is null ? node.Entry : _context.Entry(target);
                if (principal.IsKeySet)
                    _references.Add((node.SourceEntry, foreignKey,
                        [.. foreignKey.PrincipalKey.Properties.Select(p => principal.Property(p.Name).CurrentValue)], principal.Entity));
            }

            if (node.Entry.State != EntityState.Detached)
                return false;

            if (node.Entry.Metadata.IsOwned())
            {
                // A detached item never carries a shadow key of its own, so a stored item cannot be told from a
                // new one: such an owned collection is left as stored. A JSON document is written whole instead.
                if (!node.Entry.Metadata.IsMappedToJson()
                    && node.Entry.Metadata.FindPrimaryKey()!.Properties.Any(p => p.IsShadowProperty() && !p.IsForeignKey()))
                    return false;

                _ownedValues[node.Entry.Entity] = node.Entry.CurrentValues.Clone();
                try
                {
                    node.Entry.State = node.Entry.IsKeySet ? EntityState.Unchanged : EntityState.Added;
                }
                catch (InvalidOperationException exception)
                {
                    // The context already tracks an item with this key, of another owner or of this one: the database
                    // refuses such an item when the other owner is not tracked, so it is refused the same way here.
                    throw new DbUpdateException(
                        $"The owned entity '{node.Entry.Metadata.DisplayName()}' cannot be saved: {exception.Message}", exception);
                }

                node.NodeState.Add(node.Entry);
                Release(node.Entry);
                return true;
            }

            return false;
        });
    }

    private void RestoreTrackedKeys()
    {
        foreach ((EntityEntry dependent, IForeignKey foreignKey, object?[] key) in _tracked)
        {
            for (int i = 0; i < foreignKey.Properties.Count; i++)
                dependent.Property(foreignKey.Properties[i].Name).CurrentValue = key[i];
        }
    }

    private async Task ResolveReferencesAsync(CancellationToken cancellationToken)
    {
        foreach ((EntityEntry dependent, IForeignKey foreignKey, object?[] principalKey, object principalEntity) in _references)
        {
            object?[] current = [.. foreignKey.Properties.Select(p =>
                ReferenceEquals(dependent.Entity, _entity) ? _callerValues[p] : _ownedValues[dependent.Entity][p])];
            if (SameKey(foreignKey, current, principalKey))
                continue;

            // The navigation is copied into the foreign key only when the caller has not changed the key itself.
            // A shadow key cannot be set on a detached entity, so the navigation wins without asking the database.
            PropertyValues? stored = foreignKey.Properties.Any(p => p.IsShadowProperty())
                ? null
                : await dependent.GetDatabaseValuesAsync(cancellationToken).ConfigureAwait(false);
            if (stored is not null)
            {
                object?[] storedKey = [.. foreignKey.Properties.Select(p => stored[p])];
                if (!SameKey(foreignKey, current, storedKey))
                {
                    // A key left whole at its default value may have been set by the caller or never set at all.
                    bool unset = foreignKey.Properties.Select((p, i) => Equals(current[i], p.Sentinel)).All(d => d);
                    if (SameKey(foreignKey, principalKey, storedKey))
                    {
                        for (int i = 0; i < foreignKey.Properties.Count; i++)
                            dependent.Property(foreignKey.Properties[i].Name).CurrentValue = current[i];

                        // With the navigation still on the stored row, a default key is kept when it can be saved:
                        // null for an optional reference, or the key of a principal row. A key naming no row was
                        // left unset by a caller who gave the navigation only, so the navigation wins.
                        if (!unset || (current.Contains(null) ? !foreignKey.IsRequired
                            : await ((IQueryable<object>)dependent.Reference(foreignKey.DependentToPrincipal!.Name).Query())
                                .IgnoreQueryFilters().AnyAsync(cancellationToken).ConfigureAwait(false)))
                        {
                            // The navigation still points to the stored row, and a later update must not take it as changed.
                            Kept.GetOrCreateValue(dependent.Entity)[foreignKey.DependentToPrincipal!.Name] = principalEntity;
                            continue;
                        }
                    }
                    else if (!unset)
                    {
                        throw new InvalidOperationException(
                            $"The foreign key of '{dependent.Metadata.DisplayName()}' and its navigation were both changed, to different rows.");
                    }
                }
            }

            for (int i = 0; i < foreignKey.Properties.Count; i++)
                dependent.Property(foreignKey.Properties[i].Name).CurrentValue = principalKey[i];
        }
    }

    // Marks the owned entities that differ from the database modified, and those it does not hold added.
    private async Task CompareOwnedAsync(List<EntityEntry> attached, CancellationToken cancellationToken)
    {
        foreach (EntityEntry entry in attached)
        {
            PropertyValues? stored = await entry.GetDatabaseValuesAsync(cancellationToken).ConfigureAwait(false);

            // A row stored under another owner is not this owner's item: it is inserted, so a key that clashes
            // with that row is refused by the database instead of overwriting it.
            IForeignKey ownership = entry.Metadata.FindOwnership()!;
            if (stored is null || !SameKey(ownership, [.. ownership.Properties.Select(p => entry.Property(p.Name).CurrentValue)],
                [.. ownership.Properties.Select(p => stored[p])]))
            {
                entry.State = EntityState.Added;
                continue;
            }

            entry.OriginalValues.SetValues(stored);

            // A detached caller cannot have set a shadow property, so it keeps its stored value, except a foreign
            // key that a loaded navigation has just supplied.
            foreach (IProperty property in entry.Metadata.GetProperties().Where(p => p.IsShadowProperty() && !p.IsKey()
                && !_references.Any(r => ReferenceEquals(r.Dependent.Entity, entry.Entity) && r.ForeignKey.Properties.Contains(p))))
                entry.Property(property.Name).CurrentValue = stored[property];

            entry.DetectChanges();
        }
    }

    // A cleared owned reference is not in the graph. When one is stored, it is loaded with the owned entities
    // beneath it, tracked as stored and cleared again, so the context deletes them all as it does for a
    // tracked entity.
    private async Task RemoveClearedOwnedAsync(CancellationToken cancellationToken)
    {
        foreach (EntityEntry entry in _owned.Where(e => e.State != EntityState.Added).Prepend(_context.Entry(_entity)))
        {
            foreach (ReferenceEntry reference in entry.References.Where(r =>
                r.Metadata is INavigation { ForeignKey.IsOwnership: true, IsOnDependent: false } && r.CurrentValue is null))
            {
                // An owned entity can only be tracked with its owner, so it is loaded untracked and attached. The
                // owner's query filter is ignored: the caller may be restoring a row that filter hides. Principals
                // it would auto-include are not loaded, so attaching it does not insert them.
                object? stored = await ((IQueryable<object>)reference.Query()).IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
                if (stored is null)
                    continue;

                reference.CurrentValue = stored;
                KeepAsStored(reference.TargetEntry!, _cleared);
                reference.CurrentValue = null;
            }
        }
    }

    // An update that fails is put back as it was, so a later save on the context does not write it. The
    // dependents the context tracked keep their keys, and stay tracked: detaching the entity would detach
    // those of a required relationship with it, so only the entries this update added are detached.
    private void RollBack()
    {
        RestoreTrackedKeys();

        foreach (EntityEntry entry in _owned.Concat(_joins).Concat(_cleared))
            entry.State = EntityState.Detached;

        CascadeTiming timing = _context.ChangeTracker.CascadeDeleteTiming;
        _context.ChangeTracker.CascadeDeleteTiming = CascadeTiming.Never;
        try
        {
            _context.Entry(_entity).State = _previous;
        }
        finally
        {
            _context.ChangeTracker.CascadeDeleteTiming = timing;
        }
    }

    // An item keyed by a shadow property loses its key when loaded untracked, so it is left added and is
    // dropped with its owner instead of being deleted: such an owned collection is left as stored.
    private static void KeepAsStored(EntityEntry stored, List<EntityEntry> kept)
    {
        if (stored.Metadata.FindPrimaryKey()!.Properties.Any(p => p.IsShadowProperty() && !p.IsForeignKey()))
            return;

        stored.State = EntityState.Unchanged;
        kept.Add(stored);
        foreach (NavigationEntry navigation in stored.Navigations.Where(n =>
            n.Metadata is INavigation { ForeignKey.IsOwnership: true, IsOnDependent: false }))
        {
            IEnumerable<object> targets = navigation is CollectionEntry collection
                ? collection.CurrentValue!.Cast<object>()
                : navigation.CurrentValue is { } target ? [target] : [];
            foreach (object item in targets)
                KeepAsStored(stored.Context.Entry(item), kept);
        }
    }

    // A navigation that no longer points to the principal an earlier update kept the foreign key over decides again,
    // even when it is set back to that principal later. The entity's own navigations are read as the caller left them.
    private void Release(EntityEntry dependent)
    {
        if (!Kept.TryGetValue(dependent.Entity, out Dictionary<string, object>? keptOver))
            return;

        // A context that does not map the navigation cannot tell whether it moved.
        foreach (string navigation in keptOver.Keys.Where(n => dependent.Metadata.FindNavigation(n) is not null).ToList())
        {
            object? target = ReferenceEquals(dependent.Entity, _entity)
                ? _principals.GetValueOrDefault(navigation)
                : dependent.Reference(navigation).CurrentValue;
            if (!ReferenceEquals(target, keptOver[navigation]))
                keptOver.Remove(navigation);
        }
    }

    // Key values are compared as the context compares them, so two byte arrays with the same bytes are equal.
    private static bool SameKey(IForeignKey foreignKey, object?[] left, object?[] right) =>
        foreignKey.Properties.Select((p, i) => p.GetKeyValueComparer().Equals(left[i], right[i])).All(same => same);

    // The tracked dependents whose navigation points to the given instance, with their foreign keys. Such a navigation
    // may be a stale principal left on an entity whose changed foreign key was saved; attaching the instance would copy
    // its key back into that foreign key.
    private List<(EntityEntry Dependent, IForeignKey ForeignKey, object?[] Key)> Referrers(object principal) =>
        [.. _context.ChangeTracker.Entries().SelectMany(dependent => dependent.References
            .Where(r => r.Metadata is INavigation { IsOnDependent: true, ForeignKey.IsOwnership: false } && ReferenceEquals(r.CurrentValue, principal))
            .Select(r => ((INavigation)r.Metadata).ForeignKey)
            .Select(foreignKey => (dependent, foreignKey, (object?[])[.. foreignKey.Properties.Select(p => dependent.Property(p.Name).CurrentValue)])))];

    // The stored key of the link a join entry stands for, found by the foreign keys of its skip navigations; null
    // when the link is not stored.
    private async Task<object?[]?> StoredJoinKeyAsync<TJoin>(EntityEntry join, CancellationToken cancellationToken)
        where TJoin : class
    {
        List<IProperty> link = [.. join.Metadata.GetForeignKeys().Where(f => f.GetReferencingSkipNavigations().Any()).SelectMany(f => f.Properties)];
        object?[] values = [.. link.Select(p => join.Property(p.Name).CurrentValue)];
        Expression<Func<object?[]>> parameters = () => values;
        ParameterExpression row = Expression.Parameter(typeof(TJoin), "j");

        Expression<Func<TJoin, bool>> predicate = Expression.Lambda<Func<TJoin, bool>>(
            link.Select((p, i) => (Expression)Expression.Equal(Column(p),
                Expression.Convert(Expression.ArrayIndex(parameters.Body, Expression.Constant(i)), p.ClrType))).Aggregate(Expression.AndAlso),
            row);
        Expression<Func<TJoin, object?[]>> key = Expression.Lambda<Func<TJoin, object?[]>>(
            Expression.NewArrayInit(typeof(object), join.Metadata.FindPrimaryKey()!.Properties.Select(p => Expression.Convert(Column(p), typeof(object)))),
            row);

        return await _context.Set<TJoin>(join.Metadata.Name).IgnoreQueryFilters().AsNoTracking()
            .Where(predicate).Select(key).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        Expression Column(IProperty property) =>
            Expression.Call(typeof(EF), nameof(EF.Property), [property.ClrType], row, Expression.Constant(property.Name));
    }
}
