/// <summary>
/// What every MCP tool reads: the user's options, read at each call, so a code folder or Stale
/// after changed in Lode holds from the next call on, and the time a commit's age is told
/// against.
/// </summary>
sealed record ToolContext(Func<Settings?> ReadSettings, TimeProvider Time);
