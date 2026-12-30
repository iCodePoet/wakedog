// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "WakeDog",
    defaultLocalization: "en",
    platforms: [.macOS(.v14)],
    products: [
        .executable(name: "WakeDog", targets: ["WakeDog"]),
        .library(name: "WakeDogCore", targets: ["WakeDogCore"]),
    ],
    targets: [
        // From scripts/fetch-onnxruntime-macos.sh. See "ONNX Runtime version" in README.md before changing it.
        .binaryTarget(name: "onnxruntime", path: "Frameworks/onnxruntime.xcframework"),
        .target(name: "COnnxRuntime", dependencies: ["onnxruntime"]),
        .target(name: "WakeDogCore", dependencies: ["COnnxRuntime"]),
        .executableTarget(
            name: "WakeDog",
            dependencies: ["WakeDogCore"],
            // Where scripts/build-app.sh puts the ONNX Runtime library.
            linkerSettings: [.unsafeFlags(["-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks"])]
        ),
        .testTarget(name: "WakeDogCoreTests", dependencies: ["WakeDogCore"]),
    ]
)
