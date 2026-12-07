using System.Reflection;
using System.Text;
using System.Xml.Linq;

namespace WikiGen;

public sealed class XmlDocs
{
    private readonly Dictionary<string, XElement> members;

    private XmlDocs(Dictionary<string, XElement> members)
    {
        this.members = members;
    }

    public static XmlDocs Empty { get; } = new(new Dictionary<string, XElement>());

    public static XmlDocs Load(string path)
    {
        var document = XDocument.Load(path);
        var members = document.Descendants("member")
            .Where(member => member.Attribute("name") is not null)
            .ToDictionary(member => member.Attribute("name")!.Value, member => member, StringComparer.Ordinal);
        return new XmlDocs(members);
    }

    public string Summary(MemberInfo member) => Section(member, "summary");

    public string Remarks(MemberInfo member) => Section(member, "remarks");

    private string Section(MemberInfo member, string name)
    {
        var id = MemberId(member);
        if (id is null || !members.TryGetValue(id, out var element))
        {
            return string.Empty;
        }

        var section = element.Element(name);
        return section is null ? string.Empty : Render(section).Trim();
    }

    private static string Render(XElement element)
    {
        var text = new StringBuilder();
        foreach (var node in element.Nodes())
        {
            switch (node)
            {
                case XText plain:
                    text.Append(plain.Value);
                    break;
                case XElement child when child.Name == "see" && child.Attribute("cref") is { } cref:
                    text.Append('`').Append(ShortName(cref.Value)).Append('`');
                    break;
                case XElement child when child.Name == "paramref" || child.Name == "typeparamref":
                    text.Append('`').Append(child.Attribute("name")?.Value).Append('`');
                    break;
                case XElement child:
                    text.Append(child.Name == "c" ? $"`{child.Value}`" : Render(child));
                    break;
            }
        }

        return string.Join(" ", text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string ShortName(string cref)
    {
        var name = cref[(cref.IndexOf(':') + 1)..];
        var paren = name.IndexOf('(');
        if (paren >= 0)
        {
            name = name[..paren];
        }

        return name[(name.LastIndexOf('.') + 1)..];
    }

    public static string? MemberId(MemberInfo member) => member switch
    {
        Type type => "T:" + TypeId(type),
        FieldInfo field => "F:" + TypeId(field.DeclaringType!) + "." + field.Name,
        PropertyInfo property => "P:" + TypeId(property.DeclaringType!) + "." + property.Name.Replace('.', '#') + ParameterList(property.GetIndexParameters(), "[", "]"),
        EventInfo @event => "E:" + TypeId(@event.DeclaringType!) + "." + @event.Name,
        ConstructorInfo constructor => "M:" + TypeId(constructor.DeclaringType!) + ".#ctor" + ParameterList(constructor.GetParameters(), "(", ")"),
        MethodInfo method => "M:" + TypeId(method.DeclaringType!) + "." + method.Name + (method.IsGenericMethodDefinition ? "``" + method.GetGenericArguments().Length : string.Empty) + ParameterList(method.GetParameters(), "(", ")") + ReturnSuffix(method),
        _ => null,
    };

    private static string ReturnSuffix(MethodInfo method) =>
        method.Name is "op_Implicit" or "op_Explicit" ? "~" + ArgumentId(method.ReturnType, method) : string.Empty;

    private static string ParameterList(ParameterInfo[] parameters, string open, string close) =>
        parameters.Length == 0 ? string.Empty : open + string.Join(",", parameters.Select(parameter => ArgumentId(parameter.ParameterType, parameter.Member))) + close;

    private static string TypeId(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    private static string ArgumentId(Type type, MemberInfo owner)
    {
        if (type.IsByRef)
        {
            return ArgumentId(type.GetElementType()!, owner) + "@";
        }

        if (type.IsPointer)
        {
            return ArgumentId(type.GetElementType()!, owner) + "*";
        }

        if (type.IsArray)
        {
            return ArgumentId(type.GetElementType()!, owner) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        }

        if (type.IsGenericParameter)
        {
            return type.DeclaringMethod is not null ? "``" + type.GenericParameterPosition : "`" + type.GenericParameterPosition;
        }

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var name = TypeId(definition);
            name = name[..name.IndexOf('`')];
            return name + "{" + string.Join(",", type.GetGenericArguments().Select(argument => ArgumentId(argument, owner))) + "}";
        }

        return TypeId(type);
    }
}
