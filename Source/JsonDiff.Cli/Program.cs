using System.Text;
using JsonDiff.Cli;

// Output to a file or pipe is UTF-8 without a BOM, like git's, rather than in the console's code page, which cannot
// hold the arrows of change descriptions or most of the text of the files. A console keeps its code page.
var output = Console.IsOutputRedirected
    ? new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
    : Console.Out;
try
{
    return CliApp.Run(args, output, Console.Error);
}
finally
{
    output.Flush();
}
