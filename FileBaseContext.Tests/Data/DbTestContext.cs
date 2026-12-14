using System.Globalization;
using System.IO.Abstractions.TestingHelpers;
using FileBaseContext.Tests.Data.Entities;
using kDg.FileBaseContext.Extensions;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Converters;

namespace FileBaseContext.Tests.Data;

public class DbTestContext : DbContext
{
    public const string DatabaseName = "my_local_db";

    private readonly MockFileSystem _fileSystem;

    public DbTestContext(MockFileSystem fileSystem)
    {
        _fileSystem = fileSystem;
    }

    public DbSet<ContentEntry> ContentEntries { get; set; }
    public DbSet<Content> Contents { get; set; }
    public DbSet<GenericTest<int>> Generics { get; set; }
    public DbSet<Messurement> Measurements { get; set; }
    public DbSet<Setting> Settings { get; set; }
    public DbSet<SimpleEntity> SimpleEntities { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<Place> Places { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseFileBaseContextDatabase(DatabaseName, null, services =>
        {
            services.AddMockFileSystem(_fileSystem);
            services.ConfigureJsonSerializerOptions(jsonOptions =>
            {
                jsonOptions.Converters.Add(new GeoJsonConverterFactory());
            });
        });
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
    }

    public static void InitDb(DbTestContext db)
    {
        SimpleEntity? entity = db.SimpleEntities.Local.FirstOrDefault(x => x.Name.Contains("2"));
        if (entity != null)
            db.SimpleEntities.Remove(entity);
        else
            db.SimpleEntities.Add(new SimpleEntity() { Id = 2, Name = "Name2" });

        db.SaveChanges();

        if (!db.Measurements.Any())
        {
            db.Measurements.Add(new Messurement()
            {
                Id = 1,
                EntryCount = 12,
                CreatedOn = DateTime.Parse("01/01/2001", CultureInfo.InvariantCulture),
                UpdatedOn = DateTime.Parse("02/02/2002", CultureInfo.InvariantCulture),
                TimeRead = TimeSpan.Parse("0:10", CultureInfo.InvariantCulture),
                TimeWrite = TimeSpan.Parse("0:15", CultureInfo.InvariantCulture)
            });
        }

        var user = new User()
        {
            Name = "User11",
            Username = "Username222",
            Id = 2,
            Type = User.UserType.User,
            CreatedOn = DateTime.Now,
            UpdatedOn = DateTime.MinValue,
            Contents =
            [

                new ()
                {
                    Id = 55,
                    Text = "Content Text",
                    Entries =
                    [

                        new ()
                        {
                            Id = 777,
                            Text = "uyiuyuiyiuyui"
                        }
                    ]
                }
            ],
            Ignored = "false",
            Settings =
            [

                new ()
                {
                    Id = 2,
                    CreatedOn = DateTime.Now,
                    UpdatedOn = DateTime.MinValue,
                    Key = "key",
                    Value = "setting value"
                }
            ]
        };

        db.Users.Add(user);
        
        if (!db.Places.Any())
        {
            db.Places.Add(new Place() { Id = 1, Name = "St. Sophia's Cathedral", Location = new Point(30.5137373, 50.4529874) });
            db.Places.Add(new Place() { Id = 2, Name = "Kyiv-Pechersk Lavra", Location = new Point(30.5529251, 50.4338034) });
            db.Places.Add(new Place() { Id = 3, Name = "St. Michael's Golden-Domed Monastery", Location = new Point(30.5177251, 50.4533034) });
        }

        db.SaveChanges();
    }
}