using System.ComponentModel.DataAnnotations;

namespace FileBaseContext.Tests.Data.Entities
{
    public class Base
    {
        //Id = Guid.NewGuid();

        [Key]
        public int Id { get; init; }

        public DateTime CreatedOn { get; init; } = DateTime.UtcNow;


        public DateTime UpdatedOn { get; init; }
    }
}
