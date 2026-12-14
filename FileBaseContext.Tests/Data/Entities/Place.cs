using NetTopologySuite.Geometries;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FileBaseContext.Tests.Data.Entities;

[Table("Places")]
public class Place
{
    public int Id { get; init; }
    [MaxLength(255)]
    public string Name { get; init; } = null!;
    public Point Location { get; init; } = null!;
}