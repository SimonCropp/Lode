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

The exception is the screenshots, [ScreenshotTests](src/Lode.Mac.Tests/ScreenshotTests.cs), which the renderer draws: one of each thing the window has to show, two of them in the [macOS section of the readme](readme.md#macos). Their tests are skipped unless the `LODE_SCREENSHOTS` environment variable is `true`. The `mac` job of the [Build](.github/workflows/build.yml) workflow sets it, and is pinned to the macOS version the screenshots were made on, since another version draws them differently.

A new screenshot has no verified picture until that job has drawn one. Its first run fails for the lack of it and uploads what it drew as the `received-mac` artifact: look at the picture, and commit it beside the test as its `.verified.png`.

The renderer has its own tests, in [native/swift/Tests](native/swift/Tests), for what it decides without the C# side: reading a screen out of the structs, what menu items do, how clicks, keys and scrolling are reported, and which window each is from, what a drag of files carries and what letting go of one does, what a text box says of its typing and hands on of its keys, and how what macOS hands the app to open, and a pick from the Dock's menu, are reported. Both the `mac` job and the [Build native](.github/workflows/build-native.yml) workflow run them. To run them on a Mac:

```
swift test --package-path native/swift
```


### Lode.app

No build makes the app. Lode makes it of itself, when asked to on the macOS page of Settings: a copy of the head, with an `Info.plist`, an icon, and a note of which head it is a copy of. [AppBundle](src/Lode.Core/App/AppBundle.cs) writes it and [AppStart](src/Lode.Core/App/AppStart.cs) starts Lode through it. Both are in the core and only write files and command lines, so their tests run on any system.

What macOS then does with the app has to be tried on a Mac: starting it, handing it folders and links, and changing which app opens what, which the renderer asks of macOS in [Opening.swift](native/swift/Sources/LodeUi/Opening.swift). So does having several windows: which is in front, and which one a tab is dragged over, are macOS's to say, in [Runtime.swift](native/swift/Sources/LodeUi/Runtime.swift).

A head run from a build makes the app a copy of that build. The installed `lode` makes it a copy of the tool's head again the next time it starts Lode.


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
