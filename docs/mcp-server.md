# MCP server

`lode --mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io/) server over stdin and stdout, so an AI assistant can say where each repository in the code folder stands, as the [Git column](git.md#git-state) does, and [clean up branches](git.md#clean-up-branches) as the dialog does: say which look done with, and why, and delete those asked for. It runs git itself, so Lode needn't be running, and opens no window. It reads the code folder and **Stale after** from Lode's options at each call, and never changes them.

Claude Code:

```
claude mcp add --transport stdio lode --scope user -- lode --mcp
```

Or in a `.mcp.json`, or Claude Desktop's `claude_desktop_config.json`, giving the full path to `lode.exe` where the tool folder isn't on the path the app starts with:

```json
{
  "mcpServers": {
    "lode": {
      "command": "lode",
      "args": ["--mcp"]
    }
  }
}
```

The tools are for the assistant to call: ask "what haven't I pushed?", "which of my branches can go?" or "clean up the merged branches in Lode", and it picks them.

 * **list_repositories** lists where each repository of the code folder, or of a folder given, stands: its branch, or the commit when detached, and the branch it tracks, then only what there is to say, changes not committed, commits ahead and behind, a branch yet to be pushed or one its remote has deleted, how far a fork is behind upstream, and its tag and version. Those with nothing to commit, push, pull or bring in from upstream are counted, or listed too with `includeClean`. It reads what git has, as it last fetched, and changes nothing.
 * **list_stale_branches** lists the branches that look done with in every repository of the code folder, or of a folder given, each under its repository, oldest commit first: the day it was last committed to, how far it is from the default branch, why it looks done with, whether deleting it loses commits no other branch has, and the remote branch deleting it from the remote too would delete. The rest are counted, or listed too with `includeAll`, each saying why not. Origin's branches no local branch tracks are counted, or weighed and listed with `includeRemoteOnly`. `staleDays` stands in for **Stale after**. It reads what git has, as it last fetched, and changes nothing.
 * **delete_branches** deletes the branches named, here only unless `fromRemote`, and says the commit each was at, to get it back. Each is weighed again first, so one the dialog wouldn't list, the default branch, one kept for good, or one checked out here or in another worktree, is refused, with why, rather than deleted.

Over a code folder of 186 repositories, list_repositories takes 2 seconds or so and list_stale_branches 15, and the assistant is told how many are read as it goes.

An assistant starts a server for each session, which keeps the version it started with. [Updating](../readme.md#updating) Lode stops them, as it stops anything run from the version it replaces; connect again after it (from `/mcp` in Claude Code).
