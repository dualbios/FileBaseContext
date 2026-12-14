namespace FileBaseContext.Tests.Data.Entities
{
    public class Messurement : Base
    {
        public TimeSpan TimeRead { get; init; }

        public TimeSpan TimeWrite { get; init; }

        public int EntryCount { get; init; }
    }
}
