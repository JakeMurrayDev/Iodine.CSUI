namespace Harbor.Allocations;

/// <summary>The method must not allocate on the managed heap. The analyzer checks what it can see; a budget test checks the rest.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Constructor)]
public sealed class AllocationFreeAttribute : Attribute;

/// <summary>The method may allocate, rarely and for a stated reason, so an allocation-free method may call it.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Constructor)]
public sealed class MayAllocateAttribute(string when) : Attribute
{
    public string When { get; } = when;
}

/// <summary>A scenario to run after warm-up, and the most managed bytes one run may allocate.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllocationBudgetAttribute(long bytes) : Attribute
{
    public long Bytes { get; } = bytes;
}
