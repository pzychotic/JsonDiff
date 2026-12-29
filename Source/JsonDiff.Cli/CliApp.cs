using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Globalization;
using JsonDiff.Core.Models;
using JsonDiff.Core.Services;

namespace JsonDiff.Cli;

/// <summary>Command line front end for the diff engine in JsonDiff.Core.</summary>
public static class CliApp
{
    /// <summary>
    /// Parses <paramref name="args"/>, runs the command and returns the process exit code. Runs in the invariant
    /// culture, as the GUI does, so help and output read the same on every machine; the thread's culture is restored
    /// afterwards.
    /// </summary>
    /// <param name="input">Standard input, for <c>apply</c>'s patch <c>-</c>; none (empty) when null.</param>
    public static int Run(string[] args, TextWriter output, TextWriter error, TextReader? input = null)
    {
        var thread = Thread.CurrentThread;
        var (culture, uiCulture) = (thread.CurrentCulture, thread.CurrentUICulture);
        thread.CurrentCulture = CultureInfo.InvariantCulture;
        thread.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            return RunInvariant(args, input ?? TextReader.Null, output, error);
        }
        finally
        {
            thread.CurrentCulture = culture;
            thread.CurrentUICulture = uiCulture;
        }
    }

    private static int RunInvariant(string[] args, TextReader input, TextWriter output, TextWriter error)
    {
        var result = BuildRootCommand(input, output, error).Parse(args);
        var config = new InvocationConfiguration { Output = output, Error = error };

        // System.CommandLine reports parse errors with exit code 1, which here means "different".
        if (result.Errors.Count > 0 && !IsHelpOrVersion(result))
        {
            foreach (var parseError in result.Errors)
                error.WriteLine(parseError.Message);
            error.WriteLine("Run with --help for usage.");
            return ExitCodes.Error;
        }

        return result.Invoke(config);
    }

    private static bool IsHelpOrVersion(ParseResult result) =>
        result.Tokens.Any(t => t.Value is "--help" or "-h" or "-?" or "--version");

    private static RootCommand BuildRootCommand(TextReader input, TextWriter output, TextWriter error)
    {
        var root = new RootCommand(
            "Compare two JSON files structurally, and write and apply RFC 6902 JSON Patches and RFC 7396 JSON Merge " +
            "Patches. Exit code of stats, diff and patch: 0 identical, 1 different, 2 error; of apply: 0 applied, 1 does not apply, 2 error.");
        root.Subcommands.Add(BuildStatsCommand(output, error));
        root.Subcommands.Add(BuildDiffCommand(output, error));
        root.Subcommands.Add(BuildPatchCommand(output, error));
        root.Subcommands.Add(BuildApplyCommand(input, output, error));

        // The help option is recursive: the same action serves the commands' help, which lists their options.
        var help = root.Options.OfType<HelpOption>().Single();
        help.Action = new RootHelpAction((HelpAction)help.Action!);
        return root;
    }

    /// <summary>
    /// The default help, followed on the root command by a pointer to the commands' help, since the root's own help
    /// lists none of their options.
    /// </summary>
    private sealed class RootHelpAction(HelpAction inner) : SynchronousCommandLineAction
    {
        public override int Invoke(ParseResult parseResult)
        {
            var exitCode = inner.Invoke(parseResult);
            if (parseResult.CommandResult.Command is RootCommand)
            {
                var output = parseResult.InvocationConfiguration.Output;
                output.WriteLine("Run 'jsondiff-cli <command> --help' for the options of each command.");
                output.WriteLine();
            }
            return exitCode;
        }
    }

    private static Command BuildStatsCommand(TextWriter output, TextWriter error)
    {
        var compare = new CompareOptions();
        var json = new Option<bool>("--json") { Description = "Write the stats as JSON." };

        var command = new Command("stats", "Show how many differences two JSON files have, by kind.") { json };
        compare.AddTo(command);
        command.SetAction(parseResult =>
        {
            var request = new StatsRequest(compare.GetRequest(parseResult), parseResult.GetValue(json));
            return StatsCommand.Run(request, new JsonFileLoader(), output, error);
        });
        return command;
    }

    private static Command BuildDiffCommand(TextWriter output, TextWriter error)
    {
        var compare = new CompareOptions();
        var context = new Option<int>("--context", "-U")
        {
            Description = "Lines to show before and after each difference.",
            HelpName = "lines",
            DefaultValueFactory = _ => DiffCommand.DefaultContext,
        };
        context.Validators.Add(r =>
        {
            if (r.GetValueOrDefault<int>() < 0)
                r.AddError("--context cannot be negative.");
        });
        var json = new Option<bool>("--json")
        {
            Description = "Write the hunks as JSON, with each line's kind and line numbers and the hunk's changes.",
        };

        var changes = new Option<bool>("--changes")
        {
            Description = "Print one line per change, with its location, values and source lines, instead of the hunks.",
        };

        var command = new Command("diff",
            "Show the differing parts of two JSON files as a unified diff of their pretty-printed text.")
        {
            context, json, changes,
        };
        command.Validators.Add(r =>
        {
            if (r.GetValue(json) && r.GetValue(changes))
                r.AddError("--json and --changes cannot be combined.");
        });
        compare.AddTo(command);
        command.SetAction(parseResult =>
        {
            var request = new DiffRequest(compare.GetRequest(parseResult), parseResult.GetValue(context),
                parseResult.GetValue(json), parseResult.GetValue(changes));
            return DiffCommand.Run(request, new JsonFileLoader(), output, error);
        });
        return command;
    }

    private static Command BuildPatchCommand(TextWriter output, TextWriter error)
    {
        var compare = new CompareOptions(numberOptions: false);
        var test = new Option<bool>("--test")
        {
            Description = "Precede every remove and replace with a test of the old value, so the patch fails on " +
                          "any other file.",
        };

        var outputFile = new Option<FileInfo>("--output", "-o")
        {
            Description = "Write the patch to this file instead of standard output, unless there is an error: UTF-8, " +
                          "non-ASCII unescaped, \\n line endings. Identical files write a patch that changes " +
                          "nothing, [] or with --merge {}.",
            HelpName = "file",
        };
        var merge = new Option<bool>("--merge")
        {
            Description = "Write an RFC 7396 JSON Merge Patch, which replaces a changed array as a whole and uses no " +
                          "match rules. An error if it would have to set a member to null, which it cannot.",
        };

        var command = new Command("patch",
            "Write an RFC 6902 JSON Patch, or with --merge an RFC 7396 JSON Merge Patch, that turns the left file into " +
            "the right one. Of the match rules, only ArrayKeys apply, to keep the JSON Patch small; ignore rules do " +
            "not, and numbers compare by their text.")
        {
            merge, test, outputFile,
        };
        compare.AddTo(command);
        command.Validators.Add(r =>
        {
            if (!r.GetValue(merge))
                return;
            if (r.GetValue(test))
                r.AddError("--test and --merge cannot be combined.");
            if (compare.HasRulesFile(r))
                r.AddError("--rules and --merge cannot be combined.");
        });
        command.Validators.Add(r =>
        {
            if (r.GetValue(outputFile) is { } file && compare.InputPaths(r).Any(path => OutputFile.IsSame(file.FullName, path)))
                r.AddError("--output cannot be one of the input files.");
        });
        command.SetAction(parseResult =>
        {
            var request = new PatchRequest(compare.GetRequest(parseResult), parseResult.GetValue(test),
                parseResult.GetValue(outputFile)?.FullName, parseResult.GetValue(merge));
            return PatchCommand.Run(request, new JsonFileLoader(), output, error);
        });
        return command;
    }

    private static Command BuildApplyCommand(TextReader input, TextWriter output, TextWriter error)
    {
        var target = new Argument<FileInfo>("target") { Description = "The JSON file to patch." }.AcceptExistingOnly();
        var patch = new Argument<string>("patch")
        {
            Description = $"The patch file, an RFC 6902 JSON Patch unless --merge is given; {ApplyRequest.Stdin} to read it " +
                          "from standard input.",
        };
        patch.Validators.Add(r =>
        {
            var path = r.GetValueOrDefault<string>();
            if (path != ApplyRequest.Stdin && !File.Exists(path))
                r.AddError($"File does not exist: '{path}'.");
        });
        var outputFile = new Option<FileInfo>("--output", "-o")
        {
            Description = "Write the result to this file instead of standard output, only if the whole patch applies: " +
                          "UTF-8, in the target's line endings and indentation. May be the target itself, which is " +
                          "left untouched if nothing changes.",
            HelpName = "file",
        };
        var check = new Option<bool>("--check")
        {
            Description = "Only check that the patch applies; write nothing.",
        };
        var merge = new Option<bool>("--merge")
        {
            Description = "The patch is an RFC 7396 JSON Merge Patch: objects merge, null removes a member, any other " +
                          "value replaces. It always applies, so exit code 1 does not occur.",
        };

        var command = new Command("apply",
            "Apply an RFC 6902 JSON Patch, or with --merge an RFC 7396 JSON Merge Patch, to a JSON file, all or " +
            "nothing, and write the result. Exit code: 0 applied, 1 does not apply (a failed test, a missing path), 2 error (a malformed patch included).")
        {
            target, patch, merge, outputFile, check,
        };
        command.Validators.Add(r =>
        {
            if (r.GetResult(outputFile) is not null && r.GetValue(check))
                r.AddError("--output and --check cannot be combined.");
        });
        command.SetAction(parseResult =>
        {
            var request = new ApplyRequest(parseResult.GetValue(target)!.FullName, parseResult.GetValue(patch)!,
                parseResult.GetValue(outputFile)?.FullName, parseResult.GetValue(check),
                parseResult.GetValue(merge));
            return ApplyCommand.Run(request, input, output, error);
        });
        return command;
    }

    /// <summary>
    /// The arguments and options that choose the files and how to compare them, in every command; the number options
    /// only where <c>numberOptions</c> is true.
    /// </summary>
    private sealed class CompareOptions(bool numberOptions = true)
    {
        private readonly Argument<FileInfo> _left =
            new Argument<FileInfo>("left") { Description = "The left JSON file." }.AcceptExistingOnly();

        private readonly Argument<FileInfo> _right =
            new Argument<FileInfo>("right") { Description = "The right JSON file." }.AcceptExistingOnly();

        private readonly Option<FileInfo> _rules = new Option<FileInfo>("--rules", "-r")
        {
            Description = $"Match rules file. Default: JsonDiff/{MatchRulesFileLoader.FileName} in the user's " +
                          "application data (%APPDATA% on Windows, ~/.config elsewhere), else the one next to the " +
                          "executable.",
            HelpName = "file",
        }.AcceptExistingOnly();

        private readonly Option<bool> _noRules = new("--no-rules") { Description = "Ignore all match rules." };

        private readonly Option<bool> _compareNumbers = new("--compare-numbers", "-n")
        {
            Description = "Compare numbers and numeric strings by value.",
        };

        // Help prints the default in the current culture, which Run makes invariant ("0.0005", not "0,0005").
        private readonly Option<decimal> _tolerance = new("--tolerance", "-t")
        {
            Description = "Largest difference at which two numbers are still equal (with --compare-numbers).",
            HelpName = "value",
            DefaultValueFactory = _ => JsonDiffOptions.Default.NumberTolerance,
            CustomParser = ParseTolerance,
        };

        public void AddTo(Command command)
        {
            command.Arguments.Add(_left);
            command.Arguments.Add(_right);
            command.Options.Add(_rules);
            command.Options.Add(_noRules);
            if (numberOptions)
            {
                command.Options.Add(_compareNumbers);
                command.Options.Add(_tolerance);
            }
            command.Validators.Add(r =>
            {
                if (HasRulesFile(r) && r.GetValue(_noRules))
                    r.AddError("--rules and --no-rules cannot be combined.");
            });
        }

        /// <summary>True if --rules is given.</summary>
        public bool HasRulesFile(CommandResult result) => result.GetResult(_rules) is not null;

        /// <summary>The files given on the command line that the command reads: left, right and --rules.</summary>
        public IEnumerable<string> InputPaths(CommandResult result) =>
            new[] { result.GetValue(_left), result.GetValue(_right), result.GetValue(_rules) }
                .OfType<FileInfo>().Select(file => file.FullName);

        public CompareRequest GetRequest(ParseResult parseResult) => new(
            parseResult.GetValue(_left)!.FullName,
            parseResult.GetValue(_right)!.FullName,
            parseResult.GetValue(_noRules) ? null : RulesLoader(parseResult.GetValue(_rules)),
            numberOptions && parseResult.GetValue(_compareNumbers),
            numberOptions ? parseResult.GetValue(_tolerance) : JsonDiffOptions.Default.NumberTolerance);

        private static MatchRulesFileLoader RulesLoader(FileInfo? file) =>
            file is null ? new MatchRulesFileLoader() : new MatchRulesFileLoader([file.FullName]);

        // Always invariant, so "0.001" means the same on every machine.
        private static decimal ParseTolerance(ArgumentResult result)
        {
            var text = result.Tokens.Single().Value;
            if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                return value;

            result.AddError($"Invalid tolerance \"{text}\"; expected a non-negative number such as 0.001.");
            return default;
        }
    }
}
