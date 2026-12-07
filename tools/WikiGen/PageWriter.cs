using System.Reflection;
using System.Text;

namespace WikiGen;

public static class PageWriter
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static string Index(IReadOnlyList<string> namespaces)
    {
        var page = new StringBuilder();
        page.AppendLine("# API reference");
        page.AppendLine();
        page.AppendLine("This reference is generated from the compiled assemblies and their XML documentation. One page covers each namespace.");
        page.AppendLine();
        foreach (var name in namespaces)
        {
            page.AppendLine($"- [{name}](API-{name})");
        }

        return page.ToString();
    }

    public static string Namespace(string name, IReadOnlyList<Type> types, XmlDocs docs)
    {
        var page = new StringBuilder();
        page.AppendLine($"# Namespace {name}");
        page.AppendLine();
        page.AppendLine("| Type | Kind | Summary |");
        page.AppendLine("| --- | --- | --- |");
        foreach (var type in types)
        {
            page.AppendLine($"| [`{Signatures.TypeName(type)}`](#{Anchor(type)}) | {Kind(type)} | {Cell(docs.Summary(type))} |");
        }

        foreach (var type in types)
        {
            page.AppendLine();
            TypeSection(page, type, docs);
        }

        return page.ToString();
    }

    private static void TypeSection(StringBuilder page, Type type, XmlDocs docs)
    {
        page.AppendLine($"## `{Signatures.TypeName(type)}`");
        page.AppendLine();
        page.AppendLine("```csharp");
        page.AppendLine(Signatures.TypeDeclaration(type));
        page.AppendLine("```");
        page.AppendLine();
        var summary = docs.Summary(type);
        if (summary.Length > 0)
        {
            page.AppendLine(summary);
            page.AppendLine();
        }

        var remarks = docs.Remarks(type);
        if (remarks.Length > 0)
        {
            page.AppendLine(remarks);
            page.AppendLine();
        }

        if (type.IsEnum)
        {
            Members(page, "Values", type.GetFields(Declared).Where(field => field.IsLiteral).OrderBy(field => Convert.ToInt64(field.GetRawConstantValue())).Cast<MemberInfo>().ToList(), docs);
            return;
        }

        Members(page, "Constructors", type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderBy(Signatures.Member, StringComparer.Ordinal).Cast<MemberInfo>().ToList(), docs);
        Members(page, "Properties", type.GetProperties(Declared).OrderBy(property => property.Name, StringComparer.Ordinal).Cast<MemberInfo>().ToList(), docs);
        Members(page, "Methods", type.GetMethods(Declared).Where(method => !method.IsSpecialName && !IsGenerated(method)).OrderBy(Signatures.Member, StringComparer.Ordinal).Cast<MemberInfo>().ToList(), docs);
        Members(page, "Operators", type.GetMethods(Declared).Where(method => method.IsSpecialName && !IsGenerated(method) && method.Name.StartsWith("op_", StringComparison.Ordinal)).OrderBy(Signatures.Member, StringComparer.Ordinal).Cast<MemberInfo>().ToList(), docs);
        Members(page, "Fields", type.GetFields(Declared).OrderBy(field => field.Name, StringComparer.Ordinal).Cast<MemberInfo>().ToList(), docs);
    }

    private static void Members(StringBuilder page, string title, IReadOnlyList<MemberInfo> members, XmlDocs docs)
    {
        if (members.Count == 0)
        {
            return;
        }

        page.AppendLine($"### {title}");
        page.AppendLine();
        foreach (var member in members)
        {
            var summary = docs.Summary(member);
            page.AppendLine($"- `{Signatures.Member(member)}`" + (summary.Length > 0 ? " - " + summary : string.Empty));
        }

        page.AppendLine();
    }

    private static bool IsGenerated(MethodInfo method) =>
        method.Name.Contains('<') || method.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false);

    private static string Kind(Type type) =>
        type.IsEnum ? "enum" : type.IsInterface ? "interface" : type.IsValueType ? "struct" : type.IsAbstract && type.IsSealed ? "static class" : type.IsAbstract ? "abstract class" : type.IsSealed ? "sealed class" : "class";

    private static string Cell(string text) => text.Replace("|", "\\|");

    private static string Anchor(Type type) => Signatures.TypeName(type).ToLowerInvariant().Replace("<", string.Empty).Replace(">", string.Empty);
}
