using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Plumbum;

namespace Plumbum.EntityFramework.UnitTests;

[TestFixture]
public class RepositoryBaseTests
{
    private TestDbContext _db = null!;
    private TestRepository _repository = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new TestDbContext(options);
        _repository = new TestRepository(_db);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _db.DisposeAsync();
    }

    [Test]
    public async Task Get_ReturnsMatchingEntityWithoutTracking()
    {
        var entity = new TestEntity { Id = 1, Name = "match" };
        _db.Entities.Add(entity);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var result = await _repository.GetEntity(entity => entity.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("match"));
            Assert.That(_db.Entry(result.Value).State, Is.EqualTo(EntityState.Detached));
        });
    }

    [Test]
    public async Task Get_ReturnsNotFoundWhenNoEntityMatches()
    {
        var result = await _repository.GetEntity(entity => entity.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(((ILogicError)result).ErrorCode, Is.EqualTo(Plumbum.ErrorCodes.NotFound));
        });
    }

    [Test]
    public async Task Get_ReturnsNotUniqueWhenMultipleEntitiesMatch()
    {
        _db.Entities.AddRange(
            new TestEntity { Id = 1, Name = "first" },
            new TestEntity { Id = 2, Name = "second" });
        await _db.SaveChangesAsync();

        var result = await _repository.GetEntity(entity => entity.Name != "missing");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(((ILogicError)result).ErrorCode, Is.EqualTo(ErrorCodes.NotUnique));
        });
    }

    [Test]
    public async Task Get_WithIncludesLoadsRelatedEntities()
    {
        var entity = new TestEntity
        {
            Id = 1,
            Name = "parent",
            Children = [new TestChild { Id = 1, Name = "child" }]
        };
        _db.Entities.Add(entity);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var result = await _repository.GetEntityWithChildren(entity => entity.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value.Children.Select(child => child.Name), Is.EqualTo(new[] { "child" }));
        });
    }

    [Test]
    public async Task GetTracked_TracksMatchingEntity()
    {
        _db.Entities.Add(new TestEntity { Id = 1, Name = "tracked" });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var result = await _repository.GetTrackedEntity(entity => entity.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(_db.Entry(result.Value).State, Is.EqualTo(EntityState.Unchanged));
        });
    }

    [Test]
    public async Task GetTracked_WithIncludesLoadsAndTracksRelatedEntities()
    {
        _db.Entities.Add(new TestEntity
        {
            Id = 1,
            Name = "parent",
            Children = [new TestChild { Id = 1, Name = "child" }]
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var result = await _repository.GetTrackedEntityWithChildren(entity => entity.Id == 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value.Children, Has.Count.EqualTo(1));
            Assert.That(_db.Entry(result.Value).State, Is.EqualTo(EntityState.Unchanged));
            Assert.That(_db.Entry(result.Value.Children.Single()).State, Is.EqualTo(EntityState.Unchanged));
        });
    }

    [Test]
    public async Task GetMany_ReturnsAllMatchingEntities()
    {
        _db.Entities.AddRange(
            new TestEntity { Id = 1, Name = "match" },
            new TestEntity { Id = 2, Name = "skip" },
            new TestEntity { Id = 3, Name = "match" });
        await _db.SaveChangesAsync();

        var result = await _repository.GetEntities(entity => entity.Name == "match");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value.Select(entity => entity.Id), Is.EquivalentTo(new[] { 1, 3 }));
        });
    }

    [Test]
    public async Task Insert_AddsEntityToContext()
    {
        var entity = new TestEntity { Id = 1, Name = "new" };

        var result = await _repository.InsertEntity(entity);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value, Is.SameAs(entity));
            Assert.That(_db.Entry(entity).State, Is.EqualTo(EntityState.Added));
        });
    }

    [Test]
    public async Task Update_MapsEntitySavesChangesAndDetachesTrackedInstance()
    {
        var entity = new TestEntity { Id = 1, Name = "before" };
        _db.Entities.Add(entity);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var updatedEntity = new TestEntity { Id = 1, Name = "after" };

        var result = await _repository.UpdateEntity(
            updatedEntity,
            candidate => candidate.Id == updatedEntity.Id,
            tracked => tracked.Name = updatedEntity.Name);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Value.Name, Is.EqualTo("after"));
            Assert.That(_db.Entry(entity).State, Is.EqualTo(EntityState.Detached));
        });
    }

    private sealed class TestRepository(TestDbContext db) : RepositoryBase<TestDbContext>(db)
    {
        public Task<ILogicResult<TestEntity>> GetEntity(Expression<Func<TestEntity, bool>> predicate)
            => Get(predicate);

        public Task<ILogicResult<TestEntity>> GetEntityWithChildren(Expression<Func<TestEntity, bool>> predicate)
            => Get(predicate, entities => entities.Include(entity => entity.Children));

        public Task<ILogicResult<TestEntity>> GetTrackedEntity(Expression<Func<TestEntity, bool>> predicate)
            => GetTracked(predicate);

        public Task<ILogicResult<TestEntity>> GetTrackedEntityWithChildren(Expression<Func<TestEntity, bool>> predicate)
            => GetTracked(entities => entities.Include(entity => entity.Children), predicate);

        public Task<ILogicResult<List<TestEntity>>> GetEntities(Expression<Func<TestEntity, bool>> predicate)
            => GetMany(predicate);

        public Task<ILogicResult<TestEntity>> InsertEntity(TestEntity entity)
            => Insert(entity);

        public Task<ILogicResult<TestEntity>> UpdateEntity(
            TestEntity entity,
            Expression<Func<TestEntity, bool>> predicate,
            Action<TestEntity> map)
            => Update(entity, predicate, map);
    }

    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
    {
        public DbSet<TestEntity> Entities => Set<TestEntity>();
        public DbSet<TestChild> Children => Set<TestChild>();
    }

    private sealed class TestEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public List<TestChild> Children { get; set; } = [];
    }

    private sealed class TestChild
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int TestEntityId { get; set; }
        public TestEntity? Parent { get; set; }
    }
}
