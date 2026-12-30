// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "WakeDog",
    defaultLocalization: "en",
    platforms: [.macOS(.v14)],
    products: [.executable(name: "WakeDog", targets: ["WakeDog"])],
    dependencies: [.package(name: "WakeDogKit", path: "../apple")],
    targets: [
        .executableTarget(
            name: "WakeDog",
            dependencies: [.product(name: "WakeDogUI", package: "WakeDogKit")],
            // Where scripts/build-app.sh puts the ONNX Runtime library.
            linkerSettings: [.unsafeFlags(["-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks"])]
        ),
    ]
)
