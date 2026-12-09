# Notices

The checker is an authoring tool in this repository. It does not ship in the Happi player. Nothing here is a neural-network weight.

Each library below allows commercial use. Happi is a commercial product, so a library that forbids commercial use does not belong in this tool.

| Piece | Version tested | Licence | Commercial use |
| --- | --- | --- | --- |
| This tool (`tools/layer-consistency`) | — | Part of this repository | Yes |
| Pillow | 13.0.0 | MIT-CMU | Yes |
| NumPy | 1.26.4 | BSD-3-Clause | Yes |
| psd-tools | 1.27.0 | MIT | Yes |
| attrs (installed with psd-tools) | 26.1.0 | MIT | Yes |
| pytest (tests only; not needed to run a check) | 9.2.0 | MIT | Yes |

No model is downloaded. The identity check is a CIE Lab grid and histogram written in this tool, not a face-recognition network.

Pillow's SPDX identifier is MIT-CMU. That is the permissive Pillow / historical PIL licence. NumPy's BSD-3-Clause text asks that the licence notice be kept with redistributed NumPy; we depend on it, we do not vendor it.
