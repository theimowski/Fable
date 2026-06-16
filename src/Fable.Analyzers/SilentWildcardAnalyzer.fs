module Fable.Analyzers.SilentWildcardAnalyzer

open System
open System.Text.RegularExpressions
open FSharp.Compiler.Text
open FSharp.Analyzers.SDK

// | _ -> body  OR  | _ when guard -> body
let private wildcardLine =
    Regex(@"^(\s*)\|\s+_(?:\s+when[^>]*)?\s+->\s*(.*)$", RegexOptions.Compiled)

// match <scrutinee> with
let private matchLine = Regex(@"\bmatch\s+(.+?)\s+with\b", RegexOptions.Compiled)

// let [rec] name  OR  member X.name
let private funcLine =
    Regex(@"^\s*(?:let(?:\s+rec)?\s+([\w']+)|member\s+\w+\.([\w']+))\s*[\w(<]", RegexOptions.Compiled)

// Variable names that typically hold Fable IR / DU nodes when used as match scrutinee
let private astVarNames =
    Set.ofArray
        [|
            "expr"
            "value"
            "kind"
            "op"
            "typ"
            "tag"
            "stmt"
            "body"
            "e"
            "v"
            "node"
            "decl"
            "pattern"
            "case"
        |]

// Function name prefixes suggesting an AST-transformation context
let private transformPrefixes =
    [| "transform"; "print"; "write"; "emit"; "render" |]

// Keywords that indicate the wildcard body is explicitly handled (error/warn)
let private explicitMarkers =
    [|
        "failwith"
        "failwithf"
        "invalidOp"
        "AddError"
        "addError"
        "WarnOnly"
        "AddWarning"
        "addWarning"
        "raise "
        "reraise"
        "eprintfn"
    |]

// Values that mean "return nothing / silently ignore input"
let private silentValues =
    [|
        "[]"
        "()"
        "\"\""
        "List.empty"
        "Seq.empty"
        "Array.empty"
        "Map.empty"
        "Set.empty"
    |]

type private BodyKind =
    | SilentEmpty of string // trivially-empty return — input is discarded
    | SilentNone // returns None — might propagate silence upward
    | Passthrough // returns a bare identifier (may be identity/default)
    | WarnOnly // calls WarnOnlyOnce / AddWarning — degraded, not silent
    | Explicit // failwith / invalidOp / raise — crashes, already in FABLE_002
    | Complex // multi-statement or unrecognized

let private classifyBody (s: string) =
    let t = s.Trim()

    if t = "" then
        Complex // need to peek next line
    elif explicitMarkers |> Array.exists (fun k -> t.Contains(k)) then
        if t.Contains("WarnOnly") || t.Contains("AddWarning") || t.Contains("addWarning") then
            WarnOnly
        else
            Explicit
    elif t = "None" then
        SilentNone
    elif silentValues |> Array.exists (fun v -> t = v) then
        SilentEmpty t
    elif Regex.IsMatch(t, @"^[a-z_]\w*$") then
        Passthrough // single bare identifier
    else
        Complex

// Walk backwards from lineIdx looking for `match <x> with` at strictly smaller indentation
let private findScrutinee (source: ISourceText) (lineIdx: int) (wildcardIndent: int) =
    let mutable result = ""
    let mutable i = lineIdx - 1
    let mutable stop = false

    while i >= 0 && not stop do
        let line = source.GetLineString(i)

        if line.Trim() <> "" then
            let indent = line.Length - line.TrimStart().Length

            if indent < wildcardIndent then
                let m = matchLine.Match(line)

                if m.Success then
                    result <- m.Groups.[1].Value.Trim()

                stop <- true

        i <- i - 1

    result

