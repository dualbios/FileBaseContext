namespace FileBaseContext.Tests.Data.Entities
{
    public class GenericTest<T> : Base
    {
        public T Value { get; init; } = default!;

    }
}
