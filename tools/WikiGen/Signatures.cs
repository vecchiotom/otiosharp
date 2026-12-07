using System.Reflection;

namespace WikiGen;

public static class Signatures
{
    private static readonly Dictionary<Type, string> Keywords = new()
    {
        [typeof(void)] = "void", [typeof(bool)] = "bool", [typeof(byte)] = "byte", [typeof(sbyte)] = "sbyte",
        [typeof(short)] = "short", [typeof(ushort)] = "ushort", [typeof(int)] = "int", [typeof(uint)] = "uint",
        [typeof(long)] = "long", [typeof(ulong)] = "ulong", [typeof(float)] = "float", [typeof(double)] = "double",
        [typeof(decimal)] = "decimal", [typeof(string)] = "string", [typeof(object)] = "object", [typeof(char)] = "char",
    };

    public static string TypeName(Type type)
    {
        if (type.IsByRef)
        {
            return TypeName(type.GetElementType()!);
        }

        if (type.IsArray)
        {
            return TypeName(type.GetElementType()!) + "[]";
        }

        if (Keywords.TryGetValue(type, out var keyword))
        {
            return keyword;
        }

        if (type.IsGenericParameter)
        {
            return type.Name;
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return TypeName(underlying) + "?";
        }

        var name = type.Name;
        if (type.IsGenericType)
        {
            name = name[..name.IndexOf('`')] + "<" + string.Join(", ", type.GetGenericArguments().Select(TypeName)) + ">";
        }

        return name;
    }

    public static string TypeDeclaration(Type type)
    {
        var kind = type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" : "class";
        var modifiers = type.IsAbstract && type.IsSealed ? "static " : type.IsAbstract && !type.IsInterface ? "abstract " : type.IsSealed && !type.IsValueType && !type.IsEnum ? "sealed " : string.Empty;
        var bases = new List<string>();
        if (type.BaseType is { } baseType && baseType != typeof(object) && baseType != typeof(ValueType) && baseType != typeof(Enum))
        {
            bases.Add(TypeName(baseType));
        }

        bases.AddRange(type.GetInterfaces().Where(face => type.BaseType is null || !type.BaseType.GetInterfaces().Contains(face)).Select(TypeName).OrderBy(name => name, StringComparer.Ordinal));
        return $"public {modifiers}{kind} {TypeName(type)}" + (bases.Count > 0 ? " : " + string.Join(", ", bases) : string.Empty);
    }

    public static string Member(MemberInfo member) => member switch
    {
        ConstructorInfo constructor => TypeName(constructor.DeclaringType!).Split('<')[0] + "(" + Parameters(constructor.GetParameters()) + ")",
        MethodInfo method => (method.IsStatic ? "static " : string.Empty) + TypeName(method.ReturnType) + " " + method.Name + (method.IsGenericMethodDefinition ? "<" + string.Join(", ", method.GetGenericArguments().Select(argument => argument.Name)) + ">" : string.Empty) + "(" + Parameters(method.GetParameters()) + ")",
        PropertyInfo property => (property.GetMethod?.IsStatic == true ? "static " : string.Empty) + TypeName(property.PropertyType) + " " + (property.GetIndexParameters().Length > 0 ? "this[" + Parameters(property.GetIndexParameters()) + "]" : property.Name) + " { " + (property.CanRead && property.GetMethod!.IsPublic ? "get; " : string.Empty) + (property.CanWrite && property.SetMethod!.IsPublic ? (property.SetMethod.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.Name == "IsExternalInit") ? "init; " : "set; ") : string.Empty) + "}",
        FieldInfo field when field.DeclaringType!.IsEnum => field.Name + " = " + field.GetRawConstantValue(),
        FieldInfo field => (field.IsLiteral ? "const " : field.IsStatic ? "static " : string.Empty) + TypeName(field.FieldType) + " " + field.Name + (field.IsLiteral ? " = " + field.GetRawConstantValue() : string.Empty),
        _ => member.Name,
    };

    private static string Parameters(ParameterInfo[] parameters) =>
        string.Join(", ", parameters.Select(parameter =>
            (parameter.ParameterType.IsByRef ? (parameter.IsOut ? "out " : "ref ") : string.Empty) + TypeName(parameter.ParameterType) + " " + parameter.Name + (parameter.HasDefaultValue ? " = " + Default(parameter) : string.Empty)));

    private static string Default(ParameterInfo parameter) => parameter.DefaultValue switch
    {
        null => "null",
        string text => "\"" + text + "\"",
        bool flag => flag ? "true" : "false",
        var other => Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture) ?? "default",
    };
}
