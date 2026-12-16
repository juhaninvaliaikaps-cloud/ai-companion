#!/usr/bin/env python3
"""Run the layer consistency check without installing the package.

    python tools/layer-consistency/check.py --reference ref.png --set name=folder_or.psd --out report
"""

from __future__ import annotations

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from layer_consistency.cli import main  # noqa: E402

if __name__ == "__main__":
    raise SystemExit(main())
