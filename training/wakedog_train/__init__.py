"""Trains WakeDog word models from text. See training/README.md."""

import os

# ONNX Runtime can send usage data to Microsoft. It reads this when it first loads.
# https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md
os.environ.setdefault("ORT_DISABLE_TELEMETRY", "1")
