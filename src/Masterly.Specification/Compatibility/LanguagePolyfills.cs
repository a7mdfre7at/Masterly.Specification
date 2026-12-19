// The C# 15 compiler looks these types up by name when it emits a union or a closed hierarchy.
// .NET 11 ships them; on the older targets the library carries its own internal copies.
#if !NET11_0_OR_GREATER
namespace System.Runtime.CompilerServices;

internal interface IUnion
{
    object? Value { get; }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
internal sealed class UnionAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
internal sealed class IsClosedTypeAttribute : Attribute;
#endif
