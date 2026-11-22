// Publicizer: macht alle Typen, Methoden und Felder einer Assembly public (nur zum Kompilieren gegen privaten Spielcode).
// Nutzung: Publicizer <in.dll> <out.dll>  (Abhängigkeiten werden im Ordner von in.dll gesucht)
using Mono.Cecil;
var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
var rp = new ReaderParameters { ReadingMode = ReadingMode.Immediate, AssemblyResolver = res };
using var asm = AssemblyDefinition.ReadAssembly(args[0], rp);
bool Gen(ICustomAttributeProvider p) => p.CustomAttributes.Any(a => a.AttributeType.Name == "CompilerGeneratedAttribute");
foreach (var t in asm.MainModule.GetTypes())
{
    if (t.IsNested) t.IsNestedPublic = true; else t.IsPublic = true;
    var eventNames = new HashSet<string>(t.Events.Select(e => e.Name));
    foreach (var m in t.Methods) if (!Gen(m)) m.IsPublic = true;
    foreach (var f in t.Fields) if (!Gen(f) && !eventNames.Contains(f.Name)) f.IsPublic = true;
}
asm.Write(args[1]);