// Walk backwards to find the nearest enclosing let/member name at smaller indentation
let private findFunc (source: ISourceText) (lineIdx: int) (wildcardIndent: int) =
    let mutable result = "(unknown)"
    let mutable i = lineIdx - 1

    while i >= 0 && result = "(unknown)" do
        let line = source.GetLineString(i)

        if line.Trim() <> "" then
            let indent = line.Length - line.TrimStart().Length

            if indent < wildcardIndent then
                let m = funcLine.Match(line)

                if m.Success then
                    result <-
                        if m.Groups.[1].Success then
                            m.Groups.[1].Value
                        else
                            m.Groups.[2].Value

        i <- i - 1

    result

// If the wildcard body is empty on the same line, look at the first non-empty indented line below
let private peekBody (source: ISourceText) (fromLine: int) (wildcardIndent: int) =
    let mutable i = fromLine + 1
    let mutable result = ""
    let mutable stop = false

    while i < source.GetLineCount() && not stop do
        let line = source.GetLineString(i)

        if line.Trim() <> "" then
            let indent = line.Length - line.TrimStart().Length
            // Only consider lines more indented than the wildcard itself (i.e., the arm body)
            if indent > wildcardIndent then
                result <- line.Trim()

            stop <- true

        i <- i + 1

    result

let private isAstScrutinee (s: string) =
    s.Split([| ' '; '.'; '('; ')'; ','; '['; ']'; ',' |], StringSplitOptions.RemoveEmptyEntries)
    |> Array.exists (fun w -> Set.contains w astVarNames)

let private isTransformContext (funcName: string) =
    transformPrefixes
    |> Array.exists (fun p -> funcName.StartsWith(p, StringComparison.OrdinalIgnoreCase))

[<CliAnalyzer "SilentWildcardAnalyzer">]
let silentWildcardAnalyzer: Analyzer<CliContext> =
    fun (context: CliContext) ->
        async {
            let messages = ResizeArray<Message>()
            let source = context.SourceText

            for lineIdx in 0 .. source.GetLineCount() - 1 do
                let line = source.GetLineString(lineIdx)

                if not (line.TrimStart().StartsWith("//")) then
                    let m = wildcardLine.Match(line)

                    if m.Success then
                        let wildcardIndent = m.Groups.[1].Value.Length
                        let inlineBody = m.Groups.[2].Value

                        // Resolve the effective body text
                        let bodyText =
                            if inlineBody.Trim() <> "" then
                                inlineBody
                            else
                                peekBody source lineIdx wildcardIndent

                        let bodyKind = classifyBody bodyText

                        // Only report if the body is not already an explicit crash/raise
                        // (those are caught by FeatureGapAnalyzer / FABLE_002)
                        match bodyKind with
                        | Explicit -> ()
                        | _ ->
                            let scrutinee = findScrutinee source lineIdx wildcardIndent
                            let funcName = findFunc source lineIdx wildcardIndent
                            let isAst = isAstScrutinee scrutinee || isTransformContext funcName

                            if isAst then
                                let col = wildcardIndent + 2 // point at "_"

                                let range =
                                    Range.mkRange
                                        context.FileName
                                        (Position.mkPos (lineIdx + 1) col)
                                        (Position.mkPos (lineIdx + 1) (col + 1))

                                let label, sev =
                                    match bodyKind with
                                    | SilentEmpty v -> $"SILENT/{v}", Severity.Warning
                                    | SilentNone -> "SILENT/None", Severity.Warning
                                    | Passthrough -> "PASSTHROUGH", Severity.Hint
                                    | WarnOnly -> "WARN_ONLY", Severity.Hint
                                    | Complex -> "COMPLEX", Severity.Hint
                                    | Explicit -> "EXPLICIT", Severity.Hint

                                let scrutDesc =
                                    if scrutinee <> "" then
                                        $" scrutinee=`{scrutinee}`"
                                    else
                                        ""

                                messages.Add
                                    {
                                        Type = "SilentWildcardAnalyzer"
                                        Message =
                                            $"[WILDCARD/{label}]{scrutDesc} in: {funcName} — body: {bodyText.Trim()}"
                                        Code = "FABLE_004"
                                        Severity = sev
                                        Range = range
                                        Fixes = []
                                    }

            return messages |> Seq.toList
        }
