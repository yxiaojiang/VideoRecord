namespace System.Runtime.CompilerServices
{
    // 职责：标识仅初始化时可写的访问器。依赖：C# 编译器。生命周期：仅作编译标记。
    internal static class IsExternalInit
    {
    }

    // 职责：标记必须初始化的成员及其类型。依赖：Attribute 与 C# 编译器。生命周期：仅作元数据标记。
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute
    {
    }

    // 职责：描述旧编译器需要识别的语言特性。依赖：Attribute 与 C# 编译器。生命周期：仅作元数据标记。
    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        /// <summary>记录必需的编译器特性。</summary>
        /// <param name="featureName">编译器特性的名称。</param>
        public CompilerFeatureRequiredAttribute(string featureName) => FeatureName = featureName;

        public string FeatureName { get; }
        public bool IsOptional { get; init; }
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    // 职责：标记已初始化必填成员的构造方法。依赖：Attribute 与 C# 编译器。生命周期：仅作元数据标记。
    [AttributeUsage(AttributeTargets.Constructor, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute
    {
    }
}
