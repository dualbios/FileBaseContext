using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Runtime.Serialization;

namespace FileBaseContext.Tests.Data.Entities
{
    [DataContract]
    public class User : Base
    {
        [DataMember]
        [MaxLength(255)]
        public string Username { get; set; } = null!;

        [MaxLength(255)]
        public string Name { get; set; } = null!;

        public int? Test { get; init; }

        [NotMapped]
        public string Ignored { get; init; } = null!;

        public UserType Type { get; init; }
        
        public Guid Test2 { get; init; } = Guid.NewGuid();

        [NotMapped]
        public string[] VContents => Contents?.Select(c => c.Text).ToArray() ?? [];

        public virtual List<Content>? Contents { get; init; }

        public virtual List<Setting> Settings { get; init; } = null!;

        public enum UserType
        {
            Admin, User, Manager
        }

        [MaxLength(255)]
        public string Comment { get; set; } = null!;
    }
}
