// Writes docs/reference/api-core.md and docs/reference/api-entity-framework.md from the built assemblies and
// their XML documentation, so the reference always lists the real public API. Run it from the repository root
// after a Release build:
//
//   dotnet build -c Release
//   dotnet run website/scripts/GenerateApiReference.cs
//
// Folders under src/ become the sections. A public member without XML documentation stops the run.
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string framework = "net10.0";
string root = Directory.GetCurrentDirectory();
// The test project's output also holds the Entity Framework assemblies that the reflection below needs.
string bin = args.Length > 0 ? args[0] : Path.Combine(root, "test/Masterly.Specification.EntityFrameworkCore.UnitTests/bin/Release", framework);
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    string file = Path.Combine(bin, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
};

NullabilityInfoContext nullability = new();
List<string> undocumented = [];

Write("Masterly.Specification", "api-core.md", "API Reference: Core", "Core package",
    "Every public type and member of the Masterly.Specification package, by feature.",
    "Everything is in the namespace `Masterly.Specification`. The Entity Framework Core package has [its own page](./api-entity-framework.md).");
Write("Masterly.Specification.EntityFrameworkCore", "api-entity-framework.md", "API Reference: Entity Framework Core", "Entity Framework Core",
    "Every public type and member of the Masterly.Specification.EntityFrameworkCore package.",
    "Everything is in the namespace `Masterly.Specification.EntityFrameworkCore`. The core package has [its own page](./api-core.md).");

if (undocumented.Count > 0)
{
    Console.Error.WriteLine("Without XML documentation:\n  " + string.Join("\n  ", undocumented));
    return 1;
}

return 0;

