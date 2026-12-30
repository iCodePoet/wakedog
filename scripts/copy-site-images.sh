#!/usr/bin/env bash
# Copies the pictures that the website shows into site/images, so that they are stored only once.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p site/images
cp assets/mascot/*.svg docs/images/*.png site/images/
