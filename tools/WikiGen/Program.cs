using System.Reflection;
using System.Text;
using System.Xml.Linq;
using WikiGen;

if (args.Length < 3 || args[0] != "--out")
{
    Console.Error.WriteLine("usage: WikiGen --out <directory> <assembly.dll>...");
    return 2;
}

var output = args[1];
Directory.CreateDirectory(output);
var written = new List<string>();
foreach (var path in args.Skip(2))
{
    var assembly = Assembly.LoadFrom(Path.GetFullPath(path));
    var xmlPath = Path.ChangeExtension(Path.GetFullPath(path), ".xml");
    var docs = File.Exists(xmlPath) ? XmlDocs.Load(xmlPath) : XmlDocs.Empty;
    foreach (var group in assembly.GetExportedTypes().GroupBy(type => type.Namespace ?? string.Empty).OrderBy(group => group.Key, StringComparer.Ordinal))
    {
        var file = $"API-{group.Key}.md";
        File.WriteAllText(Path.Combine(output, file), PageWriter.Namespace(group.Key, group.OrderBy(type => type.Name, StringComparer.Ordinal).ToList(), docs));
        written.Add(group.Key);
    }
}

File.WriteAllText(Path.Combine(output, "API-reference.md"), PageWriter.Index(written));
return 0;
