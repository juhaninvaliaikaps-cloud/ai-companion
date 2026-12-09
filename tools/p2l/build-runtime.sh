#!/bin/sh
# Rebuild the MIT PSD2Live runtime (not the GPL app) for the plugin files in
# Assets/_Project/Plugins. Pin: f4aa42b50410b4cbfdc87729c111cf15c03b5a82
set -e
ROOT=$(CDPATH= cd -- "$(dirname "$0")/../.." && pwd)
WORK=${TMPDIR:-/tmp}/psd2live-runtime-src
if [ ! -d "$WORK/.git" ]; then
    git clone --depth 1 --filter=blob:none --sparse https://github.com/tsunehimatoi/psd2live.git "$WORK"
fi
cd "$WORK"
git fetch --depth 1 origin f4aa42b50410b4cbfdc87729c111cf15c03b5a82
git checkout f4aa42b50410b4cbfdc87729c111cf15c03b5a82
git sparse-checkout set runtime
cd runtime
rustup target add x86_64-pc-windows-gnu
cargo build --release --lib
RUSTFLAGS="-C link-arg=-static -C link-arg=-static-libgcc -C link-arg=-static-libstdc++" \
    cargo build --release --lib --target x86_64-pc-windows-gnu
cp target/release/libp2l_runtime.so "$ROOT/Assets/_Project/Plugins/x86_64/libp2l_runtime.so"
cp target/x86_64-pc-windows-gnu/release/p2l_runtime.dll "$ROOT/Assets/_Project/Plugins/x86_64/p2l_runtime.dll"
echo "copied libp2l_runtime.so and p2l_runtime.dll"
