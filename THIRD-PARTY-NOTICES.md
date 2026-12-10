# Third-party notices

Iodine.CSUI reproduces the third-party work below, and its notice is kept here. Vendored binaries carry their licences beside them: AccessKit's native libraries in `src/Iodine.CSUI.Core/native/accesskit`. The other native libraries (SDL3, wgpu-native, HarfBuzz) come from NuGet packages under their own licences.

## Base UI (`@base-ui/react` v1.9.0)

Reproduced in `src/Iodine.Headless.CSUI`: the behaviour and algorithms of the primitives (keyboard and focus handling, change reasons, the transition status machine, typeahead), as described in Iodine.Headless.Blazor's port documentation. No source is copied; the C# is written for this framework.

```
MIT License

Copyright (c) 2019 Material-UI SAS

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
