# Contributing


## How the code is laid out

The code is split into a shared core, a program with the windows for each system, called a head, and a launcher that starts the right one. [PlatformHeads](https://github.com/SimonCropp/PlatformHeads) packs them into one dotnet tool. [BuildMonitor](https://github.com/SimonCropp/BuildMonitor) is put together the same way.

| Project | What it is |
| --- | --- |
| [src/Lode.Core](src/Lode.Core) | Everything with no UI: git, reading the files git keeps, package updates, settings and the MCP server |
| [src/Lode](src/Lode) | The launcher, which is the `lode` command. It runs the MCP server itself, passes folders to a Lode that is already running, and otherwise starts the head for the current system |
| [src/Lode.Windows](src/Lode.Windows) | The Windows head, in WinForms |
| [src/Lode.Mac](src/Lode.Mac) | The macOS head, in C#. It does the window's layout, and handles the mouse and keyboard |
| [native/swift](native/swift) | The macOS renderer, in Swift. It draws what the macOS head gives it, using AppKit. The C functions between the two are in [native/include/lode.h](native/include/lode.h) |


## Running from source

On Windows:

```
dotnet run --project src/Lode.Windows
```

This runs the head directly. There is no need to go through `src/Lode`, which only starts it.

A Debug build runs beside the installed Lode, and keeps its own settings, in `settings.debug.json` beside the installed one's [`settings.json`](readme.md#settings). They start as a copy of the installed Lode's.


## Benchmarks

```
dotnet run -c Release --project src/Lode.Benchmarks
```

Set the `LodeBenchmarkCode` environment variable to a folder of repositories to have the git state and Find in Files benchmarks read it. Without it, the git state benchmarks use only the repositories they generate, and the Find in Files ones search Lode's own repository.


## Working on the macOS head

Most of it needs neither a Mac nor Xcode. Layout and input are in C#, and the built renderer, `liblode_ui.dylib`, is committed under `src/Lode.Mac/runtimes`, so a build on Windows makes a package that runs on a Mac.


### Tests

[src/Lode.Mac.Tests](src/Lode.Mac.Tests) runs on Windows, Linux and macOS. It draws the window to an SVG instead of through AppKit.

The exception is the screenshots in the [macOS section of the readme](readme.md#macos), which the renderer draws. Their tests are skipped unless the `LODE_SCREENSHOTS` environment variable is `true`. The `mac` job of the [Build](.github/workflows/build.yml) workflow sets it, and is pinned to the macOS version the screenshots were made on, since another version draws them differently.

The renderer has its own tests, in [native/swift/Tests](native/swift/Tests), for what it decides without the C# side: reading a screen out of the structs, what menu items do, and how clicks, keys and scrolling are reported. Both the `mac` job and the [Build native](.github/workflows/build-native.yml) workflow run them. To run them on a Mac:

```
swift test --package-path native/swift
```


### Building the renderer

There is no need to commit a rebuilt renderer. When `native/` changes, the [Build native](.github/workflows/build-native.yml) workflow builds it and opens a pull request with the result.

To try a change to it on a Mac:

 1. Build it:

    ```
    swift build -c release --package-path native/swift
    ```

 2. Find the folder it was built to:

    ```
    swift build -c release --package-path native/swift --show-bin-path
    ```

 3. Copy `liblode_ui.dylib` from that folder to `src/Lode.Mac/runtimes/osx-arm64/native`, or `src/Lode.Mac/runtimes/osx-x64/native` on an Intel Mac.

 4. Run the macOS head:

    ```
    dotnet run --project src/Lode.Mac
    ```
