using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FileBaseContext.Tests.Data.Entities
{
    public class ContentEntry : Base
    {
        [MaxLength(255)]
        public string Text { get; init; } = null!;

        [ForeignKey("Content")]
        public int ContentId { get; init; }

        public virtual Content Content { get; init; } = null!;
    }
}
