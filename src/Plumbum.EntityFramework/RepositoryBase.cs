using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using static Plumbum.LogicResult;

namespace Plumbum.EntityFramework;

public class RepositoryBase<TContext>(TContext db)
    where TContext : DbContext
{
    protected TContext Db { get; } = db;

    protected Task<ILogicResult<TEntity>> Get<TEntity>(
        Expression<Func<TEntity, bool>> predicate, 
        CancellationToken cancellationToken = default)
        where TEntity : class
        => Get(false, null, predicate, cancellationToken);

    protected Task<ILogicResult<TEntity>> Get<TEntity>(
        Expression<Func<TEntity, bool>> predicate,
        Func<DbSet<TEntity>, IQueryable<TEntity>> includes, 
        CancellationToken cancellationToken = default)
        where TEntity : class
        => Get(false, includes, predicate, cancellationToken);

    protected Task<ILogicResult<TEntity>> GetTracked<TEntity>(
        Expression<Func<TEntity, bool>> predicate, 
        CancellationToken cancellationToken = default)
        where TEntity : class
        => Get(true, null, predicate, cancellationToken);

    protected Task<ILogicResult<TEntity>> GetTracked<TEntity>(
        Func<DbSet<TEntity>, IQueryable<TEntity>> includes, 
        Expression<Func<TEntity, bool>> predicate, 
        CancellationToken cancellationToken = default)
        where TEntity : class
        => Get(true, includes, predicate, cancellationToken);

    private Task<ILogicResult<TEntity>> Get<TEntity>(
        bool tracked,
        Func<DbSet<TEntity>, IQueryable<TEntity>>? includes,
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
        where TEntity : class
        => Try(() =>
            {
                var dbset = ApplyIncludes(Db.Set<TEntity>(), includes);
                return (tracked ? dbset : dbset.AsNoTracking())
                    .Where(predicate);
            })
            .Pipe(async entities => !entities.Any()
                ? NotFound<TEntity>("No record matched the predicate.")
                : entities.Count() > 1
                ? Error<TEntity>(ErrorCodes.NotUnique, "More than one record matched the predicate.")
                : Success((await entities.FirstOrDefaultAsync(cancellationToken))!));

    private IQueryable<TEntity> ApplyIncludes<TEntity>(
        DbSet<TEntity> dbset,
        Func<DbSet<TEntity>, IQueryable<TEntity>>? includes)
        where TEntity : class
        => includes is null ? dbset : includes(dbset);

    protected Task<ILogicResult<List<TEntity>>> GetMany<TEntity>(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default)
        where TEntity : class
        => Try(async () => await Db.Set<TEntity>().Where(predicate).ToListAsync(cancellationToken));

    protected Task<ILogicResult<List<TEntity>>> GetAll<TEntity>(CancellationToken cancellationToken = default)
        where TEntity : class
        => Try(async () => await Db.Set<TEntity>().ToListAsync(cancellationToken));

    protected Task<ILogicResult<TEntity>> Insert<TEntity>(TEntity entity, CancellationToken cancellationToken = default)
        where TEntity : class
        => Try(async () =>
        {
            await Db.Set<TEntity>().AddAsync(entity, cancellationToken);
            return entity;
        });

    protected Task<ILogicResult<TEntity>> Update<TEntity>(
        TEntity entity,
        Expression<Func<TEntity, bool>> predicate,
        Action<TEntity> map,
        CancellationToken cancellationToken = default)
        where TEntity : class
        => GetTracked(predicate, cancellationToken)
            .Pipe(trackedEntity => Try(async () =>
            {
                map(trackedEntity);
                await Db.SaveChangesAsync(cancellationToken);
                Db.Entry(trackedEntity).State = EntityState.Detached;
            }))
            .Pipe(() => Get(predicate, cancellationToken));
}
