open System
open System.IO
open System.Reflection
open System.Runtime.Loader
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CSharp

let bin = Path.GetFullPath "engine/bin"
let context = AssemblyLoadContext.Default
context.add_Resolving(fun ctx name ->
    let path = Path.Combine(bin, name.Name + ".dll")
    if File.Exists path then ctx.LoadFromAssemblyPath path else null)
let refs =
    Array.append (Directory.GetFiles(Path.GetDirectoryName(typeof<int>.Assembly.Location), "*.dll") |> Array.filter (fun p -> try AssemblyName.GetAssemblyName(p) |> ignore; true with _ -> false))
        ([|"Eluant";"Linguini.Bundle";"Linguini.Shared";"Linguini.Syntax";"Mono.Nat";
           "ICSharpCode.SharpZipLib";"Microsoft.Extensions.DependencyModel"|]
         |> Array.map (fun n -> Path.Combine(bin,n+".dll")))
    |> Array.map (fun p -> MetadataReference.CreateFromFile(p) :> MetadataReference)
let sources =
    File.ReadAllLines(fsi.CommandLineArgs[1])
    |> Array.map (fun p -> CSharpSyntaxTree.ParseText(File.ReadAllText(p), CSharpParseOptions(LanguageVersion.CSharp13), path=p))
let options = CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe=true, optimizationLevel=OptimizationLevel.Release)
let compilation = CSharpCompilation.Create("OpenRA.Game",sources,refs,options)
let buffer = new MemoryStream()
let result = compilation.Emit(buffer)
if not result.Success then
    for d in result.Diagnostics do
        if d.Severity = DiagnosticSeverity.Error then eprintfn "%O" d
    exit 1
buffer.Position <- 0L
AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", bin + string Path.DirectorySeparatorChar)
let game = context.LoadFromStream(buffer).GetType("OpenRA.Game")
let status = game.GetMethod("InitializeAndRun").Invoke(null,[|box fsi.CommandLineArgs[2..]|])
exit (Convert.ToInt32 status)
