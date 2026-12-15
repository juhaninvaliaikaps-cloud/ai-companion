# Third-party notices

## PSD2Live runtime

The files under `Assets/_Project/Plugins/x86_64` (`p2l_runtime.dll`, `libp2l_runtime.so`) and the C# bindings `Assets/_Project/Scripts/P2lRuntime/P2lNative.cs`, `P2l.cs`, and `P2LCharacter.cs` are from the PSD2Live runtime, commit `f4aa42b50410b4cbfdc87729c111cf15c03b5a82`.

https://github.com/tsunehimatoi/psd2live

The runtime (`runtime/`, including `p2l_runtime` and the C# bindings) is MIT. Copyright (c) 2026 PSD2Live contributors.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

The PSD2Live desktop application is GPL-3.0 and is not included in this repository.

The runtime reads compressed `.p2lrt` chunks with miniz_oxide 0.8.9 (MIT, Zlib, or Apache-2.0) and adler2 2.0.1 (0BSD, MIT, or Apache-2.0), and with ruzstd 0.8.3 (MIT) and twox-hash 2.1.5 (MIT). Those crates are linked into the native libraries above.

`Live2D`, `Cubism`, and the Cubism file extensions are trademarks of Live2D Inc. This project does not include the Cubism SDK.
