using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.TypeSystem;

// Usage:
//   list  <assembly>                 -> print all type full names
//   type  <assembly> <FullTypeName>  -> decompile one type to stdout
//   grep  <assembly> <substr>        -> decompile every type whose name contains substr

if (args.Length < 2) { Console.Error.WriteLine("args: list|type|grep <assembly> [arg]"); return 2; }
string mode = args[0];
string asm = args[1];

var settings = new DecompilerSettings(LanguageVersion.CSharp10_0) { ThrowOnAssemblyResolveErrors = false };
var decompiler = new CSharpDecompiler(asm, settings);

if (mode == "list")
{
    foreach (var t in decompiler.TypeSystem.MainModule.TypeDefinitions)
        Console.WriteLine(t.FullName);
    return 0;
}

string needle = args.Length > 2 ? args[2] : "";

if (mode == "type")
{
    Console.WriteLine(decompiler.DecompileTypeAsString(new FullTypeName(needle)));
    return 0;
}

if (mode == "grep")
{
    foreach (var t in decompiler.TypeSystem.MainModule.TypeDefinitions)
    {
        if (!t.FullName.Contains(needle, StringComparison.OrdinalIgnoreCase)) continue;
        Console.WriteLine($"// ================= {t.FullName} =================");
        try { Console.WriteLine(decompiler.DecompileTypeAsString(new FullTypeName(t.FullName))); }
        catch (Exception e) { Console.WriteLine($"// decompile error: {e.Message}"); }
    }
    return 0;
}

Console.Error.WriteLine("unknown mode");
return 2;
