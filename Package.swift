// swift-tools-version: 5.10
import PackageDescription

// WakeDog for other apps. See apple/README.md. WakeDog's own apps use apple/Package.swift, which has the same targets.
let package = Package(
    name: "WakeDogKit",
    platforms: [.macOS(.v14), .iOS(.v17)],
    products: [
        // Listens to the microphone.
        .library(name: "WakeDog", targets: ["WakeDog"]),
        // Takes audio that your app already has.
        .library(name: "WakeDogCore", targets: ["WakeDogCore"]),
    ],
    targets: [
        // Microsoft's own builds, repacked by scripts/pack-onnxruntime-apple.sh. There are two, because Xcode refuses to
        // combine the dynamic library for the Mac with the static one for the iPhone.
        .binaryTarget(
            name: "onnxruntime_macos",
            url: "https://github.com/iCodePoet/wakedog/releases/download/onnxruntime-1.28.0/onnxruntime_macos.xcframework.zip",
            checksum: "9b437e9c64cab8cdbc57f5f1fb6c19ad5571ebd69696a1513f8670238f138183"
        ),
        .binaryTarget(
            name: "onnxruntime_ios",
            url: "https://github.com/iCodePoet/wakedog/releases/download/onnxruntime-1.28.0/onnxruntime_ios.xcframework.zip",
            checksum: "71036fcdde32c18f69c2ea68c88e1258d2d961c87efb2b59589e11f51de7e129"
        ),
        .target(
            name: "COnnxRuntime",
            dependencies: [
                .target(name: "onnxruntime_macos", condition: .when(platforms: [.macOS])),
                .target(name: "onnxruntime_ios", condition: .when(platforms: [.iOS])),
            ],
            path: "apple/Sources/COnnxRuntime",
            linkerSettings: [
                .linkedLibrary("c++", .when(platforms: [.iOS])),
                .linkedFramework("CoreML", .when(platforms: [.iOS])),
            ]
        ),
        .target(
            name: "WakeDogCore", dependencies: ["COnnxRuntime"], path: "apple/Sources/WakeDogCore", resources: [.copy("Models")]
        ),
        .target(name: "WakeDogMicrophone", dependencies: ["WakeDogCore"], path: "apple/Sources/WakeDogMicrophone"),
        .target(name: "WakeDog", dependencies: ["WakeDogCore", "WakeDogMicrophone"], path: "apple/Sources/WakeDog"),
    ]
)
