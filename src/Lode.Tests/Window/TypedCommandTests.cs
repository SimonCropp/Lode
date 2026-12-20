public class TypedCommandTests
{
    // A program and what it is given, the program in quotes where it has spaces. A path, or a
    // URL, is no command.
    [Test]
    public Task Parse()
    {
        string[] typed =
        [
            "cmd",
            "  code .  ",
            "git  log --oneline",
            "\"my tool\" -x",
            "C:\\Tools\\run.exe",
            "..\\src",
            "https://example.com",
            "\"unclosed",
            "   "
        ];

        return Verify(typed.ToDictionary(_ => $"[{_}]", Parsed))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  [cmd]: cmd|,
                  [  code .  ]: code|.,
                  [git  log --oneline]: git|log --oneline,
                  ["my tool" -x]: my tool|-x,
                  [C:\Tools\run.exe]: (none),
                  [..\src]: (none),
                  [https://example.com]: (none),
                  ["unclosed]: (none),
                  [   ]: (none)
                }
                """);

        static string Parsed(string text)
        {
            if (TypedCommand.Parse(text) is not { } command)
            {
                return "(none)";
            }

            return $"{command.Program}|{command.Arguments}";
        }
    }
}
