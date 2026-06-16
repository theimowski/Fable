module Build.Analyze

open Build.Utils
open SimpleExec
open BlackFox.CommandLine

let private analyzersProject =
    Path.Resolve("src", "Fable.Analyzers", "Fable.Analyzers.fsproj")

let private analyzersOutput =
    Path.Resolve("src", "Fable.Analyzers", "bin", "Release", "net10.0")

let private projectsToAnalyze =
    [
        Path.Resolve("src", "Fable.AST", "Fable.AST.fsproj")
        Path.Resolve("src", "Fable.Compiler", "Fable.Compiler.fsproj")
        Path.Resolve("src", "Fable.Transforms", "Fable.Transforms.fsproj")
        Path.Resolve("src", "Fable.Cli", "Fable.Cli.fsproj")
    ]

let handle (args: string list) =
    Command.Run("dotnet", $"build -c Release {analyzersProject}")

    for project in projectsToAnalyze do
        let analyzerArgs =
            CmdLine.empty
            |> CmdLine.appendRaw "fsharp-analyzers"
            |> CmdLine.appendPrefix "--project" project
            |> CmdLine.appendPrefix "--analyzers-path" analyzersOutput
            |> CmdLine.toString

        Command.Run("dotnet", analyzerArgs)
