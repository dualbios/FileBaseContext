using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FileBaseContext.Tests.Data.Entities
{
    public class Setting : Base
    {
        [ForeignKey("User")]
        public int UserId { get; init; }

        public virtual User User { get; init; } = null!;

        [MaxLength(255)]
        public string Key { get; init; } = null!;

        [MaxLength(255)]
        public string Value { get; init; } = null!;
    }
}
