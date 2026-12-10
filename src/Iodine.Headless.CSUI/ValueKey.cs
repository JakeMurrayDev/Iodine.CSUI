namespace Iodine.Headless.CSUI;

// A value a Selector can hold, null included, compared as T compares: the chosen radio button, the selected tab.
// Written out, not a record struct: a record's generated ToString boxes the value.
readonly struct ValueKey<T>(T value) : IEquatable<ValueKey<T>>
{
    readonly T _value = value;
    public bool Equals(ValueKey<T> other) => EqualityComparer<T>.Default.Equals(_value, other._value);
    public override bool Equals(object? obj) => obj is ValueKey<T> other && Equals(other);
    public override int GetHashCode() => _value is null ? 0 : EqualityComparer<T>.Default.GetHashCode(_value);
}
