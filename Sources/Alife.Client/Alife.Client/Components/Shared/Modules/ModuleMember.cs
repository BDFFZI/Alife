using System.Reflection;

namespace Alife.Client.Components.Shared.Modules;

sealed record ModuleMember(string Prefix, string Name, string Suffix)
{
    public static IGrouping<(MemberTypes? Kind, string? Parent), ModuleMember>[] GetPublicMembers(Type type)
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        NullabilityInfoContext nullability = new();
        return type.GetMembers(Flags)
            .Where(member => member.DeclaringType != typeof(object) &&
                (member is not MethodInfo { IsSpecialName: true } || member.Name.StartsWith("op_", StringComparison.Ordinal)))
            .OrderBy(member => member.DeclaringType != type)
            .ThenBy(member => member.MemberType == MemberTypes.Constructor)
            .ThenBy(member => member.MemberType)
            .ThenBy(member => member.Name, StringComparer.Ordinal)
            .GroupBy(member => member.DeclaringType == type
                    ? ((MemberTypes?)member.MemberType, (string?)null)
                    : (null, TypeName(member.DeclaringType!)),
                member => Describe(member, nullability))
            .ToArray();
    }

    static readonly Dictionary<Type, string> Aliases = new() {
        [typeof(void)] = "void", [typeof(string)] = "string", [typeof(object)] = "object", [typeof(bool)] = "bool",
        [typeof(int)] = "int", [typeof(long)] = "long", [typeof(float)] = "float", [typeof(double)] = "double",
        [typeof(byte)] = "byte", [typeof(char)] = "char", [typeof(decimal)] = "decimal", [typeof(short)] = "short",
        [typeof(uint)] = "uint", [typeof(ulong)] = "ulong", [typeof(ushort)] = "ushort", [typeof(sbyte)] = "sbyte",
    };

    static ModuleMember Describe(MemberInfo member, NullabilityInfoContext nullability)
    {
        static string Prefix(NullabilityInfo info, bool isStatic) => (isStatic ? "static " : "") + TypeName(info.Type, info) + " ";

        string Parameters(ParameterInfo[] parameters) => string.Join(", ", parameters.Select(parameter => {
            Type type = parameter.ParameterType;
            string modifier = "";
            if (type.IsByRef)
            {
                modifier = parameter.IsOut ? "out " : parameter.IsIn ? "in " : "ref ";
                type = type.GetElementType()!;
            }
            else if (parameter.IsDefined(typeof(ParamArrayAttribute)) || parameter.IsDefined(typeof(System.Runtime.CompilerServices.ParamCollectionAttribute)))
                modifier = "params ";
            return $"{modifier}{TypeName(type, nullability.Create(parameter))} {parameter.Name}";
        }));

        switch (member)
        {
            case MethodInfo method:
                string name = method.Name + TypeArguments(method.GetGenericArguments());
                return new(Prefix(nullability.Create(method.ReturnParameter), method.IsStatic), name, $"({Parameters(method.GetParameters())})");
            case PropertyInfo property:
                ParameterInfo[] indices = property.GetIndexParameters();
                string getter = property.GetMethod?.IsPublic == true ? "get; " : "";
                string setter = property.SetMethod?.IsPublic == true ? "set; " : "";
                return new(Prefix(nullability.Create(property), property.GetAccessors()[0].IsStatic),
                    indices.Length == 0 ? property.Name : $"this[{Parameters(indices)}]", $" {{ {getter}{setter}}}");
            case FieldInfo field:
                string modifier = field.IsLiteral ? "const " : field.IsInitOnly ? "readonly " : "";
                return new(modifier + Prefix(nullability.Create(field), field.IsStatic && field.IsLiteral == false), field.Name, "");
            case EventInfo signal:
                return new(Prefix(nullability.Create(signal), signal.AddMethod!.IsStatic), signal.Name, "");
            case ConstructorInfo constructor:
                return new("", TypeName(constructor.DeclaringType!), $"({Parameters(constructor.GetParameters())})");
            case Type nested:
                return new("", TypeName(nested), "");
            default:
                throw new NotSupportedException(member.MemberType.ToString());
        }
    }

    static string TypeName(Type type, NullabilityInfo? info = null)
    {
        if (Nullable.GetUnderlyingType(type) is Type underlying)
            return TypeName(underlying) + "?";

        string suffix = info?.ReadState == NullabilityState.Nullable ? "?" : "";
        if (Aliases.TryGetValue(type, out string? alias))
            return alias + suffix;
        if (type.IsArray)
            return $"{TypeName(type.GetElementType()!, info?.ElementType)}[{new string(',', type.GetArrayRank() - 1)}]{suffix}";
        if (type.IsGenericType == false)
            return type.Name + suffix;
        return type.Name.Split('`')[0] + TypeArguments(type.GetGenericArguments(), info) + suffix;
    }

    static string TypeArguments(Type[] arguments, NullabilityInfo? info = null)
    {
        if (arguments.Length == 0)
            return "";
        return $"<{string.Join(", ", arguments.Select((argument, index) => TypeName(argument, info?.GenericTypeArguments[index])))}>";
    }
}
