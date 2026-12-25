// swift-tools-version: 5.9
import PackageDescription

// The product name decides the file name: SwiftPM emits lib<product>.dylib, which is what
// NativeResolver probes for. Nothing else here may rename it.
let package = Package(
    name: "lode_ui",
    platforms: [.macOS(.v12)],
    products: [
        .library(name: "lode_ui", type: .dynamic, targets: ["LodeUi"])
    ],
    dependencies: [
        // What every AppKit head does underneath its drawing: the window, the event pump, the
        // scrollbars and the placement. A pin, moved with the PlatformHeads packages the managed
        // side references.
        .package(url: "https://github.com/SimonCropp/PlatformHeads", exact: "0.23.0")
    ],
    targets: [
        // Exists only to import the ABI. Swift does not guarantee struct layout, so the structs
        // have to come from the C header rather than being redeclared here.
        .target(name: "CLode"),
        .target(
            name: "LodeUi",
            dependencies: [
                "CLode",
                .product(name: "PlatformHeadsMac", package: "PlatformHeads")
            ],
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("CoreServices"),
                .linkedFramework("ImageIO"),
                .linkedFramework("QuickLookThumbnailing"),
                .linkedFramework("UniformTypeIdentifiers")
            ]),
        // What the renderer decides by itself: how a screen is read out of the structs, what a
        // menu's items do, what a press, a key or the wheel is reported as, and whether each kind
        // of item is drawn where it was put. What the window shows is managed code, and is
        // tested there, on any platform.
        .testTarget(
            name: "LodeUiTests",
            dependencies: [
                "LodeUi",
                "CLode",
                .product(name: "PlatformHeadsMac", package: "PlatformHeads")
            ])
    ])
