module Fable.Analyzers.FeatureGapAnalyzer

open System
open System.Text.RegularExpressions
open FSharp.Compiler.Text
open FSharp.Analyzers.SDK

// Matches: failwith "msg", failwithf "msg", invalidOp "msg"
// The first capture group is the string message (or empty for non-literal args)
let private callPattern =
    Regex(@"\b(failwith[f]?|invalidOp)\s+(?:\$?""([^""]*)"")?", RegexOptions.Compiled)

let private gapKeywords =
    [| "TODO"; "not supported"; "not implemented"; "not yet" |]

let private invariantKeywords =
    [| "unreachable"; "should not happen"; "should never"; "lengths differ" |]

type private Category =
    | Gap
    | Invariant
    | Crash

let private categorize (msg: string option) =
    match msg with
    | Some m when
        gapKeywords
        |> Array.exists (fun k -> m.Contains(k, StringComparison.OrdinalIgnoreCase))
        ->
        Gap
    | Some m when
        invariantKeywords
        |> Array.exists (fun k -> m.Contains(k, StringComparison.OrdinalIgnoreCase))
        ->
        Invariant
    | _ -> Crash

let private categoryLabel =
    function
    | Gap -> "GAP"
    | Invariant -> "INVARIANT"
    | Crash -> "CRASH"

// GAP = confirmed missing feature → Error so it stands out in reports
// CRASH = unexpected-state guard → Warning (may indicate unhandled cases)
// INVARIANT = defensive "unreachable" guard → Hint (low-noise)
let private categorySeverity =
    function
    | Gap -> Severity.Error
    | Crash -> Severity.Warning
    | Invariant -> Severity.Hint

[<CliAnalyzer "FeatureGapAnalyzer">]
let featureGapAnalyzer: Analyzer<CliContext> =
    fun (context: CliContext) ->
        async {
            let messages = ResizeArray<Message>()
            let source = context.SourceText

            for lineIdx in 0 .. source.GetLineCount() - 1 do
                let line = source.GetLineString(lineIdx)
                // Skip comment-only lines
                if not (line.TrimStart().StartsWith("//")) then
                    let m = callPattern.Match(line)

                    if m.Success then
                        let fnName = m.Groups.[1].Value

                        let msgText =
                            if m.Groups.[2].Success && m.Groups.[2].Value <> "" then
                                Some m.Groups.[2].Value
                            else
                                None

                        let category = categorize msgText
                        let display = msgText |> Option.defaultValue "(dynamic/formatted message)"
                        let col = m.Index

                        let range =
                            Range.mkRange
                                context.FileName
                                (Position.mkPos (lineIdx + 1) col)
                                (Position.mkPos (lineIdx + 1) (col + m.Length))

                        messages.Add
                            {
                                Type = "FeatureGapAnalyzer"
                                Message = $"[{categoryLabel category}] {fnName}: {display}"
                                Code = "FABLE_002"
                                Severity = categorySeverity category
                                Range = range
                                Fixes = []
                            }

            return messages |> Seq.toList
        }
