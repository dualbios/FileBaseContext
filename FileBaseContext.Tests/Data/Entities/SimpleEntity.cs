using System.ComponentModel.DataAnnotations;

namespace FileBaseContext.Tests.Data.Entities;

public class SimpleEntity
{
    public int Id { get; init; }
    [MaxLength(255)]
    public string Name { get; init; } = null!;
}