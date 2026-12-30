#if !NET
namespace System.Diagnostics.CodeAnalysis;

// netstandard2.0 does not ship these; the trim analyzer matches them by name.
[Flags]
internal enum DynamicallyAccessedMemberTypes
{
    None = 0,
    PublicParameterlessConstructor = 0x0001,
    PublicConstructors = 0x0002 | PublicParameterlessConstructor,
}

[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Field |
    AttributeTargets.Property | AttributeTargets.Method | AttributeTargets.Parameter |
    AttributeTargets.ReturnValue | AttributeTargets.GenericParameter,
    Inherited = false)]
internal sealed class DynamicallyAccessedMembersAttribute : Attribute
{
    public DynamicallyAccessedMembersAttribute(DynamicallyAccessedMemberTypes memberTypes)
    {
        MemberTypes = memberTypes;
    }

    public DynamicallyAccessedMemberTypes MemberTypes { get; }
}
#endif