void Write(string project, string output, string title, string label, string description, string intro)
{
    Assembly assembly = Assembly.LoadFrom(Path.Combine(bin, project + ".dll"));
    string source = Path.Combine(root, "src", project);
    Dictionary<string, XElement> docs = XDocument.Load(Path.Combine(source, "bin/Release", framework, project + ".xml"))
        .Descendants("member").ToDictionary(m => m.Attribute("name")!.Value);

    // A type's section is the folder of the file named after it.
    Dictionary<string, string> folders = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(source, f).Replace('\\', '/'))
        .Where(f => !f.StartsWith("bin/") && !f.StartsWith("obj/"))
        .GroupBy(f => Path.GetFileNameWithoutExtension(f))
        .ToDictionary(g => g.Key, g => g.First().Contains('/') ? g.First().Split('/')[0] : "");

    StringBuilder text = new();
    text.Append($"---\ntitle: \"{title}\"\nsidebar_label: \"{label}\"\ndescription: \"{description}\"\n---\n\n");
    text.Append($"{intro}\n\nThis page is generated from the assemblies and their XML documentation by `website/scripts/GenerateApiReference.cs`; do not edit it by hand. Members inherited from a base type are listed on the base type.\n");

    IEnumerable<IGrouping<string, Type>> sections = assembly.GetExportedTypes()
        .Where(t => !t.IsNested && !t.Name.Contains('<') && t.Namespace!.StartsWith("Masterly"))
        .GroupBy(t => Section(folders.GetValueOrDefault(Plain(t.Name), "")))
        .OrderBy(g => g.Key, StringComparer.Ordinal);

    foreach (IGrouping<string, Type> section in sections)
    {
        if (section.Key.Length > 0)
            text.Append($"\n## {section.Key}\n");
        string mark = section.Key.Length > 0 ? "###" : "##";
        foreach (Type type in section.OrderBy(t => t.Name, StringComparer.Ordinal))
            AppendType(type, mark);
    }

    File.WriteAllText(Path.Combine(root, "docs/reference", output), text.ToString());
    Console.WriteLine($"{output}: {text.Length} characters");

    void AppendType(Type type, string mark)
    {
        string summary = Summary(docs, "T:" + type.FullName, type.Name);
        text.Append($"\n{mark} {Plain(type.Name)}{(type.IsGenericType ? " of " + string.Join(", ", type.GetGenericArguments().Select(a => a.Name)) : "")}\n\n");
        text.Append($"`{Declaration(type)}`\n\n{summary}\n");

        if (type.IsEnum)
        {
            Table("Value", type.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(f => (f.Name, Summary(docs, $"F:{type.FullName}.{f.Name}", $"{type.Name}.{f.Name}"))));
            return;
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        bool record = type.GetMethod("<Clone>$", flags) is not null || type.GetMethod("PrintMembers", flags) is not null;
        List<(string, string)> rows = [];

        if (!type.IsAbstract || !type.IsSealed)
            rows.AddRange(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .Where(c => c.GetParameters().Length > 0 && !(record && c.GetParameters() is [{ } p] && p.ParameterType == type))
                .Select(c => ($"new {Plain(type.Name)}{Generics(type)}({Parameters(c)})", Text(docs, Id(c)) ?? "Creates the object.")));

        rows.AddRange(type.GetProperties(flags).Where(p => Visible(p.GetMethod) && !IsGenerated(p))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => (Protected(p.GetMethod!) + (p.GetIndexParameters().Length > 0
                    ? $"this[{string.Join(", ", p.GetIndexParameters().Select(Parameter))}]" : p.Name) + $" : {Name(p.PropertyType, Null(p))}",
                Summary(docs, Id(p), $"{type.Name}.{p.Name}"))));

        rows.AddRange(type.GetEvents(flags).Where(e => Visible(e.AddMethod))
            .Select(e => ($"event {e.Name} : {Name(e.EventHandlerType!)}", Summary(docs, $"E:{Full(type)}.{e.Name}", $"{type.Name}.{e.Name}"))));

        rows.AddRange(type.GetFields(flags).Where(f => f.IsPublic && !f.IsSpecialName)
            .Select(f => ($"{f.Name} : {Name(f.FieldType)}", Summary(docs, $"F:{Full(type)}.{f.Name}", $"{type.Name}.{f.Name}"))));

        rows.AddRange(type.GetMethods(flags)
            .Where(m => Visible(m) && !IsGenerated(m) && m.GetBaseDefinition().DeclaringType == type)
            .Where(m => !m.IsSpecialName || m.Name.StartsWith("op_"))
            .Where(m => !record || m.Name is not ("ToString" or "Equals" or "GetHashCode" or "Deconstruct" or "PrintMembers" or "op_Equality" or "op_Inequality"))
            .OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.GetParameters().Length)
            .Select(m => (Signature(m), Summary(docs, Id(m), $"{type.Name}.{m.Name}"))));

        Table("Member", rows);
    }

    void Table(string header, IEnumerable<(string Code, string Text)> rows)
    {
        List<(string Code, string Text)> list = [.. rows];
        if (list.Count == 0)
            return;
        text.Append($"\n| {header} | Description |\n|---|---|\n");
        foreach ((string code, string description) in list)
            text.Append($"| `{code.Replace("|", "\\|")}` | {description.Replace("|", "\\|")} |\n");
    }
}

string Signature(MethodInfo m)
{
    string self = m.IsDefined(typeof(ExtensionAttribute), false) ? "this " : "";
    string prefix = Protected(m) + (m.IsStatic && self.Length == 0 && !m.Name.StartsWith("op_") && !(m.DeclaringType!.IsAbstract && m.DeclaringType.IsSealed) ? "static " : "");
    string name = m.Name switch
    {
        "op_BitwiseAnd" => "operator &", "op_BitwiseOr" => "operator |", "op_ExclusiveOr" => "operator ^", "op_LogicalNot" => "operator !",
        "op_Equality" => "operator ==", "op_Inequality" => "operator !=", "op_Implicit" => "implicit operator", "op_True" => "operator true", "op_False" => "operator false",
        _ => m.Name,
    };
    string generic = m.IsGenericMethod ? $"<{string.Join(", ", m.GetGenericArguments().Select(a => a.Name))}>" : "";
    return $"{prefix}{name}{generic}({self}{Parameters(m)}) : {Name(m.ReturnType, m.ReturnType == typeof(void) ? null : nullability.Create(m.ReturnParameter))}";
}

