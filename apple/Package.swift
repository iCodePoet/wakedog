// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "WakeDogKit",
    platforms: [.macOS(.v14), .iOS(.v17)],
    products: [
        .library(name: "WakeDogCore", targets: ["WakeDogCore"]),
        .library(name: "WakeDogUI", targets: ["WakeDogUI"]),
    ],
    targets: [
        // From scripts/fetch-onnxruntime-apple.sh. See "ONNX Runtime version" in README.md before changing it.
        .binaryTarget(name: "onnxruntime", path: "Frameworks/onnxruntime.xcframework"),
        .target(
            name: "COnnxRuntime",
            dependencies: ["onnxruntime"],
            // The library for iPhone is static, so what it uses has to be linked here.
            linkerSettings: [
                .linkedLibrary("c++", .when(platforms: [.iOS])),
                .linkedFramework("CoreML", .when(platforms: [.iOS])),
            ]
        ),
        // Models has copies of the files in spec/models, because a package cannot use files from outside.
        .target(name: "WakeDogCore", dependencies: ["COnnxRuntime"], resources: [.copy("Models")]),
        .target(name: "WakeDogUI", dependencies: ["WakeDogCore"]),
        .testTarget(name: "WakeDogCoreTests", dependencies: ["WakeDogCore"]),
    ]
)
