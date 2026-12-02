using System.Reflection;

namespace EpicFreeGamesBot.Domain.SeedWork;

/// <summary>
/// «Умное перечисление»: набор именованных значений, объявленных как
/// <c>public static readonly</c> поля наследника. В БД хранится <see cref="Id"/>.
/// </summary>
public abstract class Enumeration : IEquatable<Enumeration>, IComparable<Enumeration>
{
    protected Enumeration(int id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name;
    }

    public int Id { get; }

    public string Name { get; }

    public static IEnumerable<T> GetAll<T>() where T : Enumeration =>
        typeof(T)
            .GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(field => field.FieldType == typeof(T))
            .Select(field => (T)field.GetValue(null)!);

    public static T FromId<T>(int id) where T : Enumeration =>
        GetAll<T>().FirstOrDefault(item => item.Id == id)
        ?? throw new InvalidOperationException($"'{id}' is not a valid id for {typeof(T).Name}.");

    public static T FromName<T>(string name) where T : Enumeration =>
        GetAll<T>().FirstOrDefault(item => item.Name == name)
        ?? throw new InvalidOperationException($"'{name}' is not a valid name for {typeof(T).Name}.");

    public bool Equals(Enumeration? other) =>
        other is not null && other.GetType() == GetType() && other.Id == Id;

    public override bool Equals(object? obj) => Equals(obj as Enumeration);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public int CompareTo(Enumeration? other) => other is null ? 1 : Id.CompareTo(other.Id);

    public override string ToString() => Name;

    public static bool operator ==(Enumeration? left, Enumeration? right) => Equals(left, right);

    public static bool operator !=(Enumeration? left, Enumeration? right) => !Equals(left, right);
}