string Parameters(MethodBase m) => string.Join(", ", m.GetParameters().Select(Parameter));

string Parameter(ParameterInfo p)
{
    string modifier = p.IsOut ? "out " : p.ParameterType.IsByRef ? "ref " : p.IsDefined(typeof(ParamArrayAttribute), false) || p.IsDefined(typeof(ParamCollectionAttribute), false) ? "params " : "";
    Type type = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
    string value = !p.HasDefaultValue ? "" : " = " + p.RawDefaultValue switch
    {
        null => "default", string s => $"\"{s}\"", bool b => b ? "true" : "false", char c => $"'{c}'",
        { } v when type.IsEnum => $"{type.Name}.{Enum.ToObject(type, v)}", { } v => v.ToString(),
    };
    return $"{modifier}{Name(type, nullability.Create(p))} {p.Name}{value}";
}

NullabilityInfo Null(PropertyInfo p) => nullability.Create(p);

string Name(Type t, NullabilityInfo? info = null)
{
    if (t.IsByRef)
        t = t.GetElementType()!;
    if (Nullable.GetUnderlyingType(t) is { } inner)
        return Name(inner) + "?";
    string mark = !t.IsValueType && !t.IsGenericParameter && info?.ReadState == NullabilityState.Nullable ? "?" : "";
    if (t.IsArray)
        return Name(t.GetElementType()!, info?.ElementType) + "[]" + mark;
    string simple = t.FullName switch
    {
        "System.String" => "string", "System.Boolean" => "bool", "System.Int32" => "int", "System.Int64" => "long", "System.Double" => "double",
        "System.Decimal" => "decimal", "System.Object" => "object", "System.Void" => "void", "System.Char" => "char", _ => Plain(t.Name),
    };
    if (!t.IsGenericType)
        return simple + mark;
    Type[] arguments = t.GetGenericArguments();
    return $"{simple}<{string.Join(", ", arguments.Select((a, i) => Name(a, info?.GenericTypeArguments.ElementAtOrDefault(i))))}>{mark}";
}

string Declaration(Type t)
{
    string kind = t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsValueType ? "struct"
        : typeof(Delegate).IsAssignableFrom(t) ? "delegate" : t.IsAbstract && t.IsSealed ? "static class" : t.IsAbstract ? "abstract class" : t.IsSealed ? "sealed class" : "class";
    List<string> bases = [];
    if (t.BaseType is { } b && b != typeof(object) && b != typeof(ValueType) && b != typeof(Enum) && b != typeof(MulticastDelegate))
        bases.Add(Name(b));
    if (!t.IsEnum)
    {
        Type[] all = t.GetInterfaces();
        bases.AddRange(all.Where(i => i.IsVisible && !(t.BaseType?.GetInterfaces().Contains(i) ?? false) && !all.Any(o => o != i && o.GetInterfaces().Contains(i))).Select(i => Name(i)));
    }
    return $"{kind} {Plain(t.Name)}{Generics(t)}{(bases.Count > 0 ? " : " + string.Join(", ", bases) : "")}";
}

string Generics(Type t) => t.IsGenericType ? $"<{string.Join(", ", t.GetGenericArguments().Select(a => a.Name))}>" : "";
string Plain(string name) => name.Split('`')[0];
string Full(Type t) => t.FullName!.Replace('+', '.');
bool Visible(MethodInfo? m) => m is { IsPublic: true } or { IsFamily: true } or { IsFamilyOrAssembly: true };
string Protected(MethodInfo m) => m.IsPublic ? "" : "protected ";
bool IsGenerated(MemberInfo m) => m.Name.Contains('<') || m.Name is "EqualityContract" || m.IsDefined(typeof(CompilerGeneratedAttribute), false) && m is MethodInfo;
string Section(string folder) => folder switch { "Linq" => "LINQ", "TimeTravel" => "Time Travel", _ => folder };

