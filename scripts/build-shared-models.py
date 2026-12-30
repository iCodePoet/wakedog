"""Builds the two models in spec/models/ without using any openWakeWord model file.

- melspectrogram.onnx: computed from the formula only (no trained weights).
- embedding_model.onnx: converted from Google's speech_embedding v1 (Apache 2.0).

    pip install tensorflow-cpu "numpy<2.4" scipy onnx onnxruntime
    # SHA-256: 0f626c42009c1eb916401b7b2800229a211e43100115bc591b9afbf1b60da27f
    curl -L -o speech_embedding.tar.gz "https://tfhub.dev/google/speech_embedding/1?tf-hub-format=compressed"
    mkdir google && tar xzf speech_embedding.tar.gz -C google
    python scripts/build-shared-models.py google spec/models [folder with openWakeWord's two files, to compare]

Both files have the same inputs and outputs as openWakeWord v0.5.1's, so existing word models keep
working. Google's own graph has one extra ReLU after the first convolution and a different mel
scale. This file follows openWakeWord on both, because the word models expect that.
"""
import sys
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
import scipy.signal
import tensorflow as tf
from onnx import TensorProto, helper, numpy_helper

node = helper.make_node


def save(nodes, weights, name, inp, out, path):
    graph = helper.make_graph(
        nodes, name,
        [helper.make_tensor_value_info(inp[0], TensorProto.FLOAT, inp[1])],
        [helper.make_tensor_value_info(out[0], TensorProto.FLOAT, out[1])],
        [numpy_helper.from_array(np.asarray(v), k) for k, v in weights.items()],
    )
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 13)])
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, str(path))


def build_mel(path):
    """25 ms periodic Hann window in a 512-point FFT, 10 ms step, 32 Slaney mel bands from 60 to
    3800 Hz, power in dB, limited to 80 dB below the peak."""
    def to_mel(f):
        f = np.asarray(f, float)
        return np.where(f >= 1000, 15 + np.log(np.maximum(f, 1e-9) / 1000) / (np.log(6.4) / 27), f / (200 / 3))

    def to_hz(m):
        return np.where(m >= 15, 1000 * np.exp((np.log(6.4) / 27) * (m - 15)), m * 200 / 3)

    n, k = np.arange(512), np.arange(257)[:, None]
    window = np.zeros(512)
    window[56:456] = scipy.signal.get_window("hann", 400)
    angle = 2 * np.pi * k * n / 512
    edges = to_hz(np.linspace(to_mel(60), to_mel(3800), 34))
    f = (np.arange(257) * 16000 / 512)[:, None]
    bands = np.maximum(0, np.minimum((f - edges[:-2]) / (edges[1:-1] - edges[:-2]),
                                     (edges[2:] - f) / (edges[2:] - edges[1:-1])))
    bands *= 2 / (edges[2:] - edges[:-2])
    weights = {
        "real": (np.cos(angle) * window).astype(np.float32)[:, None],
        "imag": (-np.sin(angle) * window).astype(np.float32)[:, None],
        "bands": bands.astype(np.float32), "axis": np.array([1]), "floor": np.float32(1e-10),
        "to_db": np.float32(10 / np.log(10)), "range": np.float32(80),
    }
    nodes = [
        node("Unsqueeze", ["input", "axis"], ["x"]),
        node("Conv", ["x", "real"], ["re"], strides=[160], kernel_shape=[512]),
        node("Conv", ["x", "imag"], ["im"], strides=[160], kernel_shape=[512]),
        node("Mul", ["re", "re"], ["re2"]), node("Mul", ["im", "im"], ["im2"]),
        node("Add", ["re2", "im2"], ["power"]), node("Transpose", ["power"], ["frames"], perm=[0, 2, 1]),
        node("MatMul", ["frames", "bands"], ["mel"]), node("Clip", ["mel", "floor"], ["clipped"]),
        node("Log", ["clipped"], ["log"]), node("Mul", ["log", "to_db"], ["db"]),
        node("ReduceMax", ["db"], ["peak"], keepdims=0), node("Sub", ["peak", "range"], ["lowest"]),
        node("Max", ["db", "lowest"], ["limited"]), node("Unsqueeze", ["limited", "axis"], ["output"]),
    ]
    save(nodes, weights, "melspectrogram", ("input", ["batch", "samples"]), ("output", ["batch", 1, "time", 32]), path)


def build_embedding(google, path):
    ckpt = tf.train.load_checkpoint(str(Path(google) / "variables" / "variables"))
    get = lambda name: ckpt.get_tensor("embeddings/state/MudpuppyLite/" + name)
    suffix = lambda i: f"_{i}" if i else ""
    pools = {2: [2, 2], 6: [1, 2], 10: [2, 2], 14: [1, 2], 18: [2, 2]}
    nodes, weights, last = [node("Transpose", ["input_1"], ["x"], perm=[0, 3, 1, 2])], {"min": np.float32(-0.4)}, "x"
    for i in range(20):
        kernel = get(("Conv" + suffix(i - 1) if i else "ZeroMeanConv2d") + "/weights")
        if i == 0:
            kernel = kernel - kernel.mean(axis=(0, 1), keepdims=True)
        pads = [0, 1, 0, 1] if kernel.shape[1] == 3 else [0, 0, 0, 0]
        if i == 19:
            weights["w19"] = kernel.transpose(3, 2, 0, 1)
            nodes += [node("Conv", [last, "w19"], ["y"], pads=pads), node("Transpose", ["y"], ["embedding"], perm=[0, 2, 3, 1])]
            break
        gamma, beta, mean, var = (get(f"BatchNorm{suffix(i)}/{v}") for v in ("gamma", "beta", "moving_mean", "moving_variance"))
        scale = gamma / np.sqrt(var + 1e-3)
        weights[f"w{i}"], weights[f"b{i}"] = (kernel * scale).transpose(3, 2, 0, 1), beta - mean * scale
        nodes += [node("Conv", [last, f"w{i}", f"b{i}"], [f"c{i}"], pads=pads),
                  node("LeakyRelu", [f"c{i}"], [f"l{i}"], alpha=0.2), node("Max", [f"l{i}", "min"], [f"m{i}"])]
        last = f"m{i}"
        if i in pools:
            nodes.append(node("MaxPool", [last], [f"p{i}"], kernel_shape=pools[i], strides=pools[i]))
            last = f"p{i}"
    save(nodes, weights, "speech_embedding", ("input_1", ["batch", 76, 32, 1]), ("embedding", ["batch", 1, 1, 96]), path)


def compare(ours, theirs):
    rng = np.random.default_rng(0)
    for name, x in (("melspectrogram.onnx", rng.normal(0, 3000, (1, 160000)).round()),
                    ("embedding_model.onnx", rng.normal(0, 1.5, (200, 76, 32, 1)))):
        out = []
        for folder in (ours, theirs):
            s = ort.InferenceSession(str(Path(folder) / name), providers=["CPUExecutionProvider"])
            out.append(s.run(None, {s.get_inputs()[0].name: x.astype(np.float32)})[0].ravel())
        print(name, "largest difference:", np.abs(out[0] - out[1]).max(), "largest value:", np.abs(out[1]).max())


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    build_mel(out / "melspectrogram.onnx")
    build_embedding(sys.argv[1], out / "embedding_model.onnx")
    if len(sys.argv) > 3:
        compare(out, sys.argv[3])
