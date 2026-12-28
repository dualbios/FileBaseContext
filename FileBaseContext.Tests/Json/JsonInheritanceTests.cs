using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace FileBaseContext.Tests.Json
{
    [TestClass]
    public class JsonInheritanceTests : DbContextTestClassBase<JsonInheritanceTests.TestDbContext>
    {
        [TestMethod]
        public void CanReadDerivedPropertiesThroughBaseSetAfterReopening()
        {
            using (var db = CreateDbContext())
            {
                db.Persons.Add(new Player { Username = "Solo", Level = 7, Voicelines = ["one", "two"] });
                db.SaveChanges();
            }

            using var reader = CreateDbContext();
            var person = reader.Persons.First();
            Assert.IsInstanceOfType<Player>(person);
            var player = (Player)person;
            Assert.AreEqual(7u, player.Level);
            CollectionAssert.AreEqual(new[] { "one", "two" }, player.Voicelines);
            Assert.AreEqual(player.Id, reader.Persons.AsNoTracking().Single().Id);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void SavingBothTypesPreservesEachRowOnce(bool playerFirst)
        {
            using (var db = CreateDbContext())
            {
                var person = new Person { Id = 1, Username = "Base" };
                var player = new Player { Id = 2, Username = "Player", Level = 3 };
                db.Persons.AddRange(playerFirst ? [player, person] : [person, player]);
                db.SaveChanges();
            }

            Assert.HasCount(1, FileSystem.AllFiles.ToList());
            using (var db = CreateDbContext())
            {
                var rows = db.Persons.OrderBy(p => p.Id).ToList();
                Assert.HasCount(2, rows);
                Assert.AreEqual(typeof(Person), rows[0].GetType());
                Assert.AreEqual(2, db.Set<Player>().Single().Id);
                db.Remove(rows[0]);
                db.SaveChanges();
            }

            using var reader = CreateDbContext();
            Assert.AreEqual(3u, ((Player)reader.Persons.Single()).Level);
        }

        [TestMethod]
        public void AddingBaseRowPreservesExistingDerivedFields()
        {
            AddDatabaseJsonFile("Person.json", """
                [{"Id":2,"Username":"Saved","person_type":"player","Level":4,"Voicelines":"[\"legacy\"]"}]
                """);

            using (var db = CreateDbContext())
            {
                db.Persons.Add(new Person { Id = 1, Username = "New" });
                db.SaveChanges();
            }

            using var reader = CreateDbContext();
            Assert.AreEqual("New", reader.Persons.Single(p => p.Id == 1).Username);
            var player = reader.Set<Player>().Single();
            Assert.AreEqual(4u, player.Level);
            CollectionAssert.AreEqual(new[] { "legacy" }, player.Voicelines);
        }

        [TestMethod]
        public void CannotOverwriteAnotherTypeWithTheSameKey()
        {
            const string saved = """[{"Id":2,"Username":"Saved","person_type":"player","Level":4,"Voicelines":"[]"}]""";
            AddDatabaseJsonFile("Person.json", saved);

            using var db = CreateDbContext();
            db.Persons.Add(new Player { Id = 3, Username = "Other" });
            db.Persons.Add(new Person { Id = 2, Username = "Duplicate" });
            Assert.Throws<ArgumentException>(() => db.SaveChanges());
            Assert.AreEqual(saved, ReadDatabaseFileText("Person.json"));

            db.ChangeTracker.Clear();
            Assert.IsInstanceOfType<Player>(db.Persons.AsNoTracking().Single());
        }

        [TestMethod]
        [DataRow(2)]
        [DataRow(3)]
        public void ReusedContextPreservesRowsAppendedByAnotherWriter(int id)
        {
            using var first = CreateDbContext();
            first.Persons.Add(new Person { Id = 1, Username = "Base" });
            first.SaveChanges();
            Assert.IsEmpty(first.Set<Player>().ToList());

            using (var second = CreateDbContext())
            {
                second.Persons.Add(new Player { Id = 2, Username = "Second", Level = 7 });
                second.SaveChanges();
            }

            first.Persons.Add(new Player { Id = id, Username = "First" });
            bool conflict = id == 2;
            if (conflict)
                Assert.Throws<ArgumentException>(() => first.SaveChanges());
            else
                first.SaveChanges();

            first.ChangeTracker.Clear();
            using var reader = CreateDbContext();
            foreach (var db in new[] { first, reader })
            {
                var rows = db.Persons.AsNoTracking().OrderBy(p => p.Id).ToList();
                Assert.HasCount(conflict ? 2 : 3, rows);
                Assert.AreEqual("Base", rows[0].Username);
                Assert.AreEqual("Second", rows[1].Username);
                Assert.AreEqual(7u, ((Player)rows[1]).Level);
                if (!conflict)
                    Assert.AreEqual("First", rows[2].Username);
            }
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void StaleWriterCannotUndoAnUpdateOrDeletion(bool delete)
        {
            using var first = CreateDbContext();
            var player = new Player { Id = 1, Level = 1 };
            first.Persons.Add(player);
            first.SaveChanges();

            using (var second = CreateDbContext())
            {
                var other = second.Set<Player>().Single();
                if (delete)
                    second.Remove(other);
                else
                    other.Level = 2;
                second.SaveChanges();
            }

            var saved = ReadDatabaseFileText("Person.json");
            player.Level = 3;
            Assert.Throws<DbUpdateConcurrencyException>(() => first.SaveChanges());
            Assert.AreEqual(saved, ReadDatabaseFileText("Person.json"));
            first.ChangeTracker.Clear();
            if (delete)
                Assert.IsEmpty(first.Persons.AsNoTracking().ToList());
            else
                Assert.AreEqual(2u, first.Set<Player>().AsNoTracking().Single().Level);
        }

        [TestMethod]
        public void IncompleteMappingReservesUnmappedKeys()
        {
            const string saved = """[{"Id":1,"person_type":"future","Extra":{"keep":42}}]""";
            AddDatabaseJsonFile("Person.json", saved);
            using var db = CreateDbContext();
            db.IncompleteMapping = true;

            db.Persons.Add(new Player { Id = 1 });
            Assert.Throws<ArgumentException>(() => db.SaveChanges());
            db.ChangeTracker.Clear();
            Assert.IsEmpty(db.Persons.AsNoTracking().ToList());
            Assert.AreEqual(saved, ReadDatabaseFileText("Person.json"));

            var generated = new Player { Username = "Generated" };
            db.Persons.Add(generated);
            db.SaveChanges();
            Assert.AreNotEqual(1, generated.Id);
            using var json = JsonDocument.Parse(ReadDatabaseFileText("Person.json"));
            Assert.AreEqual(42, json.RootElement[0].GetProperty("Extra").GetProperty("keep").GetInt32());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void AppendingBaseRowsPreservesTheDerivedSnapshot(bool delete)
        {
            using var first = CreateDbContext();
            var player = new Player { Id = 1, Level = 1 };
            first.Add(player);
            first.SaveChanges();

            using (var second = CreateDbContext())
            {
                second.Set<Player>().Single().Level = 7;
                second.Add(new Person { Id = 2 });
                second.SaveChanges();
            }

            first.Add(new Person { Id = 3 });
            first.SaveChanges();
            var saved = ReadDatabaseFileText("Person.json");
            if (delete)
                first.Remove(player);
            else
                player.Level = 9;

            Assert.Throws<DbUpdateConcurrencyException>(() => first.SaveChanges());
            Assert.AreEqual(saved, ReadDatabaseFileText("Person.json"));
            using var reader = CreateDbContext();
            Assert.AreEqual(7u, reader.Set<Player>().Single().Level);
            Assert.AreEqual(3, reader.Persons.Count());
        }

        [TestMethod]
        public void GeneratedKeysIncludeRowsAppendedByAnotherWriter()
        {
            using var first = CreateDbContext();
            var player = new Player { Level = 1 };
            first.Add(player);
            first.SaveChanges();

            using (var second = CreateDbContext())
            {
                second.Add(new Player { Level = 7 });
                second.SaveChanges();
            }

            player.Level = 2;
            first.SaveChanges();
            first.ChangeTracker.Clear();
            CollectionAssert.AreEqual(new[] { 1, 2 }, first.Persons.AsNoTracking().Select(p => p.Id).OrderBy(id => id).ToList());

            var next = new Player { Level = 9 };
            first.Add(next);
            first.SaveChanges();
            Assert.AreEqual(3, next.Id);
            using var reader = CreateDbContext();
            CollectionAssert.AreEqual(new uint[] { 2, 7, 9 }, reader.Set<Player>().OrderBy(p => p.Id).Select(p => p.Level).ToList());
        }

        protected override TestDbContext CreateDbContext(DbContextOptions<TestDbContext> options)
            => new(options);

        public sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
        {
            public DbSet<Person> Persons => Set<Person>();
            public bool IncompleteMapping { get; set; }

            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                modelBuilder.Entity<Person>().HasDiscriminator<string>("person_type")
                    .HasValue<Person>("person_base")
                    .HasValue<Player>("player")
                    .IsComplete(!IncompleteMapping);

                modelBuilder.Entity<Player>().Property(p => p.Voicelines)
                    .HasConversion(
                        lines => JsonSerializer.Serialize(lines, (JsonSerializerOptions?)null),
                        text => JsonSerializer.Deserialize<List<string>>(text, (JsonSerializerOptions?)null) ?? new List<string>());
            }
        }

        public class Person
        {
            public int Id { get; set; }
            public string Username { get; set; } = "";
        }

        public class Player : Person
        {
            public uint Level { get; set; }
            public List<string> Voicelines { get; set; } = [];
        }
    }
}