// XML documentation ids: https://learn.microsoft.com/dotnet/csharp/language-reference/xmldoc/#id-strings
string Id(MemberInfo member)
{
    Type type = member.DeclaringType!;
    ParameterInfo[] parameters = member is MethodBase m ? m.GetParameters() : ((PropertyInfo)member).GetIndexParameters();
    string arity = member is MethodInfo { IsGenericMethod: true } g ? "``" + g.GetGenericArguments().Length : "";
    string list = parameters.Length == 0 ? "" : $"({string.Join(",", parameters.Select(p => Ref(p.ParameterType)))})";
    string suffix = member is MethodInfo { Name: "op_Implicit" or "op_Explicit" } o ? "~" + Ref(o.ReturnType) : "";
    return $"{(member is PropertyInfo ? "P" : "M")}:{Full(type)}.{member.Name.Replace(".ctor", "#ctor")}{arity}{list}{suffix}";
}

string Ref(Type t)
{
    if (t.IsByRef) return Ref(t.GetElementType()!) + "@";
    if (t.IsArray) return Ref(t.GetElementType()!) + "[]";
    if (t.IsGenericParameter) return (t.DeclaringMethod is null ? "`" : "``") + t.GenericParameterPosition;
    if (!t.IsGenericType) return Full(t);
    Type d = t.GetGenericTypeDefinition();
    return $"{d.Namespace}.{(d.DeclaringType is { } o ? Plain(o.Name) + "." : "")}{Plain(d.Name)}{{{string.Join(",", t.GetGenericArguments().Select(Ref))}}}";
}

string Summary(Dictionary<string, XElement> docs, string id, string display)
{
    if (Text(docs, id) is { } text)
        return text;
    // Compiler-generated members of unions and extension blocks have no documentation of their own.
    if (!id.EndsWith("PageRequest.Value"))
        undocumented.Add($"{display}   {id}");
    return id.EndsWith("PageRequest.Value") ? "The page that was given, as an object." : "";
}

string? Text(Dictionary<string, XElement> docs, string id)
{
    if (!docs.TryGetValue(id, out XElement? member))
        return null;
    XElement? inherit = member.Element("inheritdoc") ?? member.Element("summary")?.Element("inheritdoc");
    if (inherit?.Attribute("cref")?.Value is { } target && target != id && Text(docs, target) is { } inherited)
        return inherited;
    if (inherit is not null && member.Element("summary") is null)
        return "Same as the member it overrides or implements.";
    return member.Element("summary") is { } summary ? Render(summary) : null;
}

string Render(XElement element)
{
    StringBuilder text = new();
    foreach (XNode node in element.Nodes())
        text.Append(node switch
        {
            XText t => t.Value.Replace("<", "\\<"),
            XElement { Name.LocalName: "see" or "seealso" } s => "`" + (s.Attribute("langword")?.Value ?? Cref(s.Attribute("cref")?.Value ?? s.Value)) + "`",
            XElement { Name.LocalName: "paramref" or "typeparamref" } p => "`" + p.Attribute("name")!.Value + "`",
            XElement { Name.LocalName: "c" or "code" } c => "`" + c.Value + "`",
            XElement e => " " + Render(e) + " ",
            _ => "",
        });
    return Regex.Replace(text.ToString(), @"\s+", " ").Trim();
}

string Cref(string cref)
{
    string name = Regex.Replace(cref[(cref.IndexOf(':') + 1)..], @"\(.*$", "");
    bool isMember = cref[0] is 'M' or 'P' or 'F' or 'E';
    string[] parts = [.. Regex.Replace(name, @"\{[^}]*\}|`+\d+", "").Split('.')];
    return isMember && parts.Length > 1 ? $"{parts[^2]}.{parts[^1]}" : parts[^1];
}
