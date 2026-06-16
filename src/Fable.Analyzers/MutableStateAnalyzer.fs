module Fable.Analyzers.MutableStateAnalyzer

open System
open System.Text.RegularExpressions
open FSharp.Compiler.Text
open FSharp.Analyzers.SDK

// Matches: let mutable <name> [: Type] = <init>
let private mutPattern =
    Regex(@"^(\s*)let\s+mutable\s+(\w+)\s*(?::\s*[\w.<>\[\] ]+)?\s*=\s*(.+)$", RegexOptions.Compiled)

// Matches function/member declaration to find enclosing scope name
let private funcPattern =
    Regex(@"^\s*(?:let(?:\s+rec)?\s+([\w']+)|member\s+(?:\w+\.)([\w']+))\s*[\w(]", RegexOptions.Compiled)

type private InitKind =
    | Accumulator // ResizeArray, Dictionary, HashSet, List — collecting results
    | Counter // 0, -1 integer literals — loop index or count
    | Flag // true, false — algorithm flag
    | Optional // None
    | Buffer // [||], Array.empty, array literals
    | General // anything else

let private classifyInit (init: string) =
    let t = init.Trim()

    if Regex.IsMatch(t, @"\b(ResizeArray|Dictionary|HashSet|Queue|Stack)\b") then
        Accumulator
    elif Regex.IsMatch(t, @"^\-?\d+$") then
        Counter
    elif Regex.IsMatch(t, @"^(true|false)$") then
        Flag
    elif t = "None" then
        Optional
    elif Regex.IsMatch(t, @"^\[\|?\]") || t.StartsWith("Array.") || t = "Array.empty" then
        Buffer
    else
        General

let private kindLabel =
    function
    | Accumulator -> "ACCUMULATOR"
    | Counter -> "COUNTER"
    | Flag -> "FLAG"
    | Optional -> "OPTIONAL"
    | Buffer -> "BUFFER"
    | General -> "GENERAL"

// Walk backwards from lineIdx to find the nearest enclosing let/member with less indentation
let private findEnclosingFunc (source: ISourceText) (lineIdx: int) (ownIndent: int) =
    let mutable found = None
    let mutable i = lineIdx - 1

    while i >= 0 && found.IsNone do
        let line = source.GetLineString(i)

        if line.Trim() <> "" then
            let leadingSpaces = line.Length - line.TrimStart().Length

            if leadingSpaces < ownIndent then
                let m = funcPattern.Match(line)

                if m.Success then
                    let name =
                        if m.Groups.[1].Success then
                            m.Groups.[1].Value
                        else
                            m.Groups.[2].Value

                    found <- Some name
                else if
                    // We hit a less-indented non-function line — stop searching up
                    // but only stop if it's clearly a module/type declaration
                    Regex.IsMatch(line.TrimStart(), @"^(module|type|namespace)\b")
                then
                    found <- Some "(module-level)"

        i <- i - 1

    found |> Option.defaultValue "(unknown)"

[<CliAnalyzer "MutableStateAnalyzer">]
let mutableStateAnalyzer: Analyzer<CliContext> =
    fun (context: CliContext) ->
        async {
            let messages = ResizeArray<Message>()
            let source = context.SourceText

            for lineIdx in 0 .. source.GetLineCount() - 1 do
                let line = source.GetLineString(lineIdx)

                if not (line.TrimStart().StartsWith("//")) then
                    let m = mutPattern.Match(line)

                    if m.Success then
                        let indent = m.Groups.[1].Value.Length
                        let varName = m.Groups.[2].Value
                        let init = m.Groups.[3].Value
                        let kind = classifyInit init

                        let scope =
                            if indent = 0 then
                                "(module-level)"
                            else
                                findEnclosingFunc source lineIdx indent

                        let col = m.Groups.[2].Index

                        let range =
                            Range.mkRange
                                context.FileName
                                (Position.mkPos (lineIdx + 1) col)
                                (Position.mkPos (lineIdx + 1) (col + varName.Length))

                        let severity =
                            match kind with
                            | Accumulator
                            | Counter
                            | Flag
                            | Buffer -> Severity.Hint
                            | Optional
                            | General -> Severity.Warning

                        messages.Add
                            {
                                Type = "MutableStateAnalyzer"
                                Message = $"[MUTABLE/{kindLabel kind}] `{varName}` = {init.Trim()} (in: {scope})"
                                Code = "FABLE_003"
                                Severity = severity
                                Range = range
                                Fixes = []
                            }

            return messages |> Seq.toList
        }
