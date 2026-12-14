using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FileBaseContext.Tests.Data.Entities
{
    public class Content : Base
    {
        [MaxLength(255)]
        public string Text { get; init; } = null!;

        [ForeignKey("User")]
        public int UserId { get; init; }

        public virtual User User { get; init; } = null!;

        public virtual List<ContentEntry> Entries { get; init; } = null!;
    }
}
